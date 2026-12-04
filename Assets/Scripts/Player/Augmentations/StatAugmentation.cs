using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Stat Card")]
    public sealed class StatAugmentation : AugmentationBase
    {
        private enum Stat
        {
            MoveSpeed, AttackMultiplier, MaxHealth, MaxStamina, AttackSpeed,
            MaxMagazine, ReloadDuration, ReloadSpeedMultiplier, DashDistance
        }

        [Serializable]
        private struct StatChange
        {
            public Stat stat;
            public float amount;

            public bool IsValid => Enum.IsDefined(typeof(Stat), stat) && float.IsFinite(amount) && amount != 0f;

            public float Adjust(float current) => (float)Math.Clamp((double)current + amount, -float.MaxValue, float.MaxValue);

            public int Adjust(int current) =>
                (int)Math.Clamp(Math.Round((double)current + amount, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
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

        public override void Apply(GameObject player)
        {
            var stats = player.GetComponent<PlayerStat>();
            foreach (StatChange change in changes)
            {
                switch (change.stat)
                {
                    case Stat.MoveSpeed: stats.MoveSpeed = change.Adjust(stats.MoveSpeed); break;
                    case Stat.AttackMultiplier: stats.AttackMultiplier = change.Adjust(stats.AttackMultiplier); break;
                    case Stat.MaxHealth: stats.MaxHealth = change.Adjust(stats.MaxHealth); break;
                    case Stat.MaxStamina: stats.MaxStamina = change.Adjust(stats.MaxStamina); break;
                    case Stat.AttackSpeed: stats.AttackSpeed = change.Adjust(stats.AttackSpeed); break;
                    case Stat.MaxMagazine: stats.MaxMagazine = change.Adjust(stats.MaxMagazine); break;
                    case Stat.ReloadDuration: stats.ReloadDuration = change.Adjust(stats.ReloadDuration); break;
                    case Stat.ReloadSpeedMultiplier: stats.ReloadSpeedMultiplier = change.Adjust(stats.ReloadSpeedMultiplier); break;
                    case Stat.DashDistance: stats.DashDistance = change.Adjust(stats.DashDistance); break;
                }
            }
        }
    }
}
