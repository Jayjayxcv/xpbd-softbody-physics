using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Each piece type's closed-form query (Appendix A.8) against brute force, at random
    /// points outside the piece, inside its rounded skin, and inside its core.
    ///
    /// Independent check: BruteForce.Query, a grid search over the core's surface in double
    /// precision. Can fail: a wrong clamp, axis, face winding or inside case moves the
    /// answer by millimetres, against a tolerance of a hundredth of a millimetre.
    /// The pieces are placed off-centre and tilted so an axis mix-up cannot hide.
    /// </summary>
    public class PieceQueryTests
    {
        const int    Points = 1500;
        const double DistTolerance   = 1e-5;    // metres: 0.01 mm
        const double PointTolerance  = 2e-5;
        const double NormalTolerance = 0.05;    // degrees
        const double Margin = 0.03;             // sample this far around the piece

        static readonly StringBuilder Report = new StringBuilder();

        [OneTimeSetUp]
        public void Begin()
        {
            Report.Clear();
            Report.AppendLine($"{Points} random points per piece type, within {F(Margin * 1000, 0)} mm of it. Units: metres.");
            Report.AppendLine("Reference: brute-force grid search over the core surface, double precision.");
            Report.AppendLine($"Tolerances: distance {F(DistTolerance * 1000, 3)} mm, closest point {F(PointTolerance * 1000, 3)} mm, normal {F(NormalTolerance, 2)} deg.");
            Report.AppendLine("Closest point and normal are compared outside the core only: deep inside, two faces can be equally near.");
            Report.AppendLine();
            Report.AppendLine("piece type         outside  in skin  in core   worst dist err (mm)  worst point err (mm)  worst normal err (deg)");
        }

        [OneTimeTearDown]
        public void End() => Write("4b-2", "piece_query_vs_brute_force", Report.ToString());

        [Test]
        public void Sphere_MatchesBruteForce()
        {
            var centre = new Vector3(0.01f, -0.02f, 0.03f);
            var b = new AnalyticBoneSetBuilder();
            b.BeginBody(); b.AddSphere(centre, 0.02f);
            Check("sphere", b.Build(), BruteForce.Point(centre), p => false, 0.02, hasCoreInterior: false);
        }

        [Test]
        public void Capsule_MatchesBruteForce()
        {
            Vector3 a = new Vector3(0.01f, 0f, 0.005f), c = new Vector3(-0.02f, 0.12f, 0.03f);
            var b = new AnalyticBoneSetBuilder();
            b.BeginBody(); b.AddCapsule(a, c, 0.015f);
            Check("capsule", b.Build(), BruteForce.Segment(a, c), p => false, 0.015, hasCoreInterior: false);
        }

        [Test]
        public void RoundedCylinder_MatchesBruteForce()
        {
            Vector3 centre = new Vector3(0.005f, 0.01f, -0.01f), axis = new Vector3(1f, 2f, -1f);
            const float outerRadius = 0.04f, outerHalf = 0.025f, edge = 0.008f;
            var b = new AnalyticBoneSetBuilder();
            b.BeginBody(); b.AddRoundedCylinder(centre, axis, outerRadius, outerHalf, edge);
            double coreRadius = outerRadius - edge, coreHalf = outerHalf - edge;
            Check("rounded cylinder", b.Build(),
                  BruteForce.Cylinder(centre, axis, coreRadius, coreHalf),
                  p => BruteForce.InsideCylinder(p, centre, axis, coreRadius, coreHalf), edge, hasCoreInterior: true);
        }

        [Test]
        public void RoundedPrism_MatchesBruteForce()
        {
            // A tapering triangular prism, like the shin crest but fatter so its core has room inside.
            Vector3[] start = { new Vector3(0.030f, 0.01f, 0f), new Vector3(-0.010f, 0.01f, 0.020f), new Vector3(-0.010f, 0.01f, -0.020f) };
            Vector3[] end   = { new Vector3(0.015f, 0.15f, 0f), new Vector3(-0.005f, 0.15f, 0.010f), new Vector3(-0.005f, 0.15f, -0.010f) };
            const float edge = 0.004f;
            var b = new AnalyticBoneSetBuilder();
            b.BeginBody(); b.AddRoundedPrism(start, end, edge);

            D3[][] tris = BruteForce.PrismTriangles(Array.ConvertAll(start, v => (D3)v), Array.ConvertAll(end, v => (D3)v));
            Check("rounded prism", b.Build(), BruteForce.Triangles(tris), p => BruteForce.InsideConvex(p, tris), edge, hasCoreInterior: true);
        }

        static void Check(string name, AnalyticBoneSet set, BruteForce.Patch[] core, Func<D3, bool> insideCore,
                          double radius, bool hasCoreInterior)
        {
            var random = new System.Random(20261009);
            BoneBody body = set.bodies[0];
            Vector3 min = body.boundsMin - Vector3.one * (float)Margin, size = body.boundsMax - body.boundsMin + Vector3.one * (float)(2 * Margin);

            int outside = 0, inSkin = 0, inCore = 0;
            double worstDist = 0, worstPoint = 0, worstNormal = 0;

            for (int i = 0; i < Points; i++)
            {
                // Every third point is pulled close to the piece, where the inside cases live.
                var p = new Vector3(min.x + size.x * (float)random.NextDouble(), min.y + size.y * (float)random.NextDouble(),
                                    min.z + size.z * (float)random.NextDouble());
                if (i % 3 != 0)
                {
                    Vector3 centre = 0.5f * (body.boundsMin + body.boundsMax);
                    p = centre + (p - centre) * (float)random.NextDouble() * 0.7f;
                }

                Assert.IsTrue(AnalyticBones.SampleLocal(set, 0, p, 0u, out SurfaceSample s));
                BruteForce.Answer reference = BruteForce.Query(p, core, insideCore, radius);

                if (reference.insideCore) inCore++; else if (reference.signedDist <= 0) inSkin++; else outside++;

                worstDist = Math.Max(worstDist, Math.Abs(s.signedDist - reference.signedDist));
                Assert.AreEqual(1.0, s.normal.magnitude, 1e-4, $"{name}: normal is not unit length at {p:F4}");

                if (reference.insideCore) continue;
                double pointErr = ((D3)s.point - reference.point).Length;
                worstPoint = Math.Max(worstPoint, pointErr);
                if (reference.coreDist > 0.0005)   // right on the core the direction is ill-defined
                    worstNormal = Math.Max(worstNormal, D3.AngleDegrees(s.normal, reference.normal));
            }

            Report.AppendLine($"{name,-18} {outside,7}  {inSkin,7}  {inCore,7}   {F(worstDist * 1000, 5),19}  {F(worstPoint * 1000, 5),20}  {F(worstNormal, 4),22}");

            // The test must have visited every case it claims to cover.
            Assert.Greater(outside, 100, $"{name}: too few points outside");
            Assert.Greater(inSkin, 30, $"{name}: too few points inside the rounded skin");
            if (hasCoreInterior) Assert.Greater(inCore, 30, $"{name}: too few points inside the core");

            Assert.LessOrEqual(worstDist, DistTolerance, $"{name}: signed distance");
            Assert.LessOrEqual(worstPoint, PointTolerance, $"{name}: closest point");
            Assert.LessOrEqual(worstNormal, NormalTolerance, $"{name}: normal");
        }
    }
}
