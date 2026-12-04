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
            return amount > 0 && FindAction<PlayerAttackActionBase>(player)?.Attack is HitscanAttack attack &&
                attack != null && attack.gameObject == player && attack.IsConfiguredForExecution;
        }

        public override void Apply(GameObject player) =>
            FindAction<PlayerAttackActionBase>(player).ApplyPenetrationAugmentation(amount);
    }
}
