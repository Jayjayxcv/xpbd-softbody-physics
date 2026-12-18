using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V1 — two-bone limb driven by kinematic bone anchors.
///
/// Exists to validate the roadmap step 1 decision on geometry that actually
/// exercises it. SoftbodyCylinderV1 has a single implicit bone, so it can't show
/// whether anchors rotate with a bone, how tissue behaves spanning a joint, or
/// what happens when two bones approach each other — this can.
///
/// Structure:
///   - Straight rest limb of ringCount rings along boneA's local +Y
///   - Rings [0..jointRing] anchor to boneA, the rest to boneB
///   - boneB is a child of boneA at the joint, so rotating boneB bends the limb
///     like an elbow and rotating boneA swings the whole limb like a shoulder
///   - Innermost boneLayers radial layers are anchors, the rest is free tissue
///   - Outermost layer particles ARE the mesh vertices (as in SoftbodyCylinderV1)
///
/// Anchor modes — the A/B test this prototype exists to run:
///   hardAnchors = true  → invMass 0, position written straight from the bone.
///                         Tracks animation exactly; nothing can ever resist it.
///   hardAnchors = false → finite mass plus a high-stiffness pull to the same
///                         target, projected as a constraint. Tracks closely but
///                         CAN be pushed back — the property roadmap step 3 needs
///                         for a bone to respond to collision at all.
///
/// No angular damping: kinematic anchors remove the free-body rotation drift that
/// SoftbodyCylinderV1's angularDamp existed to mask.
/// </summary>
public class SoftbodyLimbV1 : MonoBehaviour
{
    [Header("Limb Shape")]
    public int   ringCount  = 9;      // rings along the limb axis
    public int   sideCount  = 10;     // segments around the limb
    public int   layerCount = 3;      // total radial layers (anchor + tissue)
    public int   boneLayers = 1;      // innermost N layers are bone anchors
    public float radius     = 0.35f;
    public float length     = 3f;
    public int   jointRing  = 4;      // last ring owned by boneA

    [Header("Joint Taper")]
    [Tooltip("Bone-core radius multiplier at the joint. Real joints are narrower than " +
             "the flesh around them, which is what gives tissue room to fold when the " +
             "joint closes. 1 = no taper.")]
    [Range(0.1f, 1f)] public float jointTaper = 0.45f;
    [Tooltip("How many rings either side of the joint the taper spans.")]
    public float taperRings = 2f;

    [Header("Bones")]
    public Transform boneA;           // proximal — auto-created if left unset
    public Transform boneB;           // distal, child of boneA — auto-created if unset

    [Header("Joint Animation")]
    [Tooltip("Stand-in for an Animator. Poses the bones before the physics step, " +
             "which is the ordering the real rig integration also requires.")]
    public bool    animateJoint   = true;
    public float   bendAmplitude  = 60f;    // degrees
    public float   bendSpeed      = 0.4f;   // cycles per second
    public Vector3 bendAxis       = Vector3.forward;

    [Header("Physics")]
    public float mass         = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 12;
    [Range(0f, 1f)] public float distanceStiffness = 0.8f;
    [Range(0f, 1f)] public float volumeStiffness   = 0.3f;

    [Header("Anchors")]
    public bool hardAnchors = true;
    [Range(0f, 1f)] public float anchorStiffness = 0.95f;  // soft mode only
    public float anchorMass = 10f;                         // soft mode only

    [Header("Diagnostics")]
    public bool  logDiagnostics = true;
    public float logInterval    = 1f;

