using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Action Replacement Card")]
    public sealed class ActionReplacementAugmentation : ActionAugmentationBase
    {
        public override bool CanApply(GameObject player) =>
            player != null && player.TryGetComponent(out PlayerCombat combat) && combat.CanReplaceAction(ActionSlot, this);

        public override void Apply(GameObject player) => TryApply(player);

        internal override bool TryApply(GameObject player) =>
            player != null && player.TryGetComponent(out PlayerCombat combat) && combat.TryReplaceAction(ActionSlot, this);
    }
}
