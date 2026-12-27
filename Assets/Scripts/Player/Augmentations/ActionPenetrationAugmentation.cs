using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Action Penetration Card")]
    public sealed class ActionPenetrationAugmentation : ActionAugmentationBase
    {
        [SerializeField, Min(1), Tooltip("Extra enemies a hitscan shot can pass through.")]
        private int amount = 1;

        public override bool CanApply(GameObject player)
        {
            PlayerAttackActionBase action = FindAction<PlayerAttackActionBase>(player);
            return amount > 0 && action?.Attack is HitscanAttack attack &&
                attack.OwningAction == action && attack.IsConfiguredForExecution;
        }

        public override void Apply(GameObject player) =>
            FindAction<PlayerAttackActionBase>(player).ApplyPenetrationAugmentation(amount);
    }
}
