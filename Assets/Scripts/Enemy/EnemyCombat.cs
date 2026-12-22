using System;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Combatant), typeof(UnitDataContainer))]
    public sealed class EnemyCombat : MonoBehaviour
    {
        private EnemyActionBase[] actions = Array.Empty<EnemyActionBase>();
        public System.Collections.Generic.IReadOnlyList<EnemyActionBase> Actions => actions;
        internal bool IsInitialized { get; private set; }

        private void Awake()
        {
            EnemyUnitData unit = TryGetComponent(out UnitDataContainer container) ? container.UnitData : null;
            if (unit == null || !unit.TryValidate(out _) || !TryGetComponent(out EnemyMeleeAttack melee) ||
                !TryGetComponent(out EnemyProjectileAttack projectile))
            {
                Debug.LogError("EnemyCombat requires valid EnemyUnitData and both attack components.", this);
                enabled = false;
                return;
            }

            actions = new EnemyActionBase[unit.Attacks.Count];
            for (int index = 0; index < actions.Length; index++)
                actions[index] = unit.Attacks[index].Data is MeleeAttackData ? melee : projectile;
            IsInitialized = true;
        }

        public bool IsBusy
        {
            get
            {
                foreach (EnemyActionBase action in actions)
                    if (action != null && (action.IsActive || action.IsDelayLocked)) return true;
                return false;
            }
        }
        public bool IsInPosition(Combatant target) => FindActionInPosition(target) >= 0;

        internal int FindActionInPosition(Combatant target)
        {
            for (int index = 0; index < actions.Length; index++)
            {
                EnemyActionBase action = actions[index];
                if (action != null && action.isActiveAndEnabled && action.IsInPosition(target)) return index;
            }
            return -1;
        }

        public bool TryStartAvailable(Combatant target) => TryStartAvailable(target, -1);

        internal bool TryStartAvailable(Combatant target, int firstInPosition)
        {
            if (!isActiveAndEnabled || IsBusy) return false;
            for (int index = 0; index < actions.Length; index++)
            {
                EnemyActionBase action = actions[index];
                // The search checked through the first match; later actions still need their own query.
                bool? inPosition = index <= firstInPosition ? index == firstInPosition : null;
                if (action != null && action.TryStart(ActionContext.Targeting(target, inPosition))) return true;
            }
            return false;
        }
        public void CancelAll(ActionCancelReason reason)
        {
            // Include unbound actions so death/teardown cannot leave a direct request alive.
            foreach (EnemyActionBase action in GetComponents<EnemyActionBase>()) action.CancelAndClear(reason);
        }
        private void OnDisable() => CancelAll(ActionCancelReason.Disabled);
    }
}
