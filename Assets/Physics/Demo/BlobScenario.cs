using System;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Settings for the 4b-1 blob scene. The scene component and the headless measurement
    /// both build from this, so the numbers measured are the numbers you watch.
    /// </summary>
    [Serializable]
    public class BlobScenarioSettings
    {
        public enum Mode { Single, SizeComparison }

        public Mode mode = Mode.Single;

        [Tooltip("Width of the 1x blob, in scene units.")]
        public float blobSize = 0.4f;
        public int   cellsAcross = 6;
        [Range(0f, 0.9f)] public float rounding = 0.6f;

        [Tooltip("Gap between the floor and the bottom of the 1x blob at release. Scaled with size in " +
                 "comparison mode, so each blob is a scaled copy of the same event.")]
        public float dropHeight = 0.6f;

        [Tooltip("Sizes shown side by side in comparison mode, relative to the 1x blob.")]
        public float[] comparisonScales = { 0.5f, 1f, 2f };

        [Tooltip("OFF (default): the same material at every size, so bigger blobs sag and jiggle more " +
                 "relative to their size, as real bodies do. ON: firmness scaled with size so every blob " +
                 "looks equally firm. Shown for the open firmness-by-size decision (TDD §3.6); not decided here.")]
        public bool scaleFirmnessWithSize = false;

        [Tooltip("Starts firmer than the TissueMaterial default (30 kPa), which pancaked the blob to 45% " +
                 "of its height on impact and left it resting at 77%. At 120 kPa: 62% and 88%. Tune by eye.")]
        public TissueMaterial material = new TissueMaterial { name = "jelly", firmness = 120000f };

        [Range(1, 64)] public int substeps = 8;
        public float floorFriction = 0.5f;

        [Tooltip("The floor's interface (TDD §5.4): thickness in metres and modulus in pascals. Defaults are the standard interface. " +
                 "The floor is a plane substrate, and every surface particle has a one-sided contact with it: the same " +
                 "constraint that holds tissue to bone.")]
        public float floorThickness = 0.001f;
        public float floorModulus = 100000f;

        public float[] Scales => mode == Mode.Single ? new[] { 1f } : comparisonScales;
    }

    /// <summary>Builds the blob world from settings. Shared by the scene and the measurement.</summary>
    public static class BlobScenario
    {
        public struct Body
        {
            public float     scale;
            public BodyRange range;
            public float     restHeight;
        }

        public static XpbdWorld Build(BlobScenarioSettings s, out Body[] bodies, out TetMesh mesh)
        {
            mesh = BoxTetMesher.Build(Vector3.one * s.blobSize,
                                      new Vector3Int(s.cellsAcross, s.cellsAcross, s.cellsAcross),
                                      s.rounding);
            float[] scales = s.Scales;
            bodies = new Body[scales.Length];

            var b = new XpbdWorldBuilder();

            // The floor (y = 0) as a substrate: a plane, touched through the contact constraint.
            // A blob only sometimes touches it, so the contact is the collision form (no upper
            // bound), and every surface particle is told about it.
            var floor = new SubstrateRef { kind = SubstrateKind.Plane, body = 0 };
            b.substrates = new Substrates { planes = new PlaneSet { normal = new[] { Vector3.up }, offset = new[] { 0f } } };
            int floorInterface = b.AddContactMaterial(new ContactMaterial
            {
                name = "floor", gap = ContactMaterial.Collision(), friction = s.floorFriction,
                thickness = s.floorThickness, modulus = s.floorModulus,
            });
            float[] area = mesh.SurfaceAreaPerParticle();

            float x = 0f, gapX = 0.25f * s.blobSize;
            for (int i = 0; i < scales.Length; i++)
            {
                float scale = scales[i];
                float width = s.blobSize * scale;
                int mat = b.AddMaterial(MaterialFor(s, scale));

                // Bottom of the blob sits dropHeight·scale above the floor (y = 0).
                var centre = new Vector3(x + 0.5f * width, (s.dropHeight + 0.5f * s.blobSize) * scale, 0f);
                bodies[i] = new Body { scale = scale, range = b.AddTetMesh(mesh, centre, scale, mat), restHeight = width };
                x += width + gapX * scale;

                for (int p = 0; p < area.Length; p++)
                    if (area[p] > 0f)   // surface particles only; areas grow with the square of the scale
                        b.AddContact(bodies[i].range.firstParticle + p, floor, area[p] * scale * scale, floorInterface);
            }

            XpbdWorld world = b.Build();
            world.substeps = s.substeps;

            // Centre the row on x = 0.
            float shift = -0.5f * (x - gapX * scales[scales.Length - 1]);
            for (int i = 0; i < world.particleCount; i++) { world.x[i].x += shift; world.prev[i].x += shift; }
            return world;
        }

        /// <summary>Copy current material values into the world and rerun the rest-state pass.</summary>
        public static void SyncMaterials(XpbdWorld world, BlobScenarioSettings s, Body[] bodies)
        {
            for (int i = 0; i < bodies.Length; i++) world.materials[i] = MaterialFor(s, bodies[i].scale);
            world.ApplyMaterials();
        }

        static TissueMaterial MaterialFor(BlobScenarioSettings s, float scale)
        {
            TissueMaterial m = s.material.Clone();
            if (s.scaleFirmnessWithSize) m.firmness *= scale;
            return m;
        }

        // ── Metrics ──────────────────────────────────────────────────────────────

        public static int InvertedTets(XpbdWorld world)
        {
            int n = 0;
            for (int i = 0; i < world.tets.Length; i++) if (world.TetVolumeNow(i) <= 0f) n++;
            return n;
        }

        /// <summary>Current height of a body over its rest height: 1 = undeformed, lower = squashed.</summary>
        public static float HeightRatio(XpbdWorld world, in Body body)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = body.range.firstParticle; i < body.range.firstParticle + body.range.particleCount; i++)
            {
                lo = Mathf.Min(lo, world.x[i].y);
                hi = Mathf.Max(hi, world.x[i].y);
            }
            return (hi - lo) / body.restHeight;
        }

        public static float LowestPoint(XpbdWorld world)
        {
            float lo = float.MaxValue;
            for (int i = 0; i < world.particleCount; i++) lo = Mathf.Min(lo, world.x[i].y);
            return lo;
        }

        public static float MaxSpeed(XpbdWorld world)
        {
            float m = 0f;
            for (int i = 0; i < world.particleCount; i++) m = Mathf.Max(m, world.v[i].magnitude);
            return m;
        }
    }
}
