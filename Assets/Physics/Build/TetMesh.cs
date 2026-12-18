using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// A tetrahedral mesh in its rest shape: plain data, no physics. Generators produce
    /// these; XpbdWorldBuilder.AddTetMesh turns one into particles and constraints.
    /// </summary>
    public sealed class TetMesh
    {
        public Vector3[] positions;   // rest positions, local
        public int[]     tets;        // 4 indices per tet
        public int[]     surface;     // 3 indices per boundary triangle, wound to face outward

        public int TetCount => tets.Length / 4;

        /// <summary>
        /// Find the boundary: tet faces that belong to only one tet. Each is wound so that
        /// cross(b − a, c − a) points away from the tet it came from, which is outward and
        /// is also the side Unity renders as front-facing.
        /// </summary>
        public void BuildSurface()
        {
            var faces = new Dictionary<(int, int, int), (int a, int b, int c, int opposite, int count)>();

            for (int t = 0; t < TetCount; t++)
            {
                int i0 = tets[4 * t], i1 = tets[4 * t + 1], i2 = tets[4 * t + 2], i3 = tets[4 * t + 3];
                AddFace(faces, i0, i1, i2, i3);
                AddFace(faces, i0, i1, i3, i2);
                AddFace(faces, i0, i2, i3, i1);
                AddFace(faces, i1, i2, i3, i0);
            }

            var tris = new List<int>();
            foreach (var f in faces.Values)
            {
                if (f.count != 1) continue;
                Vector3 a = positions[f.a], b = positions[f.b], c = positions[f.c];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                bool inward = Vector3.Dot(normal, positions[f.opposite] - a) > 0f;
                tris.Add(f.a);
                tris.Add(inward ? f.c : f.b);
                tris.Add(inward ? f.b : f.c);
            }
            surface = tris.ToArray();
        }

        /// <summary>
        /// The surface area each particle stands for: a third of every boundary triangle it
        /// is a corner of, the same lumping as mass. This is the A in a contact's compliance.
        /// With `only`, a triangle counts only if all three of its corners are marked — the
        /// way to take one face of a body, such as the underside that lies on a substrate.
        /// </summary>
        public float[] SurfaceAreaPerParticle(bool[] only = null)
        {
            var area = new float[positions.Length];
            for (int t = 0; t < surface.Length; t += 3)
            {
                int a = surface[t], b = surface[t + 1], c = surface[t + 2];
                if (only != null && !(only[a] && only[b] && only[c])) continue;
                float third = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]).magnitude / 6f;
                area[a] += third; area[b] += third; area[c] += third;
            }
            return area;
        }

        static void AddFace(Dictionary<(int, int, int), (int, int, int, int, int)> faces,
                            int a, int b, int c, int opposite)
        {
            var key = Sorted(a, b, c);
            faces[key] = faces.TryGetValue(key, out var f)
                ? (f.Item1, f.Item2, f.Item3, f.Item4, f.Item5 + 1)
                : (a, b, c, opposite, 1);
        }

        static (int, int, int) Sorted(int a, int b, int c)
        {
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            return (a, b, c);
        }
    }
}
