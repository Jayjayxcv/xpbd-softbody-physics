using UnityEngine;

/// <summary>
/// V1 — the knee bone scaffold for the step 4 vertical slice.
///
/// Bones only. No particles, no PBD. This exists so step 4b has something to hang
/// discrete muscle bodies on, and so the "do the two bones interpenetrate as the
/// joint closes" half of the old joint failure can be answered before any tissue
/// exists to confuse it.
///
/// Implements the step 4a bone spec:
///   - Femur — capsule shaft + condyle cylinder whose axis IS the flexion axis
///   - Tibia — capsule shaft + a short wider capsule for the plateau
///   - Patella — kinematic helper, position a function of flexion angle
///   - Fibula — deliberately absent; it articulates below the knee and takes no
///     part in the knee joint. It belongs to the step 5 breadth pass.
///
/// Each bone is a UNION of analytic primitives rather than one capsule or one SDF.
/// That is the 2026-09-12 refinement of the bone-representation decision: a femur
/// is a long shaft AND an irregular articular end, so the original per-bone
/// capsule-or-SDF binary had no answer for it. <see cref="ClosestSurface"/> picks
/// the nearest primitive by SURFACE distance, since radii differ per primitive —
/// the same structure SoftbodyLimbV2.NearestBone already used.
///
/// Local axis convention, same for both bones:
///   +Y = distal (down the shaft, toward the next joint)
///   +Z = flexion axis (medial-lateral)
///   +X = anterior
/// A positive rotation about +Z carries +Y toward -X, i.e. the distal end swings
/// posteriorly. So POSITIVE ANGLE = FLEXION, which is what <see cref="flexion"/>
/// reports and what the limits below clamp.
/// </summary>
public class KneeBonesV1 : MonoBehaviour
{
    [Header("Segment Lengths")]
    public float femurLength = 1.20f;
    public float tibiaLength = 1.05f;

    [Header("Femur")]
    public float femurRadius = 0.075f;
    [Tooltip("Radius of the condyle cylinder. Its axis IS the flexion axis, so the " +
             "articular surface is invariant as the knee bends and tissue sliding on " +
             "it is never swept around. The femoral condyles approximate this closely " +
             "over the functional range — more closely than an elbow trochlea does, " +
             "which is a spool whose radius varies along its axis.")]
    public float condyleRadius = 0.11f;
    [Tooltip("Half-width of the condyle cylinder along the flexion axis. The real " +
             "medial and lateral condyles are two lobes with a groove between them; " +
             "one cylinder spanning both is the game-grade simplification.")]
    public float condyleHalfWidth = 0.075f;
    [Tooltip("How far ANTERIOR the femur shaft sits relative to the flexion axis. The " +
             "condyles bulge behind the shaft, and this is the only correct way to " +
             "express that: the condyle cylinder must stay centred exactly on the " +
             "flexion axis. Offsetting the CONDYLE posteriorly instead destroys the " +
             "one property the cylinder was chosen for — a surface invariant under " +
             "flexion — because the plateau then orbits the pivot at constant radius " +
             "while the condyle surface does not. Measured: a 0.035 condyle offset " +
             "drove the plateau 0.027 into the condyle at 90 degrees, worst mid-range " +
             "and vanishing at both ends, which is the signature of exactly that error.")]
    public float shaftAnteriorOffset = 0.035f;
    [Tooltip("How far PROXIMAL of the pivot the femur shaft capsule stops, letting the " +
             "condyle cylinder take over the distal end. A real shaft flares into the " +
             "condyles rather than running past them and poking out below — without " +
             "this the shaft's distal end cap sits inside the tibial plateau at every " +
             "flexion angle, which is a rig artifact, not a collision.")]
    public float shaftCondyleBlend = 0.055f;

    [Header("Tibia")]
    public float tibiaRadius = 0.055f;
    [Tooltip("Radius of the plateau capsule. The tibial plateau makes the upper shin " +
             "broader than the shaft — the squared look below the kneecap on thin " +
             "characters.")]
    public float plateauRadius = 0.085f;
    [Tooltip("Half-width of the plateau capsule along the flexion axis.")]
    public float plateauHalfWidth = 0.055f;
    [Tooltip("Clearance between the condyle surface and the plateau surface, standing " +
             "in for articular cartilage and joint space. The tibia ROTATES about the " +
             "pivot but its GEOMETRY starts one condyle-radius plus this below it — the " +
             "plateau rests ON the condyles rather than being centred inside them. " +
             "Getting this wrong makes every gap measurement read as permanent " +
             "interpenetration regardless of flexion angle.")]
    public float cartilageGap = 0.008f;

