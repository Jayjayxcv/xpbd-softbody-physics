using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Box lattice → tets. Each cell is split into 5 tets: four corner tets and one central
    /// tet. The split mirrors from one cell to the next (by the parity of i+j+k) so the
    /// face diagonals alternate direction. A single split repeated everywhere would make
    /// every face diagonal lean the same way, and the body would shear or drift that way.
    /// </summary>
    public static class BoxTetMesher
    {
        /// <param name="size">Box dimensions; the box is centred on the origin.</param>
        /// <param name="cells">Cells along x, y, z.</param>
        /// <param name="rounding">0 = box; toward 1 the lattice is pulled toward an
        /// ellipsoid, rounding the corners so it reads as a blob. Kept below 1 so corner
        /// cells are not squashed flat.</param>
        public static TetMesh Build(Vector3 size, Vector3Int cells, float rounding = 0f)
        {
            if (cells.x < 1 || cells.y < 1 || cells.z < 1)
                throw new ArgumentException("Need at least one cell along each axis.");
            if (rounding < 0f || rounding > 0.9f)
                throw new ArgumentException("Rounding must be in [0, 0.9].");

            int nx = cells.x + 1, ny = cells.y + 1, nz = cells.z + 1;
            int Index(int i, int j, int k) => (k * ny + j) * nx + i;

            Vector3 half = size * 0.5f;
            var positions = new Vector3[nx * ny * nz];
            for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                // q in [-1, 1]^3
                var q = new Vector3(2f * i / cells.x - 1f, 2f * j / cells.y - 1f, 2f * k / cells.z - 1f);
                if (rounding > 0f && q.sqrMagnitude > 0f)
                {
                    float inf = Mathf.Max(Mathf.Abs(q.x), Mathf.Max(Mathf.Abs(q.y), Mathf.Abs(q.z)));
                    q = Vector3.Lerp(q, q * (inf / q.magnitude), rounding);   // cube shell → sphere shell
                }
                positions[Index(i, j, k)] = Vector3.Scale(q, half);
            }

            var tets = new List<int>(cells.x * cells.y * cells.z * 20);
            for (int k = 0; k < cells.z; k++)
            for (int j = 0; j < cells.y; j++)
            for (int i = 0; i < cells.x; i++)
            {
                // Corner v[b] for b = x + 2y + 4z, so v0 = (0,0,0) and v7 = (1,1,1).
                int v0 = Index(i, j, k),         v1 = Index(i + 1, j, k);
                int v2 = Index(i, j + 1, k),     v3 = Index(i + 1, j + 1, k);
                int v4 = Index(i, j, k + 1),     v5 = Index(i + 1, j, k + 1);
                int v6 = Index(i, j + 1, k + 1), v7 = Index(i + 1, j + 1, k + 1);

                if (((i + j + k) & 1) == 0)
                {
                    // Central tet on the odd corners; each even corner cut off with its three neighbours.
                    tets.AddRange(new[] { v1, v2, v4, v7 });
                    tets.AddRange(new[] { v0, v1, v2, v4 });
                    tets.AddRange(new[] { v3, v1, v2, v7 });
                    tets.AddRange(new[] { v5, v1, v4, v7 });
                    tets.AddRange(new[] { v6, v2, v4, v7 });
                }
                else
                {
                    // Mirror image: central tet on the even corners.
                    tets.AddRange(new[] { v0, v3, v5, v6 });
                    tets.AddRange(new[] { v1, v0, v3, v5 });
                    tets.AddRange(new[] { v2, v0, v3, v6 });
                    tets.AddRange(new[] { v4, v0, v5, v6 });
                    tets.AddRange(new[] { v7, v3, v5, v6 });
                }
            }

            var mesh = new TetMesh { positions = positions, tets = tets.ToArray() };
            mesh.BuildSurface();
            return mesh;
        }
    }
}
