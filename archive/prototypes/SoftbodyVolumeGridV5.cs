using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V5 — True PBD softbody with mesh deformation.
///
/// Particle types:
///   Inside  — fully simulated; participate in distance AND volume constraints.
///   Outside — fully simulated; participate in distance constraints only.
///             Tethered to inside particles via boundary edges, so they move
///             with the body. Surface vertices bound to both inside and outside
///             particles get balanced influence from each side, eliminating
///             the spikes that arise when all binding particles are on one side.
///
/// PBD loop each step:
///   1. Predict positions (gravity + damping via Verlet velocity).
///   2. Project distance constraints   ⎫
///      Project volume constraints     ⎬  repeated solverIterations times
///   3. Enforce ground plane.
///   4. Update positions.
///   5. Update mesh vertices.
///
/// Mesh binding:
///   For each vertex, the k nearest particles (inside or outside) are found
///   at Start(). Weights are inverse-distance-squared, normalised to sum to 1.
///   A rest offset guarantees zero error in the initial pose.
///   Each frame: worldPos = sum(w_i * particle[i].position) + offset
/// </summary>
public class SoftbodyVolumeGridV5 : MonoBehaviour
{
    [Header("Grid Settings")]
    public Vector3Int resolution = new Vector3Int(8, 8, 8);
    public float spacing = 0.15f;   // must extend grid slightly beyond the mesh surface

    [Header("Physics")]
    public float mass         = 1f;
    public float gravity      = -9.81f;
    public float velocityDamp = 0.99f;

    [Header("Constraints")]
    [Range(1, 40)]  public int   solverIterations  = 10;
    [Range(0f, 1f)] public float distanceStiffness = 0.8f;
    [Range(0f, 1f)] public float volumeStiffness   = 0.3f;

    [Header("Mesh Deformation")]
    [Range(1, 32)] public int kNearest = 8;

    [Header("Mesh Source")]
    public MeshFilter   meshFilter;
    public MeshCollider meshCollider;

    // ── Particle ─────────────────────────────────────────────────────────────

    class Particle
    {
        public Vector3 position;
        public Vector3 prevPosition;
        public Vector3 predicted;
        public float   invMass;
        public bool    inside;   // true → also participates in volume constraints
    }

    // ── Constraints ──────────────────────────────────────────────────────────

    struct DistConstraint
    {
        public int   a, b;
        public float restLength;
    }

    struct VolConstraint
    {
        public int   p0, p1, p2, p3;
        public float restVolume;
    }

    // ── Mesh binding ─────────────────────────────────────────────────────────

    struct VertexBinding
    {
        public int[]   indices;
        public float[] weights;
        public Vector3 offset;   // restVertexWorldPos − sum(w_i · restParticlePos_i)
    }

    // ── State ────────────────────────────────────────────────────────────────

    Particle[]       _p;
    DistConstraint[] _dist;
    VolConstraint[]  _vol;
    VertexBinding[]  _bindings;
    Mesh             _deformMesh;
    Vector3[]        _vertBuf;

    static readonly Vector3Int[] CellCorners =
    {
        new(0,0,0), new(1,0,0), new(0,1,0), new(1,1,0),
        new(0,0,1), new(1,0,1), new(0,1,1), new(1,1,1),
    };

    // 6-tet decomposition sharing the 0–7 body diagonal; all positive signed volume.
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
        BuildVertexBindings();