    /// <summary>
    /// How far distal of the pivot the tibia's geometry begins. The pivot sits at the
    /// centre of the condyle cylinder, so the plateau has to drop clear of its surface.
    /// </summary>
    public float PlateauDrop => condyleRadius + cartilageGap + plateauRadius;

    [Header("Patella")]
    [Tooltip("The patella is NOT decorative. Quadriceps insert on it, not on the " +
             "tibia, and its mechanical job is holding that attachment line standing " +
             "off from the condyles. Without it the extensor tether runs across the " +
             "front of the joint and passes through the space the condyles occupy as " +
             "the knee flexes, dragging muscle into the joint.")]
    public bool  showPatella = true;
    public float patellaRadius = 0.058f;
    [Tooltip("Gap between the condyle surface and the patella centre, standing in for " +
             "articular cartilage plus the retropatellar surface.")]
    public float patellaStandoff = 0.012f;
    [Tooltip("Degrees PROXIMAL of straight-anterior that the patella sits at full " +
             "extension. At 0 it would sit dead in front of the pivot; in life it " +
             "rides slightly above the groove when the knee is straight.")]
    public float patellaRestAngle = 20f;
    [Tooltip("Fraction of knee flexion the patella tracks through as it glides down " +
             "the trochlear groove. This is the 'helper / half-rotation bone' pattern " +
             "— candidate #6 of the seven joint options. APPROXIMATE: tune by eye " +
             "against the condyle, do not treat as a measured constant.")]
    [Range(0f, 1.2f)] public float patellaTrackingFactor = 0.8f;

    [Header("Joint Limits (mandatory, not optional)")]
    [Tooltip("Joint limits are settled regardless of how 4d models the joint: even " +
             "perfect articular geometry interpenetrates if a kinematic rig drives it " +
             "past anatomical range, and the rig is the only place that can be " +
             "enforced. Negative = hyperextension.")]
    public float flexionMin = -5f;
    public float flexionMax = 140f;

    [Header("Drive (stand-in for an Animator)")]
    public bool  animateJoint = true;
    [Tooltip("Sweeps the full permitted range rather than oscillating about zero, so " +
             "every test exercises both ends of the ROM.")]
    public float sweepSpeed = 0.25f;
    [Tooltip("Used when animateJoint is off, so a specific angle can be held and " +
             "measured. Still clamped by the limits.")]
    public float manualFlexion = 0f;

    [Header("Visualisation")]
    public bool showBones = true;

    [Header("Diagnostics (read-only)")]
    [Tooltip("Current knee flexion in degrees. Positive = flexed.")]
    public float flexion;
    [Tooltip("True when the drive asked for an angle outside the limits and was " +
             "clamped. Should read true at the ends of a full sweep — that is the " +
             "limit doing its job, not a fault.")]
    public bool  limitClamped;
    [Tooltip("Surface separation between the femur SHAFT and the tibia SHAFT. This is " +
             "the real bone-interpenetration question — the failure that killed the " +
             "sleeve prototypes past ~110 degrees, where the two shafts close on each " +
             "other. Must stay positive through the whole sweep.")]
    public float shaftGap;
    [Tooltip("Surface separation at the articulation itself (condyle vs plateau). This " +
             "one is SUPPOSED to be small and near-constant — it is the joint space. " +
             "It is NOT a collision measure, and conflating it with shaftGap is what " +
             "made the first version of this diagnostic read a constant -0.16 at every " +
             "flexion angle.")]
    public float articularGap;
    [Tooltip("Worst (most negative) shaftGap seen since play started, and the flexion " +
             "angle it happened at.")]
    public float worstShaftGap = float.PositiveInfinity;
    public float worstShaftGapAtFlexion;

    public Transform femur;
    public Transform tibia;
    public Transform patella;

    Transform _visRoot;
    float     _sweepTime;

    // ── Primitives ───────────────────────────────────────────────────────────

    /// <summary>A capsule as a segment plus a radius. A sphere is a==b.</summary>
    public struct Capsule
    {
        public Vector3 a, b;
        public float   radius;
        public Transform owner;
    }

