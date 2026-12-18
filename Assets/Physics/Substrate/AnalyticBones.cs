using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>One bone: a run of pieces in the set's piece array, joined by smooth union.</summary>
    public struct BoneBody
    {
        public int   firstPiece, pieceCount;
        public float maxBlend;                 // widest blend among its pieces
        public Vector3 boundsMin, boundsMax;   // local box that contains the whole surface
    }

    /// <summary>
    /// Bones as analytic rounded-convex unions (TDD §4.1, candidate A): flat arrays of plain
    /// structs, built once by AnalyticBoneSetBuilder. Shapes are stored in each bone's local
    /// frame and never change with pose; a bone's pose is a position and a rotation, and
    /// never a scale (TDD §4.5).
    /// </summary>
    public sealed class AnalyticBoneSet
    {
        public BonePiece[] pieces;
        public BoneBody[]  bodies;
        public Vector3[]   hullTriangles;      // prism cores: 3 vertices per triangle
        public Vector3[]   hullPlaneNormals;   // prism cores: outward unit normal per face
        public float[]     hullPlaneOffsets;   // prism cores: face plane is dot(normal, x) = offset

        public Vector3[]    position;          // pose per body, set each frame by whatever drives the rig
        public Quaternion[] rotation;

        /// <summary>
        /// How the blended answer is corrected (see AnalyticBones.SampleLocal).
        /// −1 = none: the raw blended value, which is not a true distance (tests and cost only).
        ///  0 = one step from the query point. 1+ = that many further steps on the surface.
        /// </summary>
        public int refineSteps = 2;

        public int BodyCount => bodies.Length;
    }

    /// <summary>
    /// The surface query for analytic bones. Static, and touching only the set's arrays.
    ///
    /// Inside one bone the pieces are joined by smooth union (Appendix A.7). A plain union
    /// takes the smaller of two distances, which leaves a V-shaped valley where two pieces
    /// meet and makes the normal flip from one piece's to the other's in a single step.
    /// Smooth union subtracts a small bump wherever the two distances are within a blend
    /// width k of each other, which fills the valley with a rounded fillet; the normal
    /// becomes a weighted mix of the two, sliding from one to the other across the fillet.
    ///
    /// Bones are never blended with each other: across bones the nearest simply wins.
    /// </summary>
    public static class AnalyticBones
    {
        // A piece further than this many blend widths beyond the nearest one cannot change
        // the answer, so the nearest piece's exact closed-form answer is returned as it is.
        // Fillet surfaces lie within 1.25 k of both pieces they join; 1.5 covers a fillet
        // that itself blends with a third piece.
        const float ExactReach = 1.5f;

        /// <summary>
        /// The blended field at a point in the bone's local frame: its value f (zero on the
        /// surface, negative inside), its gradient g (which way f grows fastest; a unit
        /// vector away from blends, shorter inside one), and the piece nearest by its own distance.
        /// Excluded pieces are skipped before any blending. False if none are left.
        /// </summary>
        public static bool Field(AnalyticBoneSet set, int body, Vector3 p, uint excluded,
                                 out float f, out Vector3 g, out int nearestPiece,
                                 out Vector3 nearestNormal, out bool exact)
        {
            BoneBody b = set.bodies[body];
            f = 0f; g = default; nearestPiece = -1; nearestNormal = default;
            float nearest = float.PositiveInfinity, second = float.PositiveInfinity;

            for (int i = 0; i < b.pieceCount; i++)
            {
                if ((excluded & (1u << i)) != 0) continue;
                BonePiece piece = set.pieces[b.firstPiece + i];
                Pieces.Evaluate(in piece, p, set.hullTriangles, set.hullPlaneNormals, set.hullPlaneOffsets,
                                out float d, out Vector3 n);

                if (d < nearest) { second = nearest; nearest = d; nearestNormal = n; }
                else if (d < second) second = d;

                if (nearestPiece < 0) { f = d; g = n; nearestPiece = i; continue; }
                if (d == nearest) nearestPiece = i;

                float k = piece.blend;
                float gap = Mathf.Abs(f - d);
                if (k <= 0f || gap >= k)
                {
                    if (d < f) { f = d; g = n; }                 // plain union: the nearer wins outright
                }
                else
                {
                    // Smooth union, A.7. m is the new piece's share of the normal: one half
                    // where the two distances are equal, rising to 1 as it becomes the nearer by k.
                    float h = (k - gap) / k;
                    float m = 0.5f + 0.5f * (f - d) / k;
                    g = Vector3.LerpUnclamped(g, n, m);
                    f = Mathf.Min(f, d) - h * h * k * 0.25f;
                }
            }

            // Also direct: a point well clear of the whole bone. There the walk to the surface
            // is long and can end on the wrong side of a valley, while the nearest piece's
            // answer is off by at most the fillet's depth (k/4). Nothing in contact is this far out.
            float reach = ExactReach * b.maxBlend;
            exact = b.maxBlend <= 0f || second - Mathf.Abs(nearest) >= reach || nearest >= reach;
            return nearestPiece >= 0;
        }

        /// <summary>
        /// Surface query in the bone's local frame.
        ///
        /// Away from any blend the nearest piece's answer is exact and is returned directly.
        /// Near a blend the field value is not a true distance — in a valley it changes up
        /// to about 30% too slowly — so the answer is corrected by walking to the surface:
        /// step along the gradient by (value ÷ slope), re-measure, repeat, sliding sideways
        /// between steps so the surface point ends up directly under the query point.
        /// </summary>
        public static bool SampleLocal(AnalyticBoneSet set, int body, Vector3 p, uint excluded,
                                       out SurfaceSample s)
        {
            s = default;
            s.body = body;
            s.p0 = s.p1 = s.p2 = -1;

            if (!Field(set, body, p, excluded, out float f, out Vector3 g, out int piece,
                       out Vector3 pieceNormal, out bool exact))
                return false;

            int   steps = set.refineSteps;
            float slopeSq = g.sqrMagnitude;
            if (exact || steps < 0 || slopeSq < 1e-12f)
            {
                Vector3 direct = slopeSq >= 1e-12f ? g / Mathf.Sqrt(slopeSq) : pieceNormal;
                s.normal = direct; s.signedDist = f; s.point = p - f * direct; s.element = piece;
                return true;
            }

            float   maxSlide = set.bodies[body].maxBlend;
            Vector3 n = g / Mathf.Sqrt(slopeSq);
            Vector3 q = p - g * (f / slopeSq);                   // first step, from the query point
            for (int it = 0; it < steps; it++)
            {
                Field(set, body, q, excluded, out float fq, out Vector3 gq, out piece, out _, out _);
                float sq = gq.sqrMagnitude;
                if (sq < 1e-12f) break;
                n = gq / Mathf.Sqrt(sq);
                q -= gq * (fq / sq);                             // land on the surface
                if (it + 1 < steps)
                {
                    // Slide along the surface toward the point directly under p; the next pass re-lands.
                    Vector3 offset = p - q;
                    Vector3 slide = offset - Vector3.Dot(offset, n) * n;
                    float len = slide.magnitude;
                    if (len > maxSlide) slide *= maxSlide / len; // far from the surface: stay stable, not exact
                    q += slide;
                }
            }

            s.point = q; s.normal = n; s.signedDist = Vector3.Dot(p - q, n); s.element = piece;
            return true;
        }

        /// <summary>Surface query against one bone, in world space, at the bone's current pose.</summary>
        public static bool Sample(AnalyticBoneSet set, int body, Vector3 p, uint excluded,
                                  ref SubstrateHint hint, out SurfaceSample s)
        {
            Vector3    origin = set.position[body];
            Quaternion turn   = set.rotation[body];

            if (!SampleLocal(set, body, Quaternion.Inverse(turn) * (p - origin), excluded, out s))
                return false;

            s.point  = origin + turn * s.point;
            s.normal = turn * s.normal;
            hint.body = body; hint.element = s.element;
            return true;
        }

        /// <summary>
        /// The nearest bone of the whole set wins, with no blending between bones (A.7).
        /// Joint-line hand-off and region masks replace this plain choice at 4b-5.
        /// </summary>
        /// <param name="excludedPerBody">Excluded-piece bits per body, or null for none.</param>
        public static bool SampleNearest(AnalyticBoneSet set, Vector3 p, uint[] excludedPerBody,
                                         ref SubstrateHint hint, out SurfaceSample s)
        {
            s = default;
            bool any = false;
            SubstrateHint scratch = default;
            for (int body = 0; body < set.bodies.Length; body++)
            {
                uint excluded = excludedPerBody != null ? excludedPerBody[body] : 0u;
                if (!Sample(set, body, p, excluded, ref scratch, out SurfaceSample candidate)) continue;
                if (any && candidate.signedDist >= s.signedDist) continue;
                s = candidate; any = true;
            }
            if (any) { hint.body = s.body; hint.element = s.element; }
            return any;
        }
    }
}
