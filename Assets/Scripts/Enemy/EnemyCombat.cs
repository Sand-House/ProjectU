using System;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Combatant), typeof(UnitDataContainer), typeof(EnemyActionContainer))]
    public sealed class EnemyCombat : MonoBehaviour
    {
        private Combatant owner;
        private EnemyActionBase[] actions = Array.Empty<EnemyActionBase>();
        public System.Collections.Generic.IReadOnlyList<EnemyActionBase> Actions => actions;
        internal bool IsInitialized { get; private set; }

        private void Awake()
        {
            owner = GetComponent<Combatant>();
            EnemyUnitData unit = TryGetComponent(out UnitDataContainer container) ? container.UnitData : null;
            var actionContainer = GetComponent<EnemyActionContainer>();
            if (!actionContainer.TryResolveAttacks(unit, out EnemyAttackAction[] ordered, out _))
            {
                Debug.LogError("EnemyCombat requires valid unit data and a separate matching action and executor for each attack.", this);
                enabled = false;
                return;
            }

            foreach (ActionBase action in actionContainer.OwnedActions)
                if (action is EnemyMeleeAttack || action is EnemyProjectileAttack || action is EnemyPatternActionBase)
                    action.Enabled = false;
            for (int index = 0; index < ordered.Length; index++)
            {
                if (ordered[index] is EnemyMeleeAttack melee) melee.Bind(unit.Attacks[index]);
                else if (ordered[index] is EnemyProjectileAttack ranged) ranged.Bind(unit.Attacks[index]);
                else ordered[index].BindSettings(unit.Attacks[index]);
            }
            actions = ordered;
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

        internal bool HasUnfinishedAction
        {
            get
            {
                // A timed recovery can reach Ready before LateUpdate dispatches OnCompleted.
                foreach (ActionBase action in owner.OwnedActions)
                    if (action.HasPendingCompletion || action.IsDelayLocked) return true;
                return false;
            }
        }

        public bool IsInPosition(Combatant target) => FindActionInPosition(target) >= 0;

        internal int FindActionInPosition(Combatant target)
        {
            // Close in for a ready short-range attack instead of waiting for a longer one to cool down.
            // When every action is cooling down, keep the existing attack distance.
            bool hasReadyAttack = false;
            foreach (EnemyActionBase action in actions)
                if (action.IsAvailable && action.CooldownRemaining <= 0f)
                {
                    hasReadyAttack = true;
                    break;
                }
            for (int index = 0; index < actions.Length; index++)
            {
                EnemyActionBase action = actions[index];
                if (action.IsAvailable && (!hasReadyAttack || action.CooldownRemaining <= 0f) &&
                    action.IsInPosition(target)) return index;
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
            if (owner != null) owner.ActionContainer?.CancelAll(reason);
        }
        private void OnDisable() => CancelAll(ActionCancelReason.Disabled);
    }
}