    [Header("Diagnostics (read-only)")]
    public int   invertedTets;
    public float maxVolumeError;
    public float maxDistanceError;

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3   position;
        public Vector3   prevPosition;
        public Vector3   predicted;
        public float     invMass;
        public bool      isAnchor;
        public Transform bone;          // owning bone; null for free tissue
        public Vector3   localOffset;   // rest offset in the owning bone's local space
        public Vector3   anchorTarget;  // world target, recomputed each step
        public int       vertexIndex = -1;
    }

    // ── Constraints ──────────────────────────────────────────────────────────

    struct DistConstraint { public int a, b; public float restLength; }
    struct VolConstraint  { public int p0, p1, p2, p3; public float restVolume; }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;
    List<int>        _anchors = new List<int>();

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

    bool IsAnchorLayer(int layer) => layer < boneLayers;

    // Joint pivot sits between the last boneA ring and the first boneB ring.
    float JointDistance =>
        ringCount > 1 ? length * (jointRing + 0.5f) / (ringCount - 1) : 0f;

    // ── Unity callbacks ──────────────────────────────────────────────────────

    void Start()
    {
        jointRing = Mathf.Clamp(jointRing, 0, ringCount - 2);
        boneLayers = Mathf.Clamp(boneLayers, 1, layerCount - 1);

        EnsureBones();
        BuildParticles();
        BuildConstraints();
        BuildSurfaceMesh();

        Debug.Log($"[LimbV1] anchors={_anchors.Count}  free={_p.Length - _anchors.Count}  " +
                  $"dist={_dist.Length}  vol={_vol.Length}  verts={_vertBuf.Length}");
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Rig poses bones BEFORE the physics step — the ordering the real Animator
        // integration also requires, so anchors are in place before constraints solve.
        AnimateJoint(dt);
        UpdateAnchors();

        PredictPositions(dt);
        for (int iter = 0; iter < solverIterations; iter++)
        {
            ProjectDistanceConstraints();
            ProjectVolumeConstraints();
            ProjectAnchorConstraints();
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

    void UpdateAnchors()
    {
        foreach (int i in _anchors)
        {
            Particle p = _p[i];
            p.anchorTarget = p.bone.TransformPoint(p.localOffset);

            // Mode is live-switchable so both can be A/B tested without a restart.
            p.invMass = hardAnchors ? 0f : 1f / anchorMass;

            if (hardAnchors)
            {
                p.prevPosition = p.position;
                p.position     = p.anchorTarget;
                p.predicted    = p.anchorTarget;
            }
        }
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

            float   wSum = a.invMass + b.invMass;
            if (wSum < 1e-7f) continue;

            float   C    = len - _dist[i].restLength;
            Vector3 n    = d / len;
            Vector3 corr = distanceStiffness * C / wSum * n;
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

            float denom = p0.invMass * g0.sqrMagnitude
                        + p1.invMass * g1.sqrMagnitude
                        + p2.invMass * g2.sqrMagnitude
                        + p3.invMass * g3.sqrMagnitude;
            if (denom < 1e-10f) continue;

            float lam = -volumeStiffness * C / denom;
            p0.predicted += p0.invMass * lam * g0;
            p1.predicted += p1.invMass * lam * g1;
            p2.predicted += p2.invMass * lam * g2;
            p3.predicted += p3.invMass * lam * g3;
        }
    }

    // Soft mode only. Hard anchors are already pinned to the target and skipped.
    void ProjectAnchorConstraints()
    {
        if (hardAnchors) return;
        foreach (int i in _anchors)
        {
            Particle p  = _p[i];
            p.predicted += anchorStiffness * (p.anchorTarget - p.predicted);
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

        float distErr = 0f;
        for (int i = 0; i < _dist.Length; i++)
        {
            float len  = (_p[_dist[i].a].position - _p[_dist[i].b].position).magnitude;
            float rest = _dist[i].restLength;
            if (rest > 1e-6f) distErr = Mathf.Max(distErr, Mathf.Abs((len - rest) / rest));
        }

        invertedTets     = inverted;
        maxVolumeError   = volErr;
        maxDistanceError = distErr;

        if (logDiagnostics && Time.time - _lastLog >= logInterval)
        {
            _lastLog = Time.time;
            Debug.Log($"[LimbV1] mode={(hardAnchors ? "hard" : "soft")}  " +
                      $"bend={boneB.localEulerAngles.z:F1}  inverted={inverted}  " +
                      $"volErr={volErr:F3}  distErr={distErr:F3}");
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
            a.localRotation = Quaternion.Euler(0f, 0f, -90f);  // local +Y → world +X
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

    Vector3 RestLocalPos(int ring, int layer, int side)
    {
        float t     = ringCount > 1 ? (float)ring / (ringCount - 1) : 0f;
        float y     = t * length;
        float r     = radius * (float)(layer + 1) / layerCount;

        // Only the bone core tapers. The outer surface keeps its radius, so the
        // tissue shell gets thicker at the joint rather than the limb getting thinner.
        if (IsAnchorLayer(layer)) r *= JointTaperAt(ring);

        float angle = (float)side / sideCount * 2f * Mathf.PI;
        return new Vector3(r * Mathf.Cos(angle), y, r * Mathf.Sin(angle));
    }

    float JointTaperAt(int ring)
    {
        if (taperRings <= 0f) return 1f;
        float d = Mathf.Abs(ring - (jointRing + 0.5f));
        return Mathf.Lerp(jointTaper, 1f, Mathf.Clamp01(d / taperRings));
    }

    void BuildParticles()
    {
        _p = new Particle[ringCount * layerCount * sideCount];
        _anchors.Clear();

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            // Rest pose is straight, so boneB's space still agrees with boneA's here.
            Vector3 world  = boneA.TransformPoint(RestLocalPos(ring, layer, side));
            bool    anchor = IsAnchorLayer(layer);
            int     idx    = GridIdx(ring, layer, side);

            var p = new Particle
            {
                position     = world,
                prevPosition = world,
                predicted    = world,
                isAnchor     = anchor,
                invMass      = anchor ? (hardAnchors ? 0f : 1f / anchorMass) : 1f / mass,
            };

            if (anchor)
            {
                p.bone        = ring <= jointRing ? boneA : boneB;
                p.localOffset = p.bone.InverseTransformPoint(world);
                _anchors.Add(idx);
            }

            _p[idx] = p;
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

            AddEdge(distList, i, GridIdx(ring, layer, sNext));

            if (layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring, layer + 1, side));

            if (ring + 1 < ringCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer, side));

            if (ring + 1 < ringCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer, sNext));

            if (ring + 1 < ringCount && layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, side));

            if (layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring, layer + 1, sNext));

            if (ring + 1 < ringCount && layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, sNext));
        }

        for (int ring = 0; ring < ringCount - 1; ring++)
        for (int layer = 0; layer < layerCount - 1; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;

            int[] ci =
            {
                GridIdx(ring,   layer,   side ),
                GridIdx(ring,   layer,   sNext),
                GridIdx(ring,   layer+1, side ),
                GridIdx(ring,   layer+1, sNext),
                GridIdx(ring+1, layer,   side ),
                GridIdx(ring+1, layer,   sNext),
                GridIdx(ring+1, layer+1, side ),
                GridIdx(ring+1, layer+1, sNext),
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

    void AddEdge(List<DistConstraint> list, int a, int b)
    {
        // Two different bones are not rigidly linked to each other — that edge would
        // fight the joint. Tissue still spans the joint continuously.
        if (_p[a].isAnchor && _p[b].isAnchor && _p[a].bone != _p[b].bone) return;

        list.Add(new DistConstraint
        {
            a          = a,
            b          = b,
            restLength = (_p[a].position - _p[b].position).magnitude,
        });
    }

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

        _proxCapVertIdx = surfList.Count;
        surfList.Add(-1);
        _distCapVertIdx = surfList.Count;
        surfList.Add(-1);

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
            int a = VI(ring,   side );
            int b = VI(ring,   sNext);
            int c = VI(ring+1, side );
            int d = VI(ring+1, sNext);
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }

        // Cap winding is the reverse of what SoftbodyCylinderV1 uses — that version
        // has both caps facing inward.
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_proxCapVertIdx);
            tris.Add(VI(0, side));
            tris.Add(VI(0, sNext));
        }

        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_distCapVertIdx);
            tris.Add(VI(ringCount - 1, sNext));
            tris.Add(VI(ringCount - 1, side));
        }

        _mesh = new Mesh { name = "SoftbodyLimbV1" };
        _mesh.vertices  = _vertBuf;
        _mesh.triangles = tris.ToArray();
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();

        var mf  = gameObject.AddComponent<MeshFilter>();
        mf.mesh = _mesh;

        var mr     = gameObject.AddComponent<MeshRenderer>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit")
                  ?? Shader.Find("Standard");
        mr.material = lit != null ? new Material(lit) : new Material(Shader.Find("Diffuse"));

        Debug.Log($"[LimbV1] verts={_vertBuf.Length}  tris={tris.Count / 3}");
    }

    // ── Gizmos ───────────────────────────────────────────────────────────────

    void OnDrawGizmosSelected()
    {
        if (_p == null) return;

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            Particle p = _p[GridIdx(ring, layer, side)];

            Gizmos.color = p.isAnchor
                ? (p.bone == boneA ? Color.red : Color.magenta)
                : (layer == layerCount - 1 ? Color.cyan : Color.yellow);
            Gizmos.DrawSphere(p.position, 0.02f);

            int sNext = (side + 1) % sideCount;
            Gizmos.color = p.isAnchor ? new Color(1f, 0.4f, 0.4f) : Color.white;

            Gizmos.DrawLine(p.position, _p[GridIdx(ring, layer, sNext)].position);
            if (ring + 1 < ringCount)
                Gizmos.DrawLine(p.position, _p[GridIdx(ring + 1, layer, side)].position);
            if (layer + 1 < layerCount)
                Gizmos.DrawLine(p.position, _p[GridIdx(ring, layer + 1, side)].position);
        }
    }
}