    /// <summary>
    /// Every primitive in the union, in world space. This is what 4b will query
    /// when it needs to know where bone is.
    /// </summary>
    public Capsule[] Primitives()
    {
        return new[]
        {
            FemurShaft, CondyleCylinder,
            TibiaShaft, TibialPlateau,
            PatellaProxy,
        };
    }

    // Stops short of the pivot; the condyle cylinder covers the distal end. Sits
    // anterior of the flexion axis, which is how the condyles come to bulge behind it.
    public Capsule FemurShaft => new Capsule
    {
        a = femur.TransformPoint(new Vector3(shaftAnteriorOffset, 0f, 0f)),
        b = femur.TransformPoint(new Vector3(shaftAnteriorOffset, femurLength - shaftCondyleBlend, 0f)),
        radius = femurRadius,
        owner = femur,
    };

    // Centred on the knee pivot, axis along the flexion axis, offset posteriorly.
    // Belongs to the femur, as the condyles do — the tibia turns around them.
    public Capsule CondyleCylinder => new Capsule
    {
        a = femur.TransformPoint(new Vector3(0f, femurLength, -condyleHalfWidth)),
        b = femur.TransformPoint(new Vector3(0f, femurLength,  condyleHalfWidth)),
        radius = condyleRadius,
        owner = femur,
    };

    // Begins below the plateau, not at the pivot.
    public Capsule TibiaShaft => new Capsule
    {
        a = tibia.TransformPoint(new Vector3(0f, PlateauDrop, 0f)),
        b = tibia.TransformPoint(new Vector3(0f, tibiaLength, 0f)),
        radius = tibiaRadius,
        owner = tibia,
    };

    // Short and wide, lying across the flexion axis at the top of the shin, resting
    // on the condyle surface rather than centred on the pivot.
    public Capsule TibialPlateau => new Capsule
    {
        a = tibia.TransformPoint(new Vector3(0f, PlateauDrop, -plateauHalfWidth)),
        b = tibia.TransformPoint(new Vector3(0f, PlateauDrop,  plateauHalfWidth)),
        radius = plateauRadius,
        owner = tibia,
    };

    public Capsule PatellaProxy => new Capsule
    {
        a = patella.position,
        b = patella.position,
        radius = patellaRadius,
        owner = patella,
    };

    /// <summary>
    /// Where the patellar ligament meets the tibia. Not a primitive — an attachment
    /// landmark step 4b needs, exposed here so the muscle code does not have to
    /// re-derive tibial geometry.
    /// </summary>
    public Vector3 TibialTuberosity =>
        tibia.TransformPoint(new Vector3(tibiaRadius * 0.9f, tibiaLength * 0.12f, 0f));

    /// <summary>The knee pivot, in world space.</summary>
    public Vector3 KneePivot => femur.TransformPoint(new Vector3(0f, femurLength, 0f));

    /// <summary>The flexion axis, in world space.</summary>
    public Vector3 FlexionAxis => femur.TransformDirection(Vector3.forward);

    // ── Nearest-surface query ────────────────────────────────────────────────

    /// <summary>
    /// Nearest point on the union of bone primitives. Compares SURFACE distance
    /// rather than centre distance, because the primitives have different radii —
    /// a fat condyle cylinder can be nearer in surface terms than a thin shaft
    /// whose axis is closer.
    /// </summary>
    /// <param name="signedDist">
    /// Distance from the surface. Negative means the point is inside bone.
    /// </param>
    public void ClosestSurface(Vector3 p, out Vector3 surfacePoint, out Vector3 normal,
                               out float signedDist, out Transform owner)
    {
        surfacePoint = p;
        normal       = Vector3.up;
        signedDist   = float.PositiveInfinity;
        owner        = null;

        foreach (Capsule c in Primitives())
        {
            Vector3 q    = ClosestOnSegment(p, c.a, c.b);
            float   d    = (p - q).magnitude;
            float   surf = d - c.radius;

            if (surf >= signedDist) continue;

            signedDist   = surf;
            owner        = c.owner;
            normal       = d > 1e-6f ? (p - q) / d : Vector3.up;
            surfacePoint = q + normal * c.radius;
        }
    }

