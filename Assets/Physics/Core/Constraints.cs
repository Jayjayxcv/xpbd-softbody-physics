using UnityEngine;

namespace CharacterCreator.Physics
{
    // ── Constraint records (hot: read every substep) ───────────────────────────
    //
    // Each record holds everything one update needs and nothing else, so the solve
    // loop never looks anything up. All fields are plain numbers.

    /// <summary>Distance between two particles (Appendix A.2): edges, fibers, tethers.</summary>
    public struct DistanceConstraint
    {
        public int a, b;
        public float tau;          // relaxation time τ, copied from the material
        public TierCurve curve;    // absolute bounds and compliances
    }

    /// <summary>Signed volume of a tetrahedron (Appendix A.3): muscle and fat interiors.</summary>
    public struct TetConstraint
    {
        public int p0, p1, p2, p3;
        public float tau;
        public TierCurve curve;
    }

    /// <summary>
    /// Cold data for one constraint: read only by the rest-state pass, which rebuilds the
    /// curve from it whenever a material value or a rest value changes.
    /// </summary>
    public struct ElementRest
    {
        public float rest;      // R: rest length, or rest volume
        public float volume;    // V: volume of material this element stands for
        public int   material;  // index into the world's material table
    }

    /// <summary>
    /// A particle held to a surface (Appendix A.6): every sliding interface, and every collision.
    /// The measured value is the gap: how far the particle is from the surface along the
    /// surface's outward normal, negative inside. The surface is whatever the substrate query
    /// says it is, so the constraint never knows whether that is a bone, a floor or a muscle.
    /// </summary>
    public struct ContactConstraint
    {
        public int          particle;
        public SubstrateRef substrate;   // which kind of surface, and which body
        public uint         excluded;    // pieces of that body to ignore (masks, from 4b-5); 0 = none
        public float        friction;    // Coulomb coefficient μ, copied from the interface material
        public TierCurve    curve;       // absolute bounds on the gap, and compliances
    }

    /// <summary>Cold data for one contact, read only by the rest-state pass.</summary>
    public struct ContactRest
    {
        public float area;       // A: surface area this particle stands for
        public int   material;   // index into the world's interface (contact material) table
    }

    // ── Constraint updates ────────────────────────────────────────────────────

    /// <summary>
    /// The XPBD updates for each constraint type (TDD Appendix A). Static, and touching
    /// only the arrays passed in, so each function ports to a Burst job unchanged.
    ///
    /// Positions (Project*). Every update has the same shape:
    ///   1. measure the value, and C = how far it sits outside a tier's band;
    ///   2. if C is 0 the tier is inactive: no force;
    ///   3. dλ = (−C − α̃·λ) / (Σ wᵢ|∇ᵢC|² + α̃);
    ///   4. move each particle along its gradient by wᵢ · ∇ᵢC · dλ.
    ///
    /// A constraint's tiers are several springs on the same value. Distance and contact
    /// solve all of theirs in one go (SolveTiers), which is step 3 for all the tiers at once.
    /// Volume still takes its tiers one after another, soft first and hard last: its value is
    /// not a straight-line function of the correction, so there is no exact joint answer.
    ///
    /// Velocities (Damp*), after the positions are final: remove part of the rate at which
    /// each constraint's value is changing, in proportion to its stiffness (τ × stiffness,
    /// Rayleigh damping). Kept out of the position update on purpose: there, with many
    /// constraints sharing particles, damping shifted where a body came to rest — measured
    /// 2026-10-02 as +10% sag at τ = 0.01 and +55% at τ = 0.05. At rest every velocity is
    /// zero, so damping here cannot move the rest shape. Same split as Müller et al. 2020.
    /// </summary>
    public static class Xpbd
    {
        /// <summary>
        /// Distance constraint. x = positions, w = inverse masses, lambda = this substep's
        /// running λ per tier (MaxTiers slots per constraint, starting at index li),
        /// h = substep length.
        /// </summary>
        public static void ProjectDistance(in DistanceConstraint c, float[] lambda, int li,
                                           Vector3[] x, float[] w, float h)
        {
            float wa = w[c.a], wb = w[c.b];
            float wSum = wa + wb;
            if (wSum <= 0f) return;                  // both ends kinematic: nothing can move

            Vector3 d   = x[c.b] - x[c.a];
            float   len = d.magnitude;
            if (len < 1e-9f) return;                 // coincident ends: no direction to push along

            // ∇_b C = n and ∇_a C = −n: lengthening the edge means moving b along n, a against it.
            Vector3 n = d / len;

            // Both ends move along the one line, so the length changes by exactly wSum·dλ
            // and all the tiers can be solved at once.
            float dLambda = SolveTiers(in c.curve, len, wSum, h, lambda, li);

            x[c.a] -= wa * dLambda * n;              // lighter particles move more
            x[c.b] += wb * dLambda * n;
        }

