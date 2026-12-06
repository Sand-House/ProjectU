using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Action Explosion Radius Card")]
    public sealed class ActionExplosionRadiusAugmentation : ActionAugmentationBase
    {
        [SerializeField, Min(1f), Tooltip("Multiplier applied to the target action's grenade explosion radius.")]
        private float radiusMultiplier = 1.5f;

        public override bool CanApply(GameObject player) =>
            float.IsFinite(radiusMultiplier) && radiusMultiplier > 1f &&
            FindAction<SoilderSkill1Action>(player)?.CanAugmentExplosionRadius == true;

        public override void Apply(GameObject player) =>
            FindAction<SoilderSkill1Action>(player).ApplyExplosionRadiusAugmentation(radiusMultiplier);
    }
}
