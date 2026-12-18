using CharacterCreator.Physics;
using UnityEngine;

/// <summary>
/// Hands the knee rig's pose to the analytic bones.
///
/// The physics assembly cannot see KneeBonesV1, and should not: bones get their pose from
/// whatever rig drives them, as a position and a rotation per bone. This component sits
/// between the two. KneeBonesV1 stays the pose driver and is not modified; it is only
/// given the metre dimensions through its public fields, and its own primitive visuals
/// are switched off so the analytic bones are what is seen.
/// </summary>
[DefaultExecutionOrder(100)]   // after KneeBonesV1 has moved its Transforms this frame
public class KneePoseDriver : MonoBehaviour
{
    public KneeBonesV1 knee;
    public AnalyticBonesView view;

    [Header("Readout")]
    [Tooltip("Largest difference between the rig's Transforms and KneeRig.Pose (the formula the headless " +
             "tests use), in mm. Should stay at float-rounding size.")]
    public float rigMismatchMm;

    AnalyticBoneSet _check;

    void Awake()
    {
        if (knee == null) knee = GetComponent<KneeBonesV1>();
        if (view == null) view = GetComponent<AnalyticBonesView>();

        // Awake runs before KneeBonesV1.Start builds its rig, so it builds at metre scale.
        KneeDimensions d = view.dimensions;
        knee.femurLength = d.femurLength;
        knee.tibiaLength = d.tibiaLength;
        knee.femurRadius = d.femurRadius;
        knee.condyleRadius = d.condyleRadius;
        knee.condyleHalfWidth = d.condyleHalfWidth;
        knee.shaftAnteriorOffset = d.shaftAnteriorOffset;
        knee.shaftCondyleBlend = d.shaftStopShort;
        knee.tibiaRadius = d.tibiaRadius;
        knee.plateauRadius = d.plateauRadius;
        knee.plateauHalfWidth = d.plateauHalfWidth;
        knee.cartilageGap = d.cartilageGap;
        knee.patellaRadius = d.patellaRadius;
        knee.patellaStandoff = d.patellaStandoff;
        knee.patellaRestAngle = d.patellaRestAngle;
        knee.patellaTrackingFactor = d.patellaTrackingFactor;
        knee.flexionMin = d.flexionMin;
        knee.flexionMax = d.flexionMax;
        knee.showBones = false;

        _check = KneeBones.Build(d);
    }

    void LateUpdate()
    {
        if (knee.femur == null || knee.tibia == null || knee.patella == null) return;

        Transform[] bones = { knee.femur, knee.tibia, knee.patella };
        KneeRig.Pose(_check, view.dimensions, knee.flexion, knee.transform.position, knee.transform.rotation);

        float mismatch = 0f;
        for (int body = 0; body < bones.Length; body++)
        {
            view.SetPose(body, bones[body].position, bones[body].rotation);
            mismatch = Mathf.Max(mismatch, (bones[body].position - _check.position[body]).magnitude);
            // A rotation error shows as a displacement at the far end of the bone.
            Vector3 tip = Vector3.up * view.dimensions.femurLength;
            mismatch = Mathf.Max(mismatch, (bones[body].rotation * tip - _check.rotation[body] * tip).magnitude);
        }
        rigMismatchMm = mismatch * 1000f;
        view.flexion = knee.flexion;
    }
}
