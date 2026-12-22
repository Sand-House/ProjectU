using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public static class DamageResolver
    {
        public static int CalculateDamage(in DamageContext context, bool critical)
        {
            if (!context.IsValid) return 0;
            double value = context.Damage * (IsCriticalHit(context, critical) ? (double)context.CriticalMultiplier : 1d);
            return (int)Math.Min(int.MaxValue, Math.Round(value, MidpointRounding.AwayFromZero));
        }

        // Returns damage taken by both regular and extra HP.
        public static int Apply(in DamageContext context, Combatant target, bool critical = false)
        {
            if (!context.CanHit(target)) return 0;
            bool hostileTarget = context.SourceFaction != target.Faction;
            bool earnsCharge = context.UltimateChargeOnHit > 0 &&
                context.SourceFaction == Faction.Player && target.Faction == Faction.Enemy;
            int appliedDamage = target.Mortal.TakeDamage(CalculateDamage(context, critical), context.Attacker);
            if (context.CrowdControl.Duration > 0f && target != null && target.IsAlive)
                target.CrowdControl.Apply(context.CrowdControl);
            if (appliedDamage <= 0 || context.Source == null) return appliedDamage;
            if (earnsCharge && context.Source.TryGetComponent(out PlayerUltimateGauge gauge))
                gauge.ChargeFromHit(context.UltimateChargeOnHit);
            if (hostileTarget && context.Source != null)
            {
                context.Source.ConfirmHit(IsCriticalHit(context, critical));
                if (target != null && target.Mortal.isDead) context.Source.ConfirmKill();
            }
            return appliedDamage;
        }

        private static bool IsCriticalHit(in DamageContext context, bool critical) => critical && context.CanCritical;

        // Area attacks select one hit per Combatant; any qualifying critical hitbox wins.
        public static int ApplyArea(in DamageContext context, Collider[] colliders, Predicate<Collider> filter = null)
        {
            var targets = new Dictionary<Combatant, bool>();
            foreach (Collider collider in colliders)
            {
                if (filter != null && !filter(collider)) continue;
                if (!Hitbox.TryResolve(collider, out Combatant target, out bool critical) || !context.CanHit(target)) continue;
                targets.TryGetValue(target, out bool existingCritical);
                targets[target] = existingCritical || critical;
            }
            int damagedCount = 0;
            foreach (var pair in targets)
                if (Apply(context, pair.Key, pair.Value) > 0) damagedCount++;
            return damagedCount;
        }
    }
}
