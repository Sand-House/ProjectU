using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soilder Grenade Fuse Card")]
    public sealed class SoilderGrenadeFuseAugmentation : ActionAugmentationBase
    {
        [SerializeField, Range(0.01f, 1f)] private float lifetimeMultiplier = 0.6f;

        public override bool CanApply(GameObject player) =>
            lifetimeMultiplier >= 0.01f && lifetimeMultiplier < 1f &&
            FindAction<SoilderSkill1Action>(player)?.UsesGrenadeProjectile == true;

        public override void Apply(GameObject player) =>
            FindAction<SoilderSkill1Action>(player).ApplyLifetimeAugmentation(lifetimeMultiplier);
    }
}
