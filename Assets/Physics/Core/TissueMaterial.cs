using System;
using UnityEngine;

namespace CharacterCreator.Physics
{
    /// <summary>
    /// One tier of a tissue's response curve, written as strain rather than absolute size,
    /// so the same profile means the same thing on every element of every body.
    /// Strain is the fractional change from rest: −0.3 is 30% shorter (or smaller) than rest.
    /// </summary>
    [Serializable]
    public struct TierSpec
    {
        [Tooltip("Lower edge of this tier's band, as strain. -Infinity = no lower bound.")]
        public float lowerStrain;
        [Tooltip("Upper edge of this tier's band, as strain. Infinity = no upper bound.")]
        public float upperStrain;
        [Tooltip("Stiffness this tier ADDS once the value leaves its band, as a multiple of " +
                 "the base modulus. Tiers stack, so the slope beyond tier k is the sum of " +
                 "tiers 0..k. Ignored when hard.")]
        public float modulusScale;
        [Tooltip("Never exceeded (zero compliance). Only the last tier may be hard.")]
        public bool hard;

        public static TierSpec Elastic(float scale = 1f) =>
            new TierSpec { lowerStrain = 0f, upperStrain = 0f, modulusScale = scale };

        public static TierSpec Band(float lower, float upper, float scale) =>
            new TierSpec { lowerStrain = lower, upperStrain = upper, modulusScale = scale };

        public static TierSpec Hard(float lower, float upper) =>
            new TierSpec { lowerStrain = lower, upperStrain = upper, hard = true };
    }

    [Serializable]
    public class TierProfile
    {
        public TierSpec[] tiers = { TierSpec.Elastic() };

        public TierProfile() { }
        public TierProfile(params TierSpec[] tiers) { this.tiers = tiers; }

        /// <summary>
        /// Turns the strain-space profile into one element's absolute curve.
        ///
        /// THE COMPLIANCE RULE (accepted 2026-10-02): α = R² / (M · V)
        ///   R = the element's rest value (rest length, rest volume)
        ///   M = the tier's modulus, in pressure units
        ///   V = the volume of material the element stands for
        ///
        /// Why: XPBD stores energy C² / (2α) in a constraint. With this α that becomes
        /// ½ · M · (C/R)² · V — modulus × strain² × volume, the energy of a continuous block
        /// of the material. Summed over elements it is the body's energy whatever the element
        /// size, so firmness does not change with mesh resolution.
        /// </summary>
        public TierCurve ToCurve(float rest, float volume, float modulus)
        {
            var curve = new TierCurve { count = tiers.Length };
            for (int k = 0; k < tiers.Length; k++)
            {
                TierSpec s = tiers[k];
                curve[k] = new Tier
                {
                    min        = rest * (1f + s.lowerStrain),
                    max        = rest * (1f + s.upperStrain),
                    compliance = s.hard ? 0f : rest * rest / (s.modulusScale * modulus * volume),
                };
            }
            return curve;
        }

        /// <summary>Throws if the tiers are not nested, or a hard tier is not last.</summary>
        public void Validate(string label)
        {
            if (tiers == null || tiers.Length < 1 || tiers.Length > TierCurve.MaxTiers)
                throw new ArgumentException($"{label}: needs 1 to {TierCurve.MaxTiers} tiers.");

            for (int k = 0; k < tiers.Length; k++)
            {
                TierSpec s = tiers[k];
                if (s.lowerStrain > s.upperStrain)
                    throw new ArgumentException($"{label}: tier {k} has lower > upper.");
                if (s.hard && k != tiers.Length - 1)
                    throw new ArgumentException($"{label}: only the last tier may be hard.");
                if (!s.hard && !(s.modulusScale > 0f))
                    throw new ArgumentException($"{label}: tier {k} needs a positive modulus scale.");
                if (k > 0 && (s.lowerStrain > tiers[k - 1].lowerStrain ||
                              s.upperStrain < tiers[k - 1].upperStrain))
                    throw new ArgumentException($"{label}: tier {k} must contain tier {k - 1}'s band.");
            }
        }
    }

    /// <summary>
    /// A tissue's material values (TDD §3.6). Tuned by eye; every constraint's compliance
    /// is computed from these and the element's rest size by the rest-state pass.
    /// Read only when rest state is (re)built, never inside the solve loop.
    /// </summary>
    [Serializable]
    public class TissueMaterial
    {
        public string name = "Tissue";

        [Tooltip("Mass per unit volume. Particles get their mass from the tets around them.")]
        public float density = 1000f;

        [Tooltip("Firmness: the stretch modulus E, in pascals. The main knob to tune by eye.")]
        public float firmness = 30000f;

        [Tooltip("Volume modulus K as a multiple of E: how strongly the tissue keeps its " +
                 "volume relative to how firm it is. High for fat (keeps volume, reshapes easily).")]
        public float volumeRatio = 10f;

        [Tooltip("Relaxation time τ in seconds: internal friction. Damps how fast a constraint's " +
                 "value changes, so fast jitter dies much quicker than slow wobble.")]
        public float relaxationTime = 0.01f;

        [Tooltip("Curve for edge stretch (distance constraints).")]
        public TierProfile stretch = new TierProfile(
            TierSpec.Elastic(),
            TierSpec.Band(-0.3f, 0.3f, 3f));

        [Tooltip("Curve for tet volume. The hard floor is what stops a tet inverting.")]
        public TierProfile volume = new TierProfile(
            TierSpec.Elastic(),
            TierSpec.Hard(-0.7f, float.PositiveInfinity));

        public float VolumeModulus => firmness * volumeRatio;

        public TissueMaterial Clone()
        {
            var m = (TissueMaterial)MemberwiseClone();
            m.stretch = new TierProfile((TierSpec[])stretch.tiers.Clone());
            m.volume  = new TierProfile((TierSpec[])volume.tiers.Clone());
            return m;
        }

        public void Validate()
        {
            if (!(density > 0f) || !(firmness > 0f) || !(volumeRatio > 0f) || relaxationTime < 0f)
                throw new ArgumentException($"Material '{name}': density, firmness and volume ratio " +
                                            "must be positive; relaxation time not negative.");
            stretch.Validate($"Material '{name}' stretch");
            volume.Validate($"Material '{name}' volume");
        }
    }
}
