using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Stat Card")]
    public sealed class StatAugmentation : AugmentationBase
    {
        [Serializable]
        private struct StatChange
        {
            public PlayerStatType stat;
            public float amount;

            public bool IsValid => Enum.IsDefined(typeof(PlayerStatType), stat) && float.IsFinite(amount) && amount != 0f;
        }

        [SerializeField] private List<StatChange> changes = new List<StatChange>();

        public override bool CanApply(GameObject player) => player != null &&
            player.TryGetComponent<PlayerStat>(out var stats) && TryPreviewChanges(stats, out var values) &&
            stats.CanApplyAugmentation(values);

        internal override double GetStatValueAfterApply(PlayerStat stats, PlayerStatType stat)
        {
            double value = stats.GetAugmentedValue(stat);
            foreach (StatChange change in changes)
                if (change.stat == stat) value = PlayerStat.CalculateChangedValue(stat, value, change.amount);
            return stats.TryResolveAugmentationValue(stat, value, out double resolved) ? resolved : double.NaN;
        }

        public override void Apply(GameObject player) => TryApply(player);

        internal override bool TryApply(GameObject player)
        {
            if (player == null || !player.TryGetComponent<PlayerStat>(out var stats) || !TryPreviewChanges(stats, out var values))
                return false;

            int previousMaxHealth = stats.MaxHealth;
            int previousMaxMagazine = stats.MaxMagazine;
            if (!stats.TryApplyAugmentation(values)) return false;
            if (stats.MaxHealth > previousMaxHealth)
                player.GetComponent<Mortal>().TryRestoreHealth(stats.MaxHealth);
            else if (stats.MaxHealth < previousMaxHealth)
                stats.ClampHealthToMaximum();
            if (stats.MaxMagazine != previousMaxMagazine && player.TryGetComponent(out PlayerCombat combat))
            {
                if (stats.MaxMagazine > previousMaxMagazine) combat.RefillMagazine();
                else combat.ClampAmmoToMaximum();
            }
            return true;
        }

        private bool TryPreviewChanges(PlayerStat stats, out Dictionary<PlayerStatType, double> values)
        {
            values = null;
            if (changes == null || changes.Count == 0) return false;

            values = new Dictionary<PlayerStatType, double>(changes.Count);
            foreach (StatChange change in changes)
            {
                if (!change.IsValid) return false;
                if (!values.TryGetValue(change.stat, out double value)) value = stats.GetAugmentedValue(change.stat);
                values[change.stat] = PlayerStat.CalculateChangedValue(change.stat, value, change.amount);
            }

            return true;
        }
    }
}
