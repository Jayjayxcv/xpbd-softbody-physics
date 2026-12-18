using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Done-when 1c and 1d: a box hanging from its top face sags by the same amount
    /// whatever the substep count, and whatever the mesh resolution.
    ///
    /// Box 0.3 × 0.6 × 0.3, n × 2n × n cells, top face pinned, gravity 9.81. Sag = how far
    /// the bottom face has dropped once settled, averaged over its particles.
    /// </summary>
    public class HangingBlobTests
    {
        static readonly Vector3 BoxSize = new Vector3(0.3f, 0.6f, 0.3f);

        /// <summary>The blob's default material: what the scene will show.</summary>
        static TissueMaterial Jelly() => new TissueMaterial { name = "jelly (default, K/E = 10)" };

        /// <summary>Same firmness, five times stiffer volume: fat-like, "keeps volume, reshapes easily".</summary>
        static TissueMaterial FatLike() => new TissueMaterial { name = "fat-like (K/E = 50)", volumeRatio = 50f };

        /// <summary>Same firmness, ten times softer volume.</summary>
        static TissueMaterial SoftVolume() => new TissueMaterial { name = "soft volume (K/E = 1)", volumeRatio = 1f };

        /// <summary>
        /// How many elements a pressure wave crosses in one substep: h · √(K/ρ) / cell size.
        /// One solver pass per substep moves a correction about one element, so above ~1
        /// the solve cannot keep up and the material behaves softer than it is.
        /// </summary>
        static float WaveElementsPerSubstep(TissueMaterial m, int n, int substeps) =>
            (1f / 30f / substeps) * Mathf.Sqrt(m.VolumeModulus / m.density) / (BoxSize.x / n);

        struct Hang
        {
            public float sag, seconds, wallMs;
            public bool  settled;
            public int   particles, tets, edges;
        }

        static XpbdWorld BuildBox(int n, TissueMaterial material, List<int> bottomFace)
        {
            TetMesh mesh = BoxTetMesher.Build(BoxSize, new Vector3Int(n, 2 * n, n));

            var b = new XpbdWorldBuilder();
            int mat = b.AddMaterial(material.Clone());
            b.AddTetMesh(mesh, Vector3.zero, 1f, mat);

            float top = BoxSize.y * 0.5f;
            for (int i = 0; i < b.ParticleCount; i++)
            {
                float y = b.Position(i).y;
                if (y > top - 1e-4f)          b.Pin(i);
                else if (y < -top + 1e-4f)    bottomFace?.Add(i);
            }
            return b.Build();
        }

        static Hang HangBox(int n, int substeps, TissueMaterial material, Action<XpbdWorld> afterBuild = null)
        {
            var clock = Stopwatch.StartNew();
            var bottomFace = new List<int>();
            XpbdWorld world = BuildBox(n, material, bottomFace);
            world.substeps = substeps;
            afterBuild?.Invoke(world);
            float bottom = -BoxSize.y * 0.5f;

            // Settled = no particle faster than 5e-3 units/s for one second. Not tighter: at 32+
            // substeps float noise alone keeps a few particles near 2e-3 units/s for good.
            const int maxSteps = 60 * 30;
            int quiet = 0, step = 0;
            while (step < maxSteps && quiet < 30)
            {
                world.Step(1f / 30f);
                step++;
                float maxSpeed = 0f;
                for (int i = 0; i < world.particleCount; i++) maxSpeed = Mathf.Max(maxSpeed, world.v[i].magnitude);
                quiet = maxSpeed < 5e-3f ? quiet + 1 : 0;
            }

            float sag = 0f;
            foreach (int i in bottomFace) sag += bottom - world.x[i].y;
            sag /= bottomFace.Count;

            return new Hang
            {
                sag = sag, seconds = step / 30f, settled = quiet >= 30, wallMs = clock.ElapsedMilliseconds,
                particles = world.particleCount, tets = world.tets.Length, edges = world.distances.Length,
            };
        }

        static string Row(string label, Hang h, float reference, float wave) =>
            $"{label,10}  {F(h.sag, 5)}  {F((h.sag - reference) / reference * 100f, 2),7}%  {F(wave, 2),6}  " +
            $"{(h.settled ? F(h.seconds, 1) + " s" : "NOT SETTLED"),11}  {h.wallMs,6} ms";

        /// <summary>
        /// Done-when 1c, as revised with the developer on 2026-10-02: "8 vs 16" rather than
        /// "4 vs 16". The default jelly's stiff volume needs about 8 substeps before substep
        /// count stops changing how it behaves; 4 is reported to show the rule.
        /// </summary>
        [Test, Timeout(3600000)]
        public void HangingBlob_Sag_BarelyChangesWithSubstepCount()
        {
            var report = new StringBuilder();
            report.AppendLine("Hanging box 0.3 x 0.6 x 0.3, 4 x 8 x 4 cells, top face pinned. Sag of the bottom face.");
            report.AppendLine("Pass (revised 2026-10-02 with the developer): the default material's sag at 8 and 16");
            report.AppendLine("substeps differs by < 5%. 4 vs 16 is reported: it fails for stiff volume, by the rule below.");
            report.AppendLine("'wave' = elements a pressure wave crosses per substep, h * sqrt(K/rho) / cell size.");
            report.AppendLine("Rule: substep count stops changing how tissue behaves once wave <~ 1 for its stiffest wave.");

            float diff8vs16 = 0f;
            bool allSettled = true;
            int[] counts = { 2, 4, 8, 16, 32, 64 };
            foreach (TissueMaterial material in new[] { SoftVolume(), Jelly(), FatLike() })
            {
                var results = new Dictionary<int, Hang>();
                foreach (int n in counts) results[n] = HangBox(4, n, material);
                float reference = results[64].sag;

                report.AppendLine();
                report.AppendLine($"Material: {material.name}. E {F(material.firmness, 0)} Pa, K/E {F(material.volumeRatio, 0)}, " +
                                  $"tau {F(material.relaxationTime, 3)} s. {results[16].particles} particles, " +
                                  $"{results[16].tets} tets, {results[16].edges} edges.");
                report.AppendLine("  substeps  sag      vs 64     wave     settled in   wall time");
                foreach (int n in counts)
                    report.AppendLine(Row(n.ToString(), results[n], reference, WaveElementsPerSubstep(material, 4, n)));

                float d = Mathf.Abs(results[4].sag - results[16].sag) / results[16].sag;
                float d8 = Mathf.Abs(results[8].sag - results[16].sag) / results[16].sag;
                report.AppendLine($"  4 vs 16: {F(d * 100f, 2)}%   8 vs 16: {F(d8 * 100f, 2)}%");
                if (material.volumeRatio == 10f) diff8vs16 = d8;

                // Only the asserted rows must settle. At 32+ substeps float noise alone can
                // keep a few particles above the threshold for good; those rows are reference
                // values, and their sag is steady to five digits across runs.
                allSettled &= results[8].settled && results[16].settled;
            }

            report.AppendLine();
            report.AppendLine($"VERDICT: default material 8 vs 16 = {F(diff8vs16 * 100f, 2)}% -> {(diff8vs16 < 0.05f ? "PASS" : "FAIL")}");
            Write("4b-1", "substep_independence", report.ToString());
            Assert.IsTrue(allSettled, "a run did not settle (see the results file)");
            Assert.Less(diff8vs16, 0.05f, "sag changes by 5% or more between 8 and 16 substeps");
        }

        /// <summary>
        /// Damping must change how fast a body settles, never where. Regression test for the
        /// damping-in-the-position-update design, which shifted sag by +10% at τ = 0.01 and
        /// +55% at τ = 0.05 (4 substeps), before damping moved to the velocity pass.
        /// </summary>
        [Test]
        public void HangingBlob_RestShape_DoesNotDependOnDamping()
        {
            var report = new StringBuilder();
            report.AppendLine("Hanging box, 4 x 8 x 4 cells, default material except tau, 8 substeps.");
            report.AppendLine("Pass: settled sag within 0.5% across tau.");
            report.AppendLine();
            report.AppendLine("     tau  sag      vs tau=0.01  settled in");

            var sags = new Dictionary<float, Hang>();
            foreach (float tau in new[] { 0.002f, 0.01f, 0.05f })
                sags[tau] = HangBox(4, 8, new TissueMaterial { name = "tau", relaxationTime = tau });

            float worst = 0f;
            foreach (var kv in sags)
            {
                float d = (kv.Value.sag - sags[0.01f].sag) / sags[0.01f].sag;
                worst = Mathf.Max(worst, Mathf.Abs(d));
                report.AppendLine($"{F(kv.Key, 3),8}  {F(kv.Value.sag, 5)}  {F(d * 100f, 3),9}%  " +
                                  $"{(kv.Value.settled ? F(kv.Value.seconds, 1) + " s" : "NOT SETTLED")}");
            }
            report.AppendLine();
            report.AppendLine($"VERDICT: worst {F(worst * 100f, 3)}% -> {(worst < 0.005f ? "PASS" : "FAIL")}");
            Write("4b-1", "damping_keeps_rest_shape", report.ToString());

            foreach (var kv in sags) Assert.IsTrue(kv.Value.settled, $"tau {kv.Key} did not settle");
            Assert.Less(worst, 0.005f, "damping changed the rest shape");
        }

        [Test, Timeout(3600000)]
        public void HangingBlob_Sag_BarelyChangesWithMeshResolution()
        {
            // 32 substeps keeps even the finest mesh (n = 8) at about half an element per
            // substep for the default material, so substep error stays under 1% and this
            // test measures resolution alone.
            const int substeps = 32;
            var report = new StringBuilder();
            report.AppendLine($"Hanging box 0.3 x 0.6 x 0.3, n x 2n x n cells, top face pinned, {substeps} substeps.");
            report.AppendLine("Pass: sag at n = 4 and n = 8 differs by < 10% with per-element compliance,");
            report.AppendLine("and by > 25% in the edge control (one compliance for every edge), so the test can fail.");
            report.AppendLine("'wave' = elements a pressure wave crosses per substep (see substep_independence).");

            float jellyDiff = 0f;
            bool allSettled = true;
            foreach (TissueMaterial material in new[] { Jelly(), FatLike() })
            {
                var perElement = new Dictionary<int, Hang>();
                foreach (int n in new[] { 3, 4, 6, 8 }) perElement[n] = HangBox(n, substeps, material);

                report.AppendLine();
                report.AppendLine($"Material: {material.name}");
                report.AppendLine("  per-element compliance (alpha = R^2 / (M V)):");
                report.AppendLine("     cells  sag      vs n=8    wave     settled in   wall time");
                foreach (var kv in perElement)
                    report.AppendLine(Row(kv.Key.ToString(), kv.Value, perElement[8].sag,
                                          WaveElementsPerSubstep(material, kv.Key, substeps)));
                float d = Mathf.Abs(perElement[4].sag - perElement[8].sag) / perElement[8].sag;
                report.AppendLine($"  4 vs 8: {F(d * 100f, 2)}%");
                if (material.volumeRatio == 10f) jellyDiff = d;

                foreach (var kv in perElement) allSettled &= kv.Value.settled;
            }

            // Controls: the old way, one compliance per tissue, matched to the mean per-element
            // value of the n = 4 mesh and reused unchanged at n = 8. Edges and volume are
            // controlled separately because they move in opposite directions: one α for every
            // edge makes a finer mesh stiffer, one α for every tet makes its volume softer.
            // Changing both at once (the first version of this test) mostly cancelled out.
            TissueMaterial jelly = Jelly();
            float edgeAlpha = 0f, tetAlpha = 0f;
            XpbdWorld matched = BuildBox(4, jelly, null);
            foreach (var c in matched.distances) edgeAlpha += c.curve.t0.compliance;
            foreach (var c in matched.tets)      tetAlpha  += c.curve.t0.compliance;
            edgeAlpha /= matched.distances.Length;
            tetAlpha  /= matched.tets.Length;

            void OneEdgeCompliance(XpbdWorld w)
            {
                for (int i = 0; i < w.distances.Length; i++)
                    for (int k = 0; k < w.distances[i].curve.count; k++)
                    {
                        Tier t = w.distances[i].curve[k];
                        if (!t.IsHard) t.compliance = edgeAlpha / jelly.stretch.tiers[k].modulusScale;
                        w.distances[i].curve[k] = t;
                    }
            }
            void OneTetCompliance(XpbdWorld w)
            {
                for (int i = 0; i < w.tets.Length; i++)
                    for (int k = 0; k < w.tets[i].curve.count; k++)
                    {
                        Tier t = w.tets[i].curve[k];
                        if (!t.IsHard) t.compliance = tetAlpha / jelly.volume.tiers[k].modulusScale;
                        w.tets[i].curve[k] = t;
                    }
            }

            Hang edges4 = HangBox(4, substeps, jelly, OneEdgeCompliance);
            Hang edges8 = HangBox(8, substeps, jelly, OneEdgeCompliance);
            Hang tets4  = HangBox(4, substeps, jelly, OneTetCompliance);
            Hang tets8  = HangBox(8, substeps, jelly, OneTetCompliance);
            float dEdges = Mathf.Abs(edges4.sag - edges8.sag) / edges8.sag;
            float dTets  = Mathf.Abs(tets4.sag - tets8.sag) / tets8.sag;

            report.AppendLine();
            report.AppendLine($"Controls, {jelly.name}, matched to the n = 4 mesh's mean per-element values:");
            report.AppendLine($"  A. one compliance for every edge ({edgeAlpha:E3}); volume per element as normal");
            report.AppendLine("     cells  sag      vs n=8    wave     settled in   wall time");
            report.AppendLine(Row("4", edges4, edges8.sag, WaveElementsPerSubstep(jelly, 4, substeps)));
            report.AppendLine(Row("8", edges8, edges8.sag, WaveElementsPerSubstep(jelly, 8, substeps)));
            report.AppendLine($"  4 vs 8: {F(dEdges * 100f, 2)}%");
            report.AppendLine($"  B. one compliance for every tet ({tetAlpha:E3}); edges per element as normal");
            report.AppendLine("     cells  sag      vs n=8    wave     settled in   wall time");
            report.AppendLine(Row("4", tets4, tets8.sag, WaveElementsPerSubstep(jelly, 4, substeps)));
            report.AppendLine(Row("8", tets8, tets8.sag, WaveElementsPerSubstep(jelly, 8, substeps)));
            report.AppendLine($"  4 vs 8: {F(dTets * 100f, 2)}%");
            report.AppendLine();
            report.AppendLine($"VERDICT: per-element {F(jellyDiff * 100f, 2)}% (< 10%) -> {(jellyDiff < 0.10f ? "PASS" : "FAIL")}; " +
                              $"edge control {F(dEdges * 100f, 2)}% (> 25%) -> {(dEdges > 0.25f ? "PASS" : "FAIL")}; " +
                              $"tet control {F(dTets * 100f, 2)}% (reported)");
            Write("4b-1", "resolution_independence", report.ToString());

            Assert.IsTrue(allSettled && edges4.settled && edges8.settled && tets4.settled && tets8.settled,
                          "a run did not settle (see the results file)");
            Assert.Less(jellyDiff, 0.10f, "per-element: sag changes by 10% or more between 4 and 8 cells");
            Assert.Greater(dEdges, 0.25f, "edge control does not differ: the test cannot tell per-element compliance apart");
        }
    }
}
