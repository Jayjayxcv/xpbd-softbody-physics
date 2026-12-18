using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The pad: a small slab of soft tissue whose underside is built lying on a substrate,
    /// the way a generated layer will be. The 4b-2b test body.
    ///
    /// Sized for the knee bones (the femur shaft's radius is 28 mm). The default tissue is
    /// soft and fat-like on purpose: with 6 mm cells, a pressure wave in the 4b-1 blob's
    /// jelly would cross about 24 cells per substep at 8 substeps, far past the substep rule
    /// (TDD §3.5). At 3 kPa and 32 substeps it crosses about one.
    /// </summary>
    [Serializable]
    public class PadSettings
    {
        [Tooltip("Size on the surface, in metres: along the pad's first direction, and across it.")]
        public Vector2 size = new Vector2(0.036f, 0.036f);
        public float thickness = 0.012f;
        [Tooltip("Cells along, through the thickness, and across. An even count along and across puts a particle at the centre.")]
        public Vector3Int cells = new Vector3Int(6, 2, 6);
        public TissueMaterial tissue = new TissueMaterial { name = "test tissue (fat-like)", firmness = 3000f };
        [Range(1, 64)] public int substeps = 32;
    }

    /// <summary>Where a pad sits in its world's arrays.</summary>
    public struct Pad
    {
        public BodyRange range;
        public int firstContact, contactCount;   // contact firstContact + i holds particle underside[i]
        public int[] underside;                  // world particle indices of the particles on the substrate
        public int centre;                       // the underside particle at the pad's middle
        public int[] endBehind, endAhead;        // underside particles along the pad's two ends: the trailing one, the leading one
        public int[] sideLeft, sideRight;        // underside particles along its two sides (−across, +across)
        public TetMesh mesh;                     // the pad's own mesh, for drawing; indices are relative to range.firstParticle
    }

    [Serializable]
    public class ContactScenarioSettings
    {
        public enum Case
        {
            RestingOnTop,       // on top of a level femur shaft
            UndersideTilted,    // under a femur shaft tilted 30°, so gravity pulls it off and along
            AcrossTheValley,    // down the back of the femur shaft, across the valley, onto the condyle
            OverTheShinCrest,   // coasting round a level tibia, over the shin crest on top
        }

        public Case scene = Case.RestingOnTop;

        [Tooltip("ON: the layer's contact, with an upper bound, so the pad is held to the surface. " +
                 "OFF: a collision's contact, with none, so the pad is only pushed out.")]
        public bool twoSided = true;
        [Tooltip("Add the TEMPORARY tether (see ContactScenario.AddTemporaryTether).")]
        public bool tethered;
        public float friction;

        [Header("Interface (TDD §5.4)")]
        public float interfaceThickness = 0.001f;
        public float interfaceModulus = 100000f;

        [Header("The two sliding scenes")]
        [Tooltip("Across the valley: steady push along the route, in m/s². It stands in for gravity in that scene.")]
        public float push = 3f;
        [Tooltip("Speed the pad starts with along its route, in m/s. Over the shin crest there is no gravity and " +
                 "0 here means 0.25: the pad coasts.")]
        public float initialSpeed;

        [Tooltip("OFF builds the bones with plain unions: the control for the valley test.")]
        public bool smoothBones = true;

        public PadSettings pad = new PadSettings();
        public KneeDimensions dimensions = new KneeDimensions();
    }

    /// <summary>One built scene: the world, the bones it touches, and where the pad is.</summary>
    public sealed class ContactScene
    {
        public XpbdWorld world;
        public AnalyticBoneSet bones;
        public int bone;                   // the body the pad is told it slides on
        public Pad pad;
        public Vector3 along;              // the pad's direction of travel at the start, world space
        public int[] tetherConstraints = Array.Empty<int>();   // indices into world.distances
        public int[] anchors = Array.Empty<int>();             // the tethers' pinned particles
    }

    /// <summary>
    /// Builds the 4b-2b scenes from settings. Shared by the headless tests and the scene
    /// component, so the numbers measured are the numbers you watch.
    /// </summary>
    public static class ContactScenario
    {
        const float G = 9.81f;

        /// <param name="bones">The bone set to pose and query. Null builds one from the settings.</param>
        public static ContactScene Build(ContactScenarioSettings s, AnalyticBoneSet bones = null)
        {
            KneeDimensions d = s.dimensions;
            bones ??= KneeBones.Build(d, s.smoothBones);
            var scene = new ContactScene { bones = bones };

            // Each case says which bone, which spot on it (in the bone's own frame) goes to the
            // world origin, how the bone is turned, and which way the pad's long side points.
            Vector3 spot, gravity = new Vector3(0f, -G, 0f);
            Quaternion turn;
            PadSettings pad = s.pad;
            float startSpeed = s.initialSpeed;
            float frontOfShaft = d.shaftAnteriorOffset + d.femurRadius;

            switch (s.scene)
            {
                case ContactScenarioSettings.Case.RestingOnTop:
                    // Shaft level, pointing along +X; the femur's front faces up.
                    scene.bone  = KneeBones.Femur;
                    spot        = new Vector3(frontOfShaft, 0.2f, 0f);
                    turn        = Frame(front: Vector3.up, downTheShaft: Vector3.right);
                    scene.along = Vector3.right;
                    break;

                case ContactScenarioSettings.Case.UndersideTilted:
                {
                    // Shaft pointing 30° below level; the femur's front faces down and out: its underside.
                    const float tilt = 30f * Mathf.Deg2Rad;
                    var downTheShaft = new Vector3(Mathf.Cos(tilt), -Mathf.Sin(tilt), 0f);
                    scene.bone  = KneeBones.Femur;
                    spot        = new Vector3(frontOfShaft, 0.15f, 0f);
                    turn        = Frame(front: new Vector3(-Mathf.Sin(tilt), -Mathf.Cos(tilt), 0f), downTheShaft);
                    scene.along = downTheShaft;
                    break;
                }

                case ContactScenarioSettings.Case.AcrossTheValley:
                    // The back of the shaft, a little above the valley. The femur is turned so
                    // that "down" lies between the shaft's direction and the condyle's back: a
                    // steady pull that way carries the pad along the shaft, through the valley
                    // and on round the condyle.
                    scene.bone  = KneeBones.Femur;
                    spot        = new Vector3(d.shaftAnteriorOffset - d.femurRadius, d.femurLength - 0.078f, 0f);
                    turn        = Quaternion.AngleAxis(150f, Vector3.forward);
                    scene.along = turn * Vector3.up;
                    gravity     = new Vector3(0f, -s.push, 0f);
                    break;

                default:   // OverTheShinCrest
                {
                    // Tibia level, pointing along +Z, its crest on top. The pad starts on the
                    // bone's side, 70° round from the crest, and is sent round the bone toward
                    // it with no gravity: it coasts over the crest, on round the back, and over
                    // the crest again, about twice a second.
                    // The tibia is thinner than the femur, so the pad is smaller here: 24 mm
                    // round the bone and 30 mm along it, whatever the settings say.
                    const float fromCrest = 70f * Mathf.Deg2Rad;
                    const float height = 0.13f;   // along the tibia, where the crest stands about 6 mm proud
                    pad = new PadSettings
                    {
                        size = new Vector2(0.024f, 0.030f), cells = new Vector3Int(4, 2, 6),
                        thickness = s.pad.thickness, tissue = s.pad.tissue, substeps = s.pad.substeps,
                    };
                    scene.bone  = KneeBones.Tibia;
                    spot        = new Vector3(Mathf.Cos(fromCrest), 0f, -Mathf.Sin(fromCrest)) * d.tibiaRadius + new Vector3(0f, height, 0f);
                    turn        = Frame(front: Vector3.up, downTheShaft: Vector3.forward);
                    scene.along = new Vector3(Mathf.Cos(fromCrest), Mathf.Sin(fromCrest), 0f);   // round the bone, up toward the crest
                    gravity     = Vector3.zero;
                    startSpeed  = s.initialSpeed > 0f ? s.initialSpeed : 0.25f;
                    break;
                }
            }

            PoseKneeAround(bones, d, scene.bone, turn, spot);

            var b = new XpbdWorldBuilder { substrates = new Substrates { bones = bones } };
            var target = new SubstrateRef { kind = SubstrateKind.AnalyticBone, body = scene.bone };
            var contact = new ContactMaterial
            {
                name = s.twoSided ? "layer" : "collision",
                thickness = s.interfaceThickness, modulus = s.interfaceModulus, friction = s.friction,
                gap = s.twoSided ? ContactMaterial.Layer() : ContactMaterial.Collision(),
            };
            scene.pad = AddPad(b, target, Vector3.zero, scene.along, pad, contact);

            if (s.tethered)
            {
                // The pad is tethered along its ends, the way a muscle is at its origin and
                // insertion (developer, 2026-10-10): each underside particle in an end row gets
                // its own string from an anchor on the bone, pulling outward.
                //
                // A row, not a point. One string on one particle was tried first and overloaded
                // the soft tissue round it: the pad's whole along-bone weight through one node
                // crushed the next tet to its volume floor, which pushed the tethered particle
                // 1.2 mm into the bone (measured 2026-10-09).
                //
                // On top of a level bone nothing pulls along it, so the two sides are tied, each
                // outward round the bone, to keep the pad from sliding off either way. Elsewhere
                // the trailing end is tied, back the way the pad would travel: it hangs from it.
                var hint = new SubstrateHint();
                Substrate.Sample(b.substrates, target, b.Position(scene.pad.centre), 0u, ref hint, out SurfaceSample under);
                Vector3 across = Vector3.Cross(scene.along, under.normal);
                (int[] row, Vector3 outward)[] ends = s.scene == ContactScenarioSettings.Case.RestingOnTop
                    ? new[] { (scene.pad.sideLeft, -across), (scene.pad.sideRight, across) }
                    : new[] { (scene.pad.endBehind, -scene.along) };

                var anchors = new List<int>();
                foreach (var (row, outward) in ends)
                    foreach (int particle in row)
                    {
                        Substrate.Sample(b.substrates, target, b.Position(particle) + outward * TetherLength, 0u, ref hint, out SurfaceSample at);
                        anchors.Add(AddTemporaryTether(b, particle, at.point, TetherStiffness / row.Length));
                    }
                scene.anchors = anchors.ToArray();
            }

            XpbdWorld world = b.Build();
            world.substeps = pad.substeps;
            world.gravity  = gravity;
            if (startSpeed != 0f)
                for (int i = scene.pad.range.firstParticle; i < scene.pad.range.firstParticle + scene.pad.range.particleCount; i++)
                    world.v[i] = scene.along * startSpeed;

            // Find each tether's distance constraint, for reading its tension.
            scene.tetherConstraints = new int[scene.anchors.Length];
            for (int t = 0; t < scene.anchors.Length; t++)
                for (int i = 0; i < world.distances.Length; i++)
                    if (world.distances[i].a == scene.anchors[t] || world.distances[i].b == scene.anchors[t])
                        scene.tetherConstraints[t] = i;

            scene.world = world;
            return scene;
        }

        // ── The pad ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Add a pad lying on a substrate body. `site` is a point on or near the surface where
        /// the middle of its underside goes; `along` is roughly the direction its first side
        /// should run. The builder's substrates must be set first.
        ///
        /// A flat box lattice is laid on the surface's tangent plane at the site. Each lattice
        /// point then asks the substrate for the surface point under it and is placed on that
        /// point's normal, at its own height. Rest values are taken from the result, so the pad
        /// starts unstrained, with its underside exactly on the surface.
        /// </summary>
        public static Pad AddPad(XpbdWorldBuilder b, SubstrateRef target, Vector3 site, Vector3 along,
                                 PadSettings s, ContactMaterial contact)
        {
            var hint = new SubstrateHint();
            if (!Substrate.Sample(b.substrates, target, site, 0u, ref hint, out SurfaceSample at))
                throw new InvalidOperationException("The pad's site has no surface under it.");

            // A frame on the surface at the site: u along, n out, v across.
            Vector3 n = at.normal;
            Vector3 u = (along - Vector3.Dot(along, n) * n).normalized;
            Vector3 v = Vector3.Cross(u, n);

            TetMesh mesh = BoxTetMesher.Build(new Vector3(s.size.x, s.thickness, s.size.y), s.cells);
            float half = 0.5f * s.thickness;
            var onSubstrate = new bool[mesh.positions.Length];
            var underside = new List<int>();
            var behind = new List<int>(); var ahead = new List<int>();
            var left = new List<int>();   var right = new List<int>();
            int centre = -1;
            float nearest = float.MaxValue;
            int first = b.ParticleCount;                      // where this mesh's particles will start in the world

            for (int i = 0; i < mesh.positions.Length; i++)
            {
                Vector3 flat = mesh.positions[i];             // x along, y through the thickness, z across
                float height = flat.y + half;                 // 0 on the underside
                Substrate.Sample(b.substrates, target, at.point + flat.x * u + flat.z * v, 0u, ref hint, out SurfaceSample under);
                mesh.positions[i] = under.point + under.normal * height;

                if (height > 1e-6f) continue;
                onSubstrate[i] = true;
                underside.Add(i);
                float fromMiddle = flat.x * flat.x + flat.z * flat.z;
                if (fromMiddle < nearest) { nearest = fromMiddle; centre = i; }

                if (flat.x < -0.5f * s.size.x + 1e-6f) behind.Add(first + i);
                if (flat.x >  0.5f * s.size.x - 1e-6f) ahead.Add(first + i);
                if (flat.z < -0.5f * s.size.y + 1e-6f) left.Add(first + i);
                if (flat.z >  0.5f * s.size.y - 1e-6f) right.Add(first + i);
            }
            mesh.BuildSurface();                              // winding follows the positions, so redo it

            // The surface area each underside particle stands for, from the underside's triangles alone.
            float[] area = mesh.SurfaceAreaPerParticle(onSubstrate);

            var pad = new Pad
            {
                mesh = mesh, firstContact = b.ContactCount, contactCount = underside.Count,
                endBehind = behind.ToArray(), endAhead = ahead.ToArray(),
                sideLeft = left.ToArray(), sideRight = right.ToArray(),
            };
            pad.range = b.AddTetMesh(mesh, Vector3.zero, 1f, b.AddMaterial(s.tissue.Clone()));

            int interfaceIndex = b.AddContactMaterial(contact);
            pad.underside = new int[underside.Count];
            for (int i = 0; i < underside.Count; i++)
            {
                pad.underside[i] = pad.range.firstParticle + underside[i];
                b.AddContact(pad.underside[i], target, area[underside[i]], interfaceIndex);
            }
            pad.centre = pad.range.firstParticle + centre;
            return pad;
        }

        // ── The temporary tether ─────────────────────────────────────────────────

        public const float TetherLength = 0.010f;      // metres from each anchor to its particle
        public const float TetherStiffness = 100f;     // newtons per metre of stretch, all of one end's strings together

        /// <summary>
        /// TEMPORARY. A stand-in tether so the 4b-2b tests can hold a pad in place: a pinned
        /// anchor particle joined to one tissue particle by an ordinary distance constraint
        /// that behaves like a string — free when shorter than its rest length, firm when
        /// longer, and never more than 50% longer.
        ///
        /// The tether system replaces it (4b-5 for targets fixed in a bone's frame, 4c for
        /// muscles). A real tether is centred, with a zero rest length that pulls from every
        /// side, and its target follows its bone. This one does neither. It is test scaffolding,
        /// not part of the solver: do not build on it.
        /// </summary>
        /// <returns>The anchor particle.</returns>
        public static int AddTemporaryTether(XpbdWorldBuilder b, int particle, Vector3 anchorPosition, float stiffness)
        {
            const float modulus = 100000f;
            float length = Vector3.Distance(anchorPosition, b.Position(particle));

            int material = b.AddMaterial(new TissueMaterial
            {
                name = "TEMPORARY tether", firmness = modulus,
                stretch = new TierProfile(TierSpec.Band(-1f, 0f, 1f), TierSpec.Hard(-1f, 0.5f)),
            });
            int anchor = b.AddParticle(anchorPosition);
            b.Pin(anchor);

            // Compliance is α = L² / (E·V), so a string of stiffness k stands for V = k·L² / E.
            b.AddDistance(anchor, particle, stiffness * length * length / modulus, material);
            return anchor;
        }

        // ── Posing ───────────────────────────────────────────────────────────────

        /// <summary>The rotation that points a bone's front (+X) and its shaft (+Y) the given ways.</summary>
        static Quaternion Frame(Vector3 front, Vector3 downTheShaft) =>
            Quaternion.LookRotation(Vector3.Cross(front, downTheShaft), downTheShaft);

        /// <summary>
        /// Pose the whole knee, straight (flexion 0), so that `body` has rotation `turn` and
        /// its point `localSpot` sits at the world origin.
        /// </summary>
        static void PoseKneeAround(AnalyticBoneSet set, KneeDimensions d, int body, Quaternion turn, Vector3 localSpot)
        {
            // On a straight leg the tibia's frame is the femur's, moved down the shaft to the pivot.
            Vector3 femurPosition = -(turn * localSpot);
            if (body == KneeBones.Tibia) femurPosition -= turn * new Vector3(0f, d.femurLength, 0f);

            // KneeRig turns the root over about X to get the femur's frame; undo that here.
            Quaternion root = turn * Quaternion.Inverse(Quaternion.Euler(180f, 0f, 0f));
            KneeRig.Pose(set, d, 0f, femurPosition, root);
        }
    }
}
