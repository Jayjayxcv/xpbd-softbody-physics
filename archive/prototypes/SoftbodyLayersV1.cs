using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V1 — straight segment with separate muscle and fat layers.
///
/// Exists to test the one piece of the step 2 mechanism never validated: two-way
/// deformable-to-deformable coupling. Muscle and fat are independent soft bodies;
/// fat's inner surface is coupled to muscle's outer surface by point-triangle
/// constraints with barycentric distribution, so a correction moves the fat
/// particle AND the three muscle particles under it, weighted by inverse mass.
/// Inner-layer dominance comes from the mass ratio, not from a master/slave rule.
///
/// Deliberately has NO joint. The two-bone limb's circumferential popping comes
/// from a single tissue sleeve wrapping a hinge — a structure no real limb has —
/// and that artifact would contaminate this measurement. A straight segment
/// isolates the coupling.
///
/// The nearest muscle triangle is re-found every step from a small neighbourhood,
/// which is what lets fat slide over muscle rather than being bound to it.
/// </summary>
public class SoftbodyLayersV1 : MonoBehaviour
{
    [Header("Shape")]
    public int   ringCount = 9;
    public int   sideCount = 12;
    public float length    = 2.5f;

    [Header("Radii")]
    public float boneRadius   = 0.10f;
    public float muscleInner  = 0.14f;
    public float muscleOuter  = 0.28f;
    public float layerGap     = 0.03f;   // rest offset at the muscle/fat interface
    public float fatOuter     = 0.40f;

    [Header("Layer Resolution")]
    public int muscleLayers = 2;
    public int fatLayers    = 2;

    [Header("Bone")]
    public Transform bone;

    [Header("Drive")]
    [Tooltip("Sideways sway of the bone. Tissue inertia makes fat lag muscle, which " +
             "is what produces sliding at the interface.")]
    public float swayAmplitude = 0.35f;
    public float swaySpeed     = 0.6f;
    [Tooltip("Twist about the bone's own axis — drives circumferential sliding.")]
    public float twistAmplitude = 40f;
    public float twistSpeed     = 0.4f;

    [Header("Muscle Bulge")]
    [Tooltip("Drives the muscle's rest radius, standing in for the volume slider. Uses " +
             "the mechanism the architecture specifies for parameter changes: update the " +
             "rest state and let the solver find a new equilibrium, rather than resetting.")]
    public float bulgeAmplitude = 0.45f;
    public float bulgeSpeed     = 0.3f;
    [Tooltip("Bulge is largest at mid-length and zero at the ends, where a real muscle " +
             "becomes tendon. A uniform radial bulge would push fat straight outward with " +
             "no tangential component at all; the fusiform profile makes the surface " +
             "stretch lengthwise, which is what actually drags fat across it.")]
    public bool fusiformProfile = true;

    [Header("Physics")]
    public float muscleMass   = 4f;     // heavier, so muscle dominates the interface
    public float fatMass      = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 12;
    [Range(0f, 1f)] public float distanceStiffness = 0.307f;
    [Range(0f, 1f)] public float volumeStiffness   = 0.778f;
    [Range(0f, 1f)] public float slideStiffness    = 0.9f;
    [Range(0f, 1f)] public float tetherStiffness   = 0.95f;
    [Range(0f, 1f)] public float couplingStiffness = 0.8f;

    [Header("Visualisation")]
    public bool showMuscle = true;
    public bool showFat    = true;

