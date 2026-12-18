using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// XPBD's key property in its simplest form: a weight on one compliant spring settles
    /// at a stretch of exactly m·g·α, whatever the substep count. With PBD the stretch
    /// would depend on how many times the constraint was projected.
    ///
    /// "Exactly" up to float rounding. Near rest, each substep moves the weight by g·h² and
    /// pulls it back by almost the same amount; once the difference drops below the float
    /// resolution at that coordinate the weight stops moving, anywhere inside a small band
    /// around the true equilibrium. The band grows with substep count (smaller steps) and
    /// with distance from the origin (coarser floats). Measured 2026-10-02: ≤0.25% of the
    /// stretch near the origin up to 32 substeps, but up to 7% at 100 units out — which is
    /// why the far case is reported here, not asserted.
    /// </summary>
    public class SmokeTests
    {
        const float Mass = 2f, Firmness = 100f, G = 9.81f;

        // Rest length 1 and represented volume 1 make α = R²/(M·V) = 1/firmness = 0.01.
        const float Alpha    = 1f / Firmness;
        const float Expected = Mass * G * Alpha;

        [Test]
        public void SingleSpring_SettlesAt_mgAlpha_AtAnySubstepCount()
        {
            var report = new StringBuilder();
            report.AppendLine($"mass {F(Mass, 2)}, alpha {F(Alpha)}, expected stretch m*g*alpha = {F(Expected, 6)}");
            report.AppendLine("10 s of simulated time at 30 Hz; tolerance 0.5% of the expected stretch.");
            report.AppendLine();
            report.AppendLine("substeps  error at origin  error 100 units out (reported, not asserted)");

            foreach (int substeps in new[] { 1, 2, 4, 8, 16, 32 })
            {
                float errNear = SettledStretch(substeps, 0f)    - Expected;
                float errFar  = SettledStretch(substeps, -100f) - Expected;
                report.AppendLine($"{substeps,8}  {F(errNear, 7),15}  {F(errFar, 7),15}");
                Assert.AreEqual(0f, errNear, 0.005f * Expected, $"substeps = {substeps}");
            }

            Write("4b-1", "smoke_single_spring", report.ToString());
        }

        static float SettledStretch(int substeps, float anchorY)
        {
            var b = new XpbdWorldBuilder();
            int mat = b.AddMaterial(new TissueMaterial
            {
                name = "smoke", firmness = Firmness, relaxationTime = 0.1f,
                stretch = new TierProfile(TierSpec.Elastic()),
            });
            int anchor = b.AddParticle(new Vector3(0f, anchorY, 0f));
            int bob    = b.AddParticle(new Vector3(0f, anchorY - 1f, 0f), Mass);
            b.Pin(anchor);
            b.AddDistance(anchor, bob, 1f, mat);

            XpbdWorld world = b.Build();
            world.substeps = substeps;
            for (int step = 0; step < 300; step++) world.Step(1f / 30f);   // 10 s
            return (world.x[anchor].y - world.x[bob].y) - 1f;
        }
    }
}