        /// <summary>
        /// Solve every tier of one constraint at once, for a constraint whose value changes by
        /// exactly wSum·dλ when its particles move by wᵢ·∇ᵢC·dλ (distance, contact).
        /// Returns that dλ, summed over the tiers, and writes each tier's own λ.
        ///
        /// A tiered curve is several springs on the same value. Bands are nested, so a value
        /// far outside is outside several bands at once and several springs act together:
        /// their forces add, each measured at the same final value. Taking the tiers one
        /// after another does not do that. The first tier acts before the second has moved
        /// anything, sizes its push for a value further out than where things end up, and
        /// the pair comes out stiffer than authored — measured 2026-10-09: 12% off the curve
        /// at 4 substeps, 3.7% at 8, 1% at 16.
        ///
        /// Solving them together means finding the one final value where every active spring
        /// is in balance with how freely the particles move. With sₖ = wSum / α̃ₖ for tier k,
        /// and `past`ₖ = how far the value is beyond tier k's bound before any correction:
        ///
        ///     move = − Σ sₖ·pastₖ / (1 + Σ sₖ)        over the tiers active at the answer
        ///
        /// For one tier this is the usual dλ = −C / (wSum + α̃), written as a move of the value.
        /// Which tiers are active is found by adding them innermost first, and stopping at the
        /// first one whose bound the value is already back inside. The hard tier then clamps.
        /// </summary>
        public static float SolveTiers(in TierCurve curve, float value, float wSum, float h, float[] lambda, int li)
        {
            // If this constraint has already pushed earlier in this substep, take that push
            // back first, and solve from where the value would be without it. (With one pass
            // per substep λ starts at 0 and this changes nothing. It is the −α̃·λ term of step 3.)
            float prior = 0f;
            for (int k = 0; k < curve.count; k++)
                if (!curve[k].IsHard) prior += lambda[li + k];
            float free = value - wSum * prior;

            // Which way the value has left the rest band decides which bound of each tier matters.
            bool above = free > curve.t0.max, below = free < curve.t0.min;

            float move = 0f;                 // how far the tiers move the value, starting from `free`
            float stiff = 0f, pull = 0f;     // Σ sₖ and Σ sₖ·pastₖ over the active soft tiers
            for (int k = 0; k < curve.count && (above || below); k++)
            {
                Tier tier = curve[k];
                if (tier.IsHard) break;

                float past = free - (above ? tier.max : tier.min);
                // Already back inside this tier's band, and so inside every wider one: done.
                if (above ? past + move <= 0f : past + move >= 0f) break;

                float s = wSum * h * h / tier.compliance;                  // wSum / α̃
                stiff += s;
                pull  += s * past;
                move   = -pull / (1f + stiff);
            }

            // The hard tier has the last word: the value never ends outside its band.
            Tier last = curve[curve.count - 1];
            bool clamped = false;
            if (last.IsHard)
            {
                float end = free + move;
                if      (end > last.max) { move = last.max - free; clamped = true; }
                else if (end < last.min) { move = last.min - free; clamped = true; }
            }

            // Each soft tier's λ is its spring's force at the final value (times h²): −C / α̃.
            float soft = 0f;
            for (int k = 0; k < curve.count; k++)
            {
                Tier tier = curve[k];
                if (tier.IsHard) continue;

                float C = 0f;
                if      (above) C = Mathf.Max(0f, (free - tier.max) + move);
                else if (below) C = Mathf.Min(0f, (free - tier.min) + move);
                lambda[li + k] = -C * h * h / tier.compliance;
                soft += lambda[li + k];
            }

            float dLambda = move / wSum - prior;
            if (clamped) lambda[li + curve.count - 1] += dLambda - (soft - prior);   // the hard tier carried the rest
            return dLambda;
        }

