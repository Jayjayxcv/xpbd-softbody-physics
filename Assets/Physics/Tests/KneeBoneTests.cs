using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using static CharacterCreator.Physics.Tests.TestOutput;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// The knee bones as a set: smooth normals across the shaft-to-condyle valley, an
    /// articular surface the blend does not touch, piece ids, masks, pose, and clearances.
    /// Each test names its independent check or control in its own comment.
    /// </summary>
    public class KneeBoneTests
    {
        static readonly KneeDimensions Dims = new KneeDimensions();

        // ── Tracing a path over the femur's back, from shaft to condyle ─────────────

        /// <summary>
        /// Surface points along the back of the femur in the slice z = z0, from the shaft
        /// down onto the condyle, found by bisection along rays fanned out from a point
        /// inside the bone. Returned evenly spaced by `step` along the surface.
        /// </summary>
        static List<Vector3> FemurBackPath(AnalyticBoneSet set, float z0, float step)
        {
            var inside = new Vector3(0f, Dims.femurLength - 0.03f, z0);
            var dense = new List<Vector3>();
            const int rays = 6000;
            for (int i = 0; i <= rays; i++)
            {
                // Angle from straight back (−X), positive toward the hip (−Y).
                float angle = Mathf.Lerp(75f, -50f, i / (float)rays) * Mathf.Deg2Rad;
                var dir = new Vector3(-Mathf.Cos(angle), -Mathf.Sin(angle), 0f);
                float lo = 0f, hi = 0.2f;
                for (int b = 0; b < 40; b++)
                {
                    float mid = 0.5f * (lo + hi);
                    AnalyticBones.Field(set, KneeBones.Femur, inside + dir * mid, 0u, out float f, out _, out _, out _, out _);
                    if (f > 0f) hi = mid; else lo = mid;
                }
                dense.Add(inside + dir * (0.5f * (lo + hi)));
            }

            var path = new List<Vector3> { dense[0] };
            float carried = 0f;
            for (int i = 1; i < dense.Count; i++)
            {
                float segment = Vector3.Distance(dense[i - 1], dense[i]);
                while (carried + segment >= step)
                {
                    float t = (step - carried) / segment;
                    Vector3 point = Vector3.Lerp(dense[i - 1], dense[i], t);
                    path.Add(point);
                    segment -= step - carried;
                    dense[i - 1] = point;
                    carried = 0f;
                }
                carried += segment;
            }
            return path;
        }

        /// <summary>Largest turn of the normal between neighbouring path points, in degrees, at a height above the surface.</summary>
        static double MaxTurn(AnalyticBoneSet set, List<Vector3> path, float height)
        {
            double worst = 0;
            Vector3 previous = default;
            for (int i = 0; i < path.Count; i++)
            {
                AnalyticBones.SampleLocal(set, KneeBones.Femur, path[i], 0u, out SurfaceSample onSurface);
                Vector3 normal = onSurface.normal;
                if (height > 0f)
                {
                    AnalyticBones.SampleLocal(set, KneeBones.Femur, onSurface.point + onSurface.normal * height, 0u, out SurfaceSample above);
                    normal = above.normal;
                }
                if (i > 0) worst = Math.Max(worst, D3.AngleBetween(previous, normal));
                previous = normal;
            }
            return worst;
        }

        // Pass mark for the turn rate at the surface, fixed at the first measurement (2026-10-09).
        const double MaxDegreesPerMm = 8.0;

        /// <summary>
        /// The normal turns smoothly across the valley.
        /// Check: a smooth turn has a rate (degrees per mm) that stays the same when the
        /// sampling step is halved. Control, smoothing off: the same bones with plain unions
        /// have a real jump, so their "rate" must double when the step halves. If the control
        /// did not double, the path would not be crossing the valley at all.
        /// </summary>
        [Test]
        public void ValleyNormal_TurnsSmoothly_AndTheUnsmoothedControlJumps()
        {
            AnalyticBoneSet smooth = KneeBones.Build(Dims), plain = KneeBones.Build(Dims, smooth: false);
            const float coarse = 0.0001f, fine = 0.00005f;   // 0.1 mm and 0.05 mm

            var report = new StringBuilder();
            report.AppendLine("Femur, back of the bone, shaft down onto the condyle. Units: metres (1 unit = 1 m), so real size = scene size.");
            report.AppendLine($"Blend width k = {F(Dims.femurBlend * 1000, 1)} mm. Turn rate = largest angle between neighbouring normals / step.");
            report.AppendLine("Rates in degrees per mm; multiply by 1000 for degrees per scene unit.");
            report.AppendLine($"Pass: rate at the surface <= {F(MaxDegreesPerMm, 1)} deg/mm and unchanged (within 15%) when the step halves; control must double (>= 1.8x).");
            report.AppendLine();
            report.AppendLine("                         SMOOTH UNION                                    CONTROL: PLAIN UNION");
            report.AppendLine("slice z (mm)  height    rate @0.1mm  rate @0.05mm  ratio      jump (deg)  rate @0.1mm  rate @0.05mm  ratio");

            double worstRate = 0;
            foreach (float z in new[] { 0f, 0.008f, -0.008f, 0.016f, -0.016f })
                foreach (float height in new[] { 0f, 0.001f })
                {
                    double s1 = MaxTurn(smooth, FemurBackPath(smooth, z, coarse), height) / 0.1;
                    double s2 = MaxTurn(smooth, FemurBackPath(smooth, z, fine), height) / 0.05;
                    double jump = MaxTurn(plain, FemurBackPath(plain, z, fine), height);
                    double c1 = MaxTurn(plain, FemurBackPath(plain, z, coarse), height) / 0.1;
                    double c2 = jump / 0.05;

                    report.AppendLine($"{F(z * 1000, 0),12}  {(height > 0f ? "1 mm up" : "surface"),-8}  {F(s1, 3),11}  {F(s2, 3),12}  {F(s2 / s1, 3),5}" +
                                      $"      {F(jump, 2),10}  {F(c1, 1),11}  {F(c2, 1),12}  {F(c2 / c1, 3),5}");

                    Assert.That(s2 / s1, Is.InRange(0.85, 1.15), $"z {z}, height {height}: smooth rate changed with the step, so it is not a smooth turn");
                    Assert.GreaterOrEqual(c2 / c1, 1.8, $"z {z}, height {height}: control did not jump, so the path is not crossing a valley");
                    Assert.Greater(jump, 20.0, $"z {z}, height {height}: control jump too small to be the shaft-to-condyle valley");
                    if (height == 0f) worstRate = Math.Max(worstRate, s2);
                }

            report.AppendLine();
            report.AppendLine($"RESULT: maximum turn rate at the surface, smooth union: {F(worstRate, 3)} deg/mm = {F(worstRate * 1000, 0)} deg per scene unit.");
            report.AppendLine($"For scale: going round the femur shaft (radius {F(Dims.femurRadius * 1000, 1)} mm) the normal turns {F(180 / Math.PI / (Dims.femurRadius * 1000), 2)} deg/mm.");
            Write("4b-2", "valley_smoothness", report.ToString());

            Assert.LessOrEqual(worstRate, MaxDegreesPerMm, "turn rate at the surface");
        }

        /// <summary>
        /// Appendix B rule: the blend must not reach the arc of the condyle the tibia rides on,
        /// or that surface would stop being symmetric about the flexion axis.
        /// Check: the whole femur's answer there equals the condyle's alone, at every flexion angle.
        /// Control: a blend three times wider must fail the same check.
        /// </summary>
        [Test]
        public void ArticularArc_IsUntouchedByTheBlend()
        {
            const double tolerance = 1e-6;
            double worst = ArticularDifference(Dims, out double worstAngle);

            var wide = new KneeDimensions { femurBlend = Dims.femurBlend * 3f };
            double control = ArticularDifference(wide, out double controlAngle);

            Write("4b-2", "articular_arc",
                  $"Femur vs condyle alone, on the arc facing the tibia from {F(Dims.flexionMin - 5, 0)} to {F(Dims.flexionMax + 5, 0)} deg (5 deg beyond each limit),\n" +
                  "across the flat width of the condyle, at the surface and at the cartilage gap.\n\n" +
                  $"blend {F(Dims.femurBlend * 1000, 1)} mm: worst difference {F(worst * 1000, 6)} mm (at {F(worstAngle, 0)} deg). Pass mark {F(tolerance * 1000, 4)} mm.\n" +
                  $"CONTROL blend {F(wide.femurBlend * 1000, 1)} mm: worst difference {F(control * 1000, 4)} mm (at {F(controlAngle, 0)} deg). Must exceed the pass mark.\n");

            Assert.LessOrEqual(worst, tolerance, "the blend reaches the articular arc");
            Assert.Greater(control, 100 * tolerance, "control: a much wider blend should reach the arc, or this test is not looking at it");
        }

        static double ArticularDifference(KneeDimensions d, out double worstAngle)
        {
            AnalyticBoneSet set = KneeBones.Build(d);
            var pivot = new Vector3(0f, d.femurLength, 0f);
            float flat = d.condyleHalfWidth - d.condyleEdgeRadius;
            double worst = 0; worstAngle = 0;

            for (float angle = d.flexionMin - 5f; angle <= d.flexionMax + 5f; angle += 1f)
                foreach (float z in new[] { -0.75f * flat, 0f, 0.75f * flat })
                    foreach (float gap in new[] { 0f, d.cartilageGap })
                    {
                        // The direction from the pivot to the tibia, in the femur's frame.
                        Vector3 toTibia = Quaternion.AngleAxis(angle, Vector3.forward) * Vector3.up;
                        Vector3 p = pivot + toTibia * (d.condyleRadius + gap) + Vector3.forward * z;

                        AnalyticBones.SampleLocal(set, KneeBones.Femur, p, 0u, out SurfaceSample whole);
                        AnalyticBones.SampleLocal(set, KneeBones.Femur, p, 1u << KneeBones.FemurShaft, out SurfaceSample condyle);

                        double difference = Math.Max(Math.Abs(whole.signedDist - condyle.signedDist),
                                                     (whole.normal - condyle.normal).magnitude * d.condyleRadius);
                        difference = Math.Max(difference, Math.Abs(condyle.signedDist - gap));   // and the condyle is the cylinder it claims to be
                        if (difference > worst) { worst = difference; worstAngle = angle; }
                    }
            return worst;
        }

        /// <summary>
        /// Piece ids. Check: points placed over a piece by construction (from the dimensions,
        /// not from the query) report that piece; along the valley path the id changes exactly once.
        /// </summary>
        [Test]
        public void PieceId_IsReportedCorrectly()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            const float off = 0.002f;

            void Expect(int body, Vector3 p, int piece, string what)
            {
                Assert.IsTrue(AnalyticBones.SampleLocal(set, body, p, 0u, out SurfaceSample s), what);
                Assert.AreEqual(piece, s.element, what);
                Assert.AreEqual(body, s.body, what);
                Assert.AreEqual(-1, s.p0, what + ": rigid substrates own no particles");
            }

            Expect(KneeBones.Femur, new Vector3(Dims.shaftAnteriorOffset + Dims.femurRadius + off, 0.2f, 0f), KneeBones.FemurShaft, "front of the femur shaft");
            Expect(KneeBones.Femur, new Vector3(0f, Dims.femurLength + Dims.condyleRadius + off, 0f), KneeBones.FemurCondyle, "bottom of the condyle");
            Expect(KneeBones.Tibia, new Vector3(-Dims.tibiaRadius - off, 0.36f, 0f), KneeBones.TibiaShaft, "back of the tibia shaft, below the crest");
            Expect(KneeBones.Tibia, new Vector3(0f, Dims.PlateauDrop - Dims.plateauRadius - 0.5f * off, 0f), KneeBones.TibiaPlateau, "top of the plateau");
            Expect(KneeBones.Tibia, new Vector3(Dims.crestApex * 0.9f + Dims.crestEdgeRadius + off, 0.15f, 0f), KneeBones.TibiaCrest, "front of the shin crest");
            Expect(KneeBones.Patella, new Vector3(0.01f, 0f, 0f), KneeBones.PatellaPuck, "patella");

            int changes = 0, previous = -1;
            foreach (Vector3 p in FemurBackPath(set, 0f, 0.0001f))
            {
                AnalyticBones.SampleLocal(set, KneeBones.Femur, p, 0u, out SurfaceSample s);
                if (previous >= 0 && s.element != previous) changes++;
                previous = s.element;
            }
            Assert.AreEqual(1, changes, "the id should change once across the valley, shaft to condyle, with no flicker");
            Assert.AreEqual(KneeBones.FemurCondyle, previous, "the path should end on the condyle");

            // The nearest bone wins across the set, and the hint records it.
            KneeRig.Pose(set, Dims, 30f, Vector3.zero, Quaternion.identity);
            var hint = new SubstrateHint { body = -1, element = -1 };
            Vector3 atPatella = set.position[KneeBones.Patella] + set.rotation[KneeBones.Patella] * new Vector3(0.012f, 0f, 0f);
            Assert.IsTrue(AnalyticBones.SampleNearest(set, atPatella, null, ref hint, out SurfaceSample nearest));
            Assert.AreEqual(KneeBones.Patella, nearest.body);
            Assert.AreEqual(KneeBones.Patella, hint.body);
        }

        /// <summary>
        /// Masking removes a piece before the smooth union.
        /// Check: the femur with its condyle masked answers exactly like a bone built with
        /// the shaft alone (a separate construction, not the mask code).
        /// Control: at the valley's deepest point the unmasked (blended) value differs from
        /// the masked one by about the fillet's depth. A mask applied after blending would
        /// return the blended value, so equal values here would expose it.
        /// </summary>
        [Test]
        public void Mask_RemovesAPieceBeforeBlending()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            var alone = new AnalyticBoneSetBuilder();
            alone.BeginBody();
            alone.AddCapsule(new Vector3(Dims.shaftAnteriorOffset, 0f, 0f),
                             new Vector3(Dims.shaftAnteriorOffset, Dims.femurLength - Dims.shaftStopShort, 0f), Dims.femurRadius);
            AnalyticBoneSet shaftOnly = alone.Build();

            const uint noCondyle = 1u << KneeBones.FemurCondyle;
            var random = new System.Random(5);
            BoneBody body = set.bodies[KneeBones.Femur];
            double worst = 0;
            for (int i = 0; i < 2000; i++)
            {
                var p = new Vector3(Mathf.Lerp(body.boundsMin.x, body.boundsMax.x, (float)random.NextDouble()),
                                    Mathf.Lerp(Dims.femurLength - 0.12f, body.boundsMax.y, (float)random.NextDouble()),
                                    Mathf.Lerp(body.boundsMin.z, body.boundsMax.z, (float)random.NextDouble()));
                Assert.IsTrue(AnalyticBones.SampleLocal(set, KneeBones.Femur, p, noCondyle, out SurfaceSample masked));
                AnalyticBones.SampleLocal(shaftOnly, 0, p, 0u, out SurfaceSample expected);
                worst = Math.Max(worst, Math.Abs(masked.signedDist - expected.signedDist));
                worst = Math.Max(worst, (masked.point - expected.point).magnitude);
                Assert.AreEqual(KneeBones.FemurShaft, masked.element);
            }
            Assert.LessOrEqual(worst, 1e-7, "masked femur differs from a shaft built alone");

            // Control: the path point where the blend lifts the surface furthest off the shaft.
            double deepest = 0, blendedThere = 0;
            foreach (Vector3 p in FemurBackPath(set, 0f, 0.0002f))
            {
                AnalyticBones.SampleLocal(set, KneeBones.Femur, p, 0u, out SurfaceSample blended);
                AnalyticBones.SampleLocal(set, KneeBones.Femur, p, noCondyle, out SurfaceSample masked);
                AnalyticBones.SampleLocal(set, KneeBones.Femur, p, 1u << KneeBones.FemurShaft, out SurfaceSample other);
                double lift = Math.Min(masked.signedDist, other.signedDist);   // how far the fillet stands off both pieces
                if (lift > deepest) { deepest = lift; blendedThere = blended.signedDist; }
            }
            Assert.Less(Math.Abs(blendedThere), 1e-5, "the path point should be on the blended surface");
            Assert.Greater(deepest, 0.0005, "control: at the valley, masked and blended answers must differ by the fillet's depth");

            // Everything masked: no surface. Through the contract's entry point, to exercise the dispatch.
            var all = new Substrates { bones = set };
            var target = new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = KneeBones.Femur };
            var hint = new SubstrateHint();
            Assert.IsFalse(Substrate.Sample(all, target, new Vector3(0f, 0.4f, 0f), 0b11u, ref hint, out _));
            Assert.IsTrue(Substrate.Sample(all, target, new Vector3(0f, 0.4f, 0f), noCondyle, ref hint, out SurfaceSample viaContract));
            Assert.AreEqual(KneeBones.FemurShaft, hint.element);
            Assert.AreEqual(KneeBones.FemurShaft, viaContract.element);

            Write("4b-2", "mask",
                  $"Femur with the condyle masked vs a bone built from the shaft alone, 2000 points near the knee: worst difference {F(worst * 1000, 7)} mm.\n" +
                  $"CONTROL at the valley's deepest point: blended value {F(blendedThere * 1000, 5)} mm (on the surface), masked value {F(deepest * 1000, 3)} mm.\n" +
                  "A mask applied after the blend would have returned the blended value.\n" +
                  "All pieces masked: Sample returns false.\n");
        }

        /// <summary>
        /// A point fixed in a bone's local frame gets the same answer at every flexion angle.
        /// Check: the world-space query, taken back into the bone's frame, equals the local query.
        /// Control: a point fixed in the FEMUR, queried against the tibia, must change a lot
        /// over the sweep — a pose that never moved would pass the main check trivially.
        /// </summary>
        [Test]
        public void BoneFixedPoint_GetsTheSameAnswer_AtEveryFlexionAngle()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            var rootPosition = new Vector3(0.3f, 1.1f, -0.2f);
            Quaternion rootRotation = Quaternion.Euler(12f, -35f, 8f);
            var random = new System.Random(11);

            var report = new StringBuilder();
            report.AppendLine($"40 points fixed in each bone, flexion {F(Dims.flexionMin, 0)} to {F(Dims.flexionMax, 0)} deg in 1 deg steps, rig placed off-origin and tilted.");
            report.AppendLine("Pass marks: distance and closest point 0.005 mm, normal 0.01 deg (float rounding through the pose).");
            report.AppendLine();

            foreach (int body in new[] { KneeBones.Tibia, KneeBones.Patella })
            {
                BoneBody b = set.bodies[body];
                double worstDist = 0, worstPoint = 0, worstNormal = 0;
                for (int i = 0; i < 40; i++)
                {
                    var local = new Vector3(Mathf.Lerp(b.boundsMin.x, b.boundsMax.x, (float)random.NextDouble()) * 1.3f,
                                            Mathf.Lerp(b.boundsMin.y, b.boundsMax.y, (float)random.NextDouble()),
                                            Mathf.Lerp(b.boundsMin.z, b.boundsMax.z, (float)random.NextDouble()) * 1.3f);
                    AnalyticBones.SampleLocal(set, body, local, 0u, out SurfaceSample expected);

                    for (float angle = Dims.flexionMin; angle <= Dims.flexionMax; angle += 1f)
                    {
                        KneeRig.Pose(set, Dims, angle, rootPosition, rootRotation);
                        Vector3 world = set.position[body] + set.rotation[body] * local;
                        var hint = new SubstrateHint();
                        Assert.IsTrue(AnalyticBones.Sample(set, body, world, 0u, ref hint, out SurfaceSample s));

                        Quaternion back = Quaternion.Inverse(set.rotation[body]);
                        worstDist   = Math.Max(worstDist, Math.Abs(s.signedDist - expected.signedDist));
                        worstPoint  = Math.Max(worstPoint, (back * (s.point - set.position[body]) - expected.point).magnitude);
                        worstNormal = Math.Max(worstNormal, D3.AngleBetween(back * s.normal, expected.normal));
                        Assert.AreEqual(expected.element, s.element);
                    }
                }
                report.AppendLine($"{KneeBones.BodyNames[body],-8} worst change over the sweep: distance {F(worstDist * 1000, 5)} mm, " +
                                  $"closest point {F(worstPoint * 1000, 5)} mm, normal {F(worstNormal, 5)} deg");
                Assert.LessOrEqual(worstDist, 5e-6);
                Assert.LessOrEqual(worstPoint, 5e-6);
                Assert.LessOrEqual(worstNormal, 0.01);
            }

            // Control: fixed in the femur, just below the condyle, seen by the tibia.
            Vector3 femurFixed = new Vector3(-0.03f, Dims.femurLength + 0.06f, 0f);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (float angle = Dims.flexionMin; angle <= Dims.flexionMax; angle += 1f)
            {
                KneeRig.Pose(set, Dims, angle, rootPosition, rootRotation);
                Vector3 world = set.position[KneeBones.Femur] + set.rotation[KneeBones.Femur] * femurFixed;
                var hint = new SubstrateHint();
                AnalyticBones.Sample(set, KneeBones.Tibia, world, 0u, ref hint, out SurfaceSample s);
                min = Mathf.Min(min, s.signedDist); max = Mathf.Max(max, s.signedDist);
            }
            report.AppendLine($"CONTROL  a femur-fixed point seen by the tibia: distance ranges over {F((max - min) * 1000, 2)} mm across the sweep (must exceed 5 mm).");
            Write("4b-2", "flexion_invariance", report.ToString());
            Assert.Greater(max - min, 0.005f, "control: the tibia did not move relative to the femur, so the sweep tested nothing");
        }

        /// <summary>
        /// Clearances between the bones through the sweep, in the two kinds TDD §4.3 keeps
        /// apart: the joint space (meant to be small and constant) and everything else
        /// (must stay positive). Also the kneecap's clearance, which the femur's blend eats into.
        /// Check: distances from one bone's surface points (bisection cloud) to another bone's query.
        /// </summary>
        [Test]
        public void BoneClearances_ThroughTheSweep()
        {
            AnalyticBoneSet set = KneeBones.Build(Dims);
            var plateau = new List<Vector3>(); var shin = new List<Vector3>(); var kneecap = new List<Vector3>();

            foreach (D3 c in new BoneReference(set, KneeBones.Tibia, 60, 160, 21).cloud)
            {
                AnalyticBones.SampleLocal(set, KneeBones.Tibia, c.ToVector3(), 0u, out SurfaceSample s);
                (s.element == KneeBones.TibiaPlateau ? plateau : shin).Add(c.ToVector3());
            }
            foreach (D3 c in new BoneReference(set, KneeBones.Patella, 40, 160, 22).cloud) kneecap.Add(c.ToVector3());

            float Nearest(List<Vector3> localPoints, int from, int to, uint excluded = 0u)
            {
                float best = float.PositiveInfinity;
                var hint = new SubstrateHint();
                foreach (Vector3 local in localPoints)
                {
                    AnalyticBones.Sample(set, to, set.position[from] + set.rotation[from] * local, excluded, ref hint, out SurfaceSample s);
                    best = Mathf.Min(best, s.signedDist);
                }
                return best;
            }

            var report = new StringBuilder();
            report.AppendLine("Smallest surface-to-surface distance between bones, mm. Negative would mean overlap.");
            report.AppendLine($"Joint space should equal the cartilage gap ({F(Dims.cartilageGap * 1000, 1)} mm) at every angle. The kneecap's set standoff is {F(Dims.patellaStandoff * 1000, 1)} mm.");
            report.AppendLine();
            report.AppendLine("Joint space = plateau to condyle (the femur's shaft masked out). The plateau's distance to the femur SHAFT is a separate column:");
            report.AppendLine("that pair is not a joint and must never touch.");
            report.AppendLine();
            report.AppendLine("flexion   joint space   plateau to femur shaft   shin to femur   kneecap to femur   kneecap to tibia");

            float jointMin = float.PositiveInfinity, jointMax = float.NegativeInfinity;
            float shinMin = float.PositiveInfinity, capFemurMin = float.PositiveInfinity, capTibiaMin = float.PositiveInfinity;
            float plateauShaftMin = float.PositiveInfinity, overlapFrom = float.NaN, overlapTo = float.NaN;
            for (float angle = Dims.flexionMin; angle <= Dims.flexionMax; angle += 5f)
            {
                KneeRig.Pose(set, Dims, angle, Vector3.zero, Quaternion.identity);
                float joint = Nearest(plateau, KneeBones.Tibia, KneeBones.Femur, 1u << KneeBones.FemurShaft);
                float plateauShaft = Nearest(plateau, KneeBones.Tibia, KneeBones.Femur, 1u << KneeBones.FemurCondyle);
                float shinGap = Nearest(shin, KneeBones.Tibia, KneeBones.Femur);
                float capFemur = Nearest(kneecap, KneeBones.Patella, KneeBones.Femur);
                float capTibia = Nearest(kneecap, KneeBones.Patella, KneeBones.Tibia);
                report.AppendLine($"{F(angle, 0),7}   {F(joint * 1000, 4),11}   {F(plateauShaft * 1000, 3),22}   {F(shinGap * 1000, 3),13}   {F(capFemur * 1000, 3),16}   {F(capTibia * 1000, 3),16}");
                plateauShaftMin = Mathf.Min(plateauShaftMin, plateauShaft);
                if (capFemur < 0f) { if (float.IsNaN(overlapFrom)) overlapFrom = angle; overlapTo = angle; }

                jointMin = Mathf.Min(jointMin, joint); jointMax = Mathf.Max(jointMax, joint);
                shinMin = Mathf.Min(shinMin, shinGap); capFemurMin = Mathf.Min(capFemurMin, capFemur); capTibiaMin = Mathf.Min(capTibiaMin, capTibia);
            }

            report.AppendLine();
            report.AppendLine($"Joint space: {F(jointMin * 1000, 4)} to {F(jointMax * 1000, 4)} mm. Smallest plateau-to-femur-shaft: {F(plateauShaftMin * 1000, 3)} mm. Smallest shin-to-femur: {F(shinMin * 1000, 3)} mm.");
            report.AppendLine($"Smallest kneecap-to-femur: {F(capFemurMin * 1000, 3)} mm. Smallest kneecap-to-tibia: {F(capTibiaMin * 1000, 3)} mm.");
            if (!float.IsNaN(overlapFrom))
                report.AppendLine($"NOTE: the kneecap OVERLAPS the femur from {F(overlapFrom, 0)} to {F(overlapTo, 0)} deg. The rig's kneecap track meets the front of the shaft there; see the 4b-2 notes.");
            Write("4b-2", "bone_clearances", report.ToString());

            Assert.Greater(plateau.Count, 500); Assert.Greater(shin.Count, 500);
            Assert.LessOrEqual(jointMax - jointMin, 1e-5f, "the joint space changes with flexion");
            Assert.AreEqual(Dims.cartilageGap, jointMin, 5e-5f, "the joint space is not the cartilage gap");
            Assert.Greater(shinMin, 0f, "the shin meets the femur");
            Assert.Greater(plateauShaftMin, 0f, "the plateau meets the femur shaft");
            Assert.Greater(capFemurMin, 0f, "the kneecap meets the femur");
            Assert.Greater(capTibiaMin, 0f, "the kneecap meets the tibia");
        }
    }
}
