using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Done-when 1b: a squashed tetrahedron never inverts — the hard volume floor holds.
    ///
    /// One free tet (edge ≈ 0.1), hard volume floor at 30% of rest volume, no gravity, so
    /// only the squash acts. Volume is checked after every substep, not every step.
    ///
    /// Run on two materials. With the default (K/E = 10) the elastic volume tier stops
    /// every squash before the floor is reached, so it alone cannot show the floor working.
    /// The weak-volume material (K/E = 0.1) leaves the floor as the only thing in the way,
    /// and the test also asserts the floor was actually reached there.
    ///
    /// Scope: motion up to about one tet edge per substep. Faster than that is tunnelling,
    /// which belongs to contact and collision, not to the volume constraint.
    /// </summary>
    public class TetInversionTests
    {
        const int   SubstepsPerStep = 8;
        const float H               = 1f / 30f / SubstepsPerStep;
        const float Edge            = 0.1f;
        const float Floor           = 0.3f;
        const float MaxSpeed        = Edge / H;   // one edge per substep = 24 units/s

        /// <summary>
        /// Whether the tet is pressed between two plates. The plates are plane substrates
        /// touched through the contact constraint (since 4b-2b; before that, the 4b-1
        /// stopgap FloorPlane, which gave the same numbers:
        /// outputs/4b-2b/floor_squashed_tet_side_by_side_2026-10-10.txt).
        /// </summary>
        internal enum Plates { None, Contact }

        const float ApexHeight = 0.816f * Edge;
        const float PlateArea  = 0.25f * Edge * Edge;   // surface each corner stands for against a plate

        static (XpbdWorld world, float restVolume, PlaneSet plates) BuildTet(TissueMaterial material, Plates plates = Plates.None)
        {
            var b = new XpbdWorldBuilder();
            int mat = b.AddMaterial(material.Clone());
            int p0 = b.AddParticle(new Vector3(0f, 0f, 0f));
            int p1 = b.AddParticle(new Vector3(Edge, 0f, 0f));
            int p2 = b.AddParticle(new Vector3(0.5f * Edge, 0f, 0.866f * Edge));
            int p3 = b.AddParticle(new Vector3(0.5f * Edge, ApexHeight, 0.289f * Edge));   // apex
            b.AddTet(p0, p1, p2, p3, mat);

            // A floor facing up at y = 0 and a ceiling facing down at the apex. Frictionless;
            // each corner is told about both plates.
            PlaneSet set = null;
            if (plates == Plates.Contact)
            {
                set = new PlaneSet { normal = new[] { Vector3.up, Vector3.down }, offset = new[] { 0f, -ApexHeight } };
                b.substrates = new Substrates { planes = set };
                int plate = b.AddContactMaterial(new ContactMaterial { name = "plate", gap = ContactMaterial.Collision() });
                foreach (int p in new[] { p0, p1, p2, p3 })
                    for (int body = 0; body < 2; body++)
                        b.AddContact(p, new SubstrateRef { kind = SubstrateKind.Plane, body = body }, PlateArea, plate);
            }

            XpbdWorld world = b.Build();
            world.gravity  = Vector3.zero;
            world.substeps = 1;            // so Step(H) is exactly one substep and we can check each
            return (world, world.tetRest[0].rest, set);
        }

        /// <summary>
        /// A press. The tet sits on a frictionless floor while a ceiling comes down to 10% of
        /// its height over 1 s, then holds for 2 s. The only way to keep volume is to spread
        /// sideways, which the edges resist; the volume floor must win.
        /// Returns the smallest V/V₀ seen after any substep, and V/V₀ at the end.
        /// </summary>
        internal static (float min, float end) Press(TissueMaterial material)
        {
            var (world, v0, set) = BuildTet(material, Plates.Contact);
            float min = float.MaxValue;
            int pressSubsteps = 30 * SubstepsPerStep;
            for (int s = 0; s < 3 * pressSubsteps; s++)
            {
                float t = Mathf.Min(1f, (float)s / pressSubsteps);
                set.offset[1] = -Mathf.Lerp(ApexHeight, 0.1f * ApexHeight, t);   // the ceiling comes down
                world.Step(H);
                min = Mathf.Min(min, world.TetVolumeNow(0) / v0);
            }
            return (min, world.TetVolumeNow(0) / v0);
        }

        /// <summary>Runs substeps, returns the smallest V/V₀ seen after any of them.</summary>
        static float RunAndTrackMinVolume(XpbdWorld world, float restVolume, int substeps)
        {
            float min = float.MaxValue;
            for (int s = 0; s < substeps; s++)
            {
                world.Step(H);
                min = Mathf.Min(min, world.TetVolumeNow(0) / restVolume);
            }
            return min;
        }

        struct Cases { public float collapseMin, collapseEnd, randomMin, apexMin; }

        static Cases RunCases(TissueMaterial material)
        {
            var r = new Cases();

            // A. The press, between two plates touched through the contact constraint.
            (r.collapseMin, r.collapseEnd) = Press(material);

            // B. Violent random velocities, 100 seeded trials, 1 s each.
            XpbdWorld world;
            float v0;
            var rng = new System.Random(4021);
            r.randomMin = float.MaxValue;
            for (int trial = 0; trial < 100; trial++)
            {
                (world, v0, _) = BuildTet(material);
                for (int i = 0; i < 4; i++)
                {
                    var dir = new Vector3((float)rng.NextDouble() * 2f - 1f,
                                          (float)rng.NextDouble() * 2f - 1f,
                                          (float)rng.NextDouble() * 2f - 1f).normalized;
                    world.v[i] = dir * (float)rng.NextDouble() * MaxSpeed;
                }
                r.randomMin = Mathf.Min(r.randomMin, RunAndTrackMinVolume(world, v0, 30 * SubstepsPerStep));
            }

            // C. Apex driven straight through its base at one edge per substep.
            (world, v0, _) = BuildTet(material);
            world.v[3] = new Vector3(0f, -MaxSpeed, 0f);
            r.apexMin = RunAndTrackMinVolume(world, v0, 30 * SubstepsPerStep);
            return r;
        }

        [Test]
        public void SquashedTet_NeverInverts()
        {
            var report = new StringBuilder();
            report.AppendLine($"One tet, edge {F(Edge, 2)}, hard volume floor at {F(Floor, 2)} of rest volume, " +
                              $"hard tier re-projected up to {Xpbd.HardVolumePasses} times per substep.");
            report.AppendLine($"Substep {F(H, 6)} s ({SubstepsPerStep} per 30 Hz step); max speed {F(MaxSpeed, 1)} units/s = one edge per substep.");
            report.AppendLine("Volume checked after every substep. Pass: always > 0 (never inverted).");
            report.AppendLine("Weak-volume material must also actually reach the floor (min < 0.32), or the floor went untested.");
            report.AppendLine("Case A's plates are plane substrates touched through the contact constraint (since 4b-2b).");

            var defaults = new TissueMaterial { name = "default (K/E = 10)" };
            var weak     = new TissueMaterial { name = "weak volume (K/E = 0.1)", volumeRatio = 0.1f };
            var failures = new StringBuilder();

            foreach (TissueMaterial material in new[] { defaults, weak })
            {
                Cases r = RunCases(material);
                report.AppendLine();
                report.AppendLine($"Material: {material.name}");
                report.AppendLine("  case                                   min V/V0   (floor 0.30)");
                report.AppendLine($"  A. pressed to 10% height, held 2 s      {F(r.collapseMin, 4)}     held at {F(r.collapseEnd, 4)}");
                report.AppendLine($"  B. random velocities, 100 trials, 1 s   {F(r.randomMin, 4)}");
                report.AppendLine($"  C. apex driven through base, 1 s        {F(r.apexMin, 4)}");

                if (r.collapseMin <= 0f) failures.Append($"{material.name}: inverted under the press. ");
                if (r.randomMin   <= 0f) failures.Append($"{material.name}: inverted under random velocities. ");
                if (r.apexMin     <= 0f) failures.Append($"{material.name}: inverted with apex through base. ");
                if (material == weak && Mathf.Min(r.collapseMin, Mathf.Min(r.randomMin, r.apexMin)) >= 0.32f)
                    failures.Append("Weak-volume material never reached the floor; the floor went untested. ");
            }

            report.AppendLine();
            report.AppendLine($"VERDICT: {(failures.Length == 0 ? "PASS" : "FAIL: " + failures)}");
            Write("4b-1", "tet_never_inverts", report.ToString());
            Assert.IsTrue(failures.Length == 0, failures.ToString());
        }
    }
}
