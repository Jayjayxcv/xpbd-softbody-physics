using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>Where one body's particles and tets sit in the world's arrays.</summary>
    public struct BodyRange
    {
        public int firstParticle, particleCount;
        public int firstTet, tetCount;
    }

    /// <summary>
    /// Collects particles and constraints with growable lists, then builds an XpbdWorld
    /// whose arrays are sized exactly. Runs at load and at rebuild events only — never
    /// during the solve — so it is free to allocate.
    ///
    /// Rest values are taken from the positions as given: whatever shape the particles are
    /// in when a constraint is added is that constraint's rest shape.
    /// </summary>
    public sealed class XpbdWorldBuilder
    {
        readonly List<Vector3>        _positions = new List<Vector3>();
        readonly List<float>          _mass      = new List<float>();
        readonly List<bool>           _pinned    = new List<bool>();
        readonly List<TissueMaterial> _materials = new List<TissueMaterial>();

        readonly List<(int a, int b, float volume, int material)> _edges =
            new List<(int, int, float, int)>();
        readonly Dictionary<long, int> _edgeIndex = new Dictionary<long, int>();

        readonly List<(int p0, int p1, int p2, int p3, float volume, int material)> _tets =
            new List<(int, int, int, int, float, int)>();

        readonly List<ContactMaterial> _contactMaterials = new List<ContactMaterial>();
        readonly List<(int particle, SubstrateRef substrate, uint excluded, float area, int material)> _contacts =
            new List<(int, SubstrateRef, uint, float, int)>();

        /// <summary>The surfaces this world's contacts will query. Set before Build if any contact is added.</summary>
        public Substrates substrates;

        public int ParticleCount => _positions.Count;
        public int TetCount      => _tets.Count;
        public int ContactCount  => _contacts.Count;

        public int AddMaterial(TissueMaterial material)
        {
            material.Validate();
            _materials.Add(material);
            return _materials.Count - 1;
        }

        /// <summary>A particle. Tets add their lumped mass to it; pointMass adds more on top.</summary>
        public int AddParticle(Vector3 position, float pointMass = 0f)
        {
            _positions.Add(position);
            _mass.Add(pointMass);
            _pinned.Add(false);
            return _positions.Count - 1;
        }

        /// <summary>Make a particle kinematic: inverse mass 0, so no constraint can move it.</summary>
        public void Pin(int particle) => _pinned[particle] = true;

        public Vector3 Position(int particle) => _positions[particle];

        /// <summary>
        /// A distance constraint between a and b standing for materialVolume of material.
        /// Adding the same pair twice accumulates the volume into one constraint.
        /// </summary>
        public void AddDistance(int a, int b, float materialVolume, int material)
        {
            long key = EdgeKey(a, b);
            if (_edgeIndex.TryGetValue(key, out int e))
            {
                var edge = _edges[e];
                edge.volume += materialVolume;
                _edges[e] = edge;
            }
            else
            {
                _edgeIndex[key] = _edges.Count;
                _edges.Add((Math.Min(a, b), Math.Max(a, b), materialVolume, material));
            }
        }

        /// <summary>
        /// A tetrahedron: a volume constraint, plus its six edges as distance constraints,
        /// plus its mass lumped onto its corners. Each edge is credited with a sixth of the
        /// tet's volume, so shared edges end up standing for their share of every tet
        /// around them (the V in α = R² / (M·V)). Corners are re-ordered if needed so the
        /// rest volume is positive.
        /// </summary>
        public void AddTet(int p0, int p1, int p2, int p3, int material)
        {
            float vol = Xpbd.TetVolume(_positions[p0], _positions[p1], _positions[p2], _positions[p3]);
            if (vol < 0f) { (p2, p3) = (p3, p2); vol = -vol; }
            if (vol < 1e-12f)
                throw new ArgumentException($"Degenerate tet ({p0},{p1},{p2},{p3}): zero rest volume.");

            _tets.Add((p0, p1, p2, p3, vol, material));

            float cornerMass = _materials[material].density * vol / 4f;
            _mass[p0] += cornerMass; _mass[p1] += cornerMass;
            _mass[p2] += cornerMass; _mass[p3] += cornerMass;

            float edgeVolume = vol / 6f;
            AddDistance(p0, p1, edgeVolume, material); AddDistance(p0, p2, edgeVolume, material);
            AddDistance(p0, p3, edgeVolume, material); AddDistance(p1, p2, edgeVolume, material);
            AddDistance(p1, p3, edgeVolume, material); AddDistance(p2, p3, edgeVolume, material);
        }

        /// <summary>
        /// Append a tet mesh as one body: positions scaled then offset, every tet added with
        /// its edges and lumped mass. Returns where the body sits in the world's arrays.
        /// </summary>
        public BodyRange AddTetMesh(TetMesh mesh, Vector3 offset, float scale, int material)
        {
            var range = new BodyRange { firstParticle = ParticleCount, firstTet = TetCount };
            foreach (Vector3 p in mesh.positions) AddParticle(offset + p * scale);
            for (int t = 0; t < mesh.TetCount; t++)
                AddTet(range.firstParticle + mesh.tets[4 * t],     range.firstParticle + mesh.tets[4 * t + 1],
                       range.firstParticle + mesh.tets[4 * t + 2], range.firstParticle + mesh.tets[4 * t + 3],
                       material);
            range.particleCount = ParticleCount - range.firstParticle;
            range.tetCount      = TetCount      - range.firstTet;
            return range;
        }

        public int AddContactMaterial(ContactMaterial material)
        {
            material.Validate();
            _contactMaterials.Add(material);
            return _contactMaterials.Count - 1;
        }

        /// <summary>
        /// Hold a particle to a substrate body. The particle is told which body it slides on;
        /// nothing is discovered (that is collision's broad phase, roadmap step 3).
        /// `area` is the surface area the particle stands for, the A in the contact's
        /// compliance. Contacts are solved in the order they are added.
        /// </summary>
        /// <param name="excludedPieces">Bit i set = ignore piece i of that body (analytic bones only).</param>
        public void AddContact(int particle, SubstrateRef substrate, float area, int material, uint excludedPieces = 0u)
        {
            if (!(area > 0f)) throw new ArgumentException($"Contact on particle {particle}: area must be positive.");
            _contacts.Add((particle, substrate, excludedPieces, area, material));
        }

        public XpbdWorld Build()
        {
            if (_contacts.Count > 0 && substrates == null)
                throw new InvalidOperationException("Contacts were added but the builder has no substrates to query.");

            int n = _positions.Count;
            var x = _positions.ToArray();
            var w = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (_pinned[i]) continue;
                if (!(_mass[i] > 0f))
                    throw new InvalidOperationException($"Particle {i} is free but has no mass.");
                w[i] = 1f / _mass[i];
            }

            var dist     = new DistanceConstraint[_edges.Count];
            var distRest = new ElementRest[_edges.Count];
            for (int i = 0; i < _edges.Count; i++)
            {
                var e = _edges[i];
                dist[i]     = new DistanceConstraint { a = e.a, b = e.b };
                distRest[i] = new ElementRest
                {
                    rest     = Vector3.Distance(x[e.a], x[e.b]),
                    volume   = e.volume,
                    material = e.material,
                };
            }

            var tets     = new TetConstraint[_tets.Count];
            var tetRest  = new ElementRest[_tets.Count];
            for (int i = 0; i < _tets.Count; i++)
            {
                var t = _tets[i];
                tets[i]    = new TetConstraint { p0 = t.p0, p1 = t.p1, p2 = t.p2, p3 = t.p3 };
                tetRest[i] = new ElementRest { rest = t.volume, volume = t.volume, material = t.material };
            }

            var contacts    = new ContactConstraint[_contacts.Count];
            var contactRest = new ContactRest[_contacts.Count];
            for (int i = 0; i < _contacts.Count; i++)
            {
                var c = _contacts[i];
                contacts[i]    = new ContactConstraint { particle = c.particle, substrate = c.substrate, excluded = c.excluded };
                contactRest[i] = new ContactRest { area = c.area, material = c.material };
            }

            return new XpbdWorld(x, w, dist, distRest, tets, tetRest, _materials.ToArray(),
                                 contacts, contactRest, _contactMaterials.ToArray(), substrates);
        }

        static long EdgeKey(int a, int b) =>
            ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
    }
}