        int inside = 0, outside = 0;
        foreach (var p in _p) { if (p.inside) inside++; else outside++; }
        Debug.Log($"[V5] inside={inside} outside={outside}  dist={_dist.Length}  vol={_vol.Length}  verts={_bindings.Length}");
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
        UpdatePositions();
        UpdateMesh();
    }

    // ── PBD steps ────────────────────────────────────────────────────────────

    void PredictPositions(float dt)
    {
        // All particles simulate — outside particles are tethered to inside ones
        // via boundary distance constraints and so follow the body naturally.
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

    void UpdatePositions()
    {
        foreach (var p in _p)
        {
            if (p.invMass == 0f) continue;
            p.prevPosition = p.position;
            p.position     = p.predicted;
        }
    }

    void UpdateMesh()
    {
        Transform t = meshFilter.transform;
        for (int vi = 0; vi < _bindings.Length; vi++)
        {
            ref VertexBinding b = ref _bindings[vi];
            Vector3 worldPos = b.offset;
            for (int j = 0; j < b.indices.Length; j++)
                worldPos += b.weights[j] * _p[b.indices[j]].position;
            _vertBuf[vi] = t.InverseTransformPoint(worldPos);
        }
        _deformMesh.vertices = _vertBuf;
        _deformMesh.RecalculateNormals();
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    int Idx(int x, int y, int z) =>
        x + resolution.x * (y + resolution.y * z);

    void BuildParticles()
    {
        int n = resolution.x * resolution.y * resolution.z;
        _p = new Particle[n];

        Vector3 origin = meshCollider.bounds.center
                       - 0.5f * new Vector3(
                           (resolution.x - 1) * spacing,
                           (resolution.y - 1) * spacing,
                           (resolution.z - 1) * spacing);

        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            Vector3 pos    = origin + new Vector3(x, y, z) * spacing;
            bool    inside = PointInsideMesh(pos);
            _p[Idx(x, y, z)] = new Particle
            {
                position     = pos,
                prevPosition = pos,
                predicted    = pos,
                invMass      = 1f / mass,   // all particles simulate
                inside       = inside,
            };
        }
    }

    void BuildConstraints()
    {
        var distList = new List<DistConstraint>();
        var volList  = new List<VolConstraint>();

        // Distance constraints: all neighbouring pairs (inside-inside, inside-outside,
        // outside-outside). Outside particles are tethered by boundary edges.
        for (int x = 0; x < resolution.x; x++)
        for (int y = 0; y < resolution.y; y++)
        for (int z = 0; z < resolution.z; z++)
        {
            int i = Idx(x, y, z);
            // +direction only to avoid duplicate edges
            if (x + 1 < resolution.x) AddEdge(distList, i, Idx(x+1, y,   z  ));
            if (y + 1 < resolution.y) AddEdge(distList, i, Idx(x,   y+1, z  ));
            if (z + 1 < resolution.z) AddEdge(distList, i, Idx(x,   y,   z+1));

            // Face diagonals (shear resistance)
            if (x+1 < resolution.x && y+1 < resolution.y) AddEdge(distList, i, Idx(x+1, y+1, z  ));
            if (x+1 < resolution.x && z+1 < resolution.z) AddEdge(distList, i, Idx(x+1, y,   z+1));
            if (y+1 < resolution.y && z+1 < resolution.z) AddEdge(distList, i, Idx(x,   y+1, z+1));
        }

        // Volume constraints: inside particles only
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
                int i0 = ci[TetCorners[t, 0]]; int i1 = ci[TetCorners[t, 1]];
                int i2 = ci[TetCorners[t, 2]]; int i3 = ci[TetCorners[t, 3]];

                if (!_p[i0].inside || !_p[i1].inside ||
                    !_p[i2].inside || !_p[i3].inside) continue;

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
        list.Add(new DistConstraint
        {
            a          = a,
            b          = b,
            restLength = (_p[a].position - _p[b].position).magnitude,
        });
    }

    void BuildVertexBindings()
    {
        _deformMesh = meshFilter.mesh;
        Vector3[] localVerts = _deformMesh.vertices;
        int       vertCount  = localVerts.Length;

        _bindings = new VertexBinding[vertCount];
        _vertBuf  = new Vector3[vertCount];

        int k = Mathf.Min(kNearest, _p.Length);
        Transform t = meshFilter.transform;

        float[] bestDist = new float[k];
        int[]   bestIdx  = new int[k];

        for (int vi = 0; vi < vertCount; vi++)
        {
            Vector3 worldPos = t.TransformPoint(localVerts[vi]);

            for (int j = 0; j < k; j++) { bestDist[j] = float.MaxValue; bestIdx[j] = -1; }

            for (int pi = 0; pi < _p.Length; pi++)
            {
                float d = (worldPos - _p[pi].position).sqrMagnitude;
                for (int j = 0; j < k; j++)
                {
                    if (d < bestDist[j])
                    {
                        for (int s = k - 1; s > j; s--)
                        {
                            bestDist[s] = bestDist[s - 1];
                            bestIdx[s]  = bestIdx[s - 1];
                        }
                        bestDist[j] = d;
                        bestIdx[j]  = pi;
                        break;
                    }
                }
            }

            float[] w   = new float[k];
            float   sum = 0f;
            for (int j = 0; j < k; j++)
            {
                w[j]  = bestDist[j] > 1e-8f ? 1f / bestDist[j] : 1e8f;
                sum  += w[j];
            }
            for (int j = 0; j < k; j++) w[j] /= sum;

            Vector3 restBlend = Vector3.zero;
            for (int j = 0; j < k; j++)
                restBlend += w[j] * _p[bestIdx[j]].position;

            _bindings[vi] = new VertexBinding
            {
                indices = (int[])bestIdx.Clone(),
                weights = w,
                offset  = worldPos - restBlend,
            };
        }
    }

    // ── Mesh inside-test (Möller–Trumbore) ───────────────────────────────────

    bool PointInsideMesh(Vector3 point)
    {
        Mesh      mesh  = meshFilter.sharedMesh;
        Vector3[] verts = mesh.vertices;
        int[]     tris  = mesh.triangles;
        int       hits  = 0;
        Vector3   dir   = Vector3.right;

        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 v0 = meshFilter.transform.TransformPoint(verts[tris[i    ]]);
            Vector3 v1 = meshFilter.transform.TransformPoint(verts[tris[i + 1]]);
            Vector3 v2 = meshFilter.transform.TransformPoint(verts[tris[i + 2]]);
            if (RayIntersectsTriangle(point, dir, v0, v1, v2)) hits++;
        }
        return (hits & 1) == 1;
    }

    bool RayIntersectsTriangle(Vector3 o, Vector3 d,
                                Vector3 v0, Vector3 v1, Vector3 v2)
    {
        const float EPS = 1e-6f;
        Vector3 e1 = v1 - v0, e2 = v2 - v0;
        Vector3 h  = Vector3.Cross(d, e2);
        float   a  = Vector3.Dot(e1, h);
        if (a > -EPS && a < EPS) return false;
        float   f  = 1f / a;
        Vector3 s  = o - v0;
        float   u  = f * Vector3.Dot(s, h);
        if (u < 0f || u > 1f) return false;
        Vector3 q  = Vector3.Cross(s, e1);
        float   v  = f * Vector3.Dot(d, q);
        if (v < 0f || u + v > 1f) return false;
        return f * Vector3.Dot(e2, q) > EPS;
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

            // Edges: yellow for inside-inside, cyan for boundary, grey for outside-outside
            void DrawEdge(int ni)
            {
                if (ni < 0 || ni >= _p.Length) return;
                Particle nb = _p[ni];
                Gizmos.color = (p.inside && nb.inside) ? Color.yellow
                             : (!p.inside && !nb.inside) ? Color.grey
                             : Color.cyan;
                Gizmos.DrawLine(p.position, nb.position);
            }

            if (x+1 < resolution.x) DrawEdge(Idx(x+1, y,   z  ));
            if (y+1 < resolution.y) DrawEdge(Idx(x,   y+1, z  ));
            if (z+1 < resolution.z) DrawEdge(Idx(x,   y,   z+1));
        }
    }
}
