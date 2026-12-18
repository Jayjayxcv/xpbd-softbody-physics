using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Headless runs of the 4b-1 scene, built from the same BlobScenario code and default
    /// settings the scene uses, so these numbers describe what you see. Only "no inverted
    /// tets" is asserted; the rest is reported for the visual read and for the
    /// firmness-by-size decision (TDD §3.6).
    /// </summary>
    public class BlobDropMeasurements
    {
        const float Dt = 1f / 30f;

        internal struct Trace
        {
            public float peakSquash;        // lowest height ratio after first touching the floor
            public float settledRatio;      // height ratio at the end
            public float wobblePeriod;      // time between the first two height maxima after impact
            public float settleTime;        // when every particle stays under 0.01 units/s for good
            public float touchdown;
            public float lateChange;        // how much the height ratio still varied over the last second
        }

        internal static (Trace[] traces, int maxInverted, float maxPenetration) Run(BlobScenarioSettings s, float seconds)
        {
            XpbdWorld world = BlobScenario.Build(s, out BlobScenario.Body[] bodies, out _);
            int steps = Mathf.RoundToInt(seconds / Dt);

            var heights = new List<float>[bodies.Length];
            var touch   = new int[bodies.Length];
            for (int b = 0; b < bodies.Length; b++) { heights[b] = new List<float>(); touch[b] = -1; }
            int maxInverted = 0, lastMoving = 0;
            float maxPenetration = 0f;

            for (int step = 0; step < steps; step++)
            {
                world.Step(Dt);
                maxInverted    = Mathf.Max(maxInverted, BlobScenario.InvertedTets(world));
                maxPenetration = Mathf.Max(maxPenetration, -BlobScenario.LowestPoint(world));
                if (BlobScenario.MaxSpeed(world) >= 0.01f) lastMoving = step;

                for (int b = 0; b < bodies.Length; b++)
                {
                    heights[b].Add(BlobScenario.HeightRatio(world, bodies[b]));
                    if (touch[b] < 0 && LowestOf(world, bodies[b]) < 1e-4f) touch[b] = step;
                }
            }

            var traces = new Trace[bodies.Length];
            for (int b = 0; b < bodies.Length; b++)
            {
                List<float> h = heights[b];
                var t = new Trace { settledRatio = h[h.Count - 1], peakSquash = float.MaxValue, touchdown = touch[b] * Dt };
                for (int i = Mathf.Max(touch[b], 0); i < h.Count; i++) t.peakSquash = Mathf.Min(t.peakSquash, h[i]);

                var maxima = new List<int>();
                for (int i = Mathf.Max(touch[b], 1); i < h.Count - 1 && maxima.Count < 2; i++)
                    if (h[i] > h[i - 1] && h[i] >= h[i + 1]) maxima.Add(i);
                t.wobblePeriod = maxima.Count == 2 ? (maxima[1] - maxima[0]) * Dt : float.NaN;
                t.settleTime   = (lastMoving + 1) * Dt;

                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = Mathf.Max(0, h.Count - 30); i < h.Count; i++) { lo = Mathf.Min(lo, h[i]); hi = Mathf.Max(hi, h[i]); }
                t.lateChange = hi - lo;
                traces[b] = t;
            }
            return (traces, maxInverted, maxPenetration);
        }

        static float LowestOf(XpbdWorld world, in BlobScenario.Body body)
        {
            float lo = float.MaxValue;
            for (int i = body.range.firstParticle; i < body.range.firstParticle + body.range.particleCount; i++)
                lo = Mathf.Min(lo, world.x[i].y);
            return lo;
        }

        static void AppendTable(StringBuilder sb, float[] scales, Trace[] traces)
        {
            sb.AppendLine("  scale  touchdown  peak squash  wobble period  settled height  settle time (all < 0.01/s)");
            for (int i = 0; i < traces.Length; i++)
            {
                Trace t = traces[i];
                string period = float.IsNaN(t.wobblePeriod) ? "  -" : F(t.wobblePeriod, 3) + " s";
                sb.AppendLine($"  {F(scales[i], 1),5}  {F(t.touchdown, 2),7} s  {F(t.peakSquash, 3),11}  {period,13}  " +
                              $"{F(t.settledRatio, 4),14}  {F(t.settleTime, 2),8} s (whole scene)");
            }
        }

        [Test]
        public void SingleBlob_DropsAndSettles_WithoutInverting()
        {
            var s = new BlobScenarioSettings();
            var (traces, maxInverted, maxPenetration) = Run(s, 8f);

            var sb = new StringBuilder();
            sb.AppendLine($"Scene defaults: blob {F(s.blobSize, 2)} wide, {s.cellsAcross}^3 cells, rounding {F(s.rounding, 1)}, " +
                          $"dropped from {F(s.dropHeight, 2)}, {s.substeps} substeps, 30 Hz, 8 s.");
            sb.AppendLine($"Material: E {F(s.material.firmness, 0)} Pa, K/E {F(s.material.volumeRatio, 0)}, " +
                          $"tau {F(s.material.relaxationTime, 3)} s, density {F(s.material.density, 0)}.");
            sb.AppendLine("Height ratio = current height / rest height (1 = undeformed).");
            sb.AppendLine();
            AppendTable(sb, s.Scales, traces);
            sb.AppendLine();
            sb.AppendLine($"Most inverted tets at any step: {maxInverted} (pass: 0)");
            sb.AppendLine($"Floor: a plane substrate through the contact constraint. Deepest floor penetration: {F(maxPenetration, 6)} " +
                          "(the hard volume floors have the last word over the contact, so tissue may clip for a substep on impact: TDD §3.4)");
            Write("4b-1", "blob_drop_single", sb.ToString());

            Assert.AreEqual(0, maxInverted, "a tet inverted during the drop");
        }

        [Test, Timeout(3600000)]
        public void SizeComparison_SameMaterial_AndFirmnessScaledWithSize()
        {
            var sb = new StringBuilder();
            sb.AppendLine("The same blob at 0.5x, 1x and 2x, drop heights scaled to match: each is a scaled copy");
            sb.AppendLine("of the same event, so differences come from physics, not setup. 10 s each.");
            sb.AppendLine("Physical expectation with the same material: relative sag grows in proportion to size,");
            sb.AppendLine("and wobble period grows in proportion to size.");

            sb.AppendLine("Run at 40 substeps, as the scene bakes it: the 0.5x blob's elements are smallest, and at");
            sb.AppendLine("8 substeps its stiff volume is under-resolved (a pressure wave crosses ~4 elements per");
            sb.AppendLine("substep), which makes it behave softer than its material. The 8-substep run shows that bias.");

            int worstInverted = 0;
            foreach (var (compensate, substeps) in new[] { (false, 40), (true, 40), (false, 8) })
            {
                var s = new BlobScenarioSettings
                {
                    mode = BlobScenarioSettings.Mode.SizeComparison,
                    scaleFirmnessWithSize = compensate,
                    substeps = substeps,
                };
                var (traces, maxInverted, _) = Run(s, 10f);
                worstInverted = Mathf.Max(worstInverted, maxInverted);

                sb.AppendLine();
                sb.AppendLine(compensate
                    ? $"Firmness scaled with size (the alternative style setting, toggle ON), {substeps} substeps:"
                    : $"Same material at every size (default, toggle OFF), {substeps} substeps:");
                AppendTable(sb, s.Scales, traces);
                sb.AppendLine($"  inverted tets at any step: {maxInverted}");
            }
            Write("4b-1", "blob_drop_size_comparison", sb.ToString());

            Assert.AreEqual(0, worstInverted, "a tet inverted during the drop");
        }
    }
}
