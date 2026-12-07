using UnityEngine;

namespace ProjectU
{
    public abstract class ActionAugmentationBase : AugmentationBase
    {
        [SerializeField] private PlayerActionSlot actionSlot = PlayerActionSlot.None;
        protected PlayerActionSlot ActionSlot => actionSlot;

        protected TAction FindAction<TAction>(GameObject player) where TAction : PlayerActionBase
        {
            if (player == null || !player.TryGetComponent(out PlayerCombat combat)) return null;
            var action = combat.GetAction(actionSlot) as TAction;
            return action != null && action.gameObject == player && action.isActiveAndEnabled ? action : null;
        }
    }
}
