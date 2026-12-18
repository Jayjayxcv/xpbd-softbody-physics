using System;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The XPBD solver core (TDD §3): particles, constraints, and the substep loop.
    ///
    /// Data layout is Burst-ready (TDD §3.4): particles as a structure of arrays — one
    /// array per property — and constraints as arrays of plain structs, all sized once by
    /// XpbdWorldBuilder. Step() allocates nothing and touches no Unity objects, so porting
    /// it to a Burst job later is a matter of swapping array types.
    ///
    /// Bodies are just ranges of particles and constraints in the same arrays; the world
    /// does not need to know where one body ends and the next begins.
    /// </summary>
    public sealed class XpbdWorld
    {
        // ── Particles (structure of arrays) ──────────────────────────────────────

        public readonly int       particleCount;
        public readonly Vector3[] x;      // position
        public readonly Vector3[] prev;   // position at the start of the current substep
        public readonly Vector3[] v;      // velocity
        public readonly float[]   w;      // inverse mass; 0 = kinematic (moved by script, not physics)

        // ── Constraints ──────────────────────────────────────────────────────────

        public readonly DistanceConstraint[] distances;
        public readonly ElementRest[]        distanceRest;
        public readonly TetConstraint[]      tets;
        public readonly ElementRest[]        tetRest;
        public readonly TissueMaterial[]     materials;

        public readonly ContactConstraint[]  contacts;
        public readonly ContactRest[]        contactRest;
        public readonly ContactMaterial[]    contactMaterials;
        public readonly SubstrateHint[]      contactHint;   // what each contact remembers about its surface between substeps
        public readonly float[]              contactGap;    // readout: the gap each contact measured last substep, before correcting it

        /// <summary>
        /// The surfaces the contacts query. Shapes are fixed; whatever drives the rig writes
        /// the bones' poses into it before each step.
        /// </summary>
        public readonly Substrates substrates;

        // λ per constraint per tier, cleared every substep. Also the force readout:
        // a tier's force is λ / h².
        readonly float[] _distanceLambda;
        readonly float[] _tetLambda;
        readonly float[] _contactLambda;

        // ── Settings ─────────────────────────────────────────────────────────────

        public Vector3 gravity  = new Vector3(0f, -9.81f, 0f);
        public int     substeps = 8;


        /// <summary>Length of the most recent substep, for reading λ back as force.</summary>
        public float LastSubstep { get; private set; }

        internal XpbdWorld(Vector3[] positions, float[] inverseMasses,
                           DistanceConstraint[] distances, ElementRest[] distanceRest,
                           TetConstraint[] tets, ElementRest[] tetRest,
                           TissueMaterial[] materials,
                           ContactConstraint[] contacts, ContactRest[] contactRest,
                           ContactMaterial[] contactMaterials, Substrates substrates)
        {
            particleCount = positions.Length;
            x    = positions;
            prev = (Vector3[])positions.Clone();
            v    = new Vector3[particleCount];
            w    = inverseMasses;

            this.distances    = distances;
            this.distanceRest = distanceRest;
            this.tets         = tets;
            this.tetRest      = tetRest;
            this.materials    = materials;

            this.contacts         = contacts;
            this.contactRest      = contactRest;
            this.contactMaterials = contactMaterials;
            this.substrates       = substrates;
            contactHint = new SubstrateHint[contacts.Length];
            contactGap  = new float[contacts.Length];
            for (int i = 0; i < contactHint.Length; i++) contactHint[i] = new SubstrateHint { body = -1, element = -1 };

            _distanceLambda = new float[distances.Length * TierCurve.MaxTiers];
            _tetLambda      = new float[tets.Length      * TierCurve.MaxTiers];
            _contactLambda  = new float[contacts.Length  * TierCurve.MaxTiers];

            ApplyMaterials();
        }

        // ── The substep loop ─────────────────────────────────────────────────────

        /// <summary>
        /// Advance by one physics step (1/30 s in the game), split into `substeps`
        /// substeps of one solver pass each (TDD §2.2, §3.1).
        /// </summary>
        public void Step(float dt)
        {
            float h = dt / substeps;
            LastSubstep = h;

            for (int s = 0; s < substeps; s++)
            {
                // Each substep is a fresh solve: no constraint carries force over from the last.
                Array.Clear(_distanceLambda, 0, _distanceLambda.Length);
                Array.Clear(_tetLambda,      0, _tetLambda.Length);
                Array.Clear(_contactLambda,  0, _contactLambda.Length);

                // 1. Predict: move every free particle as if nothing held it.
                for (int i = 0; i < particleCount; i++)
                {
                    prev[i] = x[i];
                    if (w[i] == 0f) continue;
                    v[i] += gravity * h;
                    x[i] += v[i] * h;
                }

                // 2. Project: pull the predicted positions back toward what the constraints
                //    allow, one constraint at a time, each seeing the last one's result.

                //    Intra-body. Volume after distance, so the hard volume floor has the
                //    last word over the edges.
                for (int i = 0; i < distances.Length; i++)
                    Xpbd.ProjectDistance(in distances[i], _distanceLambda, i * TierCurve.MaxTiers, x, w, h);
                for (int i = 0; i < tets.Length; i++)
                    Xpbd.ProjectTetVolume(in tets[i], _tetLambda, i * TierCurve.MaxTiers, x, w, h);

                //    Tethers .................. 4b-5 / 4c (distance constraints to kinematic targets)

                //    Contacts, in list order (inner to outer once there are layers). Each one
                //    asks its substrate where the surface is, holds its particle to it, then
                //    applies friction. Friction sits here and not in the velocity pass because
                //    only a position correction can hold a particle still on a slope.
                for (int i = 0; i < contacts.Length; i++)
                {
                    ref readonly ContactConstraint c = ref contacts[i];
                    if (!Substrate.Sample(substrates, c.substrate, x[c.particle], c.excluded,
                                          ref contactHint[i], out SurfaceSample surface)) continue;
                    contactGap[i] = surface.signedDist;
                    Xpbd.ProjectContact(in c, in surface, _contactLambda, i * TierCurve.MaxTiers, x, w, h);
                    Xpbd.ContactFriction(in c, in surface, _contactLambda, i * TierCurve.MaxTiers, x, prev, w);
                }

                //    Discovered collisions ..... step 3 (the same constraint, paired by a broad phase)

                //    Hard volume floors once more, last. A hard contact that pressed harder than
                //    a floor allows would otherwise have the last word and could invert tets
                //    (measured: 14 inverted on the drop's impact without this, 0 with it).
                //    Inversion is zero-tolerance and clipping small-tolerance (TDD §10.1), so the
                //    floor wins and tissue may sit a hair inside a contact for a substep instead.
                for (int i = 0; i < tets.Length; i++)
                    Xpbd.ProjectTetHardTier(in tets[i], x, w);

                // 3. Update: velocity is whatever motion survived the projections.
                for (int i = 0; i < particleCount; i++)
                    if (w[i] != 0f) v[i] = (x[i] - prev[i]) / h;

                // 4. Damp: each constraint slows the rate its value is changing, in
                //    proportion to its stiffness. Velocities only, so the rest shape is
                //    untouched. (Contact friction is not here: it is a position correction,
                //    applied with each contact in step 2.)
                for (int i = 0; i < distances.Length; i++)
                    Xpbd.DampDistance(in distances[i], x, v, w, h);
                for (int i = 0; i < tets.Length; i++)
                    Xpbd.DampTetVolume(in tets[i], x, v, w, h);
            }
        }

        // ── Rest-state pass ──────────────────────────────────────────────────────

        /// <summary>
        /// Rebuild every constraint's bounds, compliance and damping from its rest value,
        /// represented volume and material (TDD §3.6). Never moves a particle. Call after
        /// changing a material value or a rest value — later, after every slider move.
        /// </summary>
        public void ApplyMaterials()
        {
            for (int i = 0; i < materials.Length; i++) materials[i].Validate();

            for (int i = 0; i < distances.Length; i++)
            {
                ElementRest r = distanceRest[i];
                TissueMaterial m = materials[r.material];
                distances[i].curve = m.stretch.ToCurve(r.rest, r.volume, m.firmness);
                distances[i].tau   = m.relaxationTime;
            }
            for (int i = 0; i < tets.Length; i++)
            {
                ElementRest r = tetRest[i];
                TissueMaterial m = materials[r.material];
                tets[i].curve = m.volume.ToCurve(r.rest, r.volume, m.VolumeModulus);
                tets[i].tau   = m.relaxationTime;
            }

            for (int i = 0; i < contactMaterials.Length; i++) contactMaterials[i].Validate();

            for (int i = 0; i < contacts.Length; i++)
            {
                ContactRest r = contactRest[i];
                ContactMaterial m = contactMaterials[r.material];
                contacts[i].curve    = m.ToCurve(r.area);
                contacts[i].friction = m.friction;
            }
        }

        // ── Readouts ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Force tier k of distance constraint i applied during the last substep, along
        /// the edge (positive = pushing the ends apart). λ / h², per XPBD.
        /// </summary>
        public float DistanceTierForce(int i, int k) =>
            _distanceLambda[i * TierCurve.MaxTiers + k] / (LastSubstep * LastSubstep);

        /// <summary>
        /// Force contact i applied to its particle during the last substep, along the surface
        /// normal: positive = pressing the particle out, negative = holding it on. Σ λ / h².
        /// </summary>
        public float ContactNormalForce(int i)
        {
            float lambda = 0f;
            for (int k = 0; k < TierCurve.MaxTiers; k++) lambda += _contactLambda[i * TierCurve.MaxTiers + k];
            return lambda / (LastSubstep * LastSubstep);
        }

        public float TetVolumeNow(int i)
        {
            TetConstraint c = tets[i];
            return Xpbd.TetVolume(x[c.p0], x[c.p1], x[c.p2], x[c.p3]);
        }
    }
}
