using System;
using UnityEngine;

namespace ProjectU
{
    public enum AugmentationCharacter { Any, Soilder }
    public abstract class AugmentationBase : ScriptableObject
    {
        private enum StatCheckTiming { Current, AfterApply }
        private enum StatComparison { AtLeast, AtMost, GreaterThan, LessThan }

        [Serializable]
        private struct StatRequirement
        {
            public PlayerStatType stat;
            public StatCheckTiming timing;
            public StatComparison comparison;
            public double threshold;

            public bool IsMet(double value)
            {
                if (!double.IsFinite(value) || !double.IsFinite(threshold)) return false;

                int relation = value.CompareTo(threshold);
                if (!PlayerStat.IsInteger(stat) && Math.Abs(threshold) <= float.MaxValue &&
                    Mathf.Approximately((float)value, (float)threshold))
                    relation = 0;

                return comparison switch
                {
                    StatComparison.AtLeast => relation >= 0,
                    StatComparison.AtMost => relation <= 0,
                    StatComparison.GreaterThan => relation > 0,
                    StatComparison.LessThan => relation < 0,
                    _ => false
                };
            }
        }

        [SerializeField] private string id;
        [SerializeField] private string title;
        [TextArea, SerializeField] private string description;
        [SerializeField] private RewardRarity rarity;
        [SerializeField] private AugmentationCharacter character;
        [Min(0), SerializeField, Tooltip("Zero allows unlimited acquisitions.")] private int maxAcquisitions;
        [SerializeField] private string exclusiveGroup;
        [SerializeField, Tooltip("All requirements must pass both when offering and when selecting the card.")]
        private StatRequirement[] statRequirements = Array.Empty<StatRequirement>();

        public string Id => id;
        public string Title => title;
        public string Description => description;
        public RewardRarity Rarity => rarity;
        public AugmentationCharacter Character => character;
        public int MaxAcquisitions => maxAcquisitions;
        public string ExclusiveGroup => exclusiveGroup;

        internal bool MeetsStatRequirements(GameObject player)
        {
            if (statRequirements == null || statRequirements.Length == 0) return true;
            if (!player.TryGetComponent<PlayerStat>(out var stats)) return false;

            foreach (StatRequirement requirement in statRequirements)
            {
                double value = requirement.timing switch
                {
                    StatCheckTiming.Current => stats.GetValue(requirement.stat),
                    StatCheckTiming.AfterApply => GetStatValueAfterApply(stats, requirement.stat),
                    _ => double.NaN
                };
                if (!requirement.IsMet(value)) return false;
            }

            return true;
        }

        internal virtual double GetStatValueAfterApply(PlayerStat stats, PlayerStatType stat) => stats.GetValue(stat);

        // Eligibility checks are also used when drawing offers, so they must be read-only.
        public abstract bool CanApply(GameObject player);

        // Called immediately after CanApply succeeds for the same player.
        public abstract void Apply(GameObject player);

        internal virtual bool TryApply(GameObject player)
        {
            Apply(player);
            return true;
        }
    }
}
