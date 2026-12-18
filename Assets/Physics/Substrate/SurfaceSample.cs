using UnityEngine;

namespace CharacterCreator.Physics
{
    // ── The substrate contract (TDD §5.1) ──────────────────────────────────────
    //
    // Given a point, a substrate answers four things: where the nearest point on its
    // surface is, which way is "out" there, how far away the point is (negative if
    // inside), and which particles own that surface point.
    //
    // The TDD writes this as an interface. In code it is plain structs plus one static
    // function per substrate kind, picked by a switch on SubstrateKind, because an
    // interface call is a managed virtual call and Burst cannot compile one.

    /// <summary>The answer to one surface query.</summary>
    public struct SurfaceSample
    {
        public Vector3 point;        // nearest point on the substrate surface
        public Vector3 normal;       // outward unit normal there
        public float   signedDist;   // positive outside, negative inside
        public int     body;         // which substrate body
        public int     element;      // piece id within the body (analytic) or triangle id (mesh)
        public int     p0, p1, p2;   // particles defining the point; −1 for rigid substrates
        public float   u, v, w;      // their shares; ignored when rigid
    }

    /// <summary>What a sliding particle remembers between substeps.</summary>
    public struct SubstrateHint
    {
        public int body;
        public int element;
    }

    /// <summary>Which code answers for a substrate. Mesh surfaces join at 4b-3, composites at 4b-5.</summary>
    public enum SubstrateKind : byte
    {
        AnalyticBone = 0,
        Plane        = 1,
    }

    /// <summary>A reference to one substrate body: the kind picks the code, the index picks the body.</summary>
    public struct SubstrateRef
    {
        public SubstrateKind kind;
        public int body;
    }

    /// <summary>Every substrate the solver can query, one flat data set per kind.</summary>
    public sealed class Substrates
    {
        public AnalyticBoneSet bones;
        public PlaneSet        planes;
    }

    public static class Substrate
    {
        /// <summary>
        /// The one entry point every sliding layer calls. Returns false when the substrate
        /// has no surface to offer at all (every piece excluded); the sample is then unset.
        /// </summary>
        /// <param name="excluded">Bit i set = skip element i of this body (analytic pieces only).</param>
        public static bool Sample(Substrates all, SubstrateRef target, Vector3 p, uint excluded,
                                  ref SubstrateHint hint, out SurfaceSample sample)
        {
            switch (target.kind)
            {
                case SubstrateKind.AnalyticBone:
                    return AnalyticBones.Sample(all.bones, target.body, p, excluded, ref hint, out sample);
                case SubstrateKind.Plane:
                    return Planes.Sample(all.planes, target.body, p, ref hint, out sample);
                default:
                    sample = default;
                    return false;
            }
        }
    }
}
