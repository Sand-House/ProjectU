using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soilder Grenade Explosion Card")]
    public sealed class SoilderGrenadeExplosionAugmentation : ActionAugmentationBase
    {
        [SerializeField, Min(0.01f), Tooltip("Multiplier applied to the target action's grenade explosion radius.")]
        private float radiusMultiplier = 1.5f;
        [SerializeField, Tooltip("Fixed damage added after the attack power multiplier.")]
        private float flatDamage = -25f;

        public override bool CanApply(GameObject player) =>
            float.IsFinite(radiusMultiplier) && radiusMultiplier >= 0.01f && float.IsFinite(flatDamage) &&
            ((radiusMultiplier > 1f && flatDamage < 0f) || (radiusMultiplier < 1f && flatDamage > 0f)) &&
            FindAction<SoilderSkill1Action>(player)?.UsesGrenadeProjectile == true;

        public override void Apply(GameObject player)
        {
            var action = FindAction<SoilderSkill1Action>(player);
            action.ApplyExplosionRadiusAugmentation(radiusMultiplier);
            action.ApplyDamageAugmentation(flatDamage, 0f);
        }
    }
}
