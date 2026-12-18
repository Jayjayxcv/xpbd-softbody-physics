using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The 4b-2b scene: a pad of soft tissue on the knee's analytic bones, held there by the
    /// contact constraint. Built by ContactScenario, the same code the headless tests run.
    ///
    /// The bones are the AnalyticBonesView's own set, so the surface drawn is the surface
    /// the solver queries. Each scene poses the straight knee so that the pad's starting
    /// spot sits at the world origin.
    ///
    /// Physics runs at a fixed 30 Hz, N substeps each, from a time accumulator, and
    /// rendering interpolates between the last two substep states. `playbackSpeed` slows
    /// the clock the simulation is fed, for watching; it does not change the simulation.
    ///
    /// A particle is told one bone here, so no scene crosses from femur to tibia. That is
    /// the joint-line hand-off, step 4b-5.
    /// </summary>
    public class XpbdContactDemo : MonoBehaviour
    {
        public ContactScenarioSettings settings = new ContactScenarioSettings();

        [Tooltip("The bones the pad touches. Left empty, the one on this object is used.")]
        public AnalyticBonesView bones;

        [Tooltip("Hide the bones the pad was not told about. It would pass straight through them, which is " +
                 "the scene's limit, not the contact's doing.")]
        public bool showOnlyThePadsBone = true;

        [Header("Playback")]
        [Tooltip("Start again every this many seconds of simulated time. 0 = the scene's own length: " +
                 "0.5 s across the valley, 1.6 s over the shin crest, 3 s for the others.")]
        public float restartAfterSeconds = 0f;
        [Range(0.05f, 1f)] public float playbackSpeed = 1f;
        public float physicsRate = 30f;
        public bool  interpolate = true;
        [Tooltip("Move the main camera to suit the chosen scene whenever it is rebuilt.")]
        public bool  frameCamera = true;
        public Material renderMaterial;

        [Header("Visual read")]
        public XpbdDebugView debugView = new XpbdDebugView { showContacts = true };

        [Header("Readouts (live, since the last restart)")]
        public string status;
        public float  simTime;
        [Tooltip("Deepest any contact particle has sat inside the bone, in mm.")]
        public float  worstPenetrationMm;
        [Tooltip("Furthest any contact particle has sat off the bone, in mm. Meaningless when the contact is one-sided and the pad has left.")]
        public float  worstLiftOffMm;
        public int    invertedTets;
        public int    maxInvertedTets;
        [Tooltip("Speed of the pad's centre particle, in mm/s.")]
        public float  speedMmPerS;

        ContactScene _scene;
        int _substeps;                   // substeps per 30 Hz step
        Vector3[] _stepStart;            // positions at the start of the latest substep
        Vector3[] _drawX;                // positions drawn this frame (interpolated)
        float _accumulator;
        bool _rebuild = true;

        Mesh _mesh;
        MeshRenderer _skin;
        Vector3[] _vertices;
        XpbdDebugLines _debug;

        void OnValidate() => _rebuild = true;

        [ContextMenu("Restart")]
        public void Restart() => _rebuild = true;

        void Update()
        {
            if (bones == null) bones = GetComponent<AnalyticBonesView>();
            if (bones == null) { status = "Needs an AnalyticBonesView"; return; }
            if (bones.Set == null) { status = "Waiting for the bones to build"; return; }   // the view builds on its own Update

            // The view rebuilds its set when its dimensions change; the world must follow.
            if (_rebuild || _scene == null || _scene.bones != bones.Set) Build();

            // The world is advanced one substep at a time: Step(h) with one substep is exactly
            // one substep of Step(1/30 s) with N. The simulation is the same; what it buys is
            // a state to draw after every substep, so slow motion shows what the solver did.
            // Interpolating across a whole 30 Hz step would draw the pad cutting straight
            // through a curve it actually went round.
            XpbdWorld world = _scene.world;
            float h = 1f / physicsRate / _substeps;
            _accumulator = Mathf.Min(_accumulator + Time.deltaTime * playbackSpeed, 0.25f);
            while (_accumulator >= h)
            {
                System.Array.Copy(world.x, _stepStart, world.particleCount);
                world.Step(h);
                _accumulator -= h;
                simTime += h;
                Measure();
            }

            status = $"{settings.scene}: {(settings.twoSided ? "two-sided (layer)" : "one-sided (collision)")}" +
                     $"{(settings.tethered ? ", TEMPORARY tether" : "")}, {_substeps} substeps, {playbackSpeed:0.##}x speed";
            Draw(interpolate ? _accumulator / h : 1f);

            if (simTime >= LoopSeconds()) _rebuild = true;
        }

        /// <summary>
        /// How long one run lasts. The sliding scenes are cut where their route ends: after
        /// that the pad carries on round the bone and through bones it was never told about.
        /// </summary>
        float LoopSeconds()
        {
            if (restartAfterSeconds > 0f) return restartAfterSeconds;
            switch (settings.scene)
            {
                case ContactScenarioSettings.Case.AcrossTheValley:  return 0.5f;
                case ContactScenarioSettings.Case.OverTheShinCrest: return 1.6f;
                default:                                            return 3f;
            }
        }

        void Build()
        {
            settings.dimensions = bones.dimensions;          // one source for the bones' shapes
            settings.smoothBones = true;                     // the view only draws the smooth bones
            _scene = ContactScenario.Build(settings, bones.Set);

            // Hand the poses to the view, which moves its display meshes to match.
            for (int body = 0; body < bones.Set.BodyCount; body++)
                bones.SetPose(body, bones.Set.position[body], bones.Set.rotation[body]);
            bones.showFemur   = !showOnlyThePadsBone || _scene.bone == KneeBones.Femur;
            bones.showTibia   = !showOnlyThePadsBone || _scene.bone == KneeBones.Tibia;
            bones.showPatella = !showOnlyThePadsBone || _scene.bone == KneeBones.Patella;

            XpbdWorld world = _scene.world;
            _substeps = world.substeps;                      // as the scenario set it
            world.substeps = 1;                              // see Update
            _stepStart = (Vector3[])world.x.Clone();
            _drawX     = (Vector3[])world.x.Clone();
            _accumulator = 0f;
            simTime = 0f;
            worstPenetrationMm = worstLiftOffMm = 0f;
            invertedTets = maxInvertedTets = 0;
            _rebuild = false;

            BuildRenderMesh();
            if (frameCamera) FrameCamera();
        }

        void Measure()
        {
            XpbdWorld world = _scene.world;
            var hint = new SubstrateHint();
            for (int i = 0; i < _scene.pad.contactCount; i++)
            {
                ContactConstraint c = world.contacts[_scene.pad.firstContact + i];
                if (!Substrate.Sample(world.substrates, c.substrate, world.x[c.particle], c.excluded, ref hint, out SurfaceSample s)) continue;
                worstPenetrationMm = Mathf.Max(worstPenetrationMm, -s.signedDist * 1000f);
                worstLiftOffMm     = Mathf.Max(worstLiftOffMm, s.signedDist * 1000f);
            }
            invertedTets    = BlobScenario.InvertedTets(world);
            maxInvertedTets = Mathf.Max(maxInvertedTets, invertedTets);
            speedMmPerS     = world.v[_scene.pad.centre].magnitude * 1000f;
        }

        // ── Rendering ────────────────────────────────────────────────────────────

        void BuildRenderMesh()
        {
            _debug?.Destroy();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (child.name == "Pad") Destroy(child);     // the bones' display meshes are children too: leave them
            }

            if (renderMaterial == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) lit = Shader.Find("Standard");
                renderMaterial = new Material(lit) { color = new Color(0.9f, 0.45f, 0.4f) };
            }

            // Every pad particle is a vertex; the triangles are the pad mesh's own surface.
            BodyRange range = _scene.pad.range;
            var go = new GameObject("Pad");
            go.transform.SetParent(transform, false);
            _mesh = new Mesh { name = "Pad" };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _skin = go.AddComponent<MeshRenderer>();
            _skin.sharedMaterial = renderMaterial;

            _vertices = new Vector3[range.particleCount];
            UpdateVertices();
            _mesh.vertices  = _vertices;
            _mesh.triangles = _scene.pad.mesh.surface;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            var surfaceInWorld = new int[_scene.pad.mesh.surface.Length];
            for (int i = 0; i < surfaceInWorld.Length; i++) surfaceInWorld[i] = range.firstParticle + _scene.pad.mesh.surface[i];
            _debug = new XpbdDebugLines(_scene.world, transform, surfaceInWorld);
        }

        /// <summary>Draw the state t of the way from the last step's start to its end.</summary>
        void Draw(float t)
        {
            XpbdWorld world = _scene.world;
            for (int p = 0; p < world.particleCount; p++)
                _drawX[p] = Vector3.LerpUnclamped(_stepStart[p], world.x[p], t);

            _skin.enabled = debugView.showSkin;
            UpdateVertices();
            _mesh.vertices = _vertices;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            _debug.Draw(_drawX, debugView, transform);
        }

        void UpdateVertices()
        {
            int first = _scene.pad.range.firstParticle;
            for (int v = 0; v < _vertices.Length; v++)
                _vertices[v] = transform.InverseTransformPoint(_drawX[first + v]);
        }

        void OnDestroy() => _debug?.Destroy();

        /// <summary>A view of the pad's route for each scene. The pad starts at the world origin.</summary>
        void FrameCamera()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 target, from;
            switch (settings.scene)
            {
                case ContactScenarioSettings.Case.RestingOnTop:
                    target = new Vector3(0f, -0.01f, 0f);      from = new Vector3(0.06f, 0.07f, -0.24f); break;
                case ContactScenarioSettings.Case.UndersideTilted:
                    target = new Vector3(0.02f, -0.03f, 0f);   from = new Vector3(0.02f, -0.07f, -0.30f); break;
                case ContactScenarioSettings.Case.AcrossTheValley:
                    target = new Vector3(-0.025f, -0.05f, 0f); from = new Vector3(-0.025f, -0.05f, -0.21f); break;
                default:   // OverTheShinCrest: looking back along the bone from its far end, from above
                    target = new Vector3(0.02f, 0f, 0f);       from = new Vector3(-0.035f, 0.08f, 0.14f); break;
            }
            cam.nearClipPlane = 0.01f;                       // the subject is centimetres across
            cam.transform.position = from;
            cam.transform.LookAt(target);
        }
    }
}
