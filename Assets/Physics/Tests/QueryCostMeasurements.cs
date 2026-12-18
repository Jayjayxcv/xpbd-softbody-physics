using System;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Time per surface query: each piece type, each bone, and the whole knee. Report only,
    /// no pass mark — the first input to comparison criterion 4 (TDD §4.1).
    /// Query points lie within 5 mm of the surface, where particles in contact are.
    /// </summary>
    public class QueryCostMeasurements
    {
        const int Queries = 1_000_000, Repeats = 5, PointCount = 4096;

        [Test, Timeout(3600000)]
        public void QueryCost_PerPieceType_PerBone_AndWholeKnee()
        {
            var dims = new KneeDimensions();
            AnalyticBoneSet knee = KneeBones.Build(dims);
            KneeRig.Pose(knee, dims, 45f, Vector3.zero, Quaternion.identity);

            var report = new StringBuilder();
            report.AppendLine($"Nanoseconds per query: median of {Repeats} runs of {Queries:N0} queries, points within 5 mm of the surface.");
            report.AppendLine("Plain C# in the Unity editor (Mono, no Burst), single thread. For scale, 4b-1 measured about 290 ns per constraint update.");
            report.AppendLine();

            // ── One piece of each type, alone ──
            report.AppendLine("ONE PIECE (closed form, no blending)");
            var pieces = new (string name, Action<AnalyticBoneSetBuilder> add)[]
            {
                ("sphere",           b => b.AddSphere(Vector3.zero, 0.02f)),
                ("capsule",          b => b.AddCapsule(Vector3.zero, new Vector3(0f, 0.3f, 0f), 0.02f)),
                ("rounded cylinder", b => b.AddRoundedCylinder(Vector3.zero, Vector3.forward, 0.04f, 0.028f, 0.008f)),
                ("rounded prism",    b => b.AddRoundedPrism(
                    new[] { new Vector3(0.024f, 0f, 0f), new Vector3(-0.004f, 0f, 0.014f), new Vector3(-0.004f, 0f, -0.014f) },
                    new[] { new Vector3(0.0132f, 0.23f, 0f), new Vector3(-0.0022f, 0.23f, 0.0077f), new Vector3(-0.0022f, 0.23f, -0.0077f) }, 0.004f)),
            };
            foreach (var (name, add) in pieces)
            {
                var builder = new AnalyticBoneSetBuilder();
                builder.BeginBody(); add(builder);
                AnalyticBoneSet single = builder.Build();
                Vector3[] points = NearSurface(single, 0, 31);
                report.AppendLine($"  {name,-18} {F(TimeLocal(single, 0, points), 0),6} ns");
            }

            // ── Whole bones and the whole knee, by correction setting ──
            report.AppendLine();
            report.AppendLine("WHOLE BONES (smooth union).  'direct' = share of queries answered by the nearest piece alone, with no correction needed.");
            report.AppendLine("                      no correction   1 step from point   +1 on surface   +2 on surface (default)   direct");
            int[] modes = { -1, 0, 1, 2 };
            for (int body = 0; body < knee.BodyCount; body++)
            {
                Vector3[] points = NearSurface(knee, body, 41 + body);
                var line = new StringBuilder($"  {KneeBones.BodyNames[body],-18}");
                foreach (int mode in modes) { knee.refineSteps = mode; line.Append($"  {F(TimeLocal(knee, body, points), 0),13} ns"); }
                line.Append($"   {F(100.0 * DirectShare(knee, body, points), 0),5}%");
                report.AppendLine(line.ToString());
            }

            // The whole knee: every bone asked, in world space, nearest wins.
            var world = new Vector3[PointCount];
            var perBody = new Vector3[knee.BodyCount][];
            for (int body = 0; body < knee.BodyCount; body++) perBody[body] = NearSurface(knee, body, 51 + body);
            for (int i = 0; i < PointCount; i++)
            {
                int body = i % knee.BodyCount;
                world[i] = knee.position[body] + knee.rotation[body] * perBody[body][i];
            }
            var kneeLine = new StringBuilder($"  {"whole knee (3 bones)",-18}");
            foreach (int mode in modes) { knee.refineSteps = mode; kneeLine.Append($"  {F(TimeNearest(knee, world), 0),11} ns"); }
            report.AppendLine(kneeLine.ToString());
            knee.refineSteps = 2;

            report.AppendLine();
            report.AppendLine("The whole-knee figure asks all three bones for every point. A particle that remembers its bone (the hint) pays one bone's cost.");
            Write("4b-2", "query_cost", report.ToString());
        }

        /// <summary>Points scattered within 5 mm either side of a bone's surface, in its local frame.</summary>
        static Vector3[] NearSurface(AnalyticBoneSet set, int body, int seed)
        {
            var random = new System.Random(seed);
            BoneBody b = set.bodies[body];
            var points = new Vector3[PointCount];
            for (int i = 0; i < PointCount;)
            {
                var p = new Vector3(Mathf.Lerp(b.boundsMin.x, b.boundsMax.x, (float)random.NextDouble()),
                                    Mathf.Lerp(b.boundsMin.y, b.boundsMax.y, (float)random.NextDouble()),
                                    Mathf.Lerp(b.boundsMin.z, b.boundsMax.z, (float)random.NextDouble()));
                AnalyticBones.SampleLocal(set, body, p, 0u, out SurfaceSample s);
                points[i++] = s.point + s.normal * Mathf.Lerp(-0.005f, 0.005f, (float)random.NextDouble());
            }
            return points;
        }

        static double TimeLocal(AnalyticBoneSet set, int body, Vector3[] points)
        {
            var runs = new double[Repeats];
            float sink = 0f;
            for (int i = 0; i < 20000; i++) { AnalyticBones.SampleLocal(set, body, points[i & (PointCount - 1)], 0u, out SurfaceSample s); sink += s.signedDist; }   // warm up
            for (int r = 0; r < Repeats; r++)
            {
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < Queries; i++)
                {
                    AnalyticBones.SampleLocal(set, body, points[i & (PointCount - 1)], 0u, out SurfaceSample s);
                    sink += s.signedDist;
                }
                runs[r] = clock.Elapsed.TotalMilliseconds * 1e6 / Queries;
            }
            GC.KeepAlive(sink);
            Array.Sort(runs);
            return runs[Repeats / 2];
        }

        static double TimeNearest(AnalyticBoneSet set, Vector3[] points)
        {
            var runs = new double[Repeats];
            var hint = new SubstrateHint();
            float sink = 0f;
            for (int r = 0; r < Repeats; r++)
            {
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < Queries; i++)
                {
                    AnalyticBones.SampleNearest(set, points[i & (PointCount - 1)], null, ref hint, out SurfaceSample s);
                    sink += s.signedDist;
                }
                runs[r] = clock.Elapsed.TotalMilliseconds * 1e6 / Queries;
            }
            GC.KeepAlive(sink);
            Array.Sort(runs);
            return runs[Repeats / 2];
        }

        static double DirectShare(AnalyticBoneSet set, int body, Vector3[] points)
        {
            int direct = 0;
            foreach (Vector3 p in points)
            {
                AnalyticBones.Field(set, body, p, 0u, out _, out _, out _, out _, out bool exact);
                if (exact) direct++;
            }
            return direct / (double)points.Length;
        }
    }
}
