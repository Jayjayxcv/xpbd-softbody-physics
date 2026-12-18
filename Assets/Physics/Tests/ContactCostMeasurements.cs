using System;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Time per contact, split into its three parts: the surface query, the normal update,
    /// and friction. Report only, no pass mark.
    ///
    /// Each part is timed alone, and then the whole contact as the solver's loop runs it.
    /// Points lie within 0.3 mm either side of the surface, where a held particle is, so
    /// about half of them are being pushed out (and get friction) and half pulled back.
    /// </summary>
    public class ContactCostMeasurements
    {
        const int Calls = 1_000_000, Repeats = 5, PointCount = 4096;
        const float H = 1f / 30f / 32f;

        [Test, Timeout(3600000)]
        public void ContactCost_QueryUpdateAndFriction()
        {
            var dims = new KneeDimensions();
            AnalyticBoneSet knee = KneeBones.Build(dims);
            KneeRig.Pose(knee, dims, 45f, Vector3.zero, Quaternion.identity);
            var all = new Substrates
            {
                bones = knee,
                planes = new PlaneSet { normal = new[] { Vector3.up }, offset = new[] { 0f } },
            };

            // One contact record on one particle: a pad particle's numbers (6 mm cell of soft tissue).
            var contact = new ContactConstraint
            {
                particle = 0, friction = 0.5f,
                curve = new ContactMaterial().ToCurve(3.6e-5f),
            };
            float[] w = { 9259f };

            var report = new StringBuilder();
            report.AppendLine($"Nanoseconds per contact: median of {Repeats} runs of {Calls:N0}, points within 0.3 mm of the surface.");
            report.AppendLine("Plain C# in the Unity editor (Mono, no Burst), single thread. For scale, 4b-1 measured about 290 ns per distance or volume update.");
            report.AppendLine("'whole contact' is the three parts run together as the solver's loop runs them, timed directly, not added up.");
            report.AppendLine("Friction coefficient 0.5; friction only does work on the half of the points that are being pushed out.");
            report.AppendLine();
            report.AppendLine("substrate       query   normal update   friction   whole contact   query's share   empty loop");

            var cases = new (string name, SubstrateRef target)[]
            {
                ("plane",   new SubstrateRef { kind = SubstrateKind.Plane, body = 0 }),
                ("femur",   new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Femur }),
                ("tibia",   new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Tibia }),
                ("patella", new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Patella }),
            };

            foreach (var (name, target) in cases)
            {
                contact.substrate = target;
                Vector3[] points = NearSurface(all, target, 71);
                var samples = new SurfaceSample[PointCount];
                var hint = new SubstrateHint();
                for (int i = 0; i < PointCount; i++) Substrate.Sample(all, target, points[i], 0u, ref hint, out samples[i]);

                double empty    = Time(Part.Empty, all, contact, points, samples, w);
                double query    = Time(Part.Query, all, contact, points, samples, w);
                double update   = Time(Part.Update, all, contact, points, samples, w);
                double friction = Time(Part.Friction, all, contact, points, samples, w);
                double whole    = Time(Part.Whole, all, contact, points, samples, w);

                report.AppendLine($"{name,-12}  {F(query - empty, 0),6} ns   {F(update - empty, 0),10} ns   {F(friction - empty, 0),5} ns   " +
                                  $"{F(whole - empty, 0),10} ns   {F(100.0 * (query - empty) / (whole - empty), 0),12}%   {F(empty, 0),7} ns");
            }

            report.AppendLine();
            report.AppendLine("Every figure has the empty loop (resetting the particle and the multipliers) already taken off.");
            report.AppendLine("The tibia's query is the costly one: its shin crest is a rounded prism, and most of its surface lies near a blend (4b-2).");
            Write("4b-2b", "contact_cost", report.ToString());
        }

        enum Part { Empty, Query, Update, Friction, Whole }

        static double Time(Part part, Substrates all, ContactConstraint contact, Vector3[] points, SurfaceSample[] samples, float[] w)
        {
            var x = new Vector3[1];
            var prev = new Vector3[1];
            var lambda = new float[TierCurve.MaxTiers];
            var hint = new SubstrateHint();
            var slip = new Vector3(1e-4f, 1e-4f, 1e-4f);        // a tenth of a millimetre of travel this substep
            var runs = new double[Repeats];
            float sink = 0f;

            for (int r = -1; r < Repeats; r++)                    // run −1 warms up
            {
                var clock = Stopwatch.StartNew();
                int calls = r < 0 ? 20000 : Calls;
                for (int i = 0; i < calls; i++)
                {
                    int j = i & (PointCount - 1);
                    x[0] = points[j]; prev[0] = points[j] - slip;
                    lambda[0] = 0f; lambda[1] = 0f; lambda[2] = 0f;

                    switch (part)
                    {
                        case Part.Query:
                            Substrate.Sample(all, contact.substrate, x[0], 0u, ref hint, out SurfaceSample s);
                            sink += s.signedDist;
                            break;
                        case Part.Update:
                            Xpbd.ProjectContact(in contact, in samples[j], lambda, 0, x, w, H);
                            break;
                        case Part.Friction:
                            lambda[0] = 1e-9f;                    // as if the contact had just pushed
                            Xpbd.ContactFriction(in contact, in samples[j], lambda, 0, x, prev, w);
                            break;
                        case Part.Whole:
                            if (!Substrate.Sample(all, contact.substrate, x[0], 0u, ref hint, out SurfaceSample surface)) break;
                            Xpbd.ProjectContact(in contact, in surface, lambda, 0, x, w, H);
                            Xpbd.ContactFriction(in contact, in surface, lambda, 0, x, prev, w);
                            break;
                    }
                    sink += x[0].x;
                }
                if (r >= 0) runs[r] = clock.Elapsed.TotalMilliseconds * 1e6 / Calls;
            }
            GC.KeepAlive(sink);
            Array.Sort(runs);
            return runs[Repeats / 2];
        }

        /// <summary>World-space points scattered within 0.3 mm either side of a substrate's surface.</summary>
        static Vector3[] NearSurface(Substrates all, SubstrateRef target, int seed)
        {
            var random = new System.Random(seed);
            var points = new Vector3[PointCount];
            var hint = new SubstrateHint();
            for (int i = 0; i < PointCount; i++)
            {
                Vector3 start;
                if (target.kind == SubstrateKind.Plane)
                    start = new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f);
                else
                {
                    BoneBody b = all.bones.bodies[target.body];
                    var local = new Vector3(Mathf.Lerp(b.boundsMin.x, b.boundsMax.x, (float)random.NextDouble()),
                                            Mathf.Lerp(b.boundsMin.y, b.boundsMax.y, (float)random.NextDouble()),
                                            Mathf.Lerp(b.boundsMin.z, b.boundsMax.z, (float)random.NextDouble()));
                    start = all.bones.position[target.body] + all.bones.rotation[target.body] * local;
                }
                Substrate.Sample(all, target, start, 0u, ref hint, out SurfaceSample s);
                points[i] = s.point + s.normal * Mathf.Lerp(-0.0003f, 0.0003f, (float)random.NextDouble());
            }
            return points;
        }
    }
}