    static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denom = Vector3.Dot(ab, ab);
        if (denom < 1e-10f) return a;
        return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom);
    }

    // Closest points between two segments (Ericson, Real-Time Collision Detection).
    // Degenerate segments (a sphere's a==b) fall out of the clamps correctly.
    static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;

        if (a <= 1e-10f && e <= 1e-10f) return r.magnitude;

        if (a <= 1e-10f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-10f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom != 0f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)      { t = 0f; s = Mathf.Clamp01(-c / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            }
        }

        return ((p1 + d1 * s) - (p2 + d2 * t)).magnitude;
    }

    // ── Lifecycle ────────────────────────────────────────────────────────────

    void Start()
    {
        EnsureBones();
        BuildVisuals();
        Apply(animateJoint ? flexionMin : manualFlexion);
    }

    void Update()
    {
        float target = manualFlexion;

        if (animateJoint)
        {
            _sweepTime += Time.deltaTime;
            // Sweep the whole permitted range rather than oscillating about zero,
            // so both ends of the ROM get exercised every cycle.
            float u = (Mathf.Sin(_sweepTime * sweepSpeed * 2f * Mathf.PI) + 1f) * 0.5f;
            target = Mathf.Lerp(flexionMin, flexionMax, u);
        }

        Apply(target);
        MeasureGaps();

        if (_visRoot != null && _visRoot.gameObject.activeSelf != showBones)
            _visRoot.gameObject.SetActive(showBones);
    }

    /// <summary>
    /// Drives the rig to a flexion angle, clamped by the joint limits, then places
    /// the patella. Everything downstream reads <see cref="flexion"/>, not the
    /// requested angle, so a clamped request cannot leak past the limit.
    /// </summary>
    void Apply(float requested)
    {
        float clamped = Mathf.Clamp(requested, flexionMin, flexionMax);
        limitClamped = !Mathf.Approximately(clamped, requested);
        flexion = clamped;

        tibia.localRotation = Quaternion.AngleAxis(flexion, Vector3.forward);
        PlacePatella();
    }

    /// <summary>
    /// The patella glides down the trochlear groove as the knee flexes, so its
    /// position is a deterministic function of flexion angle — no physics needed.
    /// It stays a child of the FEMUR because it rides on the femoral groove, even
    /// though the patellar ligament ties it to the tibia below.
    /// </summary>
    void PlacePatella()
    {
        if (patella == null) return;

        // Angle measured from straight-anterior, positive = sweeping distally.
        float sweep = -patellaRestAngle + patellaTrackingFactor * flexion;

        // Start anterior, rotate about the flexion axis. Ride at the condyle
        // surface plus a standoff, so the patella sits ON the groove rather than
        // in it or floating off it.
        float   ride = condyleRadius + patellaStandoff + patellaRadius;
        Vector3 dir  = Quaternion.AngleAxis(sweep, Vector3.forward) * Vector3.right;
        Vector3 hub  = new Vector3(0f, femurLength, 0f);

        patella.localPosition = hub + dir * ride;
        patella.localRotation = Quaternion.AngleAxis(sweep, Vector3.forward);
    }

    /// <summary>
    /// Two separate measurements, because they mean opposite things.
    ///
    /// <c>shaftGap</c> is the bone-interpenetration question from the old joint
    /// failure, asked with no tissue present to confuse the answer: as the knee
    /// closes, do the two shafts drive into each other? Must stay positive.
    ///
    /// <c>articularGap</c> is the joint space at the condyle-plateau contact. It is
    /// near-constant by construction and is NOT a collision measure. Rolling both
    /// into one min-over-all-pairs number is what made the first version of this
    /// read a flat -0.16 at every flexion angle — the articulation dominated the
    /// minimum and hid the quantity actually of interest.
    ///
    /// The patella is excluded from both; it rides on the femur by construction.
    /// </summary>
    void MeasureGaps()
    {
        Capsule fs = FemurShaft, ts = TibiaShaft;
        shaftGap = SegmentDistance(fs.a, fs.b, ts.a, ts.b) - fs.radius - ts.radius;

        Capsule cc = CondyleCylinder, tp = TibialPlateau;
        articularGap = SegmentDistance(cc.a, cc.b, tp.a, tp.b) - cc.radius - tp.radius;

        if (shaftGap < worstShaftGap)
        {
            worstShaftGap = shaftGap;
            worstShaftGapAtFlexion = flexion;
        }
    }

    // ── Rig construction ─────────────────────────────────────────────────────

    void EnsureBones()
    {
        if (femur == null)
        {
            var f = new GameObject("Femur").transform;
            f.SetParent(transform, false);
            f.localPosition = Vector3.zero;
            // Flip local +Y to point DOWN, so "distal" runs toward the floor and the
            // leg reads as a leg. Local +Z stays the flexion axis.
            f.localRotation = Quaternion.Euler(180f, 0f, 0f);
            femur = f;
        }
        if (tibia == null)
        {
            var t = new GameObject("Tibia").transform;
            t.SetParent(femur, false);
            t.localPosition = new Vector3(0f, femurLength, 0f);
            t.localRotation = Quaternion.identity;
            tibia = t;
        }
        if (patella == null)
        {
            var p = new GameObject("Patella").transform;
            p.SetParent(femur, false);
            patella = p;
        }
    }

    void BuildVisuals()
    {
        var root = new GameObject("BoneVisuals").transform;
        root.SetParent(transform, false);
        _visRoot = root;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var boneMat    = new Material(lit) { color = new Color(0.92f, 0.88f, 0.78f) };
        var condyleMat = new Material(lit) { color = new Color(0.80f, 0.55f, 0.50f) };
        var patellaMat = new Material(lit) { color = new Color(0.62f, 0.74f, 0.86f) };

        // Shafts. Unity's cylinder primitive is Y-aligned and 2 units tall, hence
        // the half-length scale; spheres cap the ends so the visual matches the
        // capsule the query actually uses.
        float femShaft = femurLength - shaftCondyleBlend;
        AddPrim(PrimitiveType.Cylinder, femur, new Vector3(shaftAnteriorOffset, femShaft * 0.5f, 0f),
                new Vector3(femurRadius * 2f, femShaft * 0.5f, femurRadius * 2f), boneMat);
        AddPrim(PrimitiveType.Sphere, femur, new Vector3(shaftAnteriorOffset, 0f, 0f),
                Vector3.one * femurRadius * 2f, boneMat);

        float tibTop = PlateauDrop, tibShaft = tibiaLength - tibTop;
        AddPrim(PrimitiveType.Cylinder, tibia, new Vector3(0f, tibTop + tibShaft * 0.5f, 0f),
                new Vector3(tibiaRadius * 2f, tibShaft * 0.5f, tibiaRadius * 2f), boneMat);
        AddPrim(PrimitiveType.Sphere, tibia, new Vector3(0f, tibiaLength, 0f),
                Vector3.one * tibiaRadius * 2f, boneMat);

        // Condyle cylinder — rotated onto the flexion axis.
        var c = AddPrim(PrimitiveType.Cylinder, femur,
                        new Vector3(0f, femurLength, 0f),
                        new Vector3(condyleRadius * 2f, condyleHalfWidth, condyleRadius * 2f),
                        condyleMat);
        c.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        // Tibial plateau — also across the flexion axis, resting on the condyles.
        var pl = AddPrim(PrimitiveType.Cylinder, tibia, new Vector3(0f, PlateauDrop, 0f),
                         new Vector3(plateauRadius * 2f, plateauHalfWidth, plateauRadius * 2f),
                         boneMat);
        pl.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        if (showPatella)
            AddPrim(PrimitiveType.Sphere, patella, Vector3.zero,
                    new Vector3(patellaRadius * 2f, patellaRadius * 2.4f, patellaRadius * 1.2f),
                    patellaMat);
    }

    GameObject AddPrim(PrimitiveType type, Transform parent, Vector3 localPos,
                       Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = $"{type}_{parent.name}";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale    = localScale;
        go.GetComponent<MeshRenderer>().material = mat;
        return go;
    }

    // ── Gizmos ───────────────────────────────────────────────────────────────

    void OnDrawGizmosSelected()
    {
        if (femur == null || tibia == null) return;

        foreach (Capsule c in Primitives())
        {
            if (c.owner == null) continue;
            Gizmos.color = c.owner == femur ? Color.red
                         : c.owner == tibia ? Color.magenta
                         : Color.cyan;
            Gizmos.DrawLine(c.a, c.b);
            Gizmos.DrawWireSphere(c.a, c.radius);
            Gizmos.DrawWireSphere(c.b, c.radius);
        }

        // Flexion axis and the tuberosity landmark 4b will attach to.
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(KneePivot - FlexionAxis * 0.25f, KneePivot + FlexionAxis * 0.25f);
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(TibialTuberosity, 0.02f);
    }
}
