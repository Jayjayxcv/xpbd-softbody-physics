using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V1 — PBD softbody cylinder with a rigid bone core.
///
/// Structure:
///   - ringCount rings along Y axis (bottom to top)
///   - Each ring has layerCount radial layers × sideCount angular segments
///   - Innermost boneLayers are the "bone": normal mass but very stiff internal
///     constraints (boneStiffness). They fall under gravity and interact with the
///     floor like soft particles, but maintain their shape relative to each other.
///   - Remaining layers are soft tissue (distanceStiffness, volumeStiffness)
///   - Outermost layer particles ARE the mesh vertices (no binding layer)
///   - Cap-centre positions are derived each frame from the ring centroids (not
///     physics particles) so the end caps track the cylinder as it moves
///
/// Cylindrical coordinate indexing:
///   ring  0 = bottom,  ringCount-1 = top
///   layer 0 = innermost (bone),  layerCount-1 = outermost (skin/mesh)
///   side  0..sideCount-1 going CCW when viewed from +Y
///
/// PBD loop each FixedUpdate:
///   1. Predict positions  (Verlet + gravity + damping)
///   2. Project distance constraints  ⎫
///      Project volume  constraints   ⎬  × solverIterations
///   3. Enforce ground plane
///   4. Commit positions
///   5. Write outer-layer particles + computed cap centres → mesh vertices
/// </summary>
public class SoftbodyCylinderV1 : MonoBehaviour
{
    [Header("Cylinder Shape")]
    public int   ringCount  = 6;       // rings along Y
    public int   sideCount  = 8;       // segments around the cylinder
    public int   layerCount = 3;       // total radial layers (bone + soft)
    public int   boneLayers = 1;       // innermost N layers treated as bone
    public float radius     = 0.5f;    // outer radius
    public float height     = 2.0f;    // total height

    [Header("Physics")]
    public float mass         = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 10;
    [Range(0f, 1f)] public float boneStiffness     = 1.0f;  // stiffness for bone-to-bone edges
    [Range(0f, 1f)] public float distanceStiffness = 0.8f;  // stiffness for soft tissue edges
    [Range(0f, 1f)] public float volumeStiffness   = 0.3f;

