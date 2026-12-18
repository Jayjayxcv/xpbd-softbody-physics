using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V6 — PBD softbody on an empty GameObject. No source mesh required.
///
/// A grid of particles is spawned procedurally, centred on the GameObject's
/// world position at Start().
///
/// Particle roles:
///   Inside  — fully interior to the grid; distance + volume constraints.
///   Surface — on the outer shell of the grid; distance constraints only.
///              Surface particles ARE the mesh vertices — their positions are
///              written directly to the mesh each frame.  No binding layer.
///
/// PBD loop each FixedUpdate:
///   1. Predict positions  (Verlet + gravity + damping)
///   2. Project distance constraints  ⎫
///      Project volume  constraints   ⎬  × solverIterations
///   3. Enforce ground plane
///   4. Commit positions
///   5. Write surface particles → mesh vertices
/// </summary>
public class SoftbodyVolumeGridV6 : MonoBehaviour
{
    [Header("Grid Settings")]
    public Vector3Int resolution  = new Vector3Int(8, 8, 8);
    public float      spacing     = 0.15f;

    [Header("Physics")]
    public float mass         = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 10;
    [Range(0f, 1f)] public float distanceStiffness = 0.8f;
    [Range(0f, 1f)] public float volumeStiffness   = 0.3f;

    [Header("Angular Damping")]
    [Tooltip("Fraction of whole-body angular velocity removed each physics step. " +
             "Eliminates the slow spin caused by PBD constraint-order bias.")]
    [Range(0f, 1f)] public float angularDamp = 0.2f;

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3 position;
        public Vector3 prevPosition;
        public Vector3 predicted;
        public float   invMass;
        public bool    inside;           // true → fully interior; volume constraints apply
        public int     vertexIndex = -1; // index into mesh vertex array; -1 if inside
    }

    // ── Constraints ──────────────────────────────────────────────────────────

    struct DistConstraint { public int a, b; public float restLength; }
    struct VolConstraint  { public int p0, p1, p2, p3; public float restVolume; }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;

    Mesh      _mesh;
    Vector3[] _vertBuf;
    int[]     _surfaceIndices; // _p indices of surface particles, in vertex order

    static readonly Vector3Int[] CellCorners =
    {
        new(0,0,0), new(1,0,0), new(0,1,0), new(1,1,0),
        new(0,0,1), new(1,0,1), new(0,1,1), new(1,1,1),
    };

    // 6-tet decomposition sharing the 0-7 body diagonal; all positive signed volume.
    static readonly int[,] TetCorners =
    {
        { 0, 1, 3, 7 }, { 0, 3, 2, 7 }, { 0, 2, 6, 7 },
        { 0, 6, 4, 7 }, { 0, 4, 5, 7 }, { 0, 5, 1, 7 },
    };

    // ── Unity callbacks ──────────────────────────────────────────────────────

    void Start()
    {
        BuildParticles();
        BuildConstraints();
        BuildSurfaceMesh();  // also adds MeshFilter + MeshRenderer

        int inside = 0, surface = 0;
        foreach (var p in _p) { if (p.inside) inside++; else surface++; }
        Debug.Log($"[V6] inside={inside}  surface={surface}  " +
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
        float k = distanceStiffness;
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

    // Computes the body's angular velocity around its centre of mass and removes
    // angularDamp fraction of it from every particle's implicit velocity.
    // This kills the slow persistent spin caused by Gauss-Seidel ordering bias.
    void DampAngularVelocity()
    {
        if (angularDamp <= 0f) return;
        float dt = Time.fixedDeltaTime;
        if (dt < 1e-7f) return;

        // Centre of mass position
        Vector3 com = Vector3.zero;
        int     n   = 0;
        foreach (var p in _p) { if (p.invMass > 0f) { com += p.position; n++; } }
        if (n == 0) return;
        com /= n;

        // Angular momentum  L = Σ rᵢ × (mᵢ vᵢ)
        // Inertia tensor     I (diagonal approximation — sufficient for a blob)
        //   Ixx = Σ mᵢ (ry² + rz²)
        //   Iyy = Σ mᵢ (rx² + rz²)
        //   Izz = Σ mᵢ (rx² + ry²)
        Vector3 L   = Vector3.zero;
        float   Ixx = 0f, Iyy = 0f, Izz = 0f;
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            float   m  = 1f / p.invMass;
            Vector3 r  = p.position - com;
            Vector3 v  = (p.position - p.prevPosition) / dt;
            L   += Vector3.Cross(r, v * m);
            Ixx += m * (r.y * r.y + r.z * r.z);
            Iyy += m * (r.x * r.x + r.z * r.z);
            Izz += m * (r.x * r.x + r.y * r.y);
        }

        // ω = I⁻¹ L  (each axis independently — diagonal approximation)
        Vector3 omega = new Vector3(
            Ixx > 1e-6f ? L.x / Ixx : 0f,
            Iyy > 1e-6f ? L.y / Iyy : 0f,
            Izz > 1e-6f ? L.z / Izz : 0f) * angularDamp;

        // Subtract ω × r from each particle's implicit velocity by
        // advancing prevPosition forward by the rotational displacement.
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
        // Particles are in world space; mesh vertices must be in local space.
        for (int i = 0; i < _surfaceIndices.Length; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[_surfaceIndices[i]].position);
        _mesh.vertices = _vertBuf;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    int Idx(int x, int y, int z) =>
        x + resolution.x * (y + resolution.y * z);

    bool IsSurface(int x, int y, int z) =>
        x == 0 || x == resolution.x - 1 ||
        y == 0 || y == resolution.y - 1 ||
        z == 0 || z == resolution.z - 1;

    void BuildParticles()
    {
        int n = resolution.x * resolution.y * resolution.z;
        _p = new Particle[n];

        // Centre grid on the GameObject's world position.
        Vector3 origin = transform.position - 0.5f * new Vector3(
            (resolution.x - 1) * spacing,
            (resolution.y - 1) * spacing,
            (resolution.z - 1) * spacing);

        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            Vector3 pos = origin + new Vector3(x, y, z) * spacing;
            _p[Idx(x, y, z)] = new Particle
            {
                position     = pos,
                prevPosition = pos,
                predicted    = pos,
                invMass      = 1f / mass,
                inside       = !IsSurface(x, y, z),
            };
        }
    }

    void BuildConstraints()
    {
        var distList = new List<DistConstraint>();
        var volList  = new List<VolConstraint>();

        // ── Distance constraints: all neighbouring pairs ──────────────────────
        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            int i = Idx(x, y, z);
            // Axis-aligned edges (+direction only to avoid duplicates)
            if (x + 1 < resolution.x) AddEdge(distList, i, Idx(x+1, y,   z  ));
            if (y + 1 < resolution.y) AddEdge(distList, i, Idx(x,   y+1, z  ));
            if (z + 1 < resolution.z) AddEdge(distList, i, Idx(x,   y,   z+1));
            // Face diagonals (shear resistance)
            if (x+1 < resolution.x && y+1 < resolution.y) AddEdge(distList, i, Idx(x+1, y+1, z  ));
            if (x+1 < resolution.x && z+1 < resolution.z) AddEdge(distList, i, Idx(x+1, y,   z+1));
            if (y+1 < resolution.y && z+1 < resolution.z) AddEdge(distList, i, Idx(x,   y+1, z+1));
            // Body diagonals (anti-inversion — prevent cells folding inside-out)
            if (x+1 < resolution.x && y+1 < resolution.y && z+1 < resolution.z)
            {
                AddEdge(distList, Idx(x,   y,   z  ), Idx(x+1, y+1, z+1));
                AddEdge(distList, Idx(x+1, y,   z  ), Idx(x,   y+1, z+1));
                AddEdge(distList, Idx(x,   y+1, z  ), Idx(x+1, y,   z+1));
                AddEdge(distList, Idx(x+1, y+1, z  ), Idx(x,   y,   z+1));
            }
        }

        // ── Volume constraints: inside-only tets ─────────────────────────────
        for (int x = 0; x < resolution.x - 1; x++)
        for (int y = 0; y < resolution.y - 1; y++)
        for (int z = 0; z < resolution.z - 1; z++)
        {
            int[] ci = new int[8];
            for (int c = 0; c < 8; c++)
                ci[c] = Idx(x + CellCorners[c].x,
                            y + CellCorners[c].y,
                            z + CellCorners[c].z);

            for (int t = 0; t < 6; t++)
            {
                int i0 = ci[TetCorners[t, 0]], i1 = ci[TetCorners[t, 1]];
                int i2 = ci[TetCorners[t, 2]], i3 = ci[TetCorners[t, 3]];

                // Apply volume constraints to ALL cells, including those with
                // surface particles.  Surface cells had no volume constraint
                // before and could invert freely — this is the root cause of
                // the folding.  Inside-only was an unnecessary restriction.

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
        });

    void BuildSurfaceMesh()
    {
        // ── Assign vertex indices to surface particles ────────────────────────
        var surfList = new List<int>();
        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            if (!IsSurface(x, y, z)) continue;
            int pi = Idx(x, y, z);
            _p[pi].vertexIndex = surfList.Count;
            surfList.Add(pi);
        }

        _surfaceIndices = surfList.ToArray();
        _vertBuf = new Vector3[surfList.Count];
        // Initial vertices in local space (particles are world-space).
        for (int i = 0; i < _surfaceIndices.Length; i++)
            _vertBuf[i] = transform.InverseTransformPoint(_p[_surfaceIndices[i]].position);

        // ── Triangulate the 6 faces ───────────────────────────────────────────
        // Each face is a grid of quads.  For each quad (a,b,c,d):
        //   tri1 = (a,b,c)   tri2 = (b,d,c)
        // (a,b,c,d) ordering is chosen per-face so that
        //   (b-a) × (c-a) points outward.  Verified analytically below.
        //
        //  Face    Normal  a               b               c               d
        //  X=0     -X      (0,y,z)         (0,y,z+1)       (0,y+1,z)       (0,y+1,z+1)
        //  X=max   +X      (xm,y,z)        (xm,y+1,z)      (xm,y,z+1)      (xm,y+1,z+1)
        //  Y=0     -Y      (x,0,z)         (x+1,0,z)       (x,0,z+1)       (x+1,0,z+1)
        //  Y=max   +Y      (x,ym,z)        (x,ym,z+1)      (x+1,ym,z)      (x+1,ym,z+1)
        //  Z=0     -Z      (x,y,0)         (x,y+1,0)       (x+1,y,0)       (x+1,y+1,0)
        //  Z=max   +Z      (x,y,zm)        (x+1,y,zm)      (x,y+1,zm)      (x+1,y+1,zm)

        int VI(int x, int y, int z) => _p[Idx(x, y, z)].vertexIndex;

        var tris = new List<int>();
        void AddQuad(int a, int b, int c, int d)
        {
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }

        int xm = resolution.x - 1;
        int ym = resolution.y - 1;
        int zm = resolution.z - 1;

        // X=0  (-X normal)
        for (int y = 0; y < ym; y++)
        for (int z = 0; z < zm; z++)
            AddQuad(VI(0, y, z), VI(0, y, z+1), VI(0, y+1, z), VI(0, y+1, z+1));

        // X=max (+X normal)
        for (int y = 0; y < ym; y++)
        for (int z = 0; z < zm; z++)
            AddQuad(VI(xm, y, z), VI(xm, y+1, z), VI(xm, y, z+1), VI(xm, y+1, z+1));

        // Y=0  (-Y normal)
        for (int x = 0; x < xm; x++)
        for (int z = 0; z < zm; z++)
            AddQuad(VI(x, 0, z), VI(x+1, 0, z), VI(x, 0, z+1), VI(x+1, 0, z+1));

        // Y=max (+Y normal)
        for (int x = 0; x < xm; x++)
        for (int z = 0; z < zm; z++)
            AddQuad(VI(x, ym, z), VI(x, ym, z+1), VI(x+1, ym, z), VI(x+1, ym, z+1));

        // Z=0  (-Z normal)
        for (int x = 0; x < xm; x++)
        for (int y = 0; y < ym; y++)
            AddQuad(VI(x, y, 0), VI(x, y+1, 0), VI(x+1, y, 0), VI(x+1, y+1, 0));

        // Z=max (+Z normal)
        for (int x = 0; x < xm; x++)
        for (int y = 0; y < ym; y++)
            AddQuad(VI(x, y, zm), VI(x+1, y, zm), VI(x, y+1, zm), VI(x+1, y+1, zm));

        // ── Assemble mesh ─────────────────────────────────────────────────────
        _mesh = new Mesh { name = "SoftbodyV6" };
        _mesh.vertices  = _vertBuf;
        _mesh.triangles = tris.ToArray();
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();

        var mf  = gameObject.AddComponent<MeshFilter>();
        mf.mesh = _mesh;

        var mr      = gameObject.AddComponent<MeshRenderer>();
        // Unity 6 uses URP by default; fall back to Built-in if needed.
        Shader lit  = Shader.Find("Universal Render Pipeline/Lit")
                   ?? Shader.Find("Standard");
        mr.material = lit != null ? new Material(lit) : new Material(Shader.Find("Diffuse"));

        Debug.Log($"[V6] surface={_surfaceIndices.Length} verts  " +
                  $"tris={tris.Count / 3}  inside={_p.Length - _surfaceIndices.Length}");
    }

    // ── Gizmos ───────────────────────────────────────────────────────────────

    void OnDrawGizmosSelected()
    {
        if (_p == null) return;
        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            int      i = Idx(x, y, z);
            Particle p = _p[i];
            Gizmos.color = p.inside ? Color.yellow : Color.cyan;
            Gizmos.DrawSphere(p.position, spacing * 0.08f);

            void DrawEdge(int ni)
            {
                if (ni < 0 || ni >= _p.Length) return;
                Particle nb = _p[ni];
                Gizmos.color = (p.inside && nb.inside)   ? Color.yellow
                             : (!p.inside && !nb.inside) ? Color.cyan
                             : new Color(0.4f, 0.9f, 0.4f);
                Gizmos.DrawLine(p.position, nb.position);
            }

            if (x+1 < resolution.x) DrawEdge(Idx(x+1, y,   z  ));
            if (y+1 < resolution.y) DrawEdge(Idx(x,   y+1, z  ));
            if (z+1 < resolution.z) DrawEdge(Idx(x,   y,   z+1));
            // Body diagonals — drawn in red
            if (x+1 < resolution.x && y+1 < resolution.y && z+1 < resolution.z)
            {
                Gizmos.color = new Color(1f, 0.3f, 0.3f);
                Gizmos.DrawLine(_p[i].position, _p[Idx(x+1, y+1, z+1)].position);
                Gizmos.DrawLine(_p[Idx(x+1,y,z)].position, _p[Idx(x, y+1, z+1)].position);
                Gizmos.DrawLine(_p[Idx(x,y+1,z)].position, _p[Idx(x+1, y, z+1)].position);
                Gizmos.DrawLine(_p[Idx(x+1,y+1,z)].position, _p[Idx(x, y, z+1)].position);
            }
        }
    }
}
