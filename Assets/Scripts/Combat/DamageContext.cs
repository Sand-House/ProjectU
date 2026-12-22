using UnityEngine;

namespace ProjectU
{
    // A value snapshot. In-flight projectiles never read mutable attack assets or character stats.
    public readonly struct DamageContext
    {
        public bool IsValid { get; }
        public Combatant Source { get; }
        public GameObject Attacker { get; }
        public Faction SourceFaction { get; }
        public AttackTargetRule TargetRule { get; }
        public float Damage { get; }
        public int UltimateChargeOnHit { get; }
        public CrowdControlData CrowdControl { get; }
        public bool CanCritical { get; }
        public float CriticalMultiplier { get; }
        public int HitMask { get; }

        public DamageContext(Combatant source, AttackDataBase data, float damageMultiplier = 1f,
            float flatDamage = 0f, float criticalMultiplierOverride = 0f)
        {
            IsValid = source != null && data != null;
            Source = source;
            Attacker = source != null ? source.gameObject : null;
            SourceFaction = source != null ? source.Faction : default;
            TargetRule = data != null ? data.TargetRule : default;
            double additiveDamage = float.IsNaN(flatDamage) || float.IsInfinity(flatDamage) ? 0d : flatDamage;
            double damage = data != null ? (double)data.Damage * AttackDataBase.FiniteAtLeast(damageMultiplier, 0f) + additiveDamage : 0d;
            Damage = (float)System.Math.Clamp(damage, 0d, int.MaxValue);
            UltimateChargeOnHit = data != null ? data.UltimateChargeOnHit : 0;
            CrowdControl = data != null ? data.CrowdControl : default;
            CanCritical = data != null && data.CanCritical;
            float criticalOverride = AttackDataBase.FiniteAtLeast(criticalMultiplierOverride, 0f);
            CriticalMultiplier = data == null ? 1f : criticalOverride >= 1f ? criticalOverride : data.CriticalMultiplier;
            HitMask = data != null ? (int)data.HitMask : 0;
        }

        public bool CanHit(Combatant target)
            => IsValid && target != null && target != Source && target.IsAlive &&
               Combatant.Matches(SourceFaction, target.Faction, TargetRule);
    }
}
