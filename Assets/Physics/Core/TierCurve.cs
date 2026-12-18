namespace CharacterCreator.Physics
{
    /// <summary>
    /// One tier of a response curve (TDD §3.3): a band [min, max] on the measured value,
    /// and the compliance applied once the value leaves the band.
    ///
    /// Bounds are absolute — a length, a volume — not strains. The rest-state pass writes
    /// them from the tissue's strain-space profile (TissueMaterial), so the solver never
    /// needs to know which tissue a constraint belongs to.
    /// </summary>
    public struct Tier
    {
        public float min, max;
        public float compliance;   // α. 0 = hard: projected exactly onto its bound

        public bool IsHard => compliance == 0f;

        /// <summary>
        /// The constraint value C for this tier: how far the measured value sits outside
        /// the band, signed. Zero anywhere inside the band, including exactly on a bound —
        /// which is what makes each tier's force start from zero rather than jump.
        /// </summary>
        public float Violation(float value)
        {
            if (value > max) return value - max;
            if (value < min) return value - min;
            return 0f;
        }
    }

    /// <summary>
    /// Up to three nested tiers on one measured quantity (TDD §3.3, Appendix A.1).
    ///
    /// Tier 0's band is the rest band. Each further tier is wider and adds its own
    /// stiffness on top once the value passes its bounds; a hard tier, if present, is
    /// last and is never exceeded. Because each tier's force starts at zero on its own
    /// bound, the summed force is continuous and only its slope steps up at each boundary.
    ///
    /// Held inline rather than as an array so a constraint record stays one plain,
    /// fixed-size struct — one evaluation, no extra lookups, copyable into native memory.
    /// </summary>
    public struct TierCurve
    {
        public const int MaxTiers = 3;

        public int  count;
        public Tier t0, t1, t2;

        public Tier this[int k]
        {
            get => k == 0 ? t0 : k == 1 ? t1 : t2;
            set
            {
                if      (k == 0) t0 = value;
                else if (k == 1) t1 = value;
                else             t2 = value;
            }
        }

        /// <summary>
        /// The restoring force the curve settles to at a given value: Σ −C_k / α_k over the
        /// soft tiers. This is what XPBD converges to, since a settled tier holds
        /// λ_k = −C_k / α̃_k. Hard tiers are left out — their stiffness is infinite.
        /// Not used by the solver; it is the curve the solver is expected to reproduce.
        /// </summary>
        public float SettledForce(float value)
        {
            float f = 0f;
            for (int k = 0; k < count; k++)
            {
                Tier t = this[k];
                if (!t.IsHard) f -= t.Violation(value) / t.compliance;
            }
            return f;
        }
    }
}
