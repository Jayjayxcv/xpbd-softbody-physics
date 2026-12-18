using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Each whole knee bone's query against an independent reference, at points scattered
    /// from 2 mm inside the surface to 30 mm outside it, half of them over blended valleys.
    ///
    /// Independent check: BoneReference — surface found by bisection, nearest point by
    /// search, normal by finite differences (see its summary for what it shares and does not).
    /// Control: the same comparison with the correction switched off must FAIL the distance
    /// tolerance in the valleys. If it passed, the test would not be looking where the
    /// blended value is wrong, and a pass for the corrected query would mean nothing.
    /// </summary>
    public class BoneQueryTests
    {
        const int Points = 900;

        // Pass marks, for points within ContactBand of the surface, which is where tissue
        // in contact sits. Fixed at the first measurement (2026-10-09); see the results file.
        const double ContactBand = 0.002;
        const double DistTolerance   = 2e-5;    // metres
        const double PointTolerance  = 1e-4;
        const double NormalTolerance = 0.5;     // degrees

        static readonly double[] Bands = { ContactBand, 0.010, 0.030 };
        static readonly string[] BandNames = { "within 2 mm", "2 to 10 mm", "10 to 30 mm" };
        static readonly int[] Modes = { -1, 0, 1, 2 };
        static readonly string[] ModeNames = { "no correction", "1 step from the point", "+1 step on surface", "+2 steps (default)" };

        static readonly StringBuilder Report = new StringBuilder();

        [OneTimeSetUp]
        public void Begin()
        {
            Report.Clear();
            Report.AppendLine($"{Points} points per bone, bone-local frame, metres. Errors are the worst over the points in each band.");
            Report.AppendLine("Reference: surface by bisection on the A.7 field in double precision, nearest point by search,");
            Report.AppendLine("normal by finite differences. Reference accuracy is about 0.001 mm and 0.05 deg.");
            Report.AppendLine($"Pass marks (default correction, {BandNames[0]} of the surface): distance {F(DistTolerance * 1000, 3)} mm, " +
                              $"closest point {F(PointTolerance * 1000, 3)} mm, normal {F(NormalTolerance, 2)} deg.");
            Report.AppendLine("Bands further out are reported, not asserted: nothing in contact sits there.");
        }

        [OneTimeTearDown]
        public void End() => Write("4b-2", "bone_query_vs_reference", Report.ToString());

        [TestCase(KneeBones.Femur)]
        [TestCase(KneeBones.Tibia)]
        [TestCase(KneeBones.Patella)]
        public void WholeBone_MatchesReference(int body)
        {
            AnalyticBoneSet set = KneeBones.Build(new KneeDimensions());
            var reference = new BoneReference(set, body, seeds: 120, directions: 160, randomSeed: 7 + body);
            var random = new System.Random(100 + body);
            bool blended = set.bodies[body].maxBlend > 0f;

            var valley = new List<D3>();
            foreach (D3 c in reference.cloud) if (reference.InBlend(c)) valley.Add(c);

            // worst[mode, band, 0 = clear of blends / 1 = in a blend, 0 = dist / 1 = point / 2 = normal]
            var worst = new double[Modes.Length, Bands.Length, 2, 3];
            var count = new int[Bands.Length, 2];

            for (int i = 0; i < Points; i++)
            {
                // Start on the surface (every other point in a valley, if the bone has one) and step off along the normal.
                D3 start = blended && valley.Count > 0 && i % 2 == 0
                    ? valley[random.Next(valley.Count)]
                    : reference.cloud[random.Next(reference.cloud.Count)];
                double u = random.NextDouble();
                double offset = i % 3 == 0 ? -0.002 + 0.004 * u : i % 3 == 1 ? 0.002 + 0.008 * u : 0.010 + 0.020 * u;
                Vector3 p = (start + reference.Gradient(start).Normalized * offset).ToVector3();

                BoneReference.Answer truth = reference.Query(p);
                int band = Math.Abs(truth.signedDist) <= Bands[0] ? 0 : Math.Abs(truth.signedDist) <= Bands[1] ? 1 : 2;
                int zone = reference.InBlend(truth.point) ? 1 : 0;
                count[band, zone]++;

                for (int m = 0; m < Modes.Length; m++)
                {
                    set.refineSteps = Modes[m];
                    Assert.IsTrue(AnalyticBones.SampleLocal(set, body, p, 0u, out SurfaceSample s));
                    Assert.IsFalse(float.IsNaN(s.signedDist) || float.IsNaN(s.point.x) || float.IsNaN(s.normal.x), $"NaN at {p:F5}");

                    double[] errors =
                    {
                        Math.Abs(s.signedDist - truth.signedDist),
                        ((D3)s.point - truth.point).Length,
                        D3.AngleDegrees(s.normal, truth.normal),
                    };
                    for (int e = 0; e < 3; e++) worst[m, band, zone, e] = Math.Max(worst[m, band, zone, e], errors[e]);
                }
            }

            Report.AppendLine();
            Report.AppendLine($"== {KneeBones.BodyNames[body]} ==  reference cloud: {reference.cloud.Count} surface points, {valley.Count} of them in a blend");
            for (int zone = 0; zone < 2; zone++)
            {
                if (zone == 1 && !blended) continue;
                Report.AppendLine(zone == 0 ? "  Clear of blends:" : "  In a blended valley:");
                Report.AppendLine("    correction               band          points   dist err (mm)  point err (mm)  normal err (deg)");
                for (int m = 0; m < Modes.Length; m++)
                    for (int b = 0; b < Bands.Length; b++)
                        Report.AppendLine($"    {ModeNames[m],-24} {BandNames[b],-12} {count[b, zone],7}   {F(worst[m, b, zone, 0] * 1000, 5),13}  " +
                                          $"{F(worst[m, b, zone, 1] * 1000, 5),14}  {F(worst[m, b, zone, 2], 4),16}");
            }

            const int Default = 3, Raw = 0;
            Assert.Greater(count[0, 0], 50, "too few contact-band points clear of blends");
            for (int zone = 0; zone < 2; zone++)
            {
                Assert.LessOrEqual(worst[Default, 0, zone, 0], DistTolerance,   $"signed distance, zone {zone}");
                Assert.LessOrEqual(worst[Default, 0, zone, 1], PointTolerance,  $"closest point, zone {zone}");
                Assert.LessOrEqual(worst[Default, 0, zone, 2], NormalTolerance, $"normal, zone {zone}");
            }

            if (!blended) return;
            Assert.Greater(count[0, 1], 100, "too few contact-band points in a valley");
            Report.AppendLine($"  Control: with no correction the valley distance error is {F(worst[Raw, 0, 1, 0] * 1000, 4)} mm, " +
                              $"{F(worst[Raw, 0, 1, 0] / DistTolerance, 1)}x the pass mark (must be over 5x).");
            Assert.Greater(worst[Raw, 0, 1, 0], 5 * DistTolerance,
                           "control: the uncorrected value passed too, so this test cannot tell a corrected distance from an uncorrected one");
        }
    }
}
