using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterCreator.Physics
{
    /// <summary>What the visual-read overlay shows. Lives on whatever component runs a world.</summary>
    [Serializable]
    public class XpbdDebugView
    {
        public enum Edges { None, Surface, All }

        [Tooltip("Show the rendered skin. Turn off to see the particles and edges inside.")]
        public bool showSkin = true;

        [Tooltip("Draw each particle as a small cross: cyan = free, yellow = kinematic (pinned).")]
        public bool showParticles;

        [Tooltip("Draw distance constraints: none, only those on the surface, or all (interior included).")]
        public Edges edges = Edges.None;

        [Tooltip("Colour edges by strain: red = stretched, blue = compressed, white = at rest length.")]
        public bool colourByStrain = true;

        [Tooltip("Strain at which an edge reaches full red or blue (0.3 = 30% longer or shorter than rest).")]
        public float fullColourStrain = 0.3f;

        [Tooltip("Draw on top of the skin instead of hidden behind it.")]
        public bool drawOnTop = true;

        [Tooltip("Outline any inverted tet in magenta. There should never be one.")]
        public bool highlightInvertedTets = true;

        [Tooltip("Half-length of each particle cross, in scene units.")]
        public float particleCrossSize = 0.006f;

        [Tooltip("Draw a short stub along the surface normal at every contact particle: white = on the surface, " +
                 "turning red as the particle sinks into it, yellow as it lifts off.")]
        public bool showContacts;

        [Tooltip("Gap at which a contact stub reaches full red or yellow, in metres. 0.0005 is the default interface's hard limit.")]
        public float fullColourGap = 0.0005f;

        [Tooltip("Length of each contact stub, in scene units.")]
        public float contactStubLength = 0.004f;
    }

    /// <summary>
    /// Draws an XpbdWorld's particles and constraints as a line mesh, for visual reads.
    /// A mesh rather than Gizmos so it also shows in the Game view. Rebuilt every frame from
    /// reused lists, so it allocates nothing once warm. Never touches the solver.
    /// </summary>
    public sealed class XpbdDebugLines
    {
        static readonly Color32 Free      = new Color32(0, 230, 255, 255);
        static readonly Color32 Pinned    = new Color32(255, 220, 0, 255);
        static readonly Color32 AtRest    = new Color32(255, 255, 255, 255);
        static readonly Color32 Stretched = new Color32(255, 40, 40, 255);
        static readonly Color32 Squashed  = new Color32(40, 90, 255, 255);
        static readonly Color32 Inverted  = new Color32(255, 0, 255, 255);
        static readonly Color32 Lifted    = new Color32(255, 220, 0, 255);

        readonly XpbdWorld _world;
        readonly bool[] _surfaceEdge;
        readonly GameObject _go;
        readonly Mesh _mesh;
        readonly Material _material;

        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Color32> _colours  = new List<Color32>();
        readonly List<int>     _indices  = new List<int>();

        /// <param name="surfaceTriangles">Surface triangles in world particle indices, used to tell
        /// surface edges from interior ones.</param>
        public XpbdDebugLines(XpbdWorld world, Transform parent, int[] surfaceTriangles)
        {
            _world = world;

            var onSurface = new HashSet<long>();
            for (int t = 0; t < surfaceTriangles.Length; t += 3)
            {
                onSurface.Add(Key(surfaceTriangles[t],     surfaceTriangles[t + 1]));
                onSurface.Add(Key(surfaceTriangles[t + 1], surfaceTriangles[t + 2]));
                onSurface.Add(Key(surfaceTriangles[t + 2], surfaceTriangles[t]));
            }
            _surfaceEdge = new bool[world.distances.Length];
            for (int i = 0; i < _surfaceEdge.Length; i++)
                _surfaceEdge[i] = onSurface.Contains(Key(world.distances[i].a, world.distances[i].b));

            _material = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            _material.SetInt("_Cull", (int)CullMode.Off);
            _material.SetInt("_ZWrite", 0);

            _mesh = new Mesh { name = "XPBD debug lines", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _go = new GameObject("Debug lines");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _go.AddComponent<MeshRenderer>().sharedMaterial = _material;
        }

        /// <param name="positions">Particle positions to draw (world space), e.g. interpolated for rendering.</param>
        /// <param name="space">Transform the line mesh lives under; positions are converted into it.</param>
        public void Draw(Vector3[] positions, XpbdDebugView view, Transform space)
        {
            _vertices.Clear(); _colours.Clear(); _indices.Clear();
            _material.SetInt("_ZTest", (int)(view.drawOnTop ? CompareFunction.Always : CompareFunction.LessEqual));

            if (view.edges != XpbdDebugView.Edges.None)
            {
                for (int i = 0; i < _world.distances.Length; i++)
                {
                    if (view.edges == XpbdDebugView.Edges.Surface && !_surfaceEdge[i]) continue;
                    DistanceConstraint c = _world.distances[i];
                    Color32 colour = AtRest;
                    if (view.colourByStrain)
                    {
                        float strain = Vector3.Distance(positions[c.a], positions[c.b]) / _world.distanceRest[i].rest - 1f;
                        float t = Mathf.Clamp01(Mathf.Abs(strain) / Mathf.Max(view.fullColourStrain, 1e-4f));
                        colour = Color32.Lerp(AtRest, strain > 0f ? Stretched : Squashed, t);
                    }
                    Line(positions[c.a], positions[c.b], colour, space);
                }
            }

            if (view.showParticles)
            {
                float s = view.particleCrossSize;
                for (int i = 0; i < _world.particleCount; i++)
                {
                    Color32 colour = _world.w[i] == 0f ? Pinned : Free;
                    Vector3 p = positions[i];
                    Line(p - Vector3.right * s,   p + Vector3.right * s,   colour, space);
                    Line(p - Vector3.up * s,      p + Vector3.up * s,      colour, space);
                    Line(p - Vector3.forward * s, p + Vector3.forward * s, colour, space);
                }
            }

            if (view.showContacts)
            {
                // Each contact's gap is measured from the solver's own positions, with the same
                // query the solver uses, and drawn at the drawn position. The drawn positions
                // are interpolated between two states, which cuts corners on a curved surface;
                // colouring from them would show gaps the simulation does not have.
                var hint = new SubstrateHint();
                for (int i = 0; i < _world.contacts.Length; i++)
                {
                    ContactConstraint c = _world.contacts[i];
                    if (!Substrate.Sample(_world.substrates, c.substrate, _world.x[c.particle], c.excluded, ref hint, out SurfaceSample s)) continue;
                    float t = Mathf.Clamp01(Mathf.Abs(s.signedDist) / Mathf.Max(view.fullColourGap, 1e-9f));
                    Color32 colour = Color32.Lerp(AtRest, s.signedDist < 0f ? Stretched : Lifted, t);
                    Vector3 p = positions[c.particle];
                    Line(p, p + s.normal * view.contactStubLength, colour, space);
                }
            }

            if (view.highlightInvertedTets)
            {
                for (int i = 0; i < _world.tets.Length; i++)
                {
                    TetConstraint c = _world.tets[i];
                    Vector3 p0 = positions[c.p0], p1 = positions[c.p1], p2 = positions[c.p2], p3 = positions[c.p3];
                    if (Xpbd.TetVolume(p0, p1, p2, p3) > 0f) continue;
                    Line(p0, p1, Inverted, space); Line(p0, p2, Inverted, space); Line(p0, p3, Inverted, space);
                    Line(p1, p2, Inverted, space); Line(p1, p3, Inverted, space); Line(p2, p3, Inverted, space);
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colours);
            _mesh.SetIndices(_indices, MeshTopology.Lines, 0);
            _mesh.RecalculateBounds();
        }

        public void Destroy()
        {
            if (_go != null)       UnityEngine.Object.Destroy(_go);
            if (_mesh != null)     UnityEngine.Object.Destroy(_mesh);
            if (_material != null) UnityEngine.Object.Destroy(_material);
        }

        void Line(Vector3 a, Vector3 b, Color32 colour, Transform space)
        {
            _indices.Add(_vertices.Count); _vertices.Add(space.InverseTransformPoint(a)); _colours.Add(colour);
            _indices.Add(_vertices.Count); _vertices.Add(space.InverseTransformPoint(b)); _colours.Add(colour);
        }

        static long Key(int a, int b) => ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
    }
}
