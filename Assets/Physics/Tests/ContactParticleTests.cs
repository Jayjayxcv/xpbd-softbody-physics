using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// The contact constraint on its own, one particle at a time, before any soft body is
    /// involved: the settled gap under a known load, and friction on a slope.
    /// Each test names its independent check and its control in its own comment.
    ///
    /// Every substrate here is rigid (a bone or a plane). The part of the update that shares
    /// a correction with a soft surface's particles is written but not exercised; its test
    /// belongs to 4b-3, when a soft surface exists.
    /// </summary>
    public class ContactParticleTests
    {
        const float Dt = 1f / 30f;
        const string RigidOnly =
            "Rigid substrates only: the correction shared with a soft surface's particles is written but untested until 4b-3.";

        static readonly int[] SubstepCounts = { 4, 8, 16 };
        static readonly KneeDimensions Dims = new KneeDimensions();
        static readonly SubstrateRef FemurRef = new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Femur };

        // ── Pressed onto the femur ───────────────────────────────────────────────

        // The interface under test is the default one: 1 mm thick, 100 kPa, rest at the
        // surface, hard at ±50% of the thickness. With the particle standing for 1 cm² that
        // is 10,000 N per metre of gap (10 N per mm), and nothing past 0.5 mm, reached at 5 N.
        const float Thickness = 0.001f, Modulus = 100000f, Area = 1e-4f, Mass = 2f;
        const double HardLimit = 0.5 * Thickness;

        /// <summary>
        /// The settled gap for a load on the default interface, written out by hand from the
        /// numbers above and not taken from TierCurve. Load positive = pressing in, which
        /// gives a negative gap.
        /// </summary>
        static double ExpectedGap(double load, double area)
        {
            double k0 = Modulus * area / Thickness;          // N per metre of gap
            return -Math.Sign(load) * Math.Min(Math.Abs(load) / k0, HardLimit);
        }

        /// <summary>A spot on the femur, moved so that it sits at the world origin.</summary>
        struct Site
        {
            public string name;
            public AnalyticBoneSet set;
            public Vector3 normal;      // outward, at the spot
        }

        /// <summary>Front of the shaft, mid-length: one piece, far from any blend, so the query is exact.</summary>
        static Site ShaftFront()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            var spot = new Vector3(Dims.shaftAnteriorOffset + Dims.femurRadius, 0.2f, 0f);   // on the capsule by construction
            set.position[KneeBones.Femur] = -spot;
            return new Site { name = "shaft front", set = set, normal = Vector3.right };
        }

        /// <summary>
        /// In the shaft-to-condyle valley at the back of the femur, where the surface is the
        /// smooth union's fillet and the query's answer is the corrected one (TDD A.7).
        /// </summary>
        static Site Valley()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            var near = new Vector3(-0.022f, Dims.femurLength - 0.040f, 0f);
            AnalyticBones.SampleLocal(set, KneeBones.Femur, near, 0u, out SurfaceSample s);
            AnalyticBones.Field(set, KneeBones.Femur, s.point, 0u, out _, out _, out _, out _, out bool exact);
            Assert.IsFalse(exact, "the valley spot is not inside the blend, so it does not test the corrected query");
            set.position[KneeBones.Femur] = -s.point;
            return new Site { name = "valley", set = set, normal = s.normal };
        }

        struct Settled
        {
            public float gap;           // from the surface query at the final position
            public float alongNormal;   // the same thing measured as displacement along the spot's normal
            public float force;         // the contact's own readout, Σ λ / h²
            public float normalSpeed;   // how fast the gap is still changing at the end
            public float drift;         // how far the particle wandered along the surface
            public float deepestActive; // largest |gap| at which the contact acted, any substep
        }

        /// <summary>
        /// Load one particle along the spot's normal for a fixed time and read where it ends.
        /// Friction 0.5 keeps a pressed particle from sliding sideways off a round bone; it
        /// plays no part along the normal.
        /// </summary>
        static Settled Press(Site site, float load, float area, int substeps, TierProfile profile, float seconds = 6f)
        {
            var b = new XpbdWorldBuilder { substrates = new Substrates { bones = site.set } };
            int mat = b.AddContactMaterial(new ContactMaterial
            {
                name = "test interface", thickness = Thickness, modulus = Modulus, gap = profile, friction = 0.5f,
            });
            int p = b.AddParticle(Vector3.zero, Mass);
            b.AddContact(p, FemurRef, area, mat);

            XpbdWorld world = b.Build();
            world.substeps = 1;                              // Step(h) is then exactly one substep
            world.gravity  = -site.normal * (load / Mass);
            float h = Dt / substeps;

            var r = new Settled();
            int total = Mathf.RoundToInt(seconds / Dt) * substeps;
            for (int s = 0; s < total; s++)
            {
                world.Step(h);
                if (world.ContactNormalForce(0) != 0f)
                    r.deepestActive = Mathf.Max(r.deepestActive, Mathf.Abs(world.contactGap[0]));
            }

            var hint = new SubstrateHint();
            AnalyticBones.Sample(site.set, KneeBones.Femur, world.x[p], 0u, ref hint, out SurfaceSample at);
            r.gap         = at.signedDist;
            r.alongNormal = Vector3.Dot(world.x[p], site.normal);
            r.force       = world.ContactNormalForce(0);
            r.normalSpeed = Mathf.Abs(Vector3.Dot(world.v[p], at.normal));
            r.drift       = (world.x[p] - r.alongNormal * site.normal).magnitude;
            return r;
        }

        /// <summary>
        /// Done-when: a single particle pressed onto a bone settles at the gap the tier curve
        /// predicts for that force, at 4, 8 and 16 substeps.
        ///
        /// Independent check: the expected gap comes from ExpectedGap, written by hand from
        /// the interface's numbers; and the contact's own force readout must equal the load.
        /// Control: the same load on half the area must settle at twice the gap. If it did
        /// not, the result would not depend on the compliance and the test could not fail.
        ///
        /// The valley spot is only pressed, never pulled. Pulling a particle off a hollow with
        /// a force of fixed direction is unstable (it runs off sideways along the bone, the
        /// mirror image of pressing on a hump), so it would test the setup and not the contact.
        /// </summary>
        [Test]
        public void PressedParticle_SettlesAtTheGapTheCurvePredicts()
        {
            float[] loads = { 0.25f, 0.5f, 1f, 2f, 3f, 4f, 4.9f, 5.5f, 8f, 12f };

            var report = new StringBuilder();
            report.AppendLine("One particle (2 kg, standing for 1 cm2) on the femur, loaded along the surface normal for 6 s.");
            report.AppendLine("Interface: the default. 1 mm thick, 100 kPa, rest at the surface, hard at +/-50% of the thickness.");
            report.AppendLine("So: 10 N per mm of gap, and never past 0.5 mm, which is reached at 5 N.");
            report.AppendLine("Load positive = pressed in (negative gap); negative = pulled off (positive gap). Gaps in micrometres.");
            report.AppendLine("Expected gap is written out by hand in the test, not read from the solver's curve.");
            report.AppendLine("Pass: settled gap within 1% of expected; contact force within 1% of the load; never past 0.5 mm by more than 1 um;");
            report.AppendLine("      gap no longer changing (under 0.1 mm/s).");
            report.AppendLine("The valley spot is pressed only: pulling a particle off a hollow with a fixed-direction force is unstable.");
            report.AppendLine(RigidOnly);

            double worstRel = 0, worstForce = 0, worstPast = 0, worstAgree = 0, worstSpeed = 0, worstDrift = 0;
            float deepest = 0f;
            var worstBySubsteps = new double[SubstepCounts.Length];

            foreach (bool valley in new[] { false, true })
            {
                Site site = valley ? Valley() : ShaftFront();
                for (int n = 0; n < SubstepCounts.Length; n++)
                {
                    report.AppendLine();
                    report.AppendLine($"Site: {site.name}, {SubstepCounts[n]} substeps");
                    report.AppendLine("    load N   expected um   settled um    error %   force N   gap still moving, um/s   wandered, um");
                    foreach (float magnitude in loads)
                        foreach (float load in valley ? new[] { magnitude } : new[] { magnitude, -magnitude })
                        {
                            Settled r = Press(site, load, Area, SubstepCounts[n], ContactMaterial.Layer());
                            double expected = ExpectedGap(load, Area);
                            double rel = Math.Abs(r.gap - expected) / Math.Abs(expected);
                            double forceRel = Math.Abs(r.force - load) / Math.Abs(load);

                            report.AppendLine($"  {F(load, 2),8}   {F(expected * 1e6, 2),11}   {F(r.gap * 1e6, 2),10}   {F(rel * 100, 3),8}   " +
                                              $"{F(r.force, 3),7}   {F(r.normalSpeed * 1e6, 2),22}   {F(r.drift * 1e6, 2),12}");

                            worstRel = Math.Max(worstRel, rel);
                            worstBySubsteps[n] = Math.Max(worstBySubsteps[n], rel);
                            worstForce = Math.Max(worstForce, forceRel);
                            worstPast  = Math.Max(worstPast, Math.Abs(r.gap) - HardLimit);
                            worstSpeed = Math.Max(worstSpeed, r.normalSpeed);
                            worstDrift = Math.Max(worstDrift, r.drift);
                            if (!valley) worstAgree = Math.Max(worstAgree, Math.Abs(r.gap - r.alongNormal));
                            deepest    = Mathf.Max(deepest, r.deepestActive);
                        }
                }
            }

            // Control: half the area, same load.
            Settled full = Press(ShaftFront(), 0.5f, Area, 8, ContactMaterial.Layer());
            Settled half = Press(ShaftFront(), 0.5f, Area * 0.5f, 8, ContactMaterial.Layer());
            double ratio = half.gap / full.gap;

            report.AppendLine();
            for (int n = 0; n < SubstepCounts.Length; n++)
                report.AppendLine($"Worst error at {SubstepCounts[n],2} substeps: {F(worstBySubsteps[n] * 100, 3)}%");
            report.AppendLine($"RESULT: worst error {F(worstRel * 100, 3)}% (pass < 1%); worst force error {F(worstForce * 100, 3)}% (pass < 1%);");
            report.AppendLine($"        furthest past the hard limit {F(worstPast * 1e6, 3)} um (pass <= 1); gap still moving at most {F(worstSpeed * 1e6, 2)} um/s (pass < 100).");
            report.AppendLine($"Shaft: gap from the query vs displacement along the spot's normal differ by at most {F(worstAgree * 1e6, 3)} um.");
            report.AppendLine($"Largest wander along the surface in 6 s: {F(worstDrift * 1e6, 2)} um. A pulled particle has no friction, and along the shaft nothing pulls it back,");
            report.AppendLine("so float rounding in the normal (about 1e-7 of the load) is free to move it. Reported, not asserted.");
            report.AppendLine($"CONTROL: 0.5 N on half the area settles at {F(half.gap * 1e6, 2)} um against {F(full.gap * 1e6, 2)} um: ratio {F(ratio, 4)} (must be 2 within 1%).");
            report.AppendLine($"Query accuracy guard: the contact never acted further than {F(deepest * 1000, 3)} mm from the surface (limit 2 mm).");
            Write("4b-2b", "contact_single_particle", report.ToString());

            Assert.Less(worstRel, 0.01, "settled gap strays from the curve");
            Assert.Less(worstForce, 0.01, "contact force does not equal the load");
            Assert.LessOrEqual(worstPast, 1e-6, "hard limit exceeded");
            Assert.Less(worstSpeed, 1e-4, "the gap was still changing after 6 s");
            Assert.That(ratio, Is.InRange(1.98, 2.02), "control: half the area should give twice the gap");
            Assert.Less(deepest, 0.002f, "a contact acted outside the query's accurate zone");
        }

        // ── Stacked soft tiers ───────────────────────────────────────────────────

        static TierProfile ThreeTiers() => new TierProfile(
            TierSpec.Elastic(), TierSpec.Band(-0.2f, 0.2f, 3f), TierSpec.Hard(-0.5f, 0.5f));

        /// <summary>The curve as authored: 10 N/mm to 0.2 mm (2 N), 40 N/mm to 0.5 mm (14 N), hard beyond.</summary>
        static double AuthoredThreeTierGap(double load)
        {
            double k0 = Modulus * Area / Thickness, f1 = k0 * 0.2 * Thickness, f = Math.Abs(load), g;
            if      (f <= f1)                              g = f / k0;
            else if (f <  f1 + 4.0 * k0 * 0.3 * Thickness) g = 0.2 * Thickness + (f - f1) / (4.0 * k0);
            else                                           g = HardLimit;
            return -Math.Sign(load) * g;
        }

        /// <summary>
        /// Where the OLD update settled, worked out by hand: one pass per tier per substep,
        /// each tier in turn. Tier 0 was solved first and never saw tier 1's correction, so
        /// its force belonged to a gap deeper than the final one by w·h²·(tier 1's force).
        /// At rest the forces still had to add up to the load, which gave
        ///     load = k0·G + k1·(G − b)·(1 + w·k0·h²)
        /// Tier 1 behaved as if it were stiffer than authored by the factor (1 + w·k0·h²).
        /// Measured 2026-10-09 to match the old solver within 0.002%. Kept as the control.
        /// </summary>
        static double OnePassThreeTierGap(double load, double h)
        {
            double k0 = Modulus * Area / Thickness, k1 = 3.0 * k0, b = 0.2 * Thickness, w = 1.0 / Mass;
            double f = Math.Abs(load), g;
            if (f <= k0 * b) g = f / k0;
            else
            {
                double inflate = 1.0 + w * k0 * h * h;
                g = Math.Min((f + k1 * b * inflate) / (k0 + k1 * inflate), HardLimit);
            }
            return -Math.Sign(load) * g;
        }

        /// <summary>
        /// Two SOFT tiers stacked must settle on the curve as authored, at any substep count.
        ///
        /// History: the first version of the update took the tiers one after another, and the
        /// second tier came out stiffer than authored (12% off the curve at 4 substeps, 3.7%
        /// at 8, 1% at 16; measured 2026-10-09). The developer chose to fix it at once:
        /// a constraint's tiers are now solved together (Xpbd.SolveTiers).
        ///
        /// Independent check: the authored curve, written out by hand above.
        /// Control: the old update's settling point, also worked out by hand. It must lie
        /// well away from the authored curve at 4 substeps, and the solver must NOT be there.
        /// If the two could not be told apart, this test could not catch the fault returning.
        /// </summary>
        [Test]
        public void StackedSoftTiers_SettleOnTheAuthoredCurve()
        {
            float[] loads = { 1f, 2f, 3f, 5f, 8f, 11f, 14f, 16f, 20f };
            Site site = ShaftFront();

            var report = new StringBuilder();
            report.AppendLine("One particle (2 kg, 1 cm2) on the front of the femur shaft. Interface with a middle tier added:");
            report.AppendLine("10 N/mm to 0.2 mm (2 N), then 40 N/mm to 0.5 mm (14 N), hard beyond. Gaps in micrometres, pressed and pulled (worse of the two shown).");
            report.AppendLine("'authored' = the curve as written. 'old update' = where taking the tiers one after another used to settle (worked out by hand;");
            report.AppendLine("it matched the old solver within 0.002% on 2026-10-09). The tiers are now solved together.");
            report.AppendLine("Pass: settled gap within 1% of 'authored' at every substep count.");
            report.AppendLine(RigidOnly);

            double worstVsAuthored = 0, controlGap = 0, controlMiss = 0;
            var worstBySubsteps = new double[SubstepCounts.Length];
            for (int n = 0; n < SubstepCounts.Length; n++)
            {
                double h = Dt / SubstepCounts[n];
                report.AppendLine();
                report.AppendLine($"{SubstepCounts[n]} substeps");
                report.AppendLine("    load N   authored um   settled um   error %      old update um   (its error %)");
                foreach (float magnitude in loads)
                {
                    double rel = 0, settled = 0;
                    foreach (float load in new[] { magnitude, -magnitude })
                    {
                        Settled r = Press(site, load, Area, SubstepCounts[n], ThreeTiers());
                        double e = Math.Abs(r.gap - AuthoredThreeTierGap(load)) / Math.Abs(AuthoredThreeTierGap(load));
                        if (e >= rel) { rel = e; settled = Math.Abs(r.gap); }
                    }
                    double authored = Math.Abs(AuthoredThreeTierGap(magnitude)), old = Math.Abs(OnePassThreeTierGap(magnitude, h));
                    double oldError = Math.Abs(old - authored) / authored;
                    report.AppendLine($"  {F(magnitude, 2),8}   {F(authored * 1e6, 2),11}   {F(settled * 1e6, 2),10}   {F(rel * 100, 3),7}      " +
                                      $"{F(old * 1e6, 2),13}   {F(oldError * 100, 2),13}");
                    worstVsAuthored = Math.Max(worstVsAuthored, rel);
                    worstBySubsteps[n] = Math.Max(worstBySubsteps[n], rel);

                    // Control, at the case where the old update was worst: 14 N at 4 substeps.
                    if (n == 0 && magnitude == 14f) { controlGap = oldError; controlMiss = Math.Abs(settled - old) / old; }
                }
            }

            report.AppendLine();
            for (int n = 0; n < SubstepCounts.Length; n++)
                report.AppendLine($"Worst error against the authored curve at {SubstepCounts[n],2} substeps: {F(worstBySubsteps[n] * 100, 3)}%");
            report.AppendLine($"RESULT: worst {F(worstVsAuthored * 100, 3)}% (pass < 1%).");
            report.AppendLine($"CONTROL (14 N, 4 substeps): the old update's settling point is {F(controlGap * 100, 1)}% off the authored curve (must exceed 5%),");
            report.AppendLine($"         and the solver is {F(controlMiss * 100, 1)}% away from it (must exceed 5%).");
            Write("4b-2b", "contact_stacked_tiers", report.ToString());

            Assert.Less(worstVsAuthored, 0.01, "stacked tiers do not settle on the authored curve");
            Assert.Greater(controlGap, 0.05, "control: the old update should sit well off the curve here, or the test cannot tell them apart");
            Assert.Greater(controlMiss, 0.05, "control: the solver settles where the old one-tier-at-a-time update did");
        }

        /// <summary>
        /// A collision's contact has no upper bound: it pushes out and never pulls.
        /// Check: pressed, it settles where the curve says; pulled, the particle leaves in
        /// free flight and the contact's force stays exactly zero the whole time.
        /// Control: the two-sided layer curve under the same pull holds the particle at the
        /// surface. Same code, different bounds.
        /// </summary>
        [Test]
        public void OneSidedContact_PushesButNeverPulls()
        {
            Site site = ShaftFront();
            const float pull = -4f, seconds = 0.5f;
            const int substeps = 8;

            // Pressed: one-sided curve, 10 N per mm, hard at 0.5 mm inside.
            Settled pressed = Press(site, 3f, Area, substeps, ContactMaterial.Collision());
            double expectedPressed = ExpectedGap(3.0, Area);

            // Pulled: half a second of free flight.
            Settled away = Press(site, pull, Area, substeps, ContactMaterial.Collision(), seconds);
            double flight = 0.5 * (-pull / Mass) * seconds * seconds;

            // Control: the layer curve holds on.
            Settled held = Press(site, pull, Area, substeps, ContactMaterial.Layer());
            double expectedHeld = ExpectedGap(pull, Area);

            Write("4b-2b", "contact_one_sided",
                  "One particle on the front of the femur shaft, 8 substeps. Collision curve = no upper bound.\n" +
                  RigidOnly + "\n\n" +
                  $"Pressed with 3 N:  settles at {F(pressed.gap * 1e6, 2)} um (expected {F(expectedPressed * 1e6, 2)}), force {F(pressed.force, 3)} N.\n" +
                  $"Pulled with 4 N:   after {F(seconds, 1)} s it is {F(away.gap * 1000, 2)} mm off the surface (free flight: {F(flight * 1000, 2)} mm), " +
                  $"contact force {F(away.force, 6)} N, never acted beyond {F(away.deepestActive * 1e6, 3)} um.\n" +
                  $"CONTROL, layer curve, pulled with 4 N: held at {F(held.gap * 1e6, 2)} um (expected {F(expectedHeld * 1e6, 2)}), force {F(held.force, 3)} N.\n");

            Assert.AreEqual(expectedPressed, pressed.gap, 0.01 * Math.Abs(expectedPressed), "pressed gap");
            Assert.AreEqual(0f, away.force, "a one-sided contact pulled");
            Assert.AreEqual(0f, away.deepestActive, "a one-sided contact acted on a particle that was leaving");
            Assert.That(away.gap, Is.InRange(0.95 * flight, 1.10 * flight), "the pulled particle should be in free flight");
            Assert.AreEqual(expectedHeld, held.gap, 0.01 * expectedHeld, "control: the layer curve should hold the particle on");
        }

        // ── Friction on a slope ──────────────────────────────────────────────────

        const float Mu = 0.5f, SlopeMass = 0.01f, G = 9.81f;

        struct Slope
        {
            public string name;
            public Substrates substrates;
            public SubstrateRef target;
            public Vector3 downhill;    // unit, along the surface
        }

        /// <summary>A plane through the origin, tilted so it slopes down toward +X.</summary>
        static Slope TiltedPlane(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            var planes = new PlaneSet { normal = new[] { new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) }, offset = new[] { 0f } };
            return new Slope
            {
                name = "plane", substrates = new Substrates { planes = planes },
                target = new SubstrateRef { kind = SubstrateKind.Plane, body = 0 },
                downhill = new Vector3(Mathf.Cos(a), -Mathf.Sin(a), 0f),
            };
        }

        /// <summary>
        /// The femur with its shaft pointing down the same slope and its front facing up out
        /// of it, placed so the top line of the shaft passes through the origin.
        /// </summary>
        static Slope TiltedShaft(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            var downhill = new Vector3(Mathf.Cos(a), -Mathf.Sin(a), 0f);
            var outOfSlope = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);

            AnalyticBoneSet set = KneeBones.Build(Dims);
            // Femur +Y (down the shaft) points downhill; femur +X (its front) points out of the slope.
            Quaternion turn = Quaternion.LookRotation(Vector3.Cross(outOfSlope, downhill), downhill);
            var spot = new Vector3(Dims.shaftAnteriorOffset + Dims.femurRadius, 0.1f, 0f);
            set.rotation[KneeBones.Femur] = turn;
            set.position[KneeBones.Femur] = -(turn * spot);
            return new Slope { name = "femur shaft", substrates = new Substrates { bones = set }, target = FemurRef, downhill = downhill };
        }

        struct SlopeRun
        {
            public double creep;        // movement down the slope between 1 s and 2 s (hold cases)
            public double firstSlip;    // movement down the slope in the first second, while the contact loads up
            public double acceleration; // down the slope, between 0.2 s and 0.4 s (slide cases)
            public float  deepestActive;
        }

        static SlopeRun RunSlope(Slope slope, float mu, int substeps, float seconds)
        {
            var b = new XpbdWorldBuilder { substrates = slope.substrates };
            int mat = b.AddContactMaterial(new ContactMaterial { name = "slope", gap = ContactMaterial.Collision(), friction = mu });
            int p = b.AddParticle(Vector3.zero, SlopeMass);
            b.AddContact(p, slope.target, Area, mat);

            XpbdWorld world = b.Build();
            world.substeps = 1;
            float h = Dt / substeps;

            var r = new SlopeRun();
            double v02 = 0, v04 = 0, s10 = 0;
            int frames = Mathf.RoundToInt(seconds / Dt);
            for (int frame = 1; frame <= frames; frame++)
            {
                for (int s = 0; s < substeps; s++)
                {
                    world.Step(h);
                    if (world.ContactNormalForce(0) != 0f)
                        r.deepestActive = Mathf.Max(r.deepestActive, Mathf.Abs(world.contactGap[0]));
                }
                if (frame == 6)  v02 = Vector3.Dot(world.v[p], slope.downhill);
                if (frame == 12) v04 = Vector3.Dot(world.v[p], slope.downhill);
                if (frame == 30) s10 = Vector3.Dot(world.x[p], slope.downhill);
            }
            r.acceleration = (v04 - v02) / 0.2;
            r.firstSlip    = s10;
            r.creep        = Vector3.Dot(world.x[p], slope.downhill) - s10;
            return r;
        }

        /// <summary>
        /// Done-when: a particle on a tilted surface holds below the friction angle and slides above it.
        ///
        /// Independent check: the friction angle is atan(μ) = 26.57° for μ = 0.5, so 20° and
        /// 25° must hold and 28° and 35° must slide; and a sliding particle must accelerate at
        /// g·(sin θ − μ·cos θ), which is plain mechanics and involves nothing from the solver.
        /// Control: with μ = 0 the particle must slide at 20° with g·sin θ. If it held, the
        /// "hold" above would not be friction's doing.
        /// </summary>
        [Test]
        public void Friction_HoldsBelowTheFrictionAngle_AndSlidesAbove()
        {
            var report = new StringBuilder();
            report.AppendLine($"One particle ({F(SlopeMass * 1000, 0)} g, standing for 1 cm2) on a slope, friction coefficient {F(Mu, 1)}, default interface (1 mm, 100 kPa), one-sided.");
            report.AppendLine($"Friction angle = atan({F(Mu, 1)}) = {F(Mathf.Atan(Mu) * Mathf.Rad2Deg, 2)} deg.");
            report.AppendLine("HOLD: movement down the slope between 1 s and 2 s. Pass: under 1 um. (Friction on velocities alone would creep 14,000 um at 20 deg, 8 substeps.)");
            report.AppendLine("      'first slip' is movement in the first second, while the particle sinks into the contact and its pressing force builds up.");
            report.AppendLine("SLIDE: acceleration down the slope between 0.2 s and 0.4 s, against g(sin - mu cos). Pass: within 2%.");
            report.AppendLine(RigidOnly);
            report.AppendLine();
            report.AppendLine("surface       angle  substeps   expectation          measured                         first slip");

            double worstCreep = 0, worstAccel = 0, worstControl = 0;
            float deepest = 0f;

            foreach (bool onBone in new[] { false, true })
                foreach (float angle in new[] { 20f, 25f, 28f, 35f })
                    foreach (int substeps in SubstepCounts)
                    {
                        Slope slope = onBone ? TiltedShaft(angle) : TiltedPlane(angle);
                        bool holds = Mathf.Tan(angle * Mathf.Deg2Rad) < Mu;
                        SlopeRun r = RunSlope(slope, Mu, substeps, holds ? 2f : 0.4f);
                        if (onBone) deepest = Mathf.Max(deepest, r.deepestActive);

                        if (holds)
                        {
                            worstCreep = Math.Max(worstCreep, Math.Abs(r.creep));
                            report.AppendLine($"{slope.name,-12}  {F(angle, 0),5}  {substeps,8}   holds                creep {F(r.creep * 1e6, 4),9} um             {F(r.firstSlip * 1e6, 2),9} um");
                        }
                        else
                        {
                            float a = angle * Mathf.Deg2Rad;
                            double expected = G * (Mathf.Sin(a) - Mu * Mathf.Cos(a));
                            double rel = Math.Abs(r.acceleration - expected) / expected;
                            worstAccel = Math.Max(worstAccel, rel);
                            report.AppendLine($"{slope.name,-12}  {F(angle, 0),5}  {substeps,8}   slides at {F(expected, 4)} m/s2   {F(r.acceleration, 4)} m/s2 ({F(rel * 100, 3)}% off)");
                        }
                    }

            report.AppendLine();
            foreach (bool onBone in new[] { false, true })
                foreach (int substeps in SubstepCounts)
                {
                    Slope slope = onBone ? TiltedShaft(20f) : TiltedPlane(20f);
                    SlopeRun r = RunSlope(slope, 0f, substeps, 0.4f);
                    double expected = G * Mathf.Sin(20f * Mathf.Deg2Rad);
                    double rel = Math.Abs(r.acceleration - expected) / expected;
                    worstControl = Math.Max(worstControl, rel);
                    report.AppendLine($"CONTROL no friction, {slope.name,-12} 20 deg, {substeps,2} substeps: slides at {F(r.acceleration, 4)} m/s2 (g sin = {F(expected, 4)}, {F(rel * 100, 3)}% off)");
                }

            report.AppendLine();
            report.AppendLine($"RESULT: worst creep while holding {F(worstCreep * 1e6, 4)} um in 1 s (pass < 1); worst sliding acceleration error {F(worstAccel * 100, 3)}% (pass < 2%).");
            report.AppendLine($"CONTROL: worst error without friction {F(worstControl * 100, 3)}% (pass < 1%).");
            report.AppendLine($"Query accuracy guard (bone runs): the contact never acted further than {F(deepest * 1000, 4)} mm from the surface (limit 2 mm).");
            Write("4b-2b", "contact_friction", report.ToString());

            Assert.Less(worstCreep, 1e-6, "a particle below the friction angle crept");
            Assert.Less(worstAccel, 0.02, "sliding acceleration is not g(sin - mu cos)");
            Assert.Less(worstControl, 0.01, "control: without friction the particle should slide at g sin");
            Assert.Less(deepest, 0.002f, "a contact acted outside the query's accurate zone");
        }
    }
}