        /// <summary>
        /// Tet volume constraint. Same pattern with four particles; the gradient of the
        /// volume with respect to one corner is the opposite face's area-weighted normal / 3,
        /// i.e. the direction that corner must move to grow the tet fastest.
        /// </summary>
        /// <summary>
        /// How many times the hard tier of a volume constraint may be re-projected in one
        /// substep. Volume is cubic in the corner positions, so one linear correction can
        /// land well short of the bound when a tet arrives badly crushed — measured
        /// 2026-10-02: a weak-volume tet under violent motion inverted with a single pass.
        /// Repeating costs nothing when the floor is not violated, which is almost always.
        /// Distance needs no repeats: both ends move along the same line, so one correction is exact.
        /// </summary>
        public const int HardVolumePasses = 4;

        public static void ProjectTetVolume(in TetConstraint c, float[] lambda, int li,
                                            Vector3[] x, float[] w, float h)
        {
            float w0 = w[c.p0], w1 = w[c.p1], w2 = w[c.p2], w3 = w[c.p3];
            if (w0 + w1 + w2 + w3 <= 0f) return;

            for (int k = 0; k < c.curve.count; k++)
            {
                Tier tier = c.curve[k];
                int passes = tier.IsHard ? HardVolumePasses : 1;

                for (int pass = 0; pass < passes; pass++)
                {
                    Vector3 p0 = x[c.p0], p1 = x[c.p1], p2 = x[c.p2], p3 = x[c.p3];
                    float C = tier.Violation(TetVolume(p0, p1, p2, p3));
                    if (C == 0f) break;

                    Vector3 g1 = Vector3.Cross(p2 - p0, p3 - p0) / 6f;
                    Vector3 g2 = Vector3.Cross(p3 - p0, p1 - p0) / 6f;
                    Vector3 g3 = Vector3.Cross(p1 - p0, p2 - p0) / 6f;
                    Vector3 g0 = -(g1 + g2 + g3);

                    float wGrad = w0 * g0.sqrMagnitude + w1 * g1.sqrMagnitude
                                + w2 * g2.sqrMagnitude + w3 * g3.sqrMagnitude;
                    if (wGrad < 1e-30f) return;      // collapsed to a line or point

                    float alphaT  = tier.compliance / (h * h);
                    float dLambda = (-C - alphaT * lambda[li + k]) / (wGrad + alphaT);
                    lambda[li + k] += dLambda;

                    x[c.p0] += w0 * dLambda * g0;
                    x[c.p1] += w1 * dLambda * g1;
                    x[c.p2] += w2 * dLambda * g2;
                    x[c.p3] += w3 * dLambda * g3;
                }
            }
        }

        /// <summary>
        /// Re-project only the hard tier of a volume constraint (if it has one). Used after
        /// contacts so that a hard floor is not left crushed by a later hard constraint.
        /// A hard tier has α = 0, so its λ plays no part and none is kept.
        /// </summary>
        public static void ProjectTetHardTier(in TetConstraint c, Vector3[] x, float[] w)
        {
            if (c.curve.count == 0) return;
            Tier hard = c.curve[c.curve.count - 1];
            if (!hard.IsHard) return;

            var only = new TetConstraint { p0 = c.p0, p1 = c.p1, p2 = c.p2, p3 = c.p3, tau = c.tau,
                                           curve = new TierCurve { count = 1, t0 = hard } };
            ProjectTetVolume(in only, s_hardLambdaScratch, 0, x, w, 1f);
        }

        // λ slots for ProjectTetHardTier. Never read back: a hard tier's α̃·λ term is always 0.
        static readonly float[] s_hardLambdaScratch = new float[TierCurve.MaxTiers];