    [Header("Angular Damping")]
    [Tooltip("Fraction of whole-body angular velocity removed each step. " +
             "Reduces PBD constraint-order spin bias.")]
    [Range(0f, 1f)] public float angularDamp = 0.2f;

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3 position;
        public Vector3 prevPosition;
        public Vector3 predicted;
        public float   invMass;
        public bool    isBone;           // true → treated as bone (high stiffness constraints)
        public int     vertexIndex = -1; // index into mesh vertex buffer; -1 if not a mesh vertex
    }

    // ── Constraints ──────────────────────────────────────────────────────────

    // isBone: both endpoints are bone particles → use boneStiffness
    struct DistConstraint { public int a, b; public float restLength; public bool isBone; }
    struct VolConstraint  { public int p0, p1, p2, p3; public float restVolume; }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;

    Mesh      _mesh;
    Vector3[] _vertBuf;
    int[]     _surfaceParticleIndices;  // _p indices that map to mesh vertices, in vertex order
    int       _botCapVertIdx;           // index into _vertBuf for bottom cap centre
    int       _topCapVertIdx;           // index into _vertBuf for top    cap centre

    // ── Indexing ─────────────────────────────────────────────────────────────

    int GridIdx(int ring, int layer, int side) =>
        ring * (layerCount * sideCount) + layer * sideCount + side;

    bool IsBone(int layer) => layer < boneLayers;

    // ── Unity callbacks ──────────────────────────────────────────────────────

    void Start()
    {
        BuildParticles();
        BuildConstraints();
        BuildSurfaceMesh();

        int bone = 0, soft = 0;
        foreach (var p in _p) { if (p.isBone) bone++; else soft++; }
        Debug.Log($"[CylV1] bone={bone}  soft={soft}  " +
                  $"dist={_dist.Length}  vol={_vol.Length}  verts={_vertBuf.Length}");
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        PredictPositions(dt);
        for (int iter = 0; iter < solverIterations; iter++)
        {
            ProjectDistanceConstraints();
            ProjectVolumeConstraints();
        }
        ApplyGroundConstraint();
        CommitPositions();
        DampAngularVelocity();
        UpdateMesh();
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

            float   C    = len - _dist[i].restLength;
            Vector3 n    = d / len;
            float   wSum = a.invMass + b.invMass;
            if (wSum < 1e-7f) continue;

            float   k    = _dist[i].isBone ? boneStiffness : distanceStiffness;
            Vector3 corr = k * C / wSum * n;
            a.predicted -= a.invMass * corr;
            b.predicted += b.invMass * corr;
        }
    }

    void ProjectVolumeConstraints()
    {
        float k = volumeStiffness;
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

            float lam = -k * C / denom;
            p0.predicted += p0.invMass * lam * g0;
            p1.predicted += p1.invMass * lam * g1;
            p2.predicted += p2.invMass * lam * g2;
            p3.predicted += p3.invMass * lam * g3;
        }
    }

    void ApplyGroundConstraint()
    {
        foreach (var p in _p)
            if (p.invMass > 0f && p.predicted.y < 0f)
                p.predicted.y = 0f;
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

    void DampAngularVelocity()
    {
        if (angularDamp <= 0f) return;
        float dt = Time.fixedDeltaTime;
        if (dt < 1e-7f) return;

        Vector3 com = Vector3.zero;
        int     n   = 0;
        foreach (var p in _p) { if (p.invMass > 0f) { com += p.position; n++; } }
        if (n == 0) return;
        com /= n;

        Vector3 L   = Vector3.zero;
        float   Ixx = 0f, Iyy = 0f, Izz = 0f;
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            float   m = 1f / p.invMass;
            Vector3 r = p.position - com;
            Vector3 v = (p.position - p.prevPosition) / dt;
            L   += Vector3.Cross(r, v * m);
            Ixx += m * (r.y * r.y + r.z * r.z);
            Iyy += m * (r.x * r.x + r.z * r.z);
            Izz += m * (r.x * r.x + r.y * r.y);
        }

        Vector3 omega = new Vector3(
            Ixx > 1e-6f ? L.x / Ixx : 0f,
            Iyy > 1e-6f ? L.y / Iyy : 0f,
            Izz > 1e-6f ? L.z / Izz : 0f) * angularDamp;

        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            Vector3 r      = p.position - com;
            Vector3 rotVel = Vector3.Cross(omega, r);
            p.prevPosition += rotVel * dt;
        }
    }

    void UpdateMesh()
    {
        // Outer-layer particles → mesh vertices (world → local space).
        // Last two entries are -1 sentinels for the cap centres, handled below.
        for (int i = 0; i < _surfaceParticleIndices.Length - 2; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[_surfaceParticleIndices[i]].position);

        // Cap centres are not physics particles — derive them as the centroid
        // of the outer ring so they track the cylinder as it moves/deforms.
        Vector3 botCenter = Vector3.zero, topCenter = Vector3.zero;
        for (int side = 0; side < sideCount; side++)
        {
            botCenter += _p[GridIdx(0,            layerCount - 1, side)].position;
            topCenter += _p[GridIdx(ringCount - 1, layerCount - 1, side)].position;
        }
        _vertBuf[_botCapVertIdx] = transform.InverseTransformPoint(botCenter / sideCount);
        _vertBuf[_topCapVertIdx] = transform.InverseTransformPoint(topCenter / sideCount);

        _mesh.vertices = _vertBuf;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    Vector3 CylinderPos(int ring, int layer, int side)
    {
        float t     = ringCount > 1 ? (float)ring / (ringCount - 1) : 0.5f;
        float y     = (t - 0.5f) * height;
        float r     = radius * (float)(layer + 1) / layerCount;
        float angle = (float)side / sideCount * 2f * Mathf.PI;
        return transform.position + new Vector3(r * Mathf.Cos(angle), y, r * Mathf.Sin(angle));
    }

    void BuildParticles()
    {
        // No cap-centre particles in the physics array — caps are derived in UpdateMesh.
        _p = new Particle[ringCount * layerCount * sideCount];

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            Vector3 pos = CylinderPos(ring, layer, side);
            _p[GridIdx(ring, layer, side)] = new Particle
            {
                position     = pos,
                prevPosition = pos,
                predicted    = pos,
                invMass      = 1f / mass,   // all particles simulate normally
                isBone       = IsBone(layer),
            };
        }
    }

    void BuildConstraints()
    {
        var distList = new List<DistConstraint>();
        var volList  = new List<VolConstraint>();

        // ── Distance constraints ─────────────────────────────────────────────
        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int i     = GridIdx(ring, layer, side);
            int sNext = (side + 1) % sideCount;

            // Circumferential (ring edges — wrap around)
            AddEdge(distList, i, GridIdx(ring, layer, sNext));

            // Radial spokes (inner → outer)
            if (layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring, layer + 1, side));

            // Axial (bottom → top)
            if (ring + 1 < ringCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer, side));

            // Face diagonal: axial + circumferential
            if (ring + 1 < ringCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer, sNext));

            // Face diagonal: axial + radial
            if (ring + 1 < ringCount && layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, side));

            // Face diagonal: radial + circumferential
            if (layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring, layer + 1, sNext));

            // Body diagonal: all three axes (anti-inversion)
            if (ring + 1 < ringCount && layer + 1 < layerCount)
                AddEdge(distList, i, GridIdx(ring + 1, layer + 1, sNext));
        }

        // ── Volume constraints ───────────────────────────────────────────────
        for (int ring = 0; ring < ringCount - 1; ring++)
        for (int layer = 0; layer < layerCount - 1; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;

            int[] ci =
            {
                GridIdx(ring,   layer,   side ),   // 0
                GridIdx(ring,   layer,   sNext),   // 1
                GridIdx(ring,   layer+1, side ),   // 2
                GridIdx(ring,   layer+1, sNext),   // 3
                GridIdx(ring+1, layer,   side ),   // 4
                GridIdx(ring+1, layer,   sNext),   // 5
                GridIdx(ring+1, layer+1, side ),   // 6
                GridIdx(ring+1, layer+1, sNext),   // 7
            };

            // 6-tet decomposition sharing the 0-7 body diagonal (same as V6)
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
            a          = a,
            b          = b,
            restLength = (_p[a].position - _p[b].position).magnitude,
            isBone     = _p[a].isBone && _p[b].isBone,
        });

    void BuildSurfaceMesh()
    {
        var surfList = new List<int>();

        // Outer layer particles in ring-major order
        for (int ring = 0; ring < ringCount; ring++)
        for (int side = 0; side < sideCount; side++)
        {
            int pi = GridIdx(ring, layerCount - 1, side);
            _p[pi].vertexIndex = surfList.Count;
            surfList.Add(pi);
        }

        // Cap-centre vertices are appended last; positions computed in UpdateMesh
        _botCapVertIdx = surfList.Count;
        surfList.Add(-1);   // sentinel — no particle, position set per-frame
        _topCapVertIdx = surfList.Count;
        surfList.Add(-1);

        _surfaceParticleIndices = surfList.ToArray();
        _vertBuf = new Vector3[surfList.Count];

        // Initial positions (cap centres at ring centroid)
        for (int i = 0; i < surfList.Count - 2; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[surfList[i]].position);

        Vector3 botC = Vector3.zero, topC = Vector3.zero;
        for (int side = 0; side < sideCount; side++)
        {
            botC += _p[GridIdx(0,             layerCount - 1, side)].position;
            topC += _p[GridIdx(ringCount - 1, layerCount - 1, side)].position;
        }
        _vertBuf[_botCapVertIdx] = transform.InverseTransformPoint(botC / sideCount);
        _vertBuf[_topCapVertIdx] = transform.InverseTransformPoint(topC / sideCount);

        // Helpers
        int VI(int ring, int side) => _p[GridIdx(ring, layerCount - 1, side)].vertexIndex;

        var tris = new List<int>();

        // Side surface quads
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

        // Bottom cap
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_botCapVertIdx);
            tris.Add(VI(0, sNext));
            tris.Add(VI(0, side));
        }

        // Top cap
        for (int side = 0; side < sideCount; side++)
        {
            int sNext = (side + 1) % sideCount;
            tris.Add(_topCapVertIdx);
            tris.Add(VI(ringCount - 1, side));
            tris.Add(VI(ringCount - 1, sNext));
        }

        _mesh = new Mesh { name = "SoftbodyCylV1" };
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

        Debug.Log($"[CylV1] verts={_vertBuf.Length}  tris={tris.Count / 3}");
    }

    // ── Gizmos ───────────────────────────────────────────────────────────────

    void OnDrawGizmosSelected()
    {
        if (_p == null) return;

        for (int ring = 0; ring < ringCount; ring++)
        for (int layer = 0; layer < layerCount; layer++)
        for (int side = 0; side < sideCount; side++)
        {
            int      i    = GridIdx(ring, layer, side);
            Particle p    = _p[i];
            bool     bone = p.isBone;
            bool     skin = (layer == layerCount - 1);

            Gizmos.color = bone ? Color.red : skin ? Color.cyan : Color.yellow;
            Gizmos.DrawSphere(p.position, 0.02f);

            int sNext = (side + 1) % sideCount;
            Gizmos.color = bone ? new Color(1f, 0.4f, 0.4f) : Color.white;

            Gizmos.DrawLine(p.position, _p[GridIdx(ring, layer, sNext)].position);
            if (ring + 1 < ringCount)
                Gizmos.DrawLine(p.position, _p[GridIdx(ring + 1, layer, side)].position);
            if (layer + 1 < layerCount)
                Gizmos.DrawLine(p.position, _p[GridIdx(ring, layer + 1, side)].position);
        }
    }
}
