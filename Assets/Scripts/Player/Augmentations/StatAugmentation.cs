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

        public override bool CanApply(GameObject player)
        {
            if (player == null || !player.TryGetComponent<PlayerStat>(out _) || changes == null || changes.Count == 0)
                return false;

            foreach (StatChange change in changes)
                if (!change.IsValid) return false;

            return true;
        }

        internal override double GetStatValueAfterApply(PlayerStat stats, PlayerStatType stat)
        {
            double value = stats.GetValue(stat);
            foreach (StatChange change in changes)
                if (change.stat == stat) value = PlayerStat.CalculateChangedValue(stat, value, change.amount);
            return value;
        }

        public override void Apply(GameObject player)
        {
            var stats = player.GetComponent<PlayerStat>();
            int previousMaxHealth = stats.MaxHealth;
            int previousMaxMagazine = stats.MaxMagazine;
            foreach (StatChange change in changes)
                stats.AddValue(change.stat, change.amount);
            if (stats.MaxHealth < previousMaxHealth)
                stats.ClampHealthToMaximum();
            if (stats.MaxMagazine < previousMaxMagazine && player.TryGetComponent(out PlayerCombat combat))
                combat.ClampAmmoToMaximum();
        }
    }
}