        /// <summary>
        /// Contact constraint. `s` is the substrate's answer for this particle: the nearest
        /// surface point, the outward normal n there, and the gap (signedDist).
        ///
        /// The same update as ProjectDistance, with one difference: the direction comes from
        /// the substrate instead of from subtracting two particles. Moving the particle along n
        /// opens the gap one for one, so the particle's gradient is n.
        ///
        /// A one-sided contact (a collision) is the same code. Its tiers have no upper bound,
        /// so a gap of any size above the surface is inside every band, and λ can only come
        /// out positive: it pushes out and never pulls.
        /// </summary>
        public static void ProjectContact(in ContactConstraint c, in SurfaceSample s, float[] lambda, int li,
                                          Vector3[] x, float[] w, float h)
        {
            // A soft surface point q = u·a + v·b + w·c belongs to three particles. Moving owner a
            // by δ moves q by u·δ, so a's gradient is −u·n: the gap can also be opened by moving
            // the surface back. A rigid substrate has no owners, and only the particle moves.
            bool  soft = s.p0 >= 0;
            float wp = w[c.particle];
            float wa = soft ? w[s.p0] * s.u : 0f;    // inverse mass × share
            float wb = soft ? w[s.p1] * s.v : 0f;
            float wc = soft ? w[s.p2] * s.w : 0f;
            float wSum = wp + wa * s.u + wb * s.v + wc * s.w;     // Σ wᵢ|∇ᵢC|²
            if (wSum <= 0f) return;                  // nothing here can move

            // n is held fixed during the update, so the gap changes by exactly wSum·dλ and all
            // the tiers can be solved at once, from the one surface query.
            Vector3 n = s.normal;
            float dLambda = SolveTiers(in c.curve, s.signedDist, wSum, h, lambda, li);

            x[c.particle] += wp * dLambda * n;       // lighter side moves more
            if (soft)
            {
                x[s.p0] -= wa * dLambda * n;
                x[s.p1] -= wb * dLambda * n;
                x[s.p2] -= wc * dLambda * n;
            }
        }

        /// <summary>
        /// Coulomb friction for one contact, applied straight after its normal update.
        ///
        /// The contact has just pushed the particle out of the surface by some distance.
        /// Friction may cancel up to μ times that distance of how far the particle slid along
        /// the surface this substep. A slide shorter than that is cancelled completely: it sticks.
        /// (The same rule the 4b-1 stopgap floor used, with the push read from the contact's λ.)
        ///
        /// It is a position correction and not part of the velocity pass on purpose. A substep
        /// moves the particle before any velocity is touched, so friction on velocities alone
        /// could stop a particle on a slope but never hold it: it would creep by g·sinθ·h² per substep.
        ///
        /// The substrate is taken as standing still over the substep. A moving bone's surface
        /// speed joins when bones move under tissue (4b-6).
        /// </summary>
        public static void ContactFriction(in ContactConstraint c, in SurfaceSample s, float[] lambda, int li,
                                           Vector3[] x, Vector3[] prev, float[] w)
        {
            if (c.friction <= 0f) return;

            // λ summed over the tiers: positive when the contact pressed back this substep.
            float push = 0f;
            for (int k = 0; k < c.curve.count; k++) push += lambda[li + k];
            if (push <= 0f) return;                  // resting in band, or being held on: nothing to grip with

            bool  soft = s.p0 >= 0;
            float wp = w[c.particle];
            float wa = soft ? w[s.p0] * s.u : 0f;
            float wb = soft ? w[s.p1] * s.v : 0f;
            float wc = soft ? w[s.p2] * s.w : 0f;
            float wSum = wp + wa * s.u + wb * s.v + wc * s.w;
            if (wSum <= 0f) return;

            // How far the particle has moved this substep relative to the surface point under it...
            Vector3 moved = x[c.particle] - prev[c.particle];
            if (soft)
                moved -= s.u * (x[s.p0] - prev[s.p0]) + s.v * (x[s.p1] - prev[s.p1]) + s.w * (x[s.p2] - prev[s.p2]);

            // ...and the part of that along the surface.
            Vector3 n     = s.normal;
            Vector3 slide = moved - Vector3.Dot(moved, n) * n;
            float   dist  = slide.magnitude;
            if (dist < 1e-12f) return;

            // The contact opened the gap by wSum·push. Cancel up to μ times that much slide; 1 = all of it.
            float   cancel = Mathf.Min(1f, c.friction * wSum * push / dist);
            Vector3 back   = slide * (cancel / wSum);

            x[c.particle] -= wp * back;
            if (soft)
            {
                x[s.p0] += wa * back;
                x[s.p1] += wb * back;
                x[s.p2] += wc * back;
            }
        }

