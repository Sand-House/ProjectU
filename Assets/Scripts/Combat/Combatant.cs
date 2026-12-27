using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public enum Faction { Player, Enemy }
    public enum AttackTargetRule { Hostile, Friendly, Any }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Mortal), typeof(CrowdControl), typeof(EffectActivator))]
    public sealed class Combatant : MonoBehaviour
    {
        [SerializeField] private Faction faction = Faction.Enemy;
        [SerializeField, Tooltip("Only colliders with an explicit Hitbox receive damage.")] private bool requireHitbox;
        private ActionContainerBase actionContainer;
        private Mortal mortal;
        private CrowdControl crowdControl;
        private readonly List<MonoBehaviour> modifiers = new List<MonoBehaviour>();

        public Faction Faction { get => faction; set => faction = value; }
        public bool RequireHitbox => requireHitbox;
        public ActionContainerBase ActionContainer => actionContainer != null ? actionContainer :
            (actionContainer = GetComponent<ActionContainerBase>());
        internal IReadOnlyList<ActionBase> OwnedActions => ActionContainer != null ? ActionContainer.OwnedActions : Array.Empty<ActionBase>();
        internal TAction GetAction<TAction>() where TAction : ActionBase => ActionContainer?.GetAction<TAction>();
        internal bool OwnsAction(ActionBase action) => action != null && action.Owner == this;
        public Mortal Mortal
        {
            get
            {
                if (mortal == null) mortal = GetComponent<Mortal>();
                return mortal;
            }
        }
        public bool IsAlive => isActiveAndEnabled && Mortal != null && !Mortal.isDead;
        public CrowdControl CrowdControl => crowdControl != null ? crowdControl : (crowdControl = GetComponent<CrowdControl>());
        public bool IsStunned => CrowdControl.IsStunned;
        public float AttackSpeedMultiplier => CrowdControl.AttackSpeedMultiplier;
        internal event Action<bool> OnHitConfirmed;
        internal void ConfirmHit(bool critical) => OnHitConfirmed?.Invoke(critical);
        internal event Action OnKillConfirmed;
        internal void ConfirmKill() => OnKillConfirmed?.Invoke();
        public bool IsGameplayBlocked { get; private set; }
        public void SetGameplayBlocked(bool blocked) => IsGameplayBlocked = blocked;
        public float MovementSpeedMultiplier
        {
            get
            {
                GetComponents(modifiers);
                double multiplier = CrowdControl.MoveSpeedMultiplier;
                foreach (MonoBehaviour component in modifiers)
                    if (component != null && component.isActiveAndEnabled && component is IMovementSpeedModifier modifier)
                        multiplier = System.Math.Min(float.MaxValue,
                            multiplier * AttackDataBase.FiniteAtLeast(modifier.MovementSpeedMultiplier, 0f));
                return (float)multiplier;
            }
        }

        public bool IsInteractionBlocked
        {
            get
            {
                if (IsStunned) return true;
                GetComponents(modifiers);
                foreach (MonoBehaviour component in modifiers)
                    if (component != null && component.isActiveAndEnabled && component is IInteractionBlocker blocker && blocker.BlocksInteraction)
                        return true;
                return false;
            }
        }
        public bool IsPerformingAttack
        {
            get
            {
                foreach (ActionBase action in OwnedActions)
                    if (action.IsAttackAction && action.IsDelayLocked) return true;
                return false;
            }
        }

        public bool IsActionDelayLocked
        {
            get
            {
                foreach (ActionBase action in OwnedActions)
                    if (action.IsDelayLocked) return true;
                return false;
            }
        }

        public bool IsMovementLocked
        {
            get
            {
                if (IsStunned) return true;
                foreach (ActionBase action in OwnedActions)
                    if (action.BlocksMovement) return true;
                return false;
            }
        }

        internal bool BlocksAction(PlayerActionSlot slot, bool ignoreDelay, PlayerActionBase except = null)
        {
            foreach (ActionBase action in OwnedActions)
                if (action != except && !(ignoreDelay && action.IsDelayLocked) &&
                    (action is PlayerActionBase player ? player.Blocks(slot) : action.IsDelayLocked)) return true;
            return false;
        }

        internal bool BlocksAction(ActionBase requested, bool ignoreDelay, ActionBase except = null)
        {
            foreach (ActionBase action in OwnedActions)
                if (action != except && !(ignoreDelay && action.IsDelayLocked) && action.Blocks(requested)) return true;
            return false;
        }

        internal bool IsDelayBlocking(PlayerActionSlot slot)
        {
            foreach (ActionBase action in OwnedActions)
                if (action.IsDelayLocked && (action is PlayerActionBase player ? player.Blocks(slot) : true)) return true;
            return false;
        }

        public bool CanTarget(Combatant target, AttackTargetRule rule = AttackTargetRule.Hostile)
        {
            return target != null && target != this && target.IsAlive && Matches(Faction, target.Faction, rule);
        }

        internal static bool Matches(Faction source, Faction target, AttackTargetRule rule)
        {
            switch (rule)
            {
                case AttackTargetRule.Hostile: return source != target;
                case AttackTargetRule.Friendly: return source == target;
                case AttackTargetRule.Any: return true;
                default: return false;
            }
        }
    }
}
