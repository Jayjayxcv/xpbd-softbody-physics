using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The 4b-1 test scene: a soft blob (or three, at 0.5×, 1× and 2×) dropped onto a floor.
    ///
    /// Physics runs at a fixed 30 Hz from a time accumulator, independent of the project's
    /// fixed timestep, which belongs to the old prototypes. Rendering interpolates between
    /// the last two physics states, so a 60 fps display does not show each state twice.
    ///
    /// Material values can be tuned live in the Inspector (the rest-state pass reruns);
    /// shape, size and mode changes rebuild and re-drop.
    ///
    /// Size comparison is baked: simulated ahead at `comparisonSubsteps` (enough for the
    /// smallest blob, whose elements are smallest — see the substep rule, TDD §3.5), then
    /// played back in a loop at real speed. Live at that substep count it would run in slow
    /// motion; live at 8 substeps the small blob would behave softer than its material is.
    /// </summary>
    public class XpbdBlobDemo : MonoBehaviour
    {
        public BlobScenarioSettings settings = new BlobScenarioSettings();

        [Header("Playback")]
        [Tooltip("Re-drop every this many seconds of simulated time. 0 = never.")]
        public float autoRedropSeconds = 6f;
        public float physicsRate = 30f;
        public bool  interpolate = true;
        public Material renderMaterial;

        [Header("Size comparison")]
        [Tooltip("Substeps used to bake the comparison. 40 keeps even the 0.5x blob's pressure waves " +
                 "under about one element per substep at 120 kPa.")]
        [Range(8, 64)] public int comparisonSubsteps = 40;
        [Tooltip("Wall-clock milliseconds of baking per frame, so the editor stays responsive.")]
        public float bakeBudgetMs = 30f;
        [Tooltip("Move the main camera to fit all three blobs, release height included.")]
        public bool frameCameraForComparison = true;

        [Header("Visual read")]
        public XpbdDebugView debugView = new XpbdDebugView();

        [Header("Readouts (live)")]
        public string  status;
        public float   simTime;
        public int     invertedTets;
        public int     maxInvertedTetsThisDrop;
        public float   lowestPoint;
        public float[] heightRatio;      // per blob: current height / rest height

        XpbdWorld _world;
        BlobScenario.Body[] _bodies;
        TetMesh _mesh;
        Vector3[] _stepStart;            // positions at the start of the latest physics step
        Vector3[] _drawX;                // positions drawn this frame (interpolated)
        float _accumulator;
        bool _rebuild = true, _inspectorChanged;
        string _appliedMaterial;         // material values the world was last built or synced with

        bool Baked => settings.mode == BlobScenarioSettings.Mode.SizeComparison;
        System.Collections.Generic.List<Vector3[]> _frames;   // baked positions, one per physics step
        float _bakeSeconds;

        Mesh[] _renderMeshes;
        MeshRenderer[] _skins;
        Vector3[][] _vertices;
        int[] _surfaceParticles;         // mesh-local particle index of each render vertex
        XpbdDebugLines _debug;

        void OnValidate() => _inspectorChanged = true;

        [ContextMenu("Re-drop")]
        public void Redrop() => _rebuild = true;

        void Update()
        {
            if (_rebuild || NeedsRebuild()) Build();
            if (_inspectorChanged)
            {
                // Only material edits matter here (structural ones were caught above); view
                // toggles must not re-bake the comparison.
                _inspectorChanged = false;
                string current = JsonUtility.ToJson(settings.material);
                if (current != _appliedMaterial)
                {
                    if (Baked) Build();  // a baked recording is stale once the material changes
                    else       BlobScenario.SyncMaterials(_world, settings, _bodies);
                    _appliedMaterial = current;
                }
            }
            if (Baked) { UpdateBaked(); return; }

            status = $"Live, {settings.substeps} substeps";
            _world.substeps = settings.substeps;

            float dt = 1f / physicsRate;
            _accumulator = Mathf.Min(_accumulator + Time.deltaTime, 0.25f);   // never try to catch up more than 1/4 s
            while (_accumulator >= dt)
            {
                System.Array.Copy(_world.x, _stepStart, _world.particleCount);
                _world.Step(dt);
                _accumulator -= dt;
                simTime += dt;

                invertedTets = BlobScenario.InvertedTets(_world);
                maxInvertedTetsThisDrop = Mathf.Max(maxInvertedTetsThisDrop, invertedTets);
            }

            lowestPoint = BlobScenario.LowestPoint(_world);
            for (int i = 0; i < _bodies.Length; i++) heightRatio[i] = BlobScenario.HeightRatio(_world, _bodies[i]);

            UpdateRenderMeshes(interpolate ? _accumulator / dt : 1f);

            if (autoRedropSeconds > 0f && simTime >= autoRedropSeconds) _rebuild = true;
        }

        // ── Baked playback (size comparison) ─────────────────────────────────────

        void UpdateBaked()
        {
            float dt = 1f / physicsRate;
            int framesNeeded = Mathf.CeilToInt(_bakeSeconds / dt) + 1;

            if (_frames.Count < framesNeeded)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (_frames.Count < framesNeeded && clock.Elapsed.TotalMilliseconds < bakeBudgetMs)
                {
                    _world.Step(dt);
                    _frames.Add((Vector3[])_world.x.Clone());
                    maxInvertedTetsThisDrop = Mathf.Max(maxInvertedTetsThisDrop, BlobScenario.InvertedTets(_world));
                }
                status = $"Baking at {comparisonSubsteps} substeps: {100f * _frames.Count / framesNeeded:F0}%";
                if (_frames.Count < framesNeeded) return;
                simTime = 0f;
            }

            status = $"Playing back, baked at {comparisonSubsteps} substeps";
            simTime += Time.deltaTime;
            if (simTime >= _bakeSeconds) simTime %= _bakeSeconds;   // loop

            float f = simTime / dt;
            int   i = Mathf.Min((int)f, _frames.Count - 2);
            System.Array.Copy(_frames[i],     _stepStart, _world.particleCount);
            System.Array.Copy(_frames[i + 1], _world.x,   _world.particleCount);

            invertedTets = BlobScenario.InvertedTets(_world);
            lowestPoint  = BlobScenario.LowestPoint(_world);
            for (int b = 0; b < _bodies.Length; b++) heightRatio[b] = BlobScenario.HeightRatio(_world, _bodies[b]);
            UpdateRenderMeshes(interpolate ? f - i : 1f);
        }

        // ── Build ────────────────────────────────────────────────────────────────

        BlobScenarioSettings.Mode _builtMode;
        float _builtSize, _builtRounding, _builtDrop;
        int _builtCells, _builtComparisonSubsteps;
        bool _builtCompensation;
        int _builtScaleCount;

        bool NeedsRebuild() =>
            _world == null || _builtMode != settings.mode || _builtSize != settings.blobSize ||
            _builtCells != settings.cellsAcross || _builtRounding != settings.rounding ||
            _builtDrop != settings.dropHeight || _builtCompensation != settings.scaleFirmnessWithSize ||
            _builtScaleCount != settings.Scales.Length ||
            (Baked && _builtComparisonSubsteps != comparisonSubsteps);

        void Build()
        {
            _world = BlobScenario.Build(settings, out _bodies, out _mesh);
            _stepStart = (Vector3[])_world.x.Clone();
            _accumulator = 0f;
            simTime = 0f;
            maxInvertedTetsThisDrop = 0;
            heightRatio = new float[_bodies.Length];
            _drawX = (Vector3[])_world.x.Clone();
            _rebuild = false;
            _inspectorChanged = false;
            _appliedMaterial = JsonUtility.ToJson(settings.material);

            if (Baked)
            {
                _world.substeps = comparisonSubsteps;
                _frames = new System.Collections.Generic.List<Vector3[]> { (Vector3[])_world.x.Clone() };
                _bakeSeconds = autoRedropSeconds > 0f ? autoRedropSeconds : 6f;
                if (frameCameraForComparison) FrameCamera();
            }

            _builtMode = settings.mode;               _builtSize = settings.blobSize;
            _builtCells = settings.cellsAcross;        _builtRounding = settings.rounding;
            _builtDrop = settings.dropHeight;          _builtCompensation = settings.scaleFirmnessWithSize;
            _builtScaleCount = settings.Scales.Length; _builtComparisonSubsteps = comparisonSubsteps;

            BuildRenderMeshes();
        }

        // ── Rendering ────────────────────────────────────────────────────────────

        void BuildRenderMeshes()
        {
            _debug?.Destroy();
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            // Render vertices are the surface particles only; triangles re-indexed to them.
            var map = new int[_mesh.positions.Length];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            var particles = new System.Collections.Generic.List<int>();
            var tris = new int[_mesh.surface.Length];
            for (int i = 0; i < tris.Length; i++)
            {
                int p = _mesh.surface[i];
                if (map[p] < 0) { map[p] = particles.Count; particles.Add(p); }
                tris[i] = map[p];
            }
            _surfaceParticles = particles.ToArray();

            if (renderMaterial == null)
                renderMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.9f, 0.45f, 0.4f) };

            _renderMeshes = new Mesh[_bodies.Length];
            _skins = new MeshRenderer[_bodies.Length];
            _vertices = new Vector3[_bodies.Length][];
            var surfaceInWorld = new int[_bodies.Length * _mesh.surface.Length];
            for (int b = 0; b < _bodies.Length; b++)
            {
                var go = new GameObject($"Blob {_bodies[b].scale}x");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _renderMeshes[b] = new Mesh { name = go.name };
                _skins[b] = go.AddComponent<MeshRenderer>();
                _skins[b].sharedMaterial = renderMaterial;

                _renderMeshes[b].MarkDynamic();
                _vertices[b] = new Vector3[_surfaceParticles.Length];
                UpdateVertices(b);
                _renderMeshes[b].vertices  = _vertices[b];
                _renderMeshes[b].triangles = tris;
                _renderMeshes[b].RecalculateNormals();
                _renderMeshes[b].RecalculateBounds();

                for (int i = 0; i < _mesh.surface.Length; i++)
                    surfaceInWorld[b * _mesh.surface.Length + i] = _bodies[b].range.firstParticle + _mesh.surface[i];
            }

            _debug = new XpbdDebugLines(_world, transform, surfaceInWorld);
        }

        /// <summary>Draw the state t of the way from the last step's start to its end.</summary>
        void UpdateRenderMeshes(float t)
        {
            for (int p = 0; p < _world.particleCount; p++)
                _drawX[p] = Vector3.LerpUnclamped(_stepStart[p], _world.x[p], t);

            for (int b = 0; b < _bodies.Length; b++)
            {
                _skins[b].enabled = debugView.showSkin;
                UpdateVertices(b);
                _renderMeshes[b].vertices = _vertices[b];
                _renderMeshes[b].RecalculateNormals();
                _renderMeshes[b].RecalculateBounds();
            }

            _debug.Draw(_drawX, debugView, transform);
        }

        void UpdateVertices(int b)
        {
            int first = _bodies[b].range.firstParticle;
            for (int v = 0; v < _surfaceParticles.Length; v++)
                _vertices[b][v] = transform.InverseTransformPoint(_drawX[first + _surfaceParticles[v]]);
        }

        void OnDestroy() => _debug?.Destroy();

        /// <summary>Fit every particle's start position, down to the floor, in the main camera's view.</summary>
        void FrameCamera()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            var bounds = new Bounds(transform.TransformPoint(_world.x[0]), Vector3.zero);
            for (int i = 0; i < _world.particleCount; i++) bounds.Encapsulate(transform.TransformPoint(_world.x[i]));
            bounds.Encapsulate(new Vector3(bounds.center.x, 0f, bounds.center.z));

            float halfFov  = 0.5f * cam.fieldOfView * Mathf.Deg2Rad;
            float halfSize = 0.6f * Mathf.Max(bounds.size.y, bounds.size.x / cam.aspect);
            float distance = halfSize / Mathf.Tan(halfFov);
            cam.transform.position = bounds.center + new Vector3(0f, 0.15f * bounds.size.y, -distance);
            cam.transform.LookAt(bounds.center);
        }
    }
}