        // ── Damping (velocity pass) ───────────────────────────────────────────

        /// <summary>
        /// Stiffness (1/α) summed over the soft tiers active at this value: the total
        /// spring constant the constraint has here. The hard tier is left out — it has no
        /// finite stiffness to scale damping by, and is already exact.
        /// </summary>
        static float ActiveStiffness(in TierCurve curve, float value)
        {
            float s = 0f;
            for (int k = 0; k < curve.count; k++)
            {
                Tier t = curve[k];
                if (!t.IsHard && t.Violation(value) != 0f) s += 1f / t.compliance;
            }
            return s;
        }

        /// <summary>
        /// Damp one distance constraint: slow the rate its length is changing.
        /// The damping force would be τ × stiffness × rate; applied over the substep, and
        /// solved implicitly for this one constraint, it removes the fraction k/(1+k) of the
        /// rate, with k = τ × stiffness × h × Σw. The fraction is always below 1, so damping
        /// can slow the motion but never reverse it, however large τ is.
        /// </summary>
        public static void DampDistance(in DistanceConstraint c, Vector3[] x, Vector3[] v, float[] w, float h)
        {
            float wa = w[c.a], wb = w[c.b];
            float wSum = wa + wb;
            if (wSum <= 0f || c.tau <= 0f) return;

            Vector3 d   = x[c.b] - x[c.a];
            float   len = d.magnitude;
            if (len < 1e-9f) return;

            float stiffness = ActiveStiffness(in c.curve, len);
            if (stiffness == 0f) return;             // inside the rest band: undamped

            Vector3 n    = d / len;
            float   rate = Vector3.Dot(n, v[c.b] - v[c.a]);
            float   k    = c.tau * stiffness * h * wSum;
            float   mu   = -rate * (k / (1f + k)) / wSum;

            v[c.a] -= wa * mu * n;
            v[c.b] += wb * mu * n;
        }

        /// <summary>Damp one tet: slow the rate its volume is changing. Same scheme as DampDistance.</summary>
        public static void DampTetVolume(in TetConstraint c, Vector3[] x, Vector3[] v, float[] w, float h)
        {
            float w0 = w[c.p0], w1 = w[c.p1], w2 = w[c.p2], w3 = w[c.p3];
            if (w0 + w1 + w2 + w3 <= 0f || c.tau <= 0f) return;

            Vector3 p0 = x[c.p0], p1 = x[c.p1], p2 = x[c.p2], p3 = x[c.p3];
            float stiffness = ActiveStiffness(in c.curve, TetVolume(p0, p1, p2, p3));
            if (stiffness == 0f) return;

            Vector3 g1 = Vector3.Cross(p2 - p0, p3 - p0) / 6f;
            Vector3 g2 = Vector3.Cross(p3 - p0, p1 - p0) / 6f;
            Vector3 g3 = Vector3.Cross(p1 - p0, p2 - p0) / 6f;
            Vector3 g0 = -(g1 + g2 + g3);

            float wGrad = w0 * g0.sqrMagnitude + w1 * g1.sqrMagnitude
                        + w2 * g2.sqrMagnitude + w3 * g3.sqrMagnitude;
            if (wGrad < 1e-30f) return;

            float rate = Vector3.Dot(g0, v[c.p0]) + Vector3.Dot(g1, v[c.p1])
                       + Vector3.Dot(g2, v[c.p2]) + Vector3.Dot(g3, v[c.p3]);
            float k  = c.tau * stiffness * h * wGrad;
            float mu = -rate * (k / (1f + k)) / wGrad;

            v[c.p0] += w0 * mu * g0;
            v[c.p1] += w1 * mu * g1;
            v[c.p2] += w2 * mu * g2;
            v[c.p3] += w3 * mu * g3;
        }

        /// <summary>Signed volume; positive when p3 is on the side p1→p2 winds toward.</summary>
        public static float TetVolume(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) =>
            Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), p3 - p0) / 6f;
    }
}
