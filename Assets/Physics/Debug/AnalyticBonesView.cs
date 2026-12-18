using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// Builds the knee's analytic bones and shows them, for visual reads.
    ///
    /// The meshes are made from the surface query itself (SurfaceNets), so the picture is the
    /// surface tissue will touch. Works in edit mode too, posed at `previewFlexion`, so a
    /// still read needs no play mode. In play mode a pose driver (KneePoseDriver) can feed
    /// it the rig's Transforms through SetPose instead.
    ///
    /// The bone set it owns is the one the solver will query: `Set`.
    /// </summary>
    [ExecuteAlways]
    public class AnalyticBonesView : MonoBehaviour
    {
        public KneeDimensions dimensions = new KneeDimensions();

        [Header("Pose when nothing drives it")]
        [Range(-5f, 140f)] public float previewFlexion = 0f;

        [Header("Display")]
        [Tooltip("Grid spacing of the display mesh, in metres. Smaller shows sharper edges and takes longer to build.")]
        [Range(0.001f, 0.006f)] public float cellSize = 0.002f;
        [Tooltip("Give each piece of a bone its own colour, to see what the smooth union joined.")]
        public bool colourByPiece;
        public bool showFemur = true, showTibia = true, showPatella = true;

        [Header("Probe (drag this Transform around; shown in the Scene view)")]
        public Transform probe;
        public string probeBone;
        public string probePiece;
        public float  probeDistanceMm;

        [Header("Readouts")]
        public string status;
        public float  flexion;

        public AnalyticBoneSet Set { get; private set; }

        static readonly Color Bone = new Color(0.92f, 0.88f, 0.78f);
        static readonly Color[] PieceColours =
        {
            new Color(0.92f, 0.88f, 0.78f), new Color(0.85f, 0.50f, 0.45f), new Color(0.45f, 0.65f, 0.90f),
        };

        readonly List<GameObject> _bones = new List<GameObject>();
        readonly List<Object> _owned = new List<Object>();   // meshes and materials to clean up
        bool _dirty = true, _driven;
        bool _builtColourByPiece;

        void OnEnable()  { _dirty = true; _driven = false; }
        void OnDisable() => Clear();

        void OnValidate()
        {
            _dirty = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();   // edit mode only updates when asked
#endif
        }

        /// <summary>Called by a pose driver each frame, per bone, with the rig's world pose.</summary>
        public void SetPose(int body, Vector3 position, Quaternion rotation)
        {
            if (Set == null) Rebuild();
            _driven = true;
            Set.position[body] = position;
            Set.rotation[body] = rotation;
            if (body < _bones.Count) _bones[body].transform.SetPositionAndRotation(position, rotation);
        }

        void Update()
        {
            if (_dirty || Set == null || colourByPiece != _builtColourByPiece) Rebuild();

            if (!(Application.isPlaying && _driven))
            {
                flexion = KneeRig.Pose(Set, dimensions, previewFlexion, transform.position, transform.rotation);
                for (int body = 0; body < _bones.Count; body++)
                    _bones[body].transform.SetPositionAndRotation(Set.position[body], Set.rotation[body]);
            }

            bool[] show = { showFemur, showTibia, showPatella };
            for (int body = 0; body < _bones.Count; body++)
                if (_bones[body].activeSelf != show[body]) _bones[body].SetActive(show[body]);
        }

        void Rebuild()
        {
            Clear();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Set = KneeBones.Build(dimensions);
            KneeRig.Pose(Set, dimensions, previewFlexion, transform.position, transform.rotation);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            int triangles = 0;

            for (int body = 0; body < Set.BodyCount; body++)
            {
                SurfaceNets.Result net = SurfaceNets.Build(Set, body, cellSize);
                int pieceCount = Set.bodies[body].pieceCount;

                // One sub-mesh per piece, so pieces can be coloured apart.
                var mesh = new Mesh { name = KneeBones.BodyNames[body], indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(net.vertices);
                mesh.SetNormals(net.normals);
                mesh.subMeshCount = pieceCount;
                var perPiece = new List<int>[pieceCount];
                for (int p = 0; p < pieceCount; p++) perPiece[p] = new List<int>();
                for (int t = 0; t < net.triangles.Count; t += 3)
                {
                    List<int> target = perPiece[net.pieces[net.triangles[t]]];
                    target.Add(net.triangles[t]); target.Add(net.triangles[t + 1]); target.Add(net.triangles[t + 2]);
                }
                for (int p = 0; p < pieceCount; p++) mesh.SetTriangles(perPiece[p], p);
                mesh.RecalculateBounds();
                triangles += net.triangles.Count / 3;

                var materials = new Material[pieceCount];
                for (int p = 0; p < pieceCount; p++)
                {
                    materials[p] = new Material(lit) { hideFlags = HideFlags.DontSave };
                    materials[p].color = colourByPiece ? PieceColours[p % PieceColours.Length] : Bone;
                    _owned.Add(materials[p]);
                }
                _owned.Add(mesh);

                var go = new GameObject(KneeBones.BodyNames[body] + " (analytic)") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(Set.position[body], Set.rotation[body]);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = materials;
                _bones.Add(go);
            }

            _dirty = false;
            _builtColourByPiece = colourByPiece;
            status = $"{triangles:N0} triangles at {cellSize * 1000f:F1} mm cells, built in {clock.ElapsedMilliseconds} ms";
        }

        void Clear()
        {
            foreach (GameObject go in _bones) Remove(go);
            foreach (Object o in _owned) Remove(o);
            _bones.Clear(); _owned.Clear();
            // Anything left over from before a script reload.
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).name.EndsWith(" (analytic)")) Remove(transform.GetChild(i).gameObject);
        }

        static void Remove(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void OnDrawGizmos()
        {
            if (probe == null || Set == null) return;
            var hint = new SubstrateHint();
            if (!AnalyticBones.SampleNearest(Set, probe.position, null, ref hint, out SurfaceSample s)) return;

            probeBone = KneeBones.BodyNames[s.body];
            probePiece = KneeBones.PieceNames[s.body][s.element];
            probeDistanceMm = s.signedDist * 1000f;

            Gizmos.color = s.signedDist >= 0f ? Color.green : Color.red;
            Gizmos.DrawLine(probe.position, s.point);
            Gizmos.DrawSphere(s.point, 0.0015f);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(s.point, s.point + s.normal * 0.02f);
        }
    }
}
