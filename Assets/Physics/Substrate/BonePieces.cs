using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>The core a piece is built on. The piece is that core inflated by its radius.</summary>
    public enum PieceShape : byte
    {
        Sphere,            // core: a point
        Capsule,           // core: a line segment
        RoundedCylinder,   // core: a solid cylinder
        RoundedPrism,      // core: a small convex polyhedron (the shin crest's triangular prism)
    }

    /// <summary>
    /// One rounded-convex piece of a bone, in the bone's local frame (TDD §4.1, candidate A).
    /// Plain numbers only; a prism's core lives in the set's shared hull arrays.
    /// </summary>
    public struct BonePiece
    {
        public PieceShape shape;
        public Vector3 a;            // sphere: centre · capsule: segment start · cylinder: centre
        public Vector3 b;            // capsule: segment end · cylinder: unit axis
        public float   halfLength;   // cylinder core: half its length along the axis
        public float   coreRadius;   // cylinder core: its radius
        public float   radius;       // r: how far the core is inflated
        public float   blend;        // k: smooth-union width when this piece joins the ones before it; 0 = plain union
        public int     firstTriangle, triangleCount;   // prism core: range in hullTriangles (3 vertices each)
        public int     firstPlane, planeCount;         // prism core: range in hullPlaneNormals / hullPlaneOffsets
    }

    /// <summary>
    /// Closest point on one rounded-convex piece (TDD Appendix A.8): find the nearest point
    /// q on the core, then distance = |p − q| − r and normal = (p − q)/|p − q|. Exact, with
    /// no iteration. If p is inside the core itself, the nearest face of the core gives the
    /// (negative) distance and the direction instead.
    ///
    /// The nearest surface point is always p − d·n, so it is not returned separately.
    /// </summary>
    public static class Pieces
    {
        public static void Evaluate(in BonePiece c, Vector3 p, Vector3[] hullTriangles,
                                    Vector3[] hullPlaneNormals, float[] hullPlaneOffsets,
                                    out float d, out Vector3 n)
        {
            float core;   // signed distance to the core
            switch (c.shape)
            {
                case PieceShape.Sphere:
                    FromCorePoint(p, c.a, Vector3.up, out core, out n);
                    break;

                case PieceShape.Capsule:
                {
                    Vector3 ab = c.b - c.a;
                    float denom = Vector3.Dot(ab, ab);
                    float t = denom > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - c.a, ab) / denom) : 0f;
                    FromCorePoint(p, c.a + ab * t, ab, out core, out n);
                    break;
                }

                case PieceShape.RoundedCylinder:
                    Cylinder(in c, p, out core, out n);
                    break;

                default:
                    Hull(in c, p, hullTriangles, hullPlaneNormals, hullPlaneOffsets, out core, out n);
                    break;
            }
            d = core - c.radius;
        }

        static void FromCorePoint(Vector3 p, Vector3 q, Vector3 axis, out float dist, out Vector3 n)
        {
            Vector3 v = p - q;
            dist = v.magnitude;
            n = dist > 1e-9f ? v / dist : AnyPerpendicular(axis);   // p on the core: any outward direction is as good
        }

        static void Cylinder(in BonePiece c, Vector3 p, out float dist, out Vector3 n)
        {
            Vector3 axis = c.b;
            Vector3 rel  = p - c.a;
            float   t    = Vector3.Dot(rel, axis);              // how far along the axis
            Vector3 side = rel - t * axis;
            float   rho  = side.magnitude;                      // how far from the axis
            Vector3 radial = rho > 1e-9f ? side / rho : AnyPerpendicular(axis);

            float outRadial = rho - c.coreRadius;               // past the round wall by this much
            float outAxial  = Mathf.Abs(t) - c.halfLength;      // past an end face by this much

            if (outRadial <= 0f && outAxial <= 0f)
            {
                // Inside the core: the nearer of the wall and the end face decides.
                if (outRadial > outAxial) { dist = outRadial; n = radial; }
                else                      { dist = outAxial;  n = t >= 0f ? axis : -axis; }
                return;
            }

            // Outside: clamp onto the core. Slide along the axis and stop at the ends; pull in to the wall.
            Vector3 q = c.a + Mathf.Clamp(t, -c.halfLength, c.halfLength) * axis
                            + Mathf.Min(rho, c.coreRadius) * radial;
            Vector3 v = p - q;
            dist = v.magnitude;
            n = dist > 1e-9f ? v / dist : radial;
        }

        static void Hull(in BonePiece c, Vector3 p, Vector3[] tris, Vector3[] planeN, float[] planeD,
                         out float dist, out Vector3 n)
        {
            // How far p is outside each face plane. If outside none, p is inside the core,
            // and the least-negative plane is its nearest face.
            float deepest = float.NegativeInfinity;
            int   face = c.firstPlane;
            for (int i = c.firstPlane; i < c.firstPlane + c.planeCount; i++)
            {
                float s = Vector3.Dot(planeN[i], p) - planeD[i];
                if (s > deepest) { deepest = s; face = i; }
            }
            if (deepest <= 0f) { dist = deepest; n = planeN[face]; return; }

            // Outside: nearest point on each of the core's triangles, keep the best.
            float best = float.PositiveInfinity;
            Vector3 bestQ = p;
            int end = (c.firstTriangle + c.triangleCount) * 3;
            for (int i = c.firstTriangle * 3; i < end; i += 3)
            {
                Vector3 q = ClosestOnTriangle(p, tris[i], tris[i + 1], tris[i + 2]);
                float sq = (p - q).sqrMagnitude;
                if (sq < best) { best = sq; bestQ = q; }
            }
            dist = Mathf.Sqrt(best);
            n = dist > 1e-9f ? (p - bestQ) / dist : planeN[face];
        }

        /// <summary>Closest point on triangle abc to p (Ericson, Real-Time Collision Detection §5.1.5).</summary>
        public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;                              // corner a

            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;                              // corner b

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));   // edge ab

            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;                              // corner c

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));   // edge ac

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
                return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));           // edge bc

            float denom = 1f / (va + vb + vc);                               // inside the face
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        static Vector3 AnyPerpendicular(Vector3 axis)
        {
            Vector3 other = Mathf.Abs(axis.x) < 0.9f * axis.magnitude ? Vector3.right : Vector3.up;
            Vector3 perp = Vector3.Cross(axis, other);
            float len = perp.magnitude;
            return len > 1e-12f ? perp / len : Vector3.up;
        }
    }
}
