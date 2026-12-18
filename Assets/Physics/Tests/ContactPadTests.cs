using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;
using Case = CharacterCreator.Physics.ContactScenarioSettings.Case;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// The contact constraint holding a soft body to the femur: resting on it, crossing the
    /// shaft-to-condyle valley, and hanging under it. The body is the pad (ContactScenario),
    /// built by the same code the scene uses. Each test names its independent check and its
    /// control in its own comment.
    ///
    /// The femur is rigid, so the correction shared with a soft surface's particles is
    /// written but not exercised here; its test belongs to 4b-3.
    /// </summary>
    public class ContactPadTests
    {
        const float Dt = 1f / 30f, G = 9.81f;
        const string RigidOnly =
            "Rigid substrate only: the correction shared with a soft surface's particles is written but untested until 4b-3.";

        // The interface's hard limits: half its 1 mm thickness, inside and out.
        const float HardLimit = 0.0005f;

        // ── Measuring ────────────────────────────────────────────────────────────

        /// <summary>Worst values seen over a run, sampled after every substep.</summary>
        struct Track
        {
            public float penetration;     // deepest any contact particle sat inside the bone
            public float liftOff;         // furthest any contact particle sat off it
            public float deepestActive;   // largest |gap| at which a contact acted: the query-accuracy guard
            public float pulled;          // largest pull-back force any contact applied, newtons
            public int   inverted;        // most inverted tets at once
        }

        /// <summary>Gaps are measured here, from positions, with the test's own query: not read from the solver.</summary>
        static void Measure(ContactScene scene, ref Track t)
        {
            XpbdWorld w = scene.world;
            var hint = new SubstrateHint();
            for (int i = 0; i < scene.pad.contactCount; i++)
            {
                int c = scene.pad.firstContact + i;
                ContactConstraint contact = w.contacts[c];
                Substrate.Sample(w.substrates, contact.substrate, w.x[contact.particle], contact.excluded, ref hint, out SurfaceSample s);
                t.penetration = Mathf.Max(t.penetration, -s.signedDist);
                t.liftOff     = Mathf.Max(t.liftOff, s.signedDist);

                float force = w.ContactNormalForce(c);
                if (force != 0f) t.deepestActive = Mathf.Max(t.deepestActive, Mathf.Abs(w.contactGap[c]));
                t.pulled = Mathf.Max(t.pulled, -force);
            }
            t.inverted = Mathf.Max(t.inverted, BlobScenario.InvertedTets(w));
        }

        static float Mass(ContactScene scene)
        {
            float m = 0f;
            BodyRange r = scene.pad.range;
            for (int i = r.firstParticle; i < r.firstParticle + r.particleCount; i++) m += 1f / scene.world.w[i];
            return m;
        }

        static float MaxSpeed(ContactScene scene)
        {
            float m = 0f;
            BodyRange r = scene.pad.range;
            for (int i = r.firstParticle; i < r.firstParticle + r.particleCount; i++) m = Mathf.Max(m, scene.world.v[i].magnitude);
            return m;
        }

        static Vector3 CentreOfMassVelocity(ContactScene scene)
        {
            Vector3 p = Vector3.zero; float m = 0f;
            BodyRange r = scene.pad.range;
            for (int i = r.firstParticle; i < r.firstParticle + r.particleCount; i++)
            {
                float mi = 1f / scene.world.w[i];
                p += mi * scene.world.v[i]; m += mi;
            }
            return p / m;
        }

        /// <summary>Sum over the pad's contacts of (normal force × outward normal): the force the bone puts on the pad, friction aside.</summary>
        static Vector3 ContactForce(ContactScene scene)
        {
            XpbdWorld w = scene.world;
            var hint = new SubstrateHint();
            Vector3 total = Vector3.zero;
            for (int i = 0; i < scene.pad.contactCount; i++)
            {
                int c = scene.pad.firstContact + i;
                ContactConstraint contact = w.contacts[c];
                Substrate.Sample(w.substrates, contact.substrate, w.x[contact.particle], contact.excluded, ref hint, out SurfaceSample s);
                total += w.ContactNormalForce(c) * s.normal;
            }
            return total;
        }

        /// <summary>The force the temporary tethers put on the pad. A string in tension pulls its particle toward its anchor.</summary>
        static Vector3 TetherForce(ContactScene scene)
        {
            XpbdWorld w = scene.world;
            Vector3 total = Vector3.zero;
            for (int t = 0; t < scene.anchors.Length; t++)
            {
                int i = scene.tetherConstraints[t], anchor = scene.anchors[t];
                DistanceConstraint c = w.distances[i];
                int particle = c.a == anchor ? c.b : c.a;
                float push = 0f;                                  // positive = pushing the two ends apart
                for (int k = 0; k < TierCurve.MaxTiers; k++) push += w.DistanceTierForce(i, k);
                total += push * (w.x[particle] - w.x[anchor]).normalized;
            }
            return total;
        }

        static string Describe(ContactScene scene, ContactScenarioSettings s)
        {
            float area = 0f;
            for (int i = 0; i < scene.pad.contactCount; i++) area += scene.world.contactRest[scene.pad.firstContact + i].area;
            return $"Pad: {F(s.pad.size.x * 1000, 0)} x {F(s.pad.size.y * 1000, 0)} x {F(s.pad.thickness * 1000, 0)} mm, " +
                   $"{scene.pad.range.particleCount} particles, {scene.pad.range.tetCount} tets, {scene.pad.contactCount} contacts over {F(area * 1e4, 2)} cm2, " +
                   $"{F(Mass(scene) * 1000, 2)} g.\n" +
                   $"Tissue: E {F(s.pad.tissue.firmness, 0)} Pa, K/E {F(s.pad.tissue.volumeRatio, 0)}, tau {F(s.pad.tissue.relaxationTime, 3)} s; {s.pad.substeps} substeps at 30 Hz.\n" +
                   $"Interface: {F(s.interfaceThickness * 1000, 1)} mm thick, {F(s.interfaceModulus / 1000, 0)} kPa, hard limits at +/-{F(HardLimit * 1000, 1)} mm.";
        }

        // ── Resting on top of the shaft ──────────────────────────────────────────

        struct Rest
        {
            public Track whole, atRest;
            public float speed, moved;
            public Vector3 contactForce, tetherForce;
            public float weight;
        }

        static Rest RunRest(ContactScenarioSettings s, float seconds)
        {
            ContactScene scene = ContactScenario.Build(s);
            XpbdWorld w = scene.world;
            int substeps = w.substeps;
            w.substeps = 1;                                   // Step(h) is then exactly one substep
            float h = Dt / substeps;
            Vector3 start = w.x[scene.pad.centre];

            var r = new Rest { weight = Mass(scene) * G };
            int total = Mathf.RoundToInt(seconds / Dt) * substeps;
            for (int i = 0; i < total; i++) { w.Step(h); Measure(scene, ref r.whole); }

            Measure(scene, ref r.atRest);
            r.speed = MaxSpeed(scene);
            r.moved = (w.x[scene.pad.centre] - start).magnitude;
            r.contactForce = ContactForce(scene);
            r.tetherForce  = TetherForce(scene);
            return r;
        }

        /// <summary>
        /// Done-when: a blob resting on top of the femur shaft stays within its rest band;
        /// state the worst penetration and the worst lift-off.
        ///
        /// Run A is held in place by friction, as anything resting on a round bone must be:
        /// the contact restrains only the normal, and the top of a shaft is the top of a hill.
        /// Run B replaces friction with the temporary tether (the pad's two sides tied
        /// outward round the bone), because friction's force has no readout and the
        /// independent check needs every force on the pad.
        ///
        /// Independent check (run B): Newton. Contact forces plus tether forces must equal the
        /// pad's weight. The gaps are measured by the test from positions, not read from the solver.
        /// Control: the same pad on an interface 100 times softer must sit about 100 times
        /// deeper. If it did not, the resting depth would not be the contact's doing.
        /// </summary>
        [Test]
        public void PadRestingOnTheShaft_StaysWithinItsBand()
        {
            var byFriction = new ContactScenarioSettings { scene = Case.RestingOnTop, friction = 0.5f };
            var byStrings  = new ContactScenarioSettings { scene = Case.RestingOnTop, tethered = true };
            var soft       = new ContactScenarioSettings { scene = Case.RestingOnTop, tethered = true, interfaceModulus = 1000f };

            Rest a = RunRest(byFriction, 3f), b = RunRest(byStrings, 3f), c = RunRest(soft, 3f);

            Vector3 up = Vector3.up;
            double residual = (b.contactForce + b.tetherForce - b.weight * up).magnitude / b.weight;
            double frictionShare = 1.0 - Vector3.Dot(a.contactForce, up) / a.weight;
            double ratio = c.atRest.penetration / b.atRest.penetration;

            var report = new StringBuilder();
            report.AppendLine("A pad resting on top of a level femur shaft under gravity, 3 s. Gaps are measured by the test after every substep.");
            report.AppendLine(Describe(ContactScenario.Build(byFriction), byFriction));
            report.AppendLine(RigidOnly);
            report.AppendLine();
            report.AppendLine("                                       worst over the whole run        at rest (after 3 s)");
            report.AppendLine("                                       penetration    lift-off         penetration    lift-off     still moving   centre moved");
            foreach (var (label, r) in new[] { ("A  held by friction 0.5", a), ("B  no friction, sides tethered", b), ("CONTROL  B, interface 100x softer", c) })
                report.AppendLine($"{label,-36}   {F(r.whole.penetration * 1e6, 2),8} um   {F(r.whole.liftOff * 1e6, 2),8} um      " +
                                  $"{F(r.atRest.penetration * 1e6, 2),8} um   {F(r.atRest.liftOff * 1e6, 2),8} um   {F(r.speed * 1e6, 1),8} um/s   {F(r.moved * 1e6, 1),8} um");
            report.AppendLine();
            report.AppendLine($"Inverted tets at any substep: A {a.whole.inverted}, B {b.whole.inverted}, control {c.whole.inverted} (pass: 0).");
            report.AppendLine($"Force balance, run B: weight {F(b.weight * 1000, 3)} mN; contacts carry {F(Vector3.Dot(b.contactForce, up) * 1000, 3)} mN upward; " +
                              $"strings {F(b.tetherForce.magnitude * 1000, 4)} mN. Residual {F(residual * 100, 3)}% of the weight (pass < 1%).");
            report.AppendLine($"Run A: contacts carry {F(Vector3.Dot(a.contactForce, up) / a.weight * 100, 2)}% of the weight along their normals; friction carries the other {F(frictionShare * 100, 2)}% (reported).");
            report.AppendLine($"Run B's centre moved {F(b.moved * 1000, 1)} mm (pass < {F(0.5f * byStrings.pad.size.y * 1000, 0)}, half the pad's width). Tied only at its two sides, a pad this soft settles to one side,");
            report.AppendLine("stretched from the side that holds it. With friction it stays where it was put (pass < 2 mm).");
            report.AppendLine($"CONTROL: at rest the softer interface sits {F(ratio, 1)}x as deep (must be 50x to 200x).");
            report.AppendLine($"Query accuracy guard: no contact acted further than {F(Mathf.Max(a.whole.deepestActive, b.whole.deepestActive) * 1000, 3)} mm from the surface (limit 2 mm).");
            report.AppendLine();
            report.AppendLine($"RESULT (runs A and B): worst penetration {F(Mathf.Max(a.whole.penetration, b.whole.penetration) * 1e6, 2)} um, " +
                              $"worst lift-off {F(Mathf.Max(a.whole.liftOff, b.whole.liftOff) * 1e6, 2)} um. Pass: both inside the hard limits, {F(HardLimit * 1e6, 0)} um.");
            Write("4b-2b", "pad_resting", report.ToString());

            foreach (Rest r in new[] { a, b })
            {
                Assert.AreEqual(0, r.whole.inverted, "a tet inverted");
                Assert.LessOrEqual(r.whole.penetration, HardLimit + 1e-6f, "a contact particle sank past the hard limit");
                Assert.LessOrEqual(r.whole.liftOff, HardLimit + 1e-6f, "a contact particle lifted past the hard limit");
                Assert.Less(r.speed, 1e-3f, "the pad did not come to rest");
                Assert.Less(r.whole.deepestActive, 0.002f, "a contact acted outside the query's accurate zone");
            }
            // Friction holds the pad where it was put. Tied only at its two sides, a pad this
            // soft settles a few millimetres to one side, stretched from the side that holds it;
            // it must still be on its site, within half its own width.
            Assert.Less(a.moved, 0.002f, "held by friction, the pad did not stay where it was put");
            Assert.Less(b.moved, 0.5f * byStrings.pad.size.y, "tied at its sides, the pad left its site");
            Assert.Less(residual, 0.01, "contact and tether forces do not add up to the pad's weight");
            Assert.That(ratio, Is.InRange(50.0, 200.0), "control: a 100x softer interface should sit about 100x deeper");
        }

        // ── Across the valley ────────────────────────────────────────────────────

        static readonly KneeDimensions Dims = new KneeDimensions();
        const float CrossingSpeed = 0.25f;                 // m/s
        const double MaxTurnRate = 122.57;                 // rad per metre: the 7.023 deg/mm measured in 4b-2 (valley_smoothness)

        struct Kick
        {
            public float sideways, total;   // largest velocity change in one substep: the part at right angles to travel, and all of it
            public float slowest;           // lowest speed reached
            public bool  crossed;
            public float deepestActive;
        }

        /// <summary>The part of a velocity change at right angles to the direction of travel.</summary>
        static float Sideways(Vector3 before, Vector3 after)
        {
            Vector3 change = after - before;
            float speed = before.magnitude;
            if (speed < 1e-6f) return change.magnitude;
            Vector3 heading = before / speed;
            return (change - Vector3.Dot(change, heading) * heading).magnitude;
        }

        /// <summary>True once a point is on the condyle and clear of the blend with the shaft.</summary>
        static bool OnCondyle(AnalyticBoneSet set, Vector3 world)
        {
            Vector3 local = Quaternion.Inverse(set.rotation[KneeBones.Femur]) * (world - set.position[KneeBones.Femur]);
            AnalyticBones.Field(set, KneeBones.Femur, local, 0u, out _, out _, out int piece, out _, out bool exact);
            return exact && piece == KneeBones.FemurCondyle;
        }

        /// <summary>One particle sent down the back of the shaft at a steady speed, with nothing pushing it: every change in its velocity is the contact's.</summary>
        static Kick ParticleAcrossValley(bool smooth, int substeps)
        {
            AnalyticBoneSet set = KneeBones.Build(Dims, smooth);
            var b = new XpbdWorldBuilder { substrates = new Substrates { bones = set } };
            int mat = b.AddContactMaterial(new ContactMaterial { name = "layer" });
            int p = b.AddParticle(new Vector3(Dims.shaftAnteriorOffset - Dims.femurRadius, Dims.femurLength - 0.065f, 0f), 0.001f);
            b.AddContact(p, new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Femur }, 3.6e-5f, mat);

            XpbdWorld w = b.Build();
            w.substeps = 1;
            w.gravity = Vector3.zero;
            w.v[p] = new Vector3(0f, CrossingSpeed, 0f);
            float h = Dt / substeps;

            var k = new Kick { slowest = CrossingSpeed };
            int total = Mathf.RoundToInt(0.4f / Dt) * substeps;
            for (int i = 0; i < total; i++)
            {
                Vector3 before = w.v[p];
                w.Step(h);
                k.sideways = Mathf.Max(k.sideways, Sideways(before, w.v[p]));
                k.total    = Mathf.Max(k.total, (w.v[p] - before).magnitude);
                k.slowest  = Mathf.Min(k.slowest, w.v[p].magnitude);
                if (w.ContactNormalForce(0) != 0f) k.deepestActive = Mathf.Max(k.deepestActive, Mathf.Abs(w.contactGap[0]));
                k.crossed |= OnCondyle(set, w.x[p]);
            }
            return k;
        }

        struct PadCrossing
        {
            public Kick centre;             // the pad's centre of mass
            public float worstParticle;     // largest sideways change of any contact particle in one substep
            public Track track;
            public float crossedAt;         // seconds, or −1
        }

        static PadCrossing PadAcrossValley(bool smooth)
        {
            var s = new ContactScenarioSettings { scene = Case.AcrossTheValley, push = 0f, initialSpeed = CrossingSpeed, smoothBones = smooth };
            ContactScene scene = ContactScenario.Build(s);
            XpbdWorld w = scene.world;
            int substeps = w.substeps;
            w.substeps = 1;
            float h = Dt / substeps;

            var r = new PadCrossing { crossedAt = -1f };
            r.centre.slowest = CrossingSpeed;
            var before = new Vector3[scene.pad.contactCount];
            int total = Mathf.RoundToInt(0.6f / Dt) * substeps;
            for (int i = 0; i < total; i++)
            {
                Vector3 centreBefore = CentreOfMassVelocity(scene);
                for (int c = 0; c < before.Length; c++) before[c] = w.v[scene.pad.underside[c]];

                w.Step(h);

                Vector3 centreAfter = CentreOfMassVelocity(scene);
                r.centre.sideways = Mathf.Max(r.centre.sideways, Sideways(centreBefore, centreAfter));
                r.centre.total    = Mathf.Max(r.centre.total, (centreAfter - centreBefore).magnitude);
                r.centre.slowest  = Mathf.Min(r.centre.slowest, centreAfter.magnitude);
                for (int c = 0; c < before.Length; c++)
                    r.worstParticle = Mathf.Max(r.worstParticle, Sideways(before[c], w.v[scene.pad.underside[c]]));

                Measure(scene, ref r.track);
                if (r.crossedAt < 0f && OnCondyle(scene.bones, w.x[scene.pad.centre])) r.crossedAt = (i + 1) * h;
            }
            r.centre.crossed = r.crossedAt >= 0f;
            r.centre.deepestActive = r.track.deepestActive;
            return r;
        }

        // Pass marks for the pad, fixed at the first measurement (2026-10-09: centre of mass 1.72 mm/s,
        // worst contact particle 29.4 mm/s). Metres per second, in one substep.
        const float MaxPadCentreKick = 0.0025f, MaxPadParticleKick = 0.040f;

        /// <summary>
        /// Done-when: a blob pushed across the shaft-to-condyle valley slides without a kick;
        /// state the largest sideways velocity change per substep.
        ///
        /// The pad, and first a single particle, are sent along the back of the shaft at a
        /// steady 0.25 m/s with no gravity and no friction, so every change in velocity is the
        /// contact's doing. "Sideways" is the part of that change at right angles to travel.
        ///
        /// Independent check (single particle): on a smooth surface a particle's direction
        /// turns at the rate the surface normal turns, so its sideways change in one substep
        /// is at most speed² × turn rate × h. The turn rate is 4b-2's measurement.
        /// Control: the same bones built with plain unions (smoothing off). Their valley is a
        /// 69° corner, so the kick must be several times larger. If it were not, the route
        /// would not be crossing the valley, or the metric would not be seeing it.
        /// </summary>
        [Test]
        public void PadAcrossTheValley_SlidesWithoutAKick()
        {
            const int substeps = 32;
            double h = Dt / substeps;
            double bound = CrossingSpeed * CrossingSpeed * MaxTurnRate * h;

            Kick particle = ParticleAcrossValley(true, substeps), particleControl = ParticleAcrossValley(false, substeps);
            PadCrossing pad = PadAcrossValley(true), padControl = PadAcrossValley(false);

            var settings = new ContactScenarioSettings { scene = Case.AcrossTheValley, push = 0f, initialSpeed = CrossingSpeed };
            var report = new StringBuilder();
            report.AppendLine("Down the back of the femur shaft, across the valley and onto the condyle, started at 0.25 m/s. No gravity, no friction.");
            report.AppendLine("Kick = largest change of velocity in one substep (32 per 30 Hz step). Sideways = the part at right angles to travel. Units mm/s.");
            report.AppendLine(Describe(ContactScenario.Build(settings), settings));
            report.AppendLine(RigidOnly);
            report.AppendLine();
            report.AppendLine("                                   SMOOTH UNION                            CONTROL: PLAIN UNION (a 69 deg corner)");
            report.AppendLine("                                   sideways    whole    slowest   crossed    sideways    whole    slowest   crossed");
            report.AppendLine($"single particle                    {F(particle.sideways * 1000, 2),8}  {F(particle.total * 1000, 2),7}  {F(particle.slowest * 1000, 0),7}   {(particle.crossed ? "yes" : "NO"),7}    " +
                              $"{F(particleControl.sideways * 1000, 2),8}  {F(particleControl.total * 1000, 2),7}  {F(particleControl.slowest * 1000, 0),7}   {(particleControl.crossed ? "yes" : "NO"),7}");
            report.AppendLine($"pad, centre of mass                {F(pad.centre.sideways * 1000, 2),8}  {F(pad.centre.total * 1000, 2),7}  {F(pad.centre.slowest * 1000, 0),7}   {(pad.centre.crossed ? "yes" : "NO"),7}    " +
                              $"{F(padControl.centre.sideways * 1000, 2),8}  {F(padControl.centre.total * 1000, 2),7}  {F(padControl.centre.slowest * 1000, 0),7}   {(padControl.centre.crossed ? "yes" : "NO"),7}");
            report.AppendLine($"pad, worst contact particle        {F(pad.worstParticle * 1000, 2),8}                                 {F(padControl.worstParticle * 1000, 2),8}");
            report.AppendLine();
            report.AppendLine($"Single particle, smooth: predicted at most speed^2 x turn rate x h = {F(bound * 1000, 2)} mm/s (turn rate 7.023 deg/mm from 4b-2).");
            report.AppendLine($"   measured {F(particle.sideways * 1000, 2)} mm/s = {F(particle.sideways / bound, 2)}x the prediction (pass <= 1.5x). Control is {F(particleControl.sideways / particle.sideways, 1)}x the smooth figure (pass >= 5x).");
            report.AppendLine($"Pad, smooth: centre of mass {F(pad.centre.sideways * 1000, 2)} mm/s (pass <= {F(MaxPadCentreKick * 1000, 1)}), " +
                              $"worst contact particle {F(pad.worstParticle * 1000, 2)} mm/s (pass <= {F(MaxPadParticleKick * 1000, 0)}). Marks fixed at the first measurement.");
            report.AppendLine($"   Control: centre of mass {F(padControl.centre.sideways / pad.centre.sideways, 1)}x the smooth figure (pass >= 2x), " +
                              $"worst contact particle {F(padControl.worstParticle / pad.worstParticle, 1)}x (pass >= 5x).");
            report.AppendLine($"   The pad's centre reached the condyle after {(pad.crossedAt >= 0f ? F(pad.crossedAt, 3) + " s" : "NEVER")}; " +
                              $"on the control it {(padControl.centre.crossed ? "also crossed" : "stalled in the corner and never did")}.");
            report.AppendLine("   A contact particle's figure is larger than a lone particle's because its own tissue also pulls on it; the centre of mass feels the bone alone.");
            report.AppendLine();
            report.AppendLine($"Pad, smooth, over the whole crossing: worst penetration {F(pad.track.penetration * 1e6, 1)} um, worst lift-off {F(pad.track.liftOff * 1e6, 1)} um, " +
                              $"inverted tets {pad.track.inverted}.");
            report.AppendLine($"Pad, control:                         worst penetration {F(padControl.track.penetration * 1e6, 1)} um, worst lift-off {F(padControl.track.liftOff * 1e6, 1)} um, " +
                              $"inverted tets {padControl.track.inverted}.");
            report.AppendLine($"Query accuracy guard: no contact acted further than {F(Mathf.Max(particle.deepestActive, pad.track.deepestActive) * 1000, 3)} mm from the surface on the smooth bones (limit 2 mm); " +
                              $"control {F(Mathf.Max(particleControl.deepestActive, padControl.track.deepestActive) * 1000, 3)} mm.");
            Write("4b-2b", "pad_valley", report.ToString());

            Assert.IsTrue(particle.crossed, "the single particle did not reach the condyle");
            Assert.LessOrEqual(particle.sideways, 1.5 * bound, "single particle: sideways kick exceeds what the surface's turn rate allows");
            Assert.GreaterOrEqual(particleControl.sideways, 5f * particle.sideways, "control: plain-union bones should kick a particle several times harder");
            Assert.IsTrue(pad.centre.crossed, "the pad did not reach the condyle");
            Assert.AreEqual(0, pad.track.inverted, "a tet inverted while crossing the valley");
            Assert.Less(pad.track.deepestActive, 0.002f, "a contact acted outside the query's accurate zone");
            Assert.LessOrEqual(pad.centre.sideways, MaxPadCentreKick, "pad: centre-of-mass kick");
            Assert.LessOrEqual(pad.worstParticle, MaxPadParticleKick, "pad: worst contact particle kick");
            Assert.GreaterOrEqual(padControl.centre.sideways, 2f * pad.centre.sideways, "control: plain-union bones should kick the pad harder");
            Assert.GreaterOrEqual(padControl.worstParticle, 5f * pad.worstParticle, "control: plain-union bones should kick a contact particle several times harder");
        }

        // ── On the underside ─────────────────────────────────────────────────────

        struct Hang
        {
            public Track track;
            public float travelled;         // how far the centre moved along the bone
            public float rowTravelled;      // how far the tied end row moved along the bone, worst particle
            public float centreGap;         // how far the centre ended from the surface
            public float speed, weight;
            public Vector3 contactForce, tetherForce;
            public Vector3 along, outward;  // along the bone, and out of it at the pad's site
        }

        static Hang RunUnderside(bool twoSided, bool tethered, float seconds, float stopAfter = float.MaxValue)
        {
            var s = new ContactScenarioSettings { scene = Case.UndersideTilted, twoSided = twoSided, tethered = tethered };
            ContactScene scene = ContactScenario.Build(s);
            XpbdWorld w = scene.world;
            int substeps = w.substeps;
            w.substeps = 1;
            float h = Dt / substeps;
            Vector3 start = w.x[scene.pad.centre];
            var rowStart = new Vector3[scene.pad.endBehind.Length];
            for (int i = 0; i < rowStart.Length; i++) rowStart[i] = w.x[scene.pad.endBehind[i]];

            var hint = new SubstrateHint();
            SubstrateRef bone = w.contacts[scene.pad.firstContact].substrate;
            Substrate.Sample(w.substrates, bone, start, 0u, ref hint, out SurfaceSample at);

            var r = new Hang { weight = Mass(scene) * G, along = scene.along, outward = at.normal };
            int total = Mathf.RoundToInt(seconds / Dt) * substeps;
            for (int i = 0; i < total; i++)
            {
                w.Step(h);
                Measure(scene, ref r.track);
                r.travelled = Vector3.Dot(w.x[scene.pad.centre] - start, scene.along);
                if (r.travelled > stopAfter) break;
            }

            Substrate.Sample(w.substrates, bone, w.x[scene.pad.centre], 0u, ref hint, out SurfaceSample end);
            for (int i = 0; i < rowStart.Length; i++)
                r.rowTravelled = Mathf.Max(r.rowTravelled, Mathf.Abs(Vector3.Dot(w.x[scene.pad.endBehind[i]] - rowStart[i], scene.along)));
            r.centreGap    = end.signedDist;
            r.speed        = MaxSpeed(scene);
            r.contactForce = ContactForce(scene);
            r.tetherForce  = TetherForce(scene);
            return r;
        }

        /// <summary>
        /// Done-when (wording corrected by the developer 2026-10-09): a blob on the underside
        /// of a bone: untethered and unconstrained it comes away; tethered it stays on.
        ///
        /// The femur shaft is tilted 30° and the pad is underneath it. Three runs:
        ///   1. untethered, contact with no upper bound (one-sided): it must fall clear.
        ///   2. tethered, contact with an upper bound (two-sided): it must stay on, and stay put.
        ///   3. untethered, two-sided: it must stay on the surface but slide away along the bone.
        /// Run 3 is the control for the tether. Under a level bone the pad would hang at the
        /// lowest point with or without one, and run 2 would pass even with a broken tether.
        ///
        /// Independent check (run 2): Newton. Contact forces, tether forces and weight must
        /// cancel, and the tether's tension along the bone must equal the weight's part along
        /// it (a round shaft's normals have no part along the shaft, so only the tether can
        /// carry that). The temporary tether is test scaffolding (ContactScenario.AddTemporaryTether).
        /// </summary>
        [Test]
        public void PadOnTheUnderside_ComesAwayUnconstrained_StaysOnTethered()
        {
            const float tilt = 30f * Mathf.Deg2Rad;
            var settingsForSize = new ContactScenarioSettings();
            Hang falls  = RunUnderside(twoSided: false, tethered: false, seconds: 0.3f);
            Hang stays  = RunUnderside(twoSided: true,  tethered: true,  seconds: 3f);
            Hang slides = RunUnderside(twoSided: true,  tethered: false, seconds: 0.4f, stopAfter: 0.060f);

            double tension      = -Vector3.Dot(stays.tetherForce, stays.along);        // up the slope, toward the anchor
            double hold         = -Vector3.Dot(stays.contactForce, stays.outward);     // toward the bone
            double tensionWant  = stays.weight * Mathf.Sin(tilt), holdWant = stays.weight * Mathf.Cos(tilt);
            double residual     = (stays.contactForce + stays.tetherForce + stays.weight * Vector3.down).magnitude / stays.weight;
            float  reach        = 0.5f * ContactScenario.TetherLength;                  // the string's hard limit: 50% longer
            float  footprint    = 0.5f * settingsForSize.pad.size.x;                    // half the pad's length

            var settings = new ContactScenarioSettings { scene = Case.UndersideTilted, tethered = true };
            var report = new StringBuilder();
            report.AppendLine("A pad on the underside of a femur shaft tilted 30 degrees, under gravity. Gaps are measured by the test after every substep.");
            report.AppendLine(Describe(ContactScenario.Build(settings), settings));
            report.AppendLine($"TEMPORARY tether: the pad hangs from its up-slope end. Each underside particle in that end row has a string, {F(ContactScenario.TetherLength * 1000, 0)} mm long,");
            report.AppendLine($"from an anchor further up the bone; {F(ContactScenario.TetherStiffness, 0)} N/m all together; free when shorter than rest, hard limit at +50%.");
            report.AppendLine("Tied at an end, as a muscle is at its origin (developer, 2026-10-10). Test scaffolding; the tether system (4b-5, 4c) replaces it.");
            report.AppendLine("(One string on the centre particle alone was tried first. It put the whole along-bone weight through one node of 3 kPa tissue,");
            report.AppendLine(" crushed the next tet to its volume floor, and the floor pushed that particle 1.2 mm into the bone. A tether needs a row, not a point.)");
            report.AppendLine(RigidOnly);
            report.AppendLine();
            report.AppendLine($"1. Untethered, no upper bound (one-sided), 0.3 s:  the centre ends {F(falls.centreGap * 1000, 1)} mm from the bone (pass > 50). " +
                              $"Largest pull-back any contact applied: {F(falls.track.pulled * 1000, 6)} mN (pass: exactly 0).");
            report.AppendLine($"2. Tethered, upper bound (two-sided), 3 s:         stays on: worst lift-off {F(stays.track.liftOff * 1e6, 2)} um, worst penetration {F(stays.track.penetration * 1e6, 2)} um " +
                              $"(pass: inside {F(HardLimit * 1e6, 0)} um).");
            report.AppendLine($"                                                   stays put: the tied end row moved {F(stays.rowTravelled * 1000, 3)} mm along the bone (pass < {F(reach * 1000, 0)}, the strings' reach);");
            report.AppendLine($"                                                   the centre moved {F(stays.travelled * 1000, 3)} mm (pass < {F(footprint * 1000, 0)}, half the pad's length): that is the soft pad");
            report.AppendLine($"                                                   stretching as it hangs from its end. Still moving at {F(stays.speed * 1e6, 1)} um/s.");
            report.AppendLine($"3. CONTROL untethered, two-sided:                  stays on: worst lift-off {F(slides.track.liftOff * 1e6, 2)} um, worst penetration {F(slides.track.penetration * 1e6, 2)} um; " +
                              $"but slid {F(slides.travelled * 1000, 1)} mm along the bone (pass > 50).");
            report.AppendLine();
            report.AppendLine($"Force balance, run 2. Weight {F(stays.weight * 1000, 3)} mN.");
            report.AppendLine($"   tether tension {F(tension * 1000, 3)} mN against weight x sin 30 = {F(tensionWant * 1000, 3)} mN ({F(Math.Abs(tension - tensionWant) / tensionWant * 100, 2)}% off; pass < 2%)");
            report.AppendLine($"   contacts hold  {F(hold * 1000, 3)} mN against weight x cos 30 = {F(holdWant * 1000, 3)} mN ({F(Math.Abs(hold - holdWant) / holdWant * 100, 2)}% off; pass < 5%)");
            report.AppendLine("      The contacts need not carry all of it: on the pad's flanks gravity also pulls round the bone, and the strings there take that share.");
            report.AppendLine($"   all three forces together leave {F(residual * 100, 3)}% of the weight unbalanced (pass < 1%). This is the exact check.");
            report.AppendLine($"Inverted tets at any substep: {falls.track.inverted}, {stays.track.inverted}, {slides.track.inverted} (pass: 0).");
            report.AppendLine($"Query accuracy guard (two-sided runs): no contact acted further than {F(Mathf.Max(stays.track.deepestActive, slides.track.deepestActive) * 1000, 3)} mm from the surface (limit 2 mm).");
            Write("4b-2b", "pad_underside", report.ToString());

            Assert.Greater(falls.centreGap, 0.05f, "untethered and unconstrained, the pad should fall clear");
            Assert.AreEqual(0f, falls.track.pulled, "a one-sided contact pulled the pad back");

            Assert.LessOrEqual(stays.track.liftOff, HardLimit + 1e-6f, "tethered: a contact particle lifted past the hard limit");
            Assert.LessOrEqual(stays.track.penetration, HardLimit + 1e-6f, "tethered: a contact particle sank past the hard limit");
            Assert.Less(stays.rowTravelled, reach, "tethered: the tied end row moved further than its strings allow");
            Assert.Less(Mathf.Abs(stays.travelled), footprint, "tethered: the pad left its site");
            Assert.Less(stays.speed, 1e-3f, "tethered: the pad did not come to rest");
            Assert.Less(Math.Abs(tension - tensionWant) / tensionWant, 0.02, "tether tension is not the weight's part along the bone");
            Assert.Less(Math.Abs(hold - holdWant) / holdWant, 0.05, "contact pull is far from the weight's part across the bone");
            Assert.Less(residual, 0.01, "contact, tether and weight do not cancel");

            Assert.Greater(slides.travelled, 0.05f, "control: untethered, the two-sided pad should slide away along the bone");
            Assert.LessOrEqual(slides.track.liftOff, HardLimit + 1e-6f, "control: a contact particle lifted past the hard limit");

            foreach (Hang r in new[] { falls, stays, slides }) Assert.AreEqual(0, r.track.inverted, "a tet inverted");
            Assert.Less(Mathf.Max(stays.track.deepestActive, slides.track.deepestActive), 0.002f, "a contact acted outside the query's accurate zone");
        }
    }
}
