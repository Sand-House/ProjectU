using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Soldier Grenade Fuse Card")]
    public sealed class SoldierGrenadeFuseAugmentation : ActionAugmentationBase
    {
        private const float MinFuseLifetimeMultiplier = 0.01f;

        [SerializeField, Range(MinFuseLifetimeMultiplier, 1f)] private float lifetimeMultiplier = 0.6f;

        public override bool CanApply(GameObject player) =>
            lifetimeMultiplier >= MinFuseLifetimeMultiplier && lifetimeMultiplier < 1f &&
            FindAction<SoldierSkill1Action>(player)?.UsesGrenadeProjectile == true;

        public override void Apply(GameObject player) =>
            FindAction<SoldierSkill1Action>(player).ApplyLifetimeAugmentation(lifetimeMultiplier);
    }
}
