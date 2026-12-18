using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V2 — two-bone limb with rigid capsule bones and sliding tissue attachment.
///
/// Differs from V1 in the thing that matters: there are no bone particles. Bone is
/// rigid proxy geometry (a capsule per bone, driven by its Transform), and tissue
/// slides over its surface. V1's innermost particle layers were kinematic anchors,
/// and those anchors interpenetrating each other past ~110 degrees of bend was the
/// failure this is meant to remove rather than patch.
///
/// Three attachment behaviours, matching the decided design:
///   - Innermost tissue layer: BILATERAL slide. Held at a fixed offset from the bone
///     surface along the normal, free tangentially. It stays on the bone but can
///     travel along it.
///   - Outer tissue layers: UNILATERAL. Pushed out only when inside the bone; free
///     otherwise, held by the tissue's own internal constraints.
///   - Tethered rings (muscle origin and insertion): pulled toward a fixed offset in
///     the owning bone's local space. This is V1's soft anchor, reused.
///
/// Tethers are not optional. Sliding constrains only the normal direction, so with
/// nothing pinning the tissue longitudinally it would drift along the bone under
/// gravity until it fell off the end.
/// </summary>
public class SoftbodyLimbV2 : MonoBehaviour
{
    [Header("Limb Shape")]
    public int   ringCount  = 9;
    public int   sideCount  = 10;
    public int   layerCount = 3;
    public float radius     = 0.35f;   // outer tissue radius
    public float length     = 3f;
    public int   jointRing  = 4;

    [Header("Bone Proxies")]
    public float boneRadius   = 0.10f;
    public float attachOffset = 0.03f;  // innermost layer's rest gap from the bone surface
    [Tooltip("Radius of the joint cylinder — a trochlea. Its axis IS the rotation axis, " +
             "so the surface is invariant as the joint bends and tissue sliding on it is " +
             "never swept around. Same diameter as the shafts by default.")]
    public float jointRadius = 0.10f;
    [Tooltip("Half-length of the joint cylinder along the rotation axis. Only sliding " +
             "particles query the bones, so extending it well past the limb costs nothing " +
             "and denies tissue any route around its ends.")]
    public float jointHalfLength = 0.6f;
    public Transform boneA;
    public Transform boneB;

    [Header("Compartments")]
    [Tooltip("Split the tissue into separate flexor and extensor compartments, divided " +
             "along the plane perpendicular to the bend. A continuous ring spanning a " +
             "bending joint is stretched on its outer arc and compressed on its inner " +
             "one, and the circumferential constraints transmit that differential strain " +
             "as tangential flow — which is what drives tissue around the bone. Real " +
             "limbs are divided into compartments by intermuscular septa for the same " +
             "reason. The skin mesh stays continuous across the seam, as it is in life.")]
    public bool splitCompartments = true;

    [Tooltip("Anchoring the seam's deep edge to bone. Tried and set aside — it holds the " +
             "seam in place but is not the structure being modelled. Left at 0; kept only " +
             "so the comparison can be re-run.")]
    [Range(0f, 1f)] public float septumStiffness = 0f;

    [Header("Visualisation")]
    public bool showBones  = true;
    public bool showTissue = true;

    [Header("Joint Animation")]
    public bool    animateJoint  = true;
    public float   bendAmplitude = 90f;
    public float   bendSpeed     = 0.4f;
    public Vector3 bendAxis      = Vector3.forward;

    [Header("Physics")]
    public float mass         = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 12;
    [Range(0f, 1f)] public float distanceStiffness = 0.307f;
    [Range(0f, 1f)] public float volumeStiffness   = 0.778f;
    [Range(0f, 1f)] public float slideStiffness    = 0.9f;
    [Range(0f, 1f)] public float tetherStiffness   = 0.95f;

    [Header("Diagnostics (read-only)")]
    public int   invertedTets;
    public float maxVolumeError;
    public float maxBonePenetration;   // how far the worst particle sits inside a bone
    public float maxSlideDistance;     // how far attached tissue has travelled along the bone
    public float meanSlideDistance;

    [Header("Pop Diagnosis (read-only)")]
    public int   boneSwitches;      // attached particles whose nearest bone changed this step
    public float maxStepJump;       // largest single-step move by an attached particle
    public int   worstJumpRing = -1;
    public int   inOverlapZone;     // particles inside BOTH capsules at once
    public int   pastCapEnd;        // particles whose nearest point is a capsule END (the shared pivot sphere)

