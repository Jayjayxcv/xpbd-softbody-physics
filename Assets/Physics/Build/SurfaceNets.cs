using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Turns an analytic bone into triangles for display, from the query itself, so what is
    /// drawn is exactly what tissue will touch — smoothed valleys included.
    ///
    /// Method ("surface nets"): measure the bone's field on a grid; put one vertex in every
    /// grid cell the surface passes through; join the vertices of neighbouring cells. Each
    /// vertex is then moved onto the true surface with the real query, and takes the
    /// query's normal and piece id.
    ///
    /// Display only. The triangles follow the grid, so this is not the ring-based layout
    /// 4b-4a needs on articular surfaces; the snap-to-surface step is the reusable part.
    /// </summary>
    public static class SurfaceNets
    {
        public sealed class Result
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> normals  = new List<Vector3>();
            public readonly List<int>     pieces   = new List<int>();   // piece id under each vertex
            public readonly List<int>     triangles = new List<int>();
        }

        /// <param name="cell">Grid spacing, in the bone's units. Features smaller than this are lost.</param>
        public static Result Build(AnalyticBoneSet set, int body, float cell)
        {
            BoneBody b = set.bodies[body];
            Vector3 origin = b.boundsMin - Vector3.one * (2f * cell);
            Vector3 size   = b.boundsMax - b.boundsMin + Vector3.one * (4f * cell);
            int nx = Mathf.CeilToInt(size.x / cell) + 1, ny = Mathf.CeilToInt(size.y / cell) + 1, nz = Mathf.CeilToInt(size.z / cell) + 1;

            // The field at every grid corner. Only its sign and rough size are used here.
            var field = new float[nx * ny * nz];
            int Corner(int i, int j, int k) => i + nx * (j + ny * k);
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        AnalyticBones.Field(set, body, origin + new Vector3(i, j, k) * cell, 0u,
                                            out float f, out _, out _, out _, out _);
                        field[Corner(i, j, k)] = f;
                    }

            // One vertex per cell the surface crosses: the average of where it cuts the cell's edges.
            var result = new Result();
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var vertexOfCell = new int[cx * cy * cz];
            int Cell(int i, int j, int k) => i + cx * (j + cy * k);

            for (int k = 0; k < cz; k++)
                for (int j = 0; j < cy; j++)
                    for (int i = 0; i < cx; i++)
                    {
                        Vector3 sum = Vector3.zero;
                        int cuts = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int a = EdgeCorners[e, 0], c = EdgeCorners[e, 1];
                            int ai = i + (a & 1), aj = j + ((a >> 1) & 1), ak = k + ((a >> 2) & 1);
                            int ci = i + (c & 1), cj = j + ((c >> 1) & 1), ck = k + ((c >> 2) & 1);
                            float fa = field[Corner(ai, aj, ak)], fc = field[Corner(ci, cj, ck)];
                            if ((fa < 0f) == (fc < 0f)) continue;
                            float t = fa / (fa - fc);
                            sum += Vector3.Lerp(new Vector3(ai, aj, ak), new Vector3(ci, cj, ck), t);
                            cuts++;
                        }
                        if (cuts == 0) { vertexOfCell[Cell(i, j, k)] = -1; continue; }

                        vertexOfCell[Cell(i, j, k)] = result.vertices.Count;
                        result.vertices.Add(origin + sum / cuts * cell);
                    }

            // Every grid edge the surface cuts is shared by four cells: join their vertices into a quad.
            for (int k = 1; k < cz; k++)
                for (int j = 1; j < cy; j++)
                    for (int i = 1; i < cx; i++)
                    {
                        bool inside = field[Corner(i, j, k)] < 0f;
                        if (inside != field[Corner(i + 1, j, k)] < 0f)
                            Quad(result, vertexOfCell[Cell(i, j - 1, k - 1)], vertexOfCell[Cell(i, j, k - 1)],
                                         vertexOfCell[Cell(i, j, k)],         vertexOfCell[Cell(i, j - 1, k)]);
                        if (inside != field[Corner(i, j + 1, k)] < 0f)
                            Quad(result, vertexOfCell[Cell(i - 1, j, k - 1)], vertexOfCell[Cell(i, j, k - 1)],
                                         vertexOfCell[Cell(i, j, k)],         vertexOfCell[Cell(i - 1, j, k)]);
                        if (inside != field[Corner(i, j, k + 1)] < 0f)
                            Quad(result, vertexOfCell[Cell(i - 1, j - 1, k)], vertexOfCell[Cell(i, j - 1, k)],
                                         vertexOfCell[Cell(i, j, k)],         vertexOfCell[Cell(i - 1, j, k)]);
                    }

            // Move every vertex onto the true surface, and take the true normal and piece id there.
            for (int v = 0; v < result.vertices.Count; v++)
            {
                AnalyticBones.SampleLocal(set, body, result.vertices[v], 0u, out SurfaceSample s);
                result.vertices[v] = s.point;
                result.normals.Add(s.normal);
                result.pieces.Add(s.element);
            }

            // Wind every triangle so its face points the way the surface does.
            List<int> tri = result.triangles;
            for (int t = 0; t < tri.Count; t += 3)
            {
                Vector3 a = result.vertices[tri[t]], c = result.vertices[tri[t + 1]], d = result.vertices[tri[t + 2]];
                Vector3 facing = result.normals[tri[t]] + result.normals[tri[t + 1]] + result.normals[tri[t + 2]];
                if (Vector3.Dot(Vector3.Cross(c - a, d - a), facing) < 0f) (tri[t + 1], tri[t + 2]) = (tri[t + 2], tri[t + 1]);
            }
            return result;
        }

        static void Quad(Result result, int a, int b, int c, int d)
        {
            if (a < 0 || b < 0 || c < 0 || d < 0) return;
            result.triangles.Add(a); result.triangles.Add(b); result.triangles.Add(c);
            result.triangles.Add(a); result.triangles.Add(c); result.triangles.Add(d);
        }

        // A cell's 12 edges as pairs of its corners; corner bits are (x, y, z).
        static readonly int[,] EdgeCorners =
        {
            { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 },   // along x
            { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 },   // along y
            { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 },   // along z
        };
    }
}
