using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(110)]
    public sealed class EnemyActionContainer : ActionContainerBase
    {
        [SerializeReference, Tooltip("Match Unit Data attacks in order within each kind. Combo attacks count as melee.")]
        private EnemyActionBase[] actions = Array.Empty<EnemyActionBase>();

        protected override IEnumerable<ActionBase> EnumerateSerializedActions()
        {
            foreach (EnemyActionBase action in actions)
                if (action != null) yield return action;
        }

        // Unit data orders requests. The prefab orders implementations within each attack kind.
        // Resolving a prefab during stage validation must not change its managed references.
        internal bool TryResolveAttacks(EnemyUnitData unit, out EnemyAttackAction[] resolved, out bool requiresPool)
        {
            resolved = Array.Empty<EnemyAttackAction>();
            requiresPool = false;
            if (unit == null || !unit.TryValidate(out requiresPool)) return false;

            IReadOnlyList<ActionBase> owned = OwnedActions;
            var ordered = new EnemyAttackAction[unit.Attacks.Count];
            var executors = new HashSet<AttackBase>();
            int meleeIndex = 0, projectileIndex = 0;
            for (int index = 0; index < ordered.Length; index++)
            {
                EnemyAttackAction action;
                if (unit.Attacks[index].Data is MeleeAttackData)
                {
                    action = Next<EnemyMeleeAttack>(owned, ref meleeIndex);
                    if (!(action?.Attack is MeleeAttack)) return false;
                }
                else
                {
                    action = Next<EnemyProjectileAttack>(owned, ref projectileIndex);
                    if (!(action?.Attack is ProjectileAttack)) return false;
                }
                if (action.Attack.Origin == null || !executors.Add(action.Attack)) return false;
                ordered[index] = action;
            }
            resolved = ordered;
            return true;
        }

        private static T Next<T>(IReadOnlyList<ActionBase> owned, ref int cursor) where T : EnemyAttackAction
        {
            while (cursor < owned.Count)
                if (owned[cursor++] is T match) return match;
            return null;
        }
    }
}
