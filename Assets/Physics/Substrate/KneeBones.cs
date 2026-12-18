using System;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The knee slice's bone dimensions, in METRES (1 unit = 1 m, decided 2026-10-09).
    /// Values carried over from KneeBonesV1 are its Appendix B values × 0.375, which takes
    /// its 1.20-unit femur to 0.45 m and keeps every proportion. Values for shapes that are
    /// new here (rounded edges, the shin crest, the kneecap's puck) are first guesses for
    /// the developer's visual read.
    ///
    /// Local axes, the same for every bone and the same as KneeBonesV1:
    ///   +Y = distal (down the shaft), +Z = flexion axis (medial-lateral), +X = anterior.
    /// </summary>
    [Serializable]
    public class KneeDimensions
    {
        [Header("Femur")]
        public float femurLength = 0.45f;
        public float femurRadius = 0.028125f;
        [Tooltip("How far anterior of the flexion axis the shaft sits. The condyle stays centred on the axis.")]
        public float shaftAnteriorOffset = 0.013125f;
        [Tooltip("How far proximal of the pivot the shaft stops.")]
        public float shaftStopShort = 0.020625f;
        public float condyleRadius = 0.04125f;
        [Tooltip("Half the condyle's width along the flexion axis, rounded edges included.")]
        public float condyleHalfWidth = 0.028125f;
        public float condyleEdgeRadius = 0.008f;
        [Tooltip("Smooth-union width where the condyle joins the shaft. Must not reach the arc the tibia touches.")]
        public float femurBlend = 0.007f;

        [Header("Tibia")]
        public float tibiaLength = 0.39375f;
        public float tibiaRadius = 0.020625f;
        public float plateauRadius = 0.031875f;
        public float plateauHalfWidth = 0.020625f;
        public float plateauEdgeRadius = 0.006f;
        [Tooltip("Clearance between condyle and plateau, standing in for cartilage.")]
        public float cartilageGap = 0.003f;
        public float tibiaBlend = 0.010f;

        [Header("Shin crest (rounded triangular prism, apex forward)")]
        [Tooltip("Where the crest starts and ends, measured down the tibia from the pivot.")]
        public float crestStart = 0.100f;
        public float crestEnd = 0.330f;
        [Tooltip("How far forward of the shaft axis the core's front edge sits at the top of the crest.")]
        public float crestApex = 0.024f;
        [Tooltip("How far behind the shaft axis the core's back face sits at the top.")]
        public float crestBack = 0.004f;
        [Tooltip("Half the width of the core's back face at the top.")]
        public float crestHalfWidth = 0.014f;
        [Tooltip("Rounding of the crest's edges. Smaller reads sharper.")]
        public float crestEdgeRadius = 0.004f;
        [Tooltip("Size of the crest's bottom end relative to its top. Below about 0.7 it sinks into the shaft and fades out.")]
        [Range(0.2f, 1f)] public float crestTaper = 0.55f;
        public float crestBlend = 0.006f;

        [Header("Patella (a puck, flat face toward the condyle)")]
        [Tooltip("The rig rides the patella's centre this far outside the condyle surface plus the standoff, as KneeBonesV1 does.")]
        public float patellaRadius = 0.02175f;
        public float patellaStandoff = 0.0045f;
        public float patellaHalfThickness = 0.011f;
        public float patellaEdgeRadius = 0.007f;
        [Tooltip("Rest angle 0 and tracking 0.5 keep the kneecap opposite the bisector of the femur-tibia angle: " +
                 "it faces straight forward on a straight leg and turns half as far as the knee bends. " +
                 "Chosen by eye 2026-10-09 (was 20 and 0.8); not anatomical.")]
        public float patellaRestAngle = 0f;
        [Range(0f, 1.2f)] public float patellaTrackingFactor = 0.5f;

        [Header("Joint limits (degrees)")]
        public float flexionMin = -5f;
        public float flexionMax = 140f;

        /// <summary>How far distal of the pivot the plateau's centre sits: it rests on the condyle, not inside it.</summary>
        public float PlateauDrop => condyleRadius + cartilageGap + plateauRadius;
    }

    /// <summary>The knee bones as an analytic bone set. Body and piece ids are fixed here.</summary>
    public static class KneeBones
    {
        public const int Femur = 0, Tibia = 1, Patella = 2;
        public const int FemurShaft = 0, FemurCondyle = 1;
        public const int TibiaShaft = 0, TibiaPlateau = 1, TibiaCrest = 2;
        public const int PatellaPuck = 0;

        public static readonly string[] BodyNames = { "Femur", "Tibia", "Patella" };
        public static readonly string[][] PieceNames =
        {
            new[] { "shaft", "condyle" },
            new[] { "shaft", "plateau", "shin crest" },
            new[] { "puck" },
        };

        /// <param name="smooth">False builds the same pieces with plain unions, as a control for the smoothness test.</param>
        public static AnalyticBoneSet Build(KneeDimensions d, bool smooth = true)
        {
            float blend = smooth ? 1f : 0f;
            var b = new AnalyticBoneSetBuilder();

            // Femur. The shaft sits anterior of the flexion axis and stops short of the pivot;
            // the condyle is centred exactly on the axis, so its surface does not change as the knee bends.
            b.BeginBody();
            b.AddCapsule(new Vector3(d.shaftAnteriorOffset, 0f, 0f),
                         new Vector3(d.shaftAnteriorOffset, d.femurLength - d.shaftStopShort, 0f), d.femurRadius);
            b.AddRoundedCylinder(new Vector3(0f, d.femurLength, 0f), Vector3.forward,
                                 d.condyleRadius, d.condyleHalfWidth, d.condyleEdgeRadius, d.femurBlend * blend);

            // Tibia. Its frame's origin is the pivot, but its geometry starts below it.
            b.BeginBody();
            b.AddCapsule(new Vector3(0f, d.PlateauDrop, 0f), new Vector3(0f, d.tibiaLength, 0f), d.tibiaRadius);
            b.AddRoundedCylinder(new Vector3(0f, d.PlateauDrop, 0f), Vector3.forward,
                                 d.plateauRadius, d.plateauHalfWidth, d.plateauEdgeRadius, d.tibiaBlend * blend);
            b.AddRoundedPrism(CrestTriangle(d, d.crestStart, 1f), CrestTriangle(d, d.crestEnd, d.crestTaper),
                              d.crestEdgeRadius, d.crestBlend * blend);

            // Patella. Its frame's +X points away from the pivot. The puck is set back so its
            // flat face sits where the old sphere's back did: one standoff clear of the condyle.
            b.BeginBody();
            b.AddRoundedCylinder(new Vector3(d.patellaHalfThickness - d.patellaRadius, 0f, 0f), Vector3.right,
                                 d.patellaRadius, d.patellaHalfThickness, d.patellaEdgeRadius);

            return b.Build();
        }

        // Cross-section of the crest's core at one height: apex forward, flat face behind.
        // Scaling about the shaft axis keeps the top and bottom triangles the same shape, so the sides stay flat.
        static Vector3[] CrestTriangle(KneeDimensions d, float y, float scale) => new[]
        {
            new Vector3( d.crestApex * scale, y, 0f),
            new Vector3(-d.crestBack * scale, y,  d.crestHalfWidth * scale),
            new Vector3(-d.crestBack * scale, y, -d.crestHalfWidth * scale),
        };
    }

    /// <summary>
    /// The knee rig's kinematics as plain maths: the same pose KneeBonesV1 gives its three
    /// Transforms, for code that has no scene (headless tests, the edit-mode preview).
    /// In a running scene the pose comes from the rig's Transforms instead.
    /// </summary>
    public static class KneeRig
    {
        /// <summary>Clamps the angle to the joint limits, then writes all three bones' poses into the set.</summary>
        public static float Pose(AnalyticBoneSet set, KneeDimensions d, float flexionDegrees,
                                 Vector3 rootPosition, Quaternion rootRotation)
        {
            float flexion = Mathf.Clamp(flexionDegrees, d.flexionMin, d.flexionMax);

            // The femur's +Y points down the leg: its frame is the root's, turned over about X.
            Quaternion femurTurn = rootRotation * Quaternion.Euler(180f, 0f, 0f);
            Vector3    pivot     = rootPosition + femurTurn * new Vector3(0f, d.femurLength, 0f);

            set.position[KneeBones.Femur] = rootPosition;
            set.rotation[KneeBones.Femur] = femurTurn;

            // Positive rotation about +Z swings the shin backward: flexion.
            set.position[KneeBones.Tibia] = pivot;
            set.rotation[KneeBones.Tibia] = femurTurn * Quaternion.AngleAxis(flexion, Vector3.forward);

            // The patella glides round the condyle at a constant distance from the flexion axis.
            float      sweep = -d.patellaRestAngle + d.patellaTrackingFactor * flexion;
            Quaternion round = Quaternion.AngleAxis(sweep, Vector3.forward);
            float      ride  = d.condyleRadius + d.patellaStandoff + d.patellaRadius;
            set.position[KneeBones.Patella] = pivot + femurTurn * (round * Vector3.right * ride);
            set.rotation[KneeBones.Patella] = femurTurn * round;

            return flexion;
        }
    }
}
