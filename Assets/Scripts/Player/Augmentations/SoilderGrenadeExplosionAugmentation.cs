using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soilder Grenade Explosion Card")]
    public sealed class SoilderGrenadeExplosionAugmentation : ActionAugmentationBase
    {
        [SerializeField, Min(ProjectileAttackData.MinScaleMultiplier), Tooltip("Multiplier applied to the target action's grenade explosion radius.")]
        private float radiusMultiplier = 1.5f;
        [SerializeField, Min(0f), Tooltip("Grenade damage multiplier applied before any fixed damage adjustment.")]
        private double damageMultiplier = 0.75d;

        public override bool CanApply(GameObject player) =>
            float.IsFinite(radiusMultiplier) && radiusMultiplier >= ProjectileAttackData.MinScaleMultiplier &&
            double.IsFinite(damageMultiplier) && damageMultiplier >= 0d &&
            ((radiusMultiplier > 1f && damageMultiplier < 1d) || (radiusMultiplier < 1f && damageMultiplier > 1d)) &&
            FindAction<SoilderSkill1Action>(player)?.UsesGrenadeProjectile == true;

        public override void Apply(GameObject player) =>
            FindAction<SoilderSkill1Action>(player).ApplyExplosionAugmentation(radiusMultiplier, damageMultiplier);
    }
}
