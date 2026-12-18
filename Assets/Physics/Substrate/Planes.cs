using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Flat, rigid surfaces as a substrate kind: a floor, or the plates of a press test.
    /// One plane per body. The simplest substrate there is, and exact at any distance,
    /// which the analytic bones are not (they are accurate near their surface only).
    /// </summary>
    public sealed class PlaneSet
    {
        public Vector3[] normal;   // unit, pointing out of the solid side
        public float[]   offset;   // the plane is dot(normal, p) = offset

        public int BodyCount => normal.Length;
    }

    /// <summary>The surface query for planes. Static, and touching only the set's arrays.</summary>
    public static class Planes
    {
        public static bool Sample(PlaneSet set, int body, Vector3 p, ref SubstrateHint hint, out SurfaceSample s)
        {
            Vector3 n = set.normal[body];
            float   d = Vector3.Dot(n, p) - set.offset[body];

            s = default;
            s.point = p - d * n; s.normal = n; s.signedDist = d;
            s.body = body;
            s.p0 = s.p1 = s.p2 = -1;         // rigid: no particles own the surface point
            hint.body = body; hint.element = 0;
            return true;
        }
    }
}
