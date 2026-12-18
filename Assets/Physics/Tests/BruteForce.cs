using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>A double-precision vector, so the reference answers are not limited by float rounding.</summary>
    struct D3
    {
        public double x, y, z;
        public D3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator D3(Vector3 v) => new D3(v.x, v.y, v.z);
        public Vector3 ToVector3() => new Vector3((float)x, (float)y, (float)z);
        public static D3 operator +(D3 a, D3 b) => new D3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static D3 operator -(D3 a, D3 b) => new D3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static D3 operator *(D3 a, double s) => new D3(a.x * s, a.y * s, a.z * s);
        public static double Dot(D3 a, D3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static D3 Cross(D3 a, D3 b) => new D3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public double Length => Math.Sqrt(Dot(this, this));
        public D3 Normalized => this * (1.0 / Length);
        /// <summary>Angle in degrees, accurate for very small angles (an arc-cosine is not).</summary>
        public static double AngleBetween(D3 a, D3 b) => Math.Atan2(Cross(a, b).Length, Dot(a, b)) * 180.0 / Math.PI;

        public static double AngleDegrees(D3 a, D3 b) =>
            Math.Acos(Math.Max(-1.0, Math.Min(1.0, Dot(a.Normalized, b.Normalized)))) * 180.0 / Math.PI;
    }

    /// <summary>
    /// Reference answers for single pieces, found the slow and obvious way: lay a grid of
    /// points over the core's surface, keep the nearest, zoom in around it and repeat.
    /// It shares no formula with the closed-form query — no clamps, no case analysis —
    /// so a wrong clamp or a wrong inside case in the query shows up as a mismatch.
    /// </summary>
    static class BruteForce
    {
        /// <summary>A core surface as patches, each a point for (u, v) in the unit square.</summary>
        public delegate D3 Patch(double u, double v);

        public struct Answer
        {
            public double signedDist;   // to the finished (inflated) surface
            public D3 point, normal;
            public bool insideCore;
            public double coreDist;     // unsigned distance to the core's surface
        }

        const int Grid = 40, Levels = 8;
        const double Window = 3.0;   // zoom to this many grid cells either side of the best point

        public static Answer Query(D3 p, Patch[] patches, Func<D3, bool> insideCore, double radius)
        {
            double best = double.PositiveInfinity;
            D3 bestPoint = default;

            foreach (Patch patch in patches)
            {
                double u0 = 0, u1 = 1, v0 = 0, v1 = 1;
                for (int level = 0; level < Levels; level++)
                {
                    double bu = u0, bv = v0, levelBest = double.PositiveInfinity;
                    for (int i = 0; i <= Grid; i++)
                        for (int j = 0; j <= Grid; j++)
                        {
                            double u = u0 + (u1 - u0) * i / Grid, v = v0 + (v1 - v0) * j / Grid;
                            D3 s = patch(u, v);
                            double dist = (p - s).Length;
                            if (dist < levelBest) { levelBest = dist; bu = u; bv = v; }
                            if (dist < best) { best = dist; bestPoint = s; }
                        }
                    double du = (u1 - u0) * Window / Grid, dv = (v1 - v0) * Window / Grid;
                    u0 = Math.Max(0, bu - du); u1 = Math.Min(1, bu + du);
                    v0 = Math.Max(0, bv - dv); v1 = Math.Min(1, bv + dv);
                }
            }

            bool inside = insideCore(p);
            double core = inside ? -best : best;
            D3 away = best > 1e-12 ? (p - bestPoint) * (1.0 / best) : new D3(0, 1, 0);
            D3 normal = inside ? away * -1.0 : away;
            double d = core - radius;
            return new Answer { signedDist = d, normal = normal, point = p - normal * d, insideCore = inside, coreDist = best };
        }

        // ── Core surfaces, written from their definitions ────────────────────────

        public static Patch[] Point(D3 centre) => new Patch[] { (u, v) => centre };

        public static Patch[] Segment(D3 a, D3 b) => new Patch[] { (u, v) => a + (b - a) * u };

        public static Patch[] Cylinder(D3 centre, D3 axis, double radius, double halfLength)
        {
            axis = axis.Normalized;
            D3 e1 = D3.Cross(axis, Math.Abs(axis.x) < 0.9 ? new D3(1, 0, 0) : new D3(0, 1, 0)).Normalized;
            D3 e2 = D3.Cross(axis, e1);
            D3 Ring(double u) => (e1 * Math.Cos(2 * Math.PI * u) + e2 * Math.Sin(2 * Math.PI * u)) * radius;
            // End faces as a square squeezed onto the disc, not as angle and radius: in a polar
            // grid every angle meets at the centre, and the zoom would lock onto the wrong one.
            D3 Disc(double u, double v)
            {
                // Each square ring maps to one circle, so every disc point has exactly one (u, v).
                double x = 2 * u - 1, y = 2 * v - 1, r = Math.Sqrt(x * x + y * y);
                double squeeze = r > 0 ? radius * Math.Max(Math.Abs(x), Math.Abs(y)) / r : 0;
                return e1 * (x * squeeze) + e2 * (y * squeeze);
            }
            return new Patch[]
            {
                (u, v) => centre + axis * ((2 * v - 1) * halfLength) + Ring(u),         // wall
                (u, v) => centre + axis * ((2 * v - 1) * halfLength) + Ring(u + 0.5),   // wall again, seam on the far side
                (u, v) => centre + axis * halfLength + Disc(u, v),               // end faces
                (u, v) => centre - axis * halfLength + Disc(u, v),
            };
        }

        public static bool InsideCylinder(D3 p, D3 centre, D3 axis, double radius, double halfLength)
        {
            axis = axis.Normalized;
            D3 rel = p - centre;
            double t = D3.Dot(rel, axis);
            return Math.Abs(t) <= halfLength && (rel - axis * t).Length <= radius;
        }

        /// <summary>The prism's faces as triangles, from its six corners alone.</summary>
        public static D3[][] PrismTriangles(D3[] start, D3[] end)
        {
            var tris = new List<D3[]> { new[] { start[0], start[1], start[2] }, new[] { end[0], end[1], end[2] } };
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                tris.Add(new[] { start[i], start[j], end[j] });
                tris.Add(new[] { start[i], end[j], end[i] });
            }
            return tris.ToArray();
        }

        public static Patch[] Triangles(D3[][] tris)
        {
            var patches = new Patch[tris.Length];
            for (int t = 0; t < tris.Length; t++)
            {
                D3 a = tris[t][0], ab = tris[t][1] - a, ac = tris[t][2] - a;
                // The unit square folded onto the triangle along its diagonal, so no corner is a
                // pinch point where the zoom could lock onto the wrong side.
                patches[t] = (u, v) => u + v <= 1 ? a + ab * u + ac * v : a + ab * (1 - u) + ac * (1 - v);
            }
            return patches;
        }

        /// <summary>Inside a convex polyhedron = on the inner side of every face.</summary>
        public static bool InsideConvex(D3 p, D3[][] tris)
        {
            D3 centroid = new D3(0, 0, 0);
            foreach (D3[] t in tris) centroid = centroid + t[0] + t[1] + t[2];
            centroid = centroid * (1.0 / (3 * tris.Length));

            foreach (D3[] t in tris)
            {
                D3 n = D3.Cross(t[1] - t[0], t[2] - t[0]);
                if (D3.Dot(n, centroid - t[0]) > 0) n = n * -1.0;   // make it point outward
                if (D3.Dot(n, p - t[0]) > 0) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Reference answers for a whole bone. The bone's surface is defined as where the
    /// smooth-union field is zero, so the reference needs that field — written here
    /// separately, in double precision, straight from Appendix A.7. Everything after that
    /// is independent of the query: surface points are found by bisection along rays, the
    /// nearest one by search, and the normal by finite differences. None of it uses the
    /// query's gradient mix, its correction steps, or its "far from any blend" shortcut.
    ///
    /// The per-piece distances it blends come from Pieces.Evaluate, which PieceQueryTests
    /// checks against brute force on its own.
    /// </summary>
    sealed class BoneReference
    {
        readonly AnalyticBoneSet _set;
        readonly int _body;
        public readonly List<D3> cloud = new List<D3>();

        public BoneReference(AnalyticBoneSet set, int body, int seeds, int directions, int randomSeed)
        {
            _set = set; _body = body;
            BuildCloud(seeds, directions, new System.Random(randomSeed));
        }

        public double PieceDistance(int piece, D3 p)
        {
            BoneBody b = _set.bodies[_body];
            Pieces.Evaluate(in _set.pieces[b.firstPiece + piece], p.ToVector3(), _set.hullTriangles,
                            _set.hullPlaneNormals, _set.hullPlaneOffsets, out float d, out _);
            return d;
        }

        /// <summary>The smooth-union field, A.7, folded over the pieces in order.</summary>
        public double F(D3 p)
        {
            BoneBody b = _set.bodies[_body];
            double acc = PieceDistance(0, p);
            for (int i = 1; i < b.pieceCount; i++)
            {
                double d = PieceDistance(i, p), k = _set.pieces[b.firstPiece + i].blend;
                double h = k > 0 ? Math.Max(k - Math.Abs(acc - d), 0) / k : 0;
                acc = Math.Min(acc, d) - h * h * k / 4;
            }
            return acc;
        }

        /// <summary>True where blending changes the surface: the field differs from the plain nearest-piece distance.</summary>
        public bool InBlend(D3 p)
        {
            BoneBody b = _set.bodies[_body];
            double nearest = double.PositiveInfinity;
            for (int i = 0; i < b.pieceCount; i++) nearest = Math.Min(nearest, PieceDistance(i, p));
            return Math.Abs(F(p) - nearest) > 1e-7;
        }

        /// <summary>Gradient by central differences. The step is large enough to swamp float noise in the piece distances.</summary>
        public D3 Gradient(D3 p, double h = 1e-4) => new D3(
            F(new D3(p.x + h, p.y, p.z)) - F(new D3(p.x - h, p.y, p.z)),
            F(new D3(p.x, p.y + h, p.z)) - F(new D3(p.x, p.y - h, p.z)),
            F(new D3(p.x, p.y, p.z + h)) - F(new D3(p.x, p.y, p.z - h))) * (1.0 / (2 * h));

        /// <summary>Move a nearby point onto the surface.</summary>
        public D3 Project(D3 p)
        {
            for (int i = 0; i < 12; i++)
            {
                double f = F(p);
                if (Math.Abs(f) < 2e-9) break;
                D3 g = Gradient(p);
                p = p - g * (f / D3.Dot(g, g));
            }
            return p;
        }

        // Rays from random points inside the bone, each followed to where it first leaves.
        void BuildCloud(int seeds, int directions, System.Random random)
        {
            BoneBody b = _set.bodies[_body];
            D3 min = b.boundsMin, size = (D3)b.boundsMax - b.boundsMin;
            double reach = size.Length;
            const double march = 0.001;

            for (int s = 0, tries = 0; s < seeds && tries < seeds * 2000; tries++)
            {
                var seed = new D3(min.x + size.x * random.NextDouble(), min.y + size.y * random.NextDouble(),
                                  min.z + size.z * random.NextDouble());
                if (F(seed) > -0.002) continue;
                s++;

                for (int k = 0; k < directions; k++)
                {
                    // Evenly spread directions (a Fibonacci spiral on the sphere), turned differently per seed.
                    double z = 1 - 2 * (k + 0.5) / directions, ring = Math.Sqrt(1 - z * z);
                    double angle = k * 2.399963229728653 + s;
                    var dir = new D3(ring * Math.Cos(angle), ring * Math.Sin(angle), z);

                    double inside = 0, outside = -1;
                    for (double t = march; t < reach; t += march)
                    {
                        if (F(seed + dir * t) > 0) { outside = t; break; }
                        inside = t;
                    }
                    if (outside < 0) continue;
                    for (int i = 0; i < 40; i++)
                    {
                        double mid = 0.5 * (inside + outside);
                        if (F(seed + dir * mid) > 0) outside = mid; else inside = mid;
                    }
                    cloud.Add(seed + dir * (0.5 * (inside + outside)));
                }
            }
        }

        public struct Answer { public double signedDist; public D3 point, normal; }

        /// <summary>
        /// Nearest surface point to p: the nearest cloud point, then a search over a patch
        /// of the surface around it that shrinks until it is far finer than any tolerance.
        /// </summary>
        public Answer Query(D3 p)
        {
            D3 x = cloud[0];
            double best = double.PositiveInfinity;
            foreach (D3 c in cloud)
            {
                D3 d = p - c;
                double sq = D3.Dot(d, d);
                if (sq < best) { best = sq; x = c; }
            }
            best = Math.Sqrt(best);

            double patch = 0.006;
            for (int level = 0; level < 14; level++)
            {
                D3 n = Gradient(x).Normalized;
                D3 t1 = D3.Cross(n, Math.Abs(n.x) < 0.9 ? new D3(1, 0, 0) : new D3(0, 1, 0)).Normalized;
                D3 t2 = D3.Cross(n, t1);
                D3 centre = x;
                for (int i = -3; i <= 3; i++)
                    for (int j = -3; j <= 3; j++)
                    {
                        if (i == 0 && j == 0) continue;
                        D3 candidate = Project(centre + (t1 * i + t2 * j) * (patch / 3));
                        double dist = (p - candidate).Length;
                        if (dist < best) { best = dist; x = candidate; }
                    }
                patch *= 0.45;
            }

            return new Answer { signedDist = F(p) < 0 ? -best : best, point = x, normal = Gradient(x).Normalized };
        }
    }
}