    [Header("Diagnostics (read-only)")]
    public float maxGapError;        // deviation from layerGap at the interface
    public float maxPenetration;     // fat sitting inside the muscle surface
    public int   fatParticlesSlid;   // now over a different muscle quad than at rest
    public float maxQuadDrift;       // furthest travel in quad units
    public float muscleReaction;     // total correction the coupling applied to muscle
    public int   invertedTets;
    public float currentBulge;       // rest-radius multiplier at the belly
    public float bellySurfaceRadius; // measured, to confirm the bulge actually lands
    public float maxAxialSlide;      // world units of travel along the muscle
    public float maxCircSlide;       // world units of travel around it

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3 position, prevPosition, predicted;
        public float   invMass;
        public bool    isAttached;    // muscle innermost → slides on bone
        public bool    isTethered;    // muscle end rings → origin/insertion
        public Vector3 tetherLocal;
        public int     restQuadRing = -1, restQuadSide = -1;
        public float   restMatRing, restMatSide;   // continuous position on the muscle surface
        public bool    hasRestMat;
        public int     vertexIndex = -1;
    }

    struct DistConstraint { public int a, b; public float restLength; }
    struct VolConstraint  { public int p0, p1, p2, p3; public float restVolume; }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;
    List<int>        _attached = new List<int>();
    List<int>        _tethered = new List<int>();

    int _muscleCount;   // muscle occupies [0, _muscleCount)

    // Rest geometry in bone-local space, kept so the rest state can be rescaled and the
    // constraints rebuilt against it when the bulge parameter moves.
    Vector3[] _restLocal;
    Vector3[] _restScaled;
    int _muscleDistCount, _muscleVolCount;
    float _lastBulge = float.NaN;

    Mesh _muscleMesh, _fatMesh;
    Vector3[] _muscleVerts, _fatVerts;
    int[] _muscleSurf, _fatSurf;
    MeshRenderer _muscleRend, _fatRend;

    float _t;

    // ── Indexing ─────────────────────────────────────────────────────────────

    int MIdx(int r, int l, int s) => r * (muscleLayers * sideCount) + l * sideCount + s;
    int FIdx(int r, int l, int s) => _muscleCount + r * (fatLayers * sideCount) + l * sideCount + s;
    int MuscleSurfaceLayer => muscleLayers - 1;

    // ── Unity callbacks ──────────────────────────────────────────────────────

    void Start()
    {
        EnsureBone();
        BuildParticles();
        BuildConstraints();
        BuildMeshes();

        Debug.Log($"[LayersV1] muscle={_muscleCount} fat={_p.Length - _muscleCount} " +
                  $"dist={_dist.Length} vol={_vol.Length}");
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        DriveBone(dt);
        PredictPositions(dt);

        muscleReaction = 0f;
        for (int iter = 0; iter < solverIterations; iter++)
        {
            ProjectDistanceConstraints();
            ProjectVolumeConstraints();
            ProjectBoneConstraints();
            ProjectLayerCoupling();
            ProjectTethers();
        }

        CommitPositions();
        ComputeDiagnostics();
        UpdateMeshes();
    }

    void LateUpdate()
    {
        if (_muscleRend != null) _muscleRend.enabled = showMuscle;
        if (_fatRend    != null) _fatRend.enabled    = showFat;
    }

    // ── Drive ────────────────────────────────────────────────────────────────

    void DriveBone(float dt)
    {
        _t += dt;
        float sway  = swayAmplitude  * Mathf.Sin(_t * swaySpeed  * 2f * Mathf.PI);
        float twist = twistAmplitude * Mathf.Sin(_t * twistSpeed * 2f * Mathf.PI);
        bone.localPosition = new Vector3(sway, 0f, 0f);
        bone.localRotation = Quaternion.Euler(0f, twist, 0f);

        // 0..1, so the muscle only ever grows from its authored rest shape.
        float b = 0.5f * (1f - Mathf.Cos(_t * bulgeSpeed * 2f * Mathf.PI));
        currentBulge = 1f + bulgeAmplitude * b;
        ApplyBulge(currentBulge);
    }

    // Rescales the muscle's rest state and rebuilds its rest lengths and volumes against
    // it. The innermost layer is left alone: it is attached to the bone, and scaling it
    // would fight the attachment constraint. Anatomically the deep surface stays on the
    // bone while the superficial surface is what bulges.
    void ApplyBulge(float bulge)
    {
        if (bulge == _lastBulge) return;
        _lastBulge = bulge;

        for (int r = 0; r < ringCount; r++)
        for (int l = 0; l < muscleLayers; l++)
        for (int s = 0; s < sideCount; s++)
        {
            int i = MIdx(r, l, s);
            Vector3 rest = _restLocal[i];

            float scale = 1f;
            if (l > 0)
            {
                float profile = 1f;
                if (fusiformProfile)
                    profile = Mathf.Sin((float)r / (ringCount - 1) * Mathf.PI);
                scale = 1f + (bulge - 1f) * profile;
            }
            _restScaled[i] = new Vector3(rest.x * scale, rest.y, rest.z * scale);
        }

        for (int i = 0; i < _muscleDistCount; i++)
            _dist[i].restLength = (_restScaled[_dist[i].a] - _restScaled[_dist[i].b]).magnitude;

        for (int i = 0; i < _muscleVolCount; i++)
        {
            Vector3 q1 = _restScaled[_vol[i].p1] - _restScaled[_vol[i].p0];
            Vector3 q2 = _restScaled[_vol[i].p2] - _restScaled[_vol[i].p0];
            Vector3 q3 = _restScaled[_vol[i].p3] - _restScaled[_vol[i].p0];
            _vol[i].restVolume = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
        }
    }

    // ── PBD ──────────────────────────────────────────────────────────────────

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
            Particle a = _p[_dist[i].a], b = _p[_dist[i].b];
            Vector3 d = a.predicted - b.predicted;
            float len = d.magnitude;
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
            Particle p0 = _p[_vol[i].p0], p1 = _p[_vol[i].p1];
            Particle p2 = _p[_vol[i].p2], p3 = _p[_vol[i].p3];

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

    void ProjectBoneConstraints()
    {
        Vector3 a = bone.TransformPoint(Vector3.zero);
        Vector3 b = bone.TransformPoint(new Vector3(0f, length, 0f));

        for (int i = 0; i < _muscleCount; i++)
        {
            Particle p = _p[i];
            if (p.invMass == 0f) continue;

            Vector3 q = ClosestOnSegment(p.predicted, a, b);
            Vector3 d = p.predicted - q;
            float dist = d.magnitude;
            if (dist < 1e-6f) continue;
            Vector3 n = d / dist;

            if (p.isAttached)
            {
                float C = dist - (boneRadius + (muscleInner - boneRadius));
                p.predicted -= slideStiffness * C * n;
            }
            else if (dist < boneRadius)
            {
                p.predicted -= (dist - boneRadius) * n;
            }
        }
    }

    // The mechanism under test. One constraint spans the fat particle and the three
    // muscle particles beneath it, so both sides move; the split is by inverse mass.
    void ProjectLayerCoupling()
    {
        int L = MuscleSurfaceLayer;
        Vector3 boneA = bone.TransformPoint(Vector3.zero);
        Vector3 boneB = bone.TransformPoint(new Vector3(0f, length, 0f));

        for (int r = 0; r < ringCount; r++)
        for (int s = 0; s < sideCount; s++)
        {
            Particle p = _p[FIdx(r, 0, s)];

            if (!FindNearestMuscleTriangle(p.predicted, r, s, L,
                    out int ia, out int ib, out int ic,
                    out float u, out float v, out float w, out Vector3 closest))
                continue;

            Particle pa = _p[ia], pb = _p[ib], pc = _p[ic];

            // Orient outward from the bone axis. Flipping the normal to face the particle
            // instead makes C unsigned, so a penetrating particle reads as correctly
            // placed on the far side and the constraint drives it deeper.
            Vector3 axisPoint = ClosestOnSegment(closest, boneA, boneB);
            Vector3 n = closest - axisPoint;
            float nl = n.magnitude;
            if (nl < 1e-9f) continue;
            n /= nl;

            float C = Vector3.Dot(p.predicted - closest, n) - layerGap;

            float denom = p.invMass
                        + pa.invMass * u * u
                        + pb.invMass * v * v
                        + pc.invMass * w * w;
            if (denom < 1e-9f) continue;

            float lam = couplingStiffness * C / denom;

            p.predicted  -= lam * p.invMass * n;
            pa.predicted += lam * pa.invMass * u * n;
            pb.predicted += lam * pb.invMass * v * n;
            pc.predicted += lam * pc.invMass * w * n;

            muscleReaction += Mathf.Abs(lam) * (pa.invMass * u + pb.invMass * v + pc.invMass * w);
        }
    }

    // Searches the quads around the fat particle's own grid position. Re-running this
    // every step is what allows sliding; pinning it at build time would bind instead.
    bool FindNearestMuscleTriangle(Vector3 p, int r, int s, int L,
        out int ia, out int ib, out int ic,
        out float u, out float v, out float w, out Vector3 closest)
    {
        ia = ib = ic = -1; u = v = w = 0f; closest = Vector3.zero;
        float best = float.MaxValue;

        for (int dr = -1; dr <= 0; dr++)
        for (int ds = -1; ds <= 0; ds++)
        {
            int qr = r + dr;
            if (qr < 0 || qr >= ringCount - 1) continue;
            int qs = (s + ds + sideCount) % sideCount;
            int qs2 = (qs + 1) % sideCount;

            int a0 = MIdx(qr, L, qs),  b0 = MIdx(qr + 1, L, qs);
            int c0 = MIdx(qr, L, qs2), d0 = MIdx(qr + 1, L, qs2);

            TryTri(p, a0, b0, c0, ref best, ref ia, ref ib, ref ic, ref u, ref v, ref w, ref closest);
            TryTri(p, c0, b0, d0, ref best, ref ia, ref ib, ref ic, ref u, ref v, ref w, ref closest);
        }
        return ia >= 0;
    }

    // Which piece of muscle MATERIAL a fat particle currently sits over, as continuous
    // (ring, side) coordinates. Comparing this against its rest value is the only way to
    // see sliding — quad-index changes are far too coarse to resolve it.
    void MaterialCoord(int ia, int ib, int ic, float u, float v, float w,
                       out float matRing, out float matSide)
    {
        int LS = muscleLayers * sideCount;
        float ra = ia / LS, rb = ib / LS, rc = ic / LS;
        int sa = ia % sideCount, sb = ib % sideCount, sc = ic % sideCount;

        float fb = Unwrap(sb - sa), fc = Unwrap(sc - sa);
        matRing = u * ra + v * rb + w * rc;
        matSide = sa + v * fb + w * fc;
    }

    float Unwrap(float d)
    {
        if (d >  sideCount * 0.5f) d -= sideCount;
        if (d < -sideCount * 0.5f) d += sideCount;
        return d;
    }

    void TryTri(Vector3 p, int i0, int i1, int i2, ref float best,
                ref int ia, ref int ib, ref int ic,
                ref float u, ref float v, ref float w, ref Vector3 closest)
    {
        Vector3 q = ClosestOnTriangle(p, _p[i0].predicted, _p[i1].predicted, _p[i2].predicted,
                                      out float bu, out float bv, out float bw);
        float d = (p - q).sqrMagnitude;
        if (d >= best) return;
        best = d; ia = i0; ib = i1; ic = i2; u = bu; v = bv; w = bw; closest = q;
    }

    void ProjectTethers()
    {
        foreach (int i in _tethered)
        {
            Particle p = _p[i];
            Vector3 target = bone.TransformPoint(p.tetherLocal);
            p.predicted += tetherStiffness * (target - p.predicted);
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

    // ── Geometry helpers ─────────────────────────────────────────────────────

    static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denom = Vector3.Dot(ab, ab);
        if (denom < 1e-10f) return a;
        return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom);
    }

    static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c,
                                     out float u, out float v, out float w)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) { u = 1f; v = 0f; w = 0f; return a; }

        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) { u = 0f; v = 1f; w = 0f; return b; }

        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
        {
            float t = d1 / (d1 - d3);
            u = 1f - t; v = t; w = 0f; return a + ab * t;
        }

        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) { u = 0f; v = 0f; w = 1f; return c; }

        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
        {
            float t = d2 / (d2 - d6);
            u = 1f - t; v = 0f; w = t; return a + ac * t;
        }

        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
        {
            float t = (d4 - d3) / ((d4 - d3) + (d5 - d6));
            u = 0f; v = 1f - t; w = t; return b + (c - b) * t;
        }

        float denom = 1f / (va + vb + vc);
        float vv = vb * denom, ww = vc * denom;
        u = 1f - vv - ww; v = vv; w = ww;
        return a + ab * vv + ac * ww;
    }

    // ── Diagnostics ──────────────────────────────────────────────────────────

    void ComputeDiagnostics()
    {
        int L = MuscleSurfaceLayer;
        float gapErr = 0f, pen = 0f, drift = 0f;
        int slid = 0;
        float axialSlide = 0f, circSlide = 0f;
        float ringSpacing = length / (ringCount - 1);
        float sideArc     = 2f * Mathf.PI * muscleOuter / sideCount;

        for (int r = 0; r < ringCount; r++)
        for (int s = 0; s < sideCount; s++)
        {
            Particle p = _p[FIdx(r, 0, s)];
            if (!FindNearestMuscleTriangle(p.position, r, s, L,
                    out int ia, out int ib, out int ic,
                    out float bu, out float bv, out float bw, out Vector3 closest)) continue;

            if (p.hasRestMat)
            {
                MaterialCoord(ia, ib, ic, bu, bv, bw, out float mr, out float ms);
                axialSlide = Mathf.Max(axialSlide, Mathf.Abs(mr - p.restMatRing) * ringSpacing);
                circSlide  = Mathf.Max(circSlide,  Mathf.Abs(Unwrap(ms - p.restMatSide)) * sideArc);
            }

            // Orient outward from the bone axis rather than trusting triangle winding,
            // which varies and made the previous penetration figure meaningless.
            Vector3 axisPoint = ClosestOnSegment(closest,
                bone.TransformPoint(Vector3.zero),
                bone.TransformPoint(new Vector3(0f, length, 0f)));
            Vector3 outward = (closest - axisPoint).normalized;
            float signed = Vector3.Dot(p.position - closest, outward);
            float gap = Mathf.Abs(signed);
            gapErr = Mathf.Max(gapErr, Mathf.Abs(gap - layerGap));
            if (signed < 0f) pen = Mathf.Max(pen, -signed);

            int qr = ia / (muscleLayers * sideCount);
            int qs = ia % sideCount;
            if (p.restQuadRing >= 0)
            {
                int dRing = Mathf.Abs(qr - p.restQuadRing);
                int dSide = Mathf.Abs(qs - p.restQuadSide);
                dSide = Mathf.Min(dSide, sideCount - dSide);
                // A single quad of movement is boundary jitter, not travel.
                if (dRing + dSide > 1) slid++;
                drift = Mathf.Max(drift, Mathf.Sqrt(dRing * dRing + dSide * dSide));
            }
        }

        int inverted = 0;
        for (int i = 0; i < _vol.Length; i++)
        {
            Vector3 q1 = _p[_vol[i].p1].position - _p[_vol[i].p0].position;
            Vector3 q2 = _p[_vol[i].p2].position - _p[_vol[i].p0].position;
            Vector3 q3 = _p[_vol[i].p3].position - _p[_vol[i].p0].position;
            float V = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
            if (V * _vol[i].restVolume <= 0f) inverted++;
        }

        // Measured belly radius, to confirm the rest-state change actually reaches geometry.
        int mid = (ringCount - 1) / 2;
        Vector3 axisA = bone.TransformPoint(Vector3.zero);
        Vector3 axisB = bone.TransformPoint(new Vector3(0f, length, 0f));
        float rSum = 0f;
        for (int s = 0; s < sideCount; s++)
        {
            Vector3 q = _p[MIdx(mid, MuscleSurfaceLayer, s)].position;
            rSum += (q - ClosestOnSegment(q, axisA, axisB)).magnitude;
        }
        bellySurfaceRadius = rSum / sideCount;

        maxAxialSlide    = axialSlide;
        maxCircSlide     = circSlide;
        maxGapError      = gapErr;
        maxPenetration   = pen;
        fatParticlesSlid = slid;
        maxQuadDrift     = drift;
        invertedTets     = inverted;
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    void EnsureBone()
    {
        if (bone != null) return;
        var b = new GameObject("Bone").transform;
        b.SetParent(transform, false);
        b.localPosition = Vector3.zero;
        b.localRotation = Quaternion.Euler(0f, 0f, -90f);   // local +Y → world +X
        bone = b;
    }

    Vector3 RingPos(float radius, int ring, int side)
    {
        float y = (float)ring / (ringCount - 1) * length;
        float a = (float)side / sideCount * 2f * Mathf.PI;
        return new Vector3(radius * Mathf.Cos(a), y, radius * Mathf.Sin(a));
    }

    void BuildParticles()
    {
        _muscleCount = ringCount * muscleLayers * sideCount;
        int fatCount = ringCount * fatLayers * sideCount;
        _p = new Particle[_muscleCount + fatCount];
        _restLocal  = new Vector3[_p.Length];
        _restScaled = new Vector3[_p.Length];
        _attached.Clear();
        _tethered.Clear();

        for (int r = 0; r < ringCount; r++)
        for (int l = 0; l < muscleLayers; l++)
        for (int s = 0; s < sideCount; s++)
        {
            float f = muscleLayers > 1 ? (float)l / (muscleLayers - 1) : 0f;
            Vector3 local = RingPos(Mathf.Lerp(muscleInner, muscleOuter, f), r, s);
            _restLocal[MIdx(r, l, s)] = local;
            _restScaled[MIdx(r, l, s)] = local;
            Vector3 world = bone.TransformPoint(local);
            var p = new Particle
            {
                position = world, prevPosition = world, predicted = world,
                invMass = 1f / muscleMass,
                isAttached = l == 0,
            };
            if (r == 0 || r == ringCount - 1)
            {
                p.isTethered = true;
                p.tetherLocal = bone.InverseTransformPoint(world);
                _tethered.Add(MIdx(r, l, s));
            }
            if (p.isAttached) _attached.Add(MIdx(r, l, s));
            _p[MIdx(r, l, s)] = p;
        }

        float fatInner = muscleOuter + layerGap;
        for (int r = 0; r < ringCount; r++)
        for (int l = 0; l < fatLayers; l++)
        for (int s = 0; s < sideCount; s++)
        {
            float f = fatLayers > 1 ? (float)l / (fatLayers - 1) : 0f;
            Vector3 world = bone.TransformPoint(RingPos(Mathf.Lerp(fatInner, fatOuter, f), r, s));
            var fp = new Particle
            {
                position = world, prevPosition = world, predicted = world,
                invMass = 1f / fatMass,
            };
            // Fat needs its own tethers. The coupling constrains only the normal, so with
            // nothing holding it longitudinally gravity drags the whole sleeve around the
            // muscle until it inverts. In a real limb this end is simply continuous with
            // the tissue beyond it.
            if (r == 0 || r == ringCount - 1)
            {
                fp.isTethered = true;
                fp.tetherLocal = bone.InverseTransformPoint(world);
                _tethered.Add(FIdx(r, l, s));
            }
            _p[FIdx(r, l, s)] = fp;
        }

        // Record which muscle quad each fat particle starts over, so sliding is measurable.
        int L = MuscleSurfaceLayer;
        for (int r = 0; r < ringCount; r++)
        for (int s = 0; s < sideCount; s++)
        {
            Particle p = _p[FIdx(r, 0, s)];
            if (FindNearestMuscleTriangle(p.position, r, s, L,
                    out int ia, out int ib, out int ic,
                    out float u, out float v, out float w, out _))
            {
                p.restQuadRing = ia / (muscleLayers * sideCount);
                p.restQuadSide = ia % sideCount;
                MaterialCoord(ia, ib, ic, u, v, w, out p.restMatRing, out p.restMatSide);
                p.hasRestMat = true;
            }
        }
    }

    void BuildConstraints()
    {
        var dl = new List<DistConstraint>();
        var vl = new List<VolConstraint>();

        AddGrid(dl, vl, 0, muscleLayers, MIdx);
        // Muscle constraints occupy the leading range, so the bulge rebuild can address
        // them without re-testing which body each constraint belongs to.
        _muscleDistCount = dl.Count;
        _muscleVolCount  = vl.Count;

        AddGrid(dl, vl, _muscleCount, fatLayers, FIdx);

        _dist = dl.ToArray();
        _vol  = vl.ToArray();
    }

    void AddGrid(List<DistConstraint> dl, List<VolConstraint> vl,
                 int baseIdx, int layers, System.Func<int, int, int, int> idx)
    {
        for (int r = 0; r < ringCount; r++)
        for (int l = 0; l < layers; l++)
        for (int s = 0; s < sideCount; s++)
        {
            int i = idx(r, l, s);
            int sn = (s + 1) % sideCount;

            AddEdge(dl, i, idx(r, l, sn));
            if (l + 1 < layers)  AddEdge(dl, i, idx(r, l + 1, s));
            if (r + 1 < ringCount) AddEdge(dl, i, idx(r + 1, l, s));
            if (r + 1 < ringCount) AddEdge(dl, i, idx(r + 1, l, sn));
            if (r + 1 < ringCount && l + 1 < layers) AddEdge(dl, i, idx(r + 1, l + 1, s));
            if (l + 1 < layers)  AddEdge(dl, i, idx(r, l + 1, sn));
            if (r + 1 < ringCount && l + 1 < layers) AddEdge(dl, i, idx(r + 1, l + 1, sn));
        }

        for (int r = 0; r < ringCount - 1; r++)
        for (int l = 0; l < layers - 1; l++)
        for (int s = 0; s < sideCount; s++)
        {
            int sn = (s + 1) % sideCount;
            int[] ci =
            {
                idx(r, l, s),   idx(r, l, sn),   idx(r, l+1, s),   idx(r, l+1, sn),
                idx(r+1, l, s), idx(r+1, l, sn), idx(r+1, l+1, s), idx(r+1, l+1, sn),
            };
            int[,] tets =
            {
                { 0,1,3,7 }, { 0,3,2,7 }, { 0,2,6,7 },
                { 0,6,4,7 }, { 0,4,5,7 }, { 0,5,1,7 },
            };
            for (int t = 0; t < 6; t++)
            {
                int i0 = ci[tets[t,0]], i1 = ci[tets[t,1]];
                int i2 = ci[tets[t,2]], i3 = ci[tets[t,3]];
                Vector3 q1 = _p[i1].position - _p[i0].position;
                Vector3 q2 = _p[i2].position - _p[i0].position;
                Vector3 q3 = _p[i3].position - _p[i0].position;
                float V0 = Vector3.Dot(q1, Vector3.Cross(q2, q3)) / 6f;
                if (Mathf.Abs(V0) < 1e-10f) continue;
                vl.Add(new VolConstraint { p0=i0, p1=i1, p2=i2, p3=i3, restVolume=V0 });
            }
        }
    }

    void AddEdge(List<DistConstraint> list, int a, int b) =>
        list.Add(new DistConstraint
        {
            a = a, b = b,
            restLength = (_p[a].position - _p[b].position).magnitude,
        });

    // ── Meshes ───────────────────────────────────────────────────────────────

    void BuildMeshes()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        _muscleSurf = SurfaceIndices(MIdx, MuscleSurfaceLayer);
        _fatSurf    = SurfaceIndices(FIdx, fatLayers - 1);

        _muscleMesh = BuildTube(_muscleSurf, "MuscleSurface", out _muscleVerts);
        _fatMesh    = BuildTube(_fatSurf,    "FatSurface",    out _fatVerts);

        _muscleRend = MakeChild("Muscle", _muscleMesh,
            new Material(lit) { color = new Color(0.70f, 0.22f, 0.22f) });
        _fatRend = MakeChild("Fat", _fatMesh,
            new Material(lit) { color = new Color(0.95f, 0.88f, 0.70f) });
    }

    int[] SurfaceIndices(System.Func<int, int, int, int> idx, int layer)
    {
        var list = new List<int>();
        for (int r = 0; r < ringCount; r++)
        for (int s = 0; s < sideCount; s++)
        {
            int pi = idx(r, layer, s);
            _p[pi].vertexIndex = list.Count;
            list.Add(pi);
        }
        return list.ToArray();
    }

    Mesh BuildTube(int[] surf, string name, out Vector3[] verts)
    {
        verts = new Vector3[surf.Length];
        for (int i = 0; i < surf.Length; i++)
            verts[i] = transform.InverseTransformPoint(_p[surf[i]].position);

        var tris = new List<int>();
        for (int r = 0; r < ringCount - 1; r++)
        for (int s = 0; s < sideCount; s++)
        {
            int sn = (s + 1) % sideCount;
            int a = r * sideCount + s,  b = r * sideCount + sn;
            int c = (r+1) * sideCount + s, d = (r+1) * sideCount + sn;
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }

        var m = new Mesh { name = name };
        m.vertices = verts;
        m.triangles = tris.ToArray();
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    MeshRenderer MakeChild(string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().mesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.material = mat;
        return mr;
    }

    void UpdateMeshes()
    {
        for (int i = 0; i < _muscleSurf.Length; i++)
            _muscleVerts[i] = transform.InverseTransformPoint(_p[_muscleSurf[i]].position);
        _muscleMesh.vertices = _muscleVerts;
        _muscleMesh.RecalculateNormals();
        _muscleMesh.RecalculateBounds();

        for (int i = 0; i < _fatSurf.Length; i++)
            _fatVerts[i] = transform.InverseTransformPoint(_p[_fatSurf[i]].position);
        _fatMesh.vertices = _fatVerts;
        _fatMesh.RecalculateNormals();
        _fatMesh.RecalculateBounds();
    }
}
