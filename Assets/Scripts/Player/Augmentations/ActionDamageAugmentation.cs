using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Action Damage Card")]
    public sealed class ActionDamageAugmentation : ActionAugmentationBase
    {
        [SerializeField, Tooltip("Flat damage added to the target action.")] private float amount;
        [Min(0f), SerializeField, Tooltip("Zero keeps the current critical multiplier.")]
        private float criticalMultiplier;

        public override bool CanApply(GameObject player)
        {
            if (!float.IsFinite(amount) || !float.IsFinite(criticalMultiplier)) return false;

            var action = FindAction<PlayerAttackActionBase>(player);
            if (action == null) return false;

            AttackBase attack = action.Attack;
            return attack != null && attack.OwningAction == action && attack.IsConfiguredForExecution &&
                (criticalMultiplier == 0f ? amount != 0f : criticalMultiplier >= 1f && attack.Data.CanCritical);
        }

        public override void Apply(GameObject player) =>
            FindAction<PlayerAttackActionBase>(player).ApplyDamageAugmentation(amount, criticalMultiplier);
    }
}