    [Header("Diagnostics")]
    public bool  logDiagnostics = false;
    public float logInterval    = 1f;

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3   position;
        public Vector3   prevPosition;
        public Vector3   predicted;
        public float     invMass;

        public bool      isAttached;      // innermost layer → bilateral slide
        public bool      isTethered;      // origin/insertion ring
        public bool      isSeptum;        // deep edge of a compartment boundary
        public Transform tetherBone;
        public Vector3   tetherLocalOffset;

        public Vector3   slideOriginLocal; // initial contact point in bone-local space
        public Transform slideOriginBone;

        public Transform lastNearestBone;  // for detecting assignment switches

        public int       vertexIndex = -1;
    }

    struct DistConstraint { public int a, b; public float restLength; }
    struct VolConstraint  { public int p0, p1, p2, p3; public float restVolume; }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;
    List<int>        _attached = new List<int>();
    List<int>        _tethered = new List<int>();
    List<int>        _septum   = new List<int>();

    Mesh      _mesh;
    Vector3[] _vertBuf;
    int[]     _surfaceParticleIndices;
    int       _proxCapVertIdx;
    int       _distCapVertIdx;

    float _bendTime;
    float _lastLog;

    // ── Indexing ─────────────────────────────────────────────────────────────

    int GridIdx(int ring, int layer, int side) =>
        ring * (layerCount * sideCount) + layer * sideCount + side;

    float JointDistance =>
        ringCount > 1 ? length * (jointRing + 0.5f) / (ringCount - 1) : 0f;

    // Assumes the bend happens about local Z, so the compartments divide on the sign of
    // local X — the split plane runs perpendicular to the plane the joint bends in.
    int Compartment(int side)
    {
        float angle = (float)side / sideCount * 2f * Mathf.PI;
        return Mathf.Cos(angle) >= 0f ? 0 : 1;
    }

    bool IsSeamSide(int side)
    {
        if (!splitCompartments) return false;
        int prev = (side - 1 + sideCount) % sideCount;
        int next = (side + 1) % sideCount;
        return Compartment(side) != Compartment(next) || Compartment(side) != Compartment(prev);
    }

    // ── Capsules ─────────────────────────────────────────────────────────────

    struct Capsule { public Vector3 a, b; }

    Capsule CapsuleFor(Transform bone, float segLength) => new Capsule
    {
        a = bone.TransformPoint(Vector3.zero),
        b = bone.TransformPoint(new Vector3(0f, segLength, 0f)),
    };

    // Axis runs along boneA's local Z, which is the axis the joint rotates about.
    Capsule JointCylinder => new Capsule
    {
        a = boneA.TransformPoint(new Vector3(0f, JointDistance, -jointHalfLength)),
        b = boneA.TransformPoint(new Vector3(0f, JointDistance,  jointHalfLength)),
    };

    static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denom = Vector3.Dot(ab, ab);
        if (denom < 1e-10f) return a;
        return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom);
    }

    // Nearest of three primitives: the two bone capsules and the articular head at the
    // joint. Re-picked every step, which is what makes this sliding rather than binding.
    // `effRadius` differs per primitive, so callers must use it rather than boneRadius.
    void NearestBone(Vector3 p, out Vector3 surfacePoint, out Vector3 normal,
                     out float dist, out Transform bone, out float effRadius)
    {
        Capsule ca = CapsuleFor(boneA, JointDistance);
        Capsule cb = CapsuleFor(boneB, length - JointDistance);

        Vector3 qa = ClosestOnSegment(p, ca.a, ca.b);
        Vector3 qb = ClosestOnSegment(p, cb.a, cb.b);
        float   da = (p - qa).magnitude;
        float   db = (p - qb).magnitude;

        // Joint cylinder, axis along the rotation axis and centred on the pivot. Belongs
        // to boneA, as a trochlea belongs to the proximal bone and the distal one turns
        // around it. Long enough that there is no route around its ends.
        Capsule cj = JointCylinder;
        Vector3 qj = ClosestOnSegment(p, cj.a, cj.b);
        float   dj = (p - qj).magnitude;

        Vector3 q;
        // Compare surface distances, since radii may differ per primitive.
        float sa = da - boneRadius, sb = db - boneRadius, sj = dj - jointRadius;

        if (sj <= sa && sj <= sb) { q = qj; dist = dj; bone = boneA; effRadius = jointRadius; }
        else if (sa <= sb)        { q = qa; dist = da; bone = boneA; effRadius = boneRadius; }
        else                      { q = qb; dist = db; bone = boneB; effRadius = boneRadius; }

        surfacePoint = q;
        normal = dist > 1e-6f ? (p - q) / dist : Vector3.up;
    }

    // ── Unity callbacks ──────────────────────────────────────────────────────

    void Start()
    {
        jointRing  = Mathf.Clamp(jointRing, 0, ringCount - 2);
        layerCount = Mathf.Max(2, layerCount);

        EnsureBones();
        BuildParticles();
        BuildConstraints();
        BuildSurfaceMesh();
        BuildBoneVisuals();

        Debug.Log($"[LimbV2] particles={_p.Length}  attached={_attached.Count}  " +
                  $"tethered={_tethered.Count}  dist={_dist.Length}  vol={_vol.Length}");
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        AnimateJoint(dt);
        PredictPositions(dt);

        for (int iter = 0; iter < solverIterations; iter++)
        {
            ProjectDistanceConstraints();
            ProjectVolumeConstraints();
            ProjectBoneConstraints();
            ProjectTetherConstraints();
        }

        CommitPositions();
        ComputeDiagnostics();
        UpdateMesh();
    }

    // ── Rig ──────────────────────────────────────────────────────────────────

    void AnimateJoint(float dt)
    {
        if (!animateJoint || boneB == null) return;
        _bendTime += dt;
        float angle = bendAmplitude * Mathf.Sin(_bendTime * bendSpeed * 2f * Mathf.PI);
        boneB.localRotation = Quaternion.AngleAxis(angle, bendAxis.normalized);
    }

    // ── PBD steps ────────────────────────────────────────────────────────────

    void PredictPositions(float dt)
    {
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            Vector3 vel = (p.position - p.prevPosition) / dt;
            vel.y      += gravity * dt;
            vel        *= velocityDamp;
            p.predicted = p.position + vel * dt;
        }
    }

    void ProjectDistanceConstraints()
    {
        for (int i = 0; i < _dist.Length; i++)
        {
            Particle a = _p[_dist[i].a];
            Particle b = _p[_dist[i].b];

            Vector3 d   = a.predicted - b.predicted;
            float   len = d.magnitude;
            if (len < 1e-7f) continue;

            float wSum = a.invMass + b.invMass;
            if (wSum < 1e-7f) continue;

            Vector3 corr = distanceStiffness * (len - _dist[i].restLength) / wSum * (d / len);
            a.predicted -= a.invMass * corr;
            b.predicted += b.invMass * corr;
        }
    }

    void ProjectVolumeConstraints()
    {
        for (int i = 0; i < _vol.Length; i++)
        {
            Particle p0 = _p[_vol[i].p0];
            Particle p1 = _p[_vol[i].p1];
            Particle p2 = _p[_vol[i].p2];
            Particle p3 = _p[_vol[i].p3];

            Vector3 q1 = p1.predicted - p0.predicted;
            Vector3 q2 = p2.predicted - p0.predicted;
            Vector3 q3 = p3.predicted - p0.predicted;

            float V = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
            float C = V - _vol[i].restVolume;
            if (Mathf.Abs(C) < 1e-10f) continue;

            Vector3 g1 = Vector3.Cross(q2, q3) / 6f;
            Vector3 g2 = Vector3.Cross(q3, q1) / 6f;
            Vector3 g3 = Vector3.Cross(q1, q2) / 6f;
            Vector3 g0 = -(g1 + g2 + g3);

            float denom = p0.invMass * g0.sqrMagnitude + p1.invMass * g1.sqrMagnitude
                        + p2.invMass * g2.sqrMagnitude + p3.invMass * g3.sqrMagnitude;
            if (denom < 1e-10f) continue;

            float lam = -volumeStiffness * C / denom;
            p0.predicted += p0.invMass * lam * g0;
            p1.predicted += p1.invMass * lam * g1;
            p2.predicted += p2.invMass * lam * g2;
            p3.predicted += p3.invMass * lam * g3;
        }
    }

    // Normal direction only. Tangential motion is left completely free — that is
    // what makes this a sliding attachment rather than a binding one.
    void ProjectBoneConstraints()
    {
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;

            NearestBone(p.predicted, out _, out Vector3 n, out float dist, out _, out float r);

            if (p.isAttached)
            {
                float C = dist - (r + attachOffset);
                p.predicted -= slideStiffness * C * n;
            }
            else
            {
                float C = dist - r;
                if (C < 0f) p.predicted -= C * n;   // push out of the bone only
            }
        }
    }

    void ProjectTetherConstraints()
    {
        foreach (int i in _tethered)
        {
            Particle p = _p[i];
            Vector3 target = p.tetherBone.TransformPoint(p.tetherLocalOffset);
            p.predicted += tetherStiffness * (target - p.predicted);
        }

        if (septumStiffness <= 0f) return;
        foreach (int i in _septum)
        {
            Particle p = _p[i];
            Vector3 target = p.tetherBone.TransformPoint(p.tetherLocalOffset);
            p.predicted += septumStiffness * (target - p.predicted);
        }
    }

    void CommitPositions()
    {
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            p.prevPosition = p.position;
            p.position     = p.predicted;
        }
    }

    // ── Diagnostics ──────────────────────────────────────────────────────────

    void ComputeDiagnostics()
    {
        int   inverted = 0;
        float volErr   = 0f;

        for (int i = 0; i < _vol.Length; i++)
        {
            Vector3 q1 = _p[_vol[i].p1].position - _p[_vol[i].p0].position;
            Vector3 q2 = _p[_vol[i].p2].position - _p[_vol[i].p0].position;
            Vector3 q3 = _p[_vol[i].p3].position - _p[_vol[i].p0].position;

            float V    = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
            float rest = _vol[i].restVolume;
            if (V * rest <= 0f) inverted++;
            volErr = Mathf.Max(volErr, Mathf.Abs((V - rest) / rest));
        }

        float pen = 0f;
        foreach (var p in _p)
        {
            NearestBone(p.position, out _, out _, out float dist, out _, out float r);
            pen = Mathf.Max(pen, r - dist);
        }

        // How far attached tissue has travelled across the bone surface since rest.
        // Near zero means it is bound, not sliding.
        float maxSlide = 0f, sumSlide = 0f;
        foreach (int i in _attached)
        {
            Particle p = _p[i];
            NearestBone(p.position, out Vector3 q, out _, out _, out _, out _);
            Vector3 nowLocal = p.slideOriginBone.InverseTransformPoint(q);
            float   s = (nowLocal - p.slideOriginLocal).magnitude;
            maxSlide = Mathf.Max(maxSlide, s);
            sumSlide += s;
        }

        invertedTets       = inverted;
        maxVolumeError     = volErr;
        maxBonePenetration = pen;
        maxSlideDistance   = maxSlide;
        meanSlideDistance  = _attached.Count > 0 ? sumSlide / _attached.Count : 0f;

        // Pop diagnosis: which of the candidate mechanisms is actually firing.
        int switches = 0, overlap = 0, atCap = 0, worstRing = -1;
        float maxJump = 0f;
        int LS = layerCount * sideCount;

        Capsule ca = CapsuleFor(boneA, JointDistance);
        Capsule cb = CapsuleFor(boneB, length - JointDistance);

        foreach (int i in _attached)
        {
            Particle p = _p[i];

            NearestBone(p.position, out _, out _, out _, out Transform bone, out _);
            if (p.lastNearestBone != null && p.lastNearestBone != bone) switches++;
            p.lastNearestBone = bone;

            float jump = (p.position - p.prevPosition).magnitude;
            if (jump > maxJump) { maxJump = jump; worstRing = i / LS; }

            Vector3 qa = ClosestOnSegment(p.position, ca.a, ca.b);
            Vector3 qb = ClosestOnSegment(p.position, cb.a, cb.b);
            if ((p.position - qa).magnitude < boneRadius &&
                (p.position - qb).magnitude < boneRadius) overlap++;

            // Nearest point sitting exactly on an endpoint means the particle is on a
            // hemispherical cap — at the joint that is the surface shared by both bones.
            if ((qa - ca.b).sqrMagnitude < 1e-8f || (qb - cb.a).sqrMagnitude < 1e-8f) atCap++;
        }

        boneSwitches  = switches;
        maxStepJump   = maxJump;
        worstJumpRing = worstRing;
        inOverlapZone = overlap;
        pastCapEnd    = atCap;

        if (logDiagnostics && Time.time - _lastLog >= logInterval)
        {
            _lastLog = Time.time;
            Debug.Log($"[LimbV2] inverted={inverted} volErr={volErr:F3} " +
                      $"pen={pen:F4} slideMax={maxSlide:F4} slideMean={meanSlideDistance:F4}");
        }
    }

    // ── Mesh ─────────────────────────────────────────────────────────────────

    void UpdateMesh()
    {
        for (int i = 0; i < _surfaceParticleIndices.Length - 2; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[_surfaceParticleIndices[i]].position);

        _vertBuf[_proxCapVertIdx] = transform.InverseTransformPoint(RingCentroid(0));
        _vertBuf[_distCapVertIdx] = transform.InverseTransformPoint(RingCentroid(ringCount - 1));

        _mesh.vertices = _vertBuf;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    Vector3 RingCentroid(int ring)
    {
        Vector3 c = Vector3.zero;
        for (int side = 0; side < sideCount; side++)
            c += _p[GridIdx(ring, layerCount - 1, side)].position;
        return c / sideCount;
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    void EnsureBones()
    {
        if (boneA == null)
        {
            var a = new GameObject("BoneA").transform;
            a.SetParent(transform, false);
            a.localPosition = Vector3.zero;
            a.localRotation = Quaternion.Euler(0f, 0f, -90f);
            boneA = a;
        }
        if (boneB == null)
        {
            var b = new GameObject("BoneB").transform;
            b.SetParent(boneA, false);
            b.localPosition = new Vector3(0f, JointDistance, 0f);
            b.localRotation = Quaternion.identity;
            boneB = b;
        }
    }

    // Tissue now spans from just outside the bone surface to the outer radius,
    // since the inner layers are no longer bone.
    Vector3 RestLocalPos(int ring, int layer, int side)
    {
        float t     = ringCount > 1 ? (float)ring / (ringCount - 1) : 0f;
        float y     = t * length;
        float inner = boneRadius + attachOffset;
        float f     = layerCount > 1 ? (float)layer / (layerCount - 1) : 0f;
        float r     = Mathf.Lerp(inner, radius, f);
        float angle = (float)side / sideCount * 2f * Mathf.PI;
        return new Vector3(r * Mathf.Cos(angle), y, r * Mathf.Sin(angle));
    }

    void BuildParticles()
    {
        _p = new Particle[ringCount * layerCount * sideCount];
        _attached.Clear();
        _tethered.Clear();
        _septum.Clear();

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            Vector3 world = boneA.TransformPoint(RestLocalPos(ring, layer, side));
            int     idx   = GridIdx(ring, layer, side);

            var p = new Particle
            {
                position     = world,
                prevPosition = world,
                predicted    = world,
                invMass      = 1f / mass,
                isAttached   = layer == 0,
            };

            // Origin and insertion: the end rings pin the tissue longitudinally.
            // Without these it slides off the bone under gravity.
            if (ring == 0 || ring == ringCount - 1)
            {
                p.isTethered        = true;
                p.tetherBone        = ring == 0 ? boneA : boneB;
                p.tetherLocalOffset = p.tetherBone.InverseTransformPoint(world);
                _tethered.Add(idx);
            }
            // Septum: only the deep edge anchors to bone, as a real septum attaches
            // along a line on the shaft rather than over its whole sheet.
            else if (layer == 0 && IsSeamSide(side))
            {
                p.isSeptum          = true;
                p.tetherBone        = ring <= jointRing ? boneA : boneB;
                p.tetherLocalOffset = p.tetherBone.InverseTransformPoint(world);
                _septum.Add(idx);
            }

            _p[idx] = p;

            if (p.isAttached)
            {
                NearestBone(world, out Vector3 q, out _, out _, out Transform bone, out _);
                p.slideOriginBone  = bone;
                p.slideOriginLocal = bone.InverseTransformPoint(q);
                _attached.Add(idx);
            }
        }
    }

    void BuildConstraints()
    {
        var distList = new List<DistConstraint>();
        var volList  = new List<VolConstraint>();

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int i     = GridIdx(ring, layer, side);
            int sNext = (side + 1) % sideCount;

            // Any edge reaching sNext crosses the seam when the two sides fall in
            // different compartments, so all of those are skipped together.
            bool seam = splitCompartments && Compartment(side) != Compartment(sNext);

            if (!seam) AddEdge(distList, i, GridIdx(ring, layer, sNext));
            if (layer + 1 < layerCount) AddEdge(distList, i, GridIdx(ring, layer + 1, side));
            if (ring  + 1 < ringCount)  AddEdge(distList, i, GridIdx(ring + 1, layer, side));
            if (ring + 1 < ringCount && !seam)
                AddEdge(distList, i, GridIdx(ring + 1, layer, sNext));
            if (ring + 1 < ringCount && layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, side));
            if (layer + 1 < layerCount && !seam)
                AddEdge(distList, i, GridIdx(ring, layer + 1, sNext));
            if (ring + 1 < ringCount && layer + 1 < layerCount && !seam)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, sNext));
        }

        for (int ring = 0; ring < ringCount - 1; ring++)
        for (int layer = 0; layer < layerCount - 1; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;

            // A cell straddling the seam would re-couple the two compartments.
            if (splitCompartments && Compartment(side) != Compartment(sNext)) continue;

            int[] ci =
            {
                GridIdx(ring,   layer,   side ), GridIdx(ring,   layer,   sNext),
                GridIdx(ring,   layer+1, side ), GridIdx(ring,   layer+1, sNext),
                GridIdx(ring+1, layer,   side ), GridIdx(ring+1, layer,   sNext),
                GridIdx(ring+1, layer+1, side ), GridIdx(ring+1, layer+1, sNext),
            };
            int[,] tets =
            {
                { 0, 1, 3, 7 }, { 0, 3, 2, 7 }, { 0, 2, 6, 7 },
                { 0, 6, 4, 7 }, { 0, 4, 5, 7 }, { 0, 5, 1, 7 },
            };

            for (int t = 0; t < 6; t++)
            {
                int i0 = ci[tets[t, 0]], i1 = ci[tets[t, 1]];
                int i2 = ci[tets[t, 2]], i3 = ci[tets[t, 3]];

                Vector3 q1 = _p[i1].position - _p[i0].position;
                Vector3 q2 = _p[i2].position - _p[i0].position;
                Vector3 q3 = _p[i3].position - _p[i0].position;
                float   V0 = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
                if (Mathf.Abs(V0) < 1e-10f) continue;

                volList.Add(new VolConstraint
                    { p0 = i0, p1 = i1, p2 = i2, p3 = i3, restVolume = V0 });
            }
        }

        _dist = distList.ToArray();
        _vol  = volList.ToArray();
    }

    void AddEdge(List<DistConstraint> list, int a, int b) =>
        list.Add(new DistConstraint
        {
            a = a, b = b,
            restLength = (_p[a].position - _p[b].position).magnitude,
        });

    void BuildSurfaceMesh()
    {
        var surfList = new List<int>();

        for (int ring = 0; ring < ringCount; ring++)
        for (int side = 0; side < sideCount; side++)
        {
            int pi = GridIdx(ring, layerCount - 1, side);
            _p[pi].vertexIndex = surfList.Count;
            surfList.Add(pi);
        }

        _proxCapVertIdx = surfList.Count; surfList.Add(-1);
        _distCapVertIdx = surfList.Count; surfList.Add(-1);

        _surfaceParticleIndices = surfList.ToArray();
        _vertBuf = new Vector3[surfList.Count];

        for (int i = 0; i < surfList.Count - 2; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[surfList[i]].position);
        _vertBuf[_proxCapVertIdx] = transform.InverseTransformPoint(RingCentroid(0));
        _vertBuf[_distCapVertIdx] = transform.InverseTransformPoint(RingCentroid(ringCount - 1));

        int VI(int ring, int side) => _p[GridIdx(ring, layerCount - 1, side)].vertexIndex;

        var tris = new List<int>();

        for (int ring = 0; ring < ringCount - 1; ring++)
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            int a = VI(ring, side), b = VI(ring, sNext);
            int c = VI(ring + 1, side), d = VI(ring + 1, sNext);
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }

        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_proxCapVertIdx); tris.Add(VI(0, side)); tris.Add(VI(0, sNext));
        }
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_distCapVertIdx);
            tris.Add(VI(ringCount - 1, sNext)); tris.Add(VI(ringCount - 1, side));
        }

        _mesh = new Mesh { name = "SoftbodyLimbV2" };
        _mesh.vertices  = _vertBuf;
        _mesh.triangles = tris.ToArray();
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();

        var mf = gameObject.AddComponent<MeshFilter>();
        mf.mesh = _mesh;

        var mr = gameObject.AddComponent<MeshRenderer>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        mr.material = lit != null ? new Material(lit) : new Material(Shader.Find("Diffuse"));
    }

    // ── Bone visualisation ───────────────────────────────────────────────────

    MeshRenderer _tissueRenderer;
    Transform    _boneVisRoot;

    // Renders the collision proxies as actual geometry: a cylinder shaft capped by
    // spheres, plus the larger articular head. Unity's capsule primitive distorts its
    // caps under non-uniform scale, so the shape is assembled from parts instead.
    void BuildBoneVisuals()
    {
        var root = new GameObject("BoneVisuals").transform;
        root.SetParent(transform, false);
        _boneVisRoot = root;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var boneMat  = new Material(lit) { color = new Color(0.92f, 0.88f, 0.78f) };  // bone
        var jointMat = new Material(lit) { color = new Color(0.80f, 0.55f, 0.50f) };  // head

        AddShaft(root, boneA, JointDistance, boneMat);
        AddShaft(root, boneB, length - JointDistance, boneMat);

        // Joint cylinder, lying along the rotation axis. Unity's cylinder primitive is
        // Y-aligned and 2 units tall, so it is rotated onto Z and scaled by half-length.
        var jc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        jc.name = "JointCylinder";
        Destroy(jc.GetComponent<Collider>());
        jc.transform.SetParent(boneA, false);
        jc.transform.localPosition = new Vector3(0f, JointDistance, 0f);
        jc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        jc.transform.localScale    = new Vector3(jointRadius * 2f, jointHalfLength, jointRadius * 2f);
        jc.GetComponent<MeshRenderer>().material = jointMat;

        _tissueRenderer = GetComponent<MeshRenderer>();
    }

    void AddShaft(Transform root, Transform bone, float segLength, Material mat)
    {
        AddPrimitive(PrimitiveType.Cylinder, bone, new Vector3(0f, segLength * 0.5f, 0f),
                     new Vector3(boneRadius * 2f, segLength * 0.5f, boneRadius * 2f), mat, root);
        AddPrimitive(PrimitiveType.Sphere, bone, Vector3.zero,
                     Vector3.one * boneRadius * 2f, mat, root);
        AddPrimitive(PrimitiveType.Sphere, bone, new Vector3(0f, segLength, 0f),
                     Vector3.one * boneRadius * 2f, mat, root);
    }

    void AddPrimitive(PrimitiveType type, Transform parent, Vector3 localPos,
                      Vector3 localScale, Material mat, Transform visRoot)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = $"{type}_{parent.name}";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale    = localScale;
        go.GetComponent<MeshRenderer>().material = mat;
        go.transform.SetParent(parent, true);   // stays parented to the bone so it follows
    }

    void LateUpdate()
    {
        if (_boneVisRoot != null)
            foreach (Transform bone in new[] { boneA, boneB })
                foreach (Transform child in bone)
                    if (child.name.StartsWith("Cylinder_") || child.name.StartsWith("Sphere_")
                        || child.name == "JointCylinder")
                        child.gameObject.SetActive(showBones);

        if (_tissueRenderer != null) _tissueRenderer.enabled = showTissue;
    }

    // ── Gizmos ───────────────────────────────────────────────────────────────

    void OnDrawGizmosSelected()
    {
        if (boneA != null && boneB != null)
        {
            Capsule ca = CapsuleFor(boneA, JointDistance);
            Capsule cb = CapsuleFor(boneB, length - JointDistance);
            Gizmos.color = Color.red;
            Gizmos.DrawLine(ca.a, ca.b);
            Gizmos.DrawWireSphere(ca.a, boneRadius);
            Gizmos.DrawWireSphere(ca.b, boneRadius);
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(cb.a, cb.b);
            Gizmos.DrawWireSphere(cb.a, boneRadius);
            Gizmos.DrawWireSphere(cb.b, boneRadius);
        }

        if (_p == null) return;

        foreach (var p in _p)
        {
            Gizmos.color = p.isTethered ? Color.green
                         : p.isAttached ? Color.yellow
                         : Color.cyan;
            Gizmos.DrawSphere(p.position, 0.015f);
        }
    }
}
