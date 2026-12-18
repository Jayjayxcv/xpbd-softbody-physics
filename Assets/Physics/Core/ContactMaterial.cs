using System;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// The values of one interface: what holds a tissue to the surface it slides on, or
    /// keeps two bodies apart (TDD §5.4, §5.6). Read only when rest state is (re)built,
    /// never inside the solve loop.
    ///
    /// A contact measures a gap, and a gap's rest value is zero, so it has no rest size
    /// to take a strain of. The interface supplies one: it is treated as a thin layer of
    /// thickness t between the particle and the surface — in the body, the fascia between
    /// layers or the covering of a bone. Gap ÷ t is then a strain, and the contact is
    /// authored like every other constraint: tiers in strain, compliance from the layer's
    /// modulus. A thicker interface is both softer and looser; a thinner one firmer and tighter.
    ///
    /// The thickness is a length to measure against, not an offset. The particle still
    /// rests on the surface, at a gap of zero.
    /// </summary>
    [Serializable]
    public class ContactMaterial
    {
        public string name = "Interface";

        [Tooltip("Thickness t of the thin layer the contact stands for, in metres. Gap limits are fractions of it.")]
        public float thickness = 0.001f;

        [Tooltip("Modulus M of that layer, in pascals. The pressure needed per metre of gap is M / t.")]
        public float modulus = 100000f;

        [Tooltip("Curve for the gap, as strain of the thickness: -0.5 is half a thickness inside the surface, " +
                 "+0.5 half a thickness lifted off. An upper bound of Infinity on every tier makes the contact " +
                 "one-sided: it pushes out and never pulls back.")]
        public TierProfile gap = Layer();

        [Tooltip("Coulomb friction coefficient: sliding is resisted with up to this fraction of the pressing force.")]
        public float friction = 0f;

        /// <summary>
        /// A sliding layer's curve (TDD §5.4): rest at the surface exactly, firm either way,
        /// and never more than half a thickness inside or lifted off. Two-sided, so a particle
        /// that lifts is pulled back: no air gaps.
        /// </summary>
        public static TierProfile Layer() => new TierProfile(
            TierSpec.Elastic(),
            TierSpec.Hard(-0.5f, 0.5f));

        /// <summary>
        /// A collision's curve (TDD §5.6): the same inside, no upper bound outside. Bodies
        /// that only sometimes touch are pushed apart and never pulled together.
        /// </summary>
        public static TierProfile Collision() => new TierProfile(
            TierSpec.Band(0f, float.PositiveInfinity, 1f),
            TierSpec.Hard(-0.5f, float.PositiveInfinity));

        /// <summary>
        /// One particle's absolute curve on the gap. `area` is the surface area the particle
        /// stands for.
        ///
        /// The compliance rule is the one every constraint uses (TDD §3.6), α = R² / (M · V),
        /// with R = t and V = area · t: the piece of the layer under this particle. That makes
        /// α = t / (M · area), so the same interface feels the same at any mesh resolution.
        /// </summary>
        public TierCurve ToCurve(float area)
        {
            TierCurve curve = gap.ToCurve(thickness, area * thickness, modulus);

            // ToCurve bounds the layer's thickness, t·(1 + strain). The solver measures the
            // gap, which is that thickness minus t.
            for (int k = 0; k < curve.count; k++)
            {
                Tier tier = curve[k];
                tier.min -= thickness;
                tier.max -= thickness;
                curve[k] = tier;
            }
            return curve;
        }

        public ContactMaterial Clone()
        {
            var m = (ContactMaterial)MemberwiseClone();
            m.gap = new TierProfile((TierSpec[])gap.tiers.Clone());
            return m;
        }

        public void Validate()
        {
            if (!(thickness > 0f) || !(modulus > 0f) || friction < 0f)
                throw new ArgumentException($"Interface '{name}': thickness and modulus must be positive; " +
                                            "friction not negative.");
            gap.Validate($"Interface '{name}' gap");
        }
    }
}
