using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Done-when 1a: a tiered curve's force is continuous across each tier boundary.
    ///
    /// The curve under test: rest band ±5%, a tier adding 3× stiffness from ±20%, hard at
    /// ±50%. Rest value 1, represented volume 1 and modulus 100 make α₀ = 0.01 and
    /// α₁ = 1/300, so the settled force is 100 per unit of stretch past the band, 400 per
    /// unit past ±20%, and nothing gets past ±50%.
    /// </summary>
    public class TierCurveTests
    {
        static TissueMaterial TieredMaterial() => new TissueMaterial
        {
            name = "tiers", firmness = 100f, relaxationTime = 0.05f,
            stretch = new TierProfile(
                TierSpec.Band(-0.05f, 0.05f, 1f),
                TierSpec.Band(-0.2f, 0.2f, 3f),
                TierSpec.Hard(-0.5f, 0.5f)),
        };

        // Settled stretch for a load, read off the curve: tension positive.
        static float ExpectedStretch(float load)
        {
            float f = Mathf.Abs(load), e;
            if      (f <= 15f)  e = 0.05f + f / 100f;
            else if (f <  135f) e = (f + 65f) / 400f;
            else                e = 0.5f;
            return Mathf.Sign(load) * e;
        }

        [Test]
        public void SettledForce_IsContinuous_AcrossEachTierBoundary()
        {
            TierCurve curve = TieredMaterial().stretch.ToCurve(1f, 1f, 100f);
            float scale = Mathf.Abs(curve.SettledForce(1.5f - 1e-5f));   // largest soft force, ≈135

            var report = new StringBuilder();
            report.AppendLine("Curve: rest band ±5%, +3x from ±20%, hard ±50%; rest 1, modulus 100.");
            report.AppendLine($"Force scale (just inside the hard limit): {F(scale, 3)}. Pass: jump < 1e-3 of scale.");
            report.AppendLine("A continuous force has a jump that shrinks in proportion to eps; a real jump would not.");
            report.AppendLine();
            report.AppendLine("boundary  force inside  force on  force outside  jump(eps=1e-3)  jump(eps=1e-4)");

            foreach (float bound in new[] { 0.8f, 0.95f, 1.05f, 1.2f })
            {
                float outward = bound > 1f ? 1f : -1f;
                float jump3 = Mathf.Abs(curve.SettledForce(bound + outward * 1e-3f) - curve.SettledForce(bound - outward * 1e-3f));
                float jump4 = Mathf.Abs(curve.SettledForce(bound + outward * 1e-4f) - curve.SettledForce(bound - outward * 1e-4f));

                report.AppendLine($"{F(bound, 2),8}  {F(curve.SettledForce(bound - outward * 1e-4f), 4),12}  " +
                                  $"{F(curve.SettledForce(bound), 4),8}  {F(curve.SettledForce(bound + outward * 1e-4f), 4),13}  " +
                                  $"{F(jump3, 5),14}  {F(jump4, 5),14}");
                Assert.Less(jump4, 1e-3f * scale, $"force jumps at {bound}");
            }

            Write("4b-1", "tier_continuity_curve", report.ToString());
        }

        /// <summary>
        /// The same curve, but driven through the solver: a weight hangs on it and the load
        /// is swept through every boundary, in tension and compression. If the solver's
        /// force jumped anywhere, a range of loads would all settle at the same stretch — a
        /// flat spot. Loads past the hard limit must stay at it.
        /// </summary>
        [Test]
        public void HangingWeight_SettlesOnTheCurve_AndNeverPassesTheHardLimit()
        {
            var loads = new List<float>();
            for (float f = 2.5f; f <= 200f; f += 2.5f) { loads.Add(f); loads.Add(-f); }
            loads.Sort();

            var stretch   = new float[loads.Count];
            float worstRel = 0f, worstHard = 0f, worstLambda = 0f;

            var report = new StringBuilder();
            report.AppendLine("Weight of mass 1 on the tiered spring, load = weight, 8 substeps, 20 s per load.");
            report.AppendLine("Negative load = compression. 'lambda force' = sum over tiers of lambda/h^2.");
            report.AppendLine();
            report.AppendLine("    load  expected  settled   rel.err  lambda force");

            for (int i = 0; i < loads.Count; i++)
            {
                float load = loads[i];
                var b = new XpbdWorldBuilder();
                int mat    = b.AddMaterial(TieredMaterial());
                int anchor = b.AddParticle(Vector3.zero);
                int bob    = b.AddParticle(new Vector3(0f, -1f, 0f), 1f);
                b.Pin(anchor);
                b.AddDistance(anchor, bob, 1f, mat);

                XpbdWorld world = b.Build();
                world.substeps = 8;
                world.gravity  = new Vector3(0f, -load, 0f);
                for (int s = 0; s < 600; s++) world.Step(1f / 30f);

                stretch[i] = (world.x[anchor].y - world.x[bob].y) - 1f;
                float expected = ExpectedStretch(load);
                float rel = Mathf.Abs(stretch[i] - expected) / Mathf.Abs(expected);
                float lambdaForce = 0f;
                for (int k = 0; k < 3; k++) lambdaForce += world.DistanceTierForce(0, k);

                worstRel = Mathf.Max(worstRel, rel);
                if (Mathf.Abs(load) >= 135f) worstHard = Mathf.Max(worstHard, Mathf.Abs(stretch[i]) - 0.5f);
                worstLambda = Mathf.Max(worstLambda, Mathf.Abs(Mathf.Abs(lambdaForce) - Mathf.Abs(load)) / Mathf.Abs(load));

                report.AppendLine($"{F(load, 1),8}  {F(expected, 5),8}  {F(stretch[i], 5),8}  {F(rel, 5),8}  {F(lambdaForce, 3),12}");
            }

            // No flat spots: between neighbouring loads below the hard limit, the stretch must
            // grow by at least half what the curve says.
            float worstSlopeRatio = float.MaxValue;
            for (int i = 1; i < loads.Count; i++)
            {
                if (Mathf.Abs(loads[i]) >= 135f || Mathf.Abs(loads[i - 1]) >= 135f) continue;
                if (Mathf.Sign(loads[i]) != Mathf.Sign(loads[i - 1])) continue;   // across zero: the rest band
                float measured = stretch[i] - stretch[i - 1];
                float expected = ExpectedStretch(loads[i]) - ExpectedStretch(loads[i - 1]);
                worstSlopeRatio = Mathf.Min(worstSlopeRatio, measured / expected);
            }

            report.AppendLine();
            report.AppendLine($"Worst relative error vs the curve:     {F(worstRel, 5)}   (pass < 0.02)");
            report.AppendLine($"Worst overshoot past the hard limit:   {F(worstHard, 6)}  (pass <= 1e-4)");
            report.AppendLine($"Smallest step ratio (flat-spot check): {F(worstSlopeRatio, 4)}   (pass > 0.5; 1 = exactly the curve)");
            report.AppendLine($"Worst lambda-force error vs the load:  {F(worstLambda, 5)}   (reported)");
            Write("4b-1", "tier_continuity_solver", report.ToString());

            Assert.Less(worstRel, 0.02f, "settled stretch strays from the curve");
            Assert.LessOrEqual(worstHard, 1e-4f, "hard limit exceeded");
            Assert.Greater(worstSlopeRatio, 0.5f, "flat spot in the force-stretch response");
        }
    }
}
