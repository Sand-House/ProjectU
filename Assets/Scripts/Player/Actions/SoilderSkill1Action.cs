using System;

namespace ProjectU
{
    public sealed class SoilderSkill1Action : PlayerAttackActionBase, IProjectileLaunchModifier
    {
        private float explosionRadiusMultiplier = 1f;
        private float lifetimeMultiplier = 1f;

        public override PlayerActionSlot Slot => PlayerActionSlot.Skill1;
        internal bool UsesGrenadeProjectile =>
            Attack is ProjectileAttack attack && attack != null && attack.gameObject == gameObject &&
            attack.IsConfiguredForExecution && attack.Data is ProjectileAttackData data &&
            data.ProjectilePrefab is ProjectileGrenade;

        internal void ApplyExplosionRadiusAugmentation(float multiplier) =>
            explosionRadiusMultiplier = (float)Math.Min(float.MaxValue, (double)explosionRadiusMultiplier * multiplier);

        internal void ApplyLifetimeAugmentation(float multiplier) => lifetimeMultiplier = multiplier;

        internal override void ResetAugmentations()
        {
            base.ResetAugmentations();
            explosionRadiusMultiplier = 1f;
            lifetimeMultiplier = 1f;
        }

        ProjectileLaunchData IProjectileLaunchModifier.ModifyProjectileLaunch(in ProjectileLaunchData launch)
        {
            float radiusMultiplier = (float)Math.Min(float.MaxValue,
                (double)launch.ExplosionRadiusMultiplier * explosionRadiusMultiplier);
            return new ProjectileLaunchData(launch.Damage, launch.PiercesEnemies, launch.SizeMultiplier,
                radiusMultiplier, launch.LifetimeMultiplier * lifetimeMultiplier, launch.Speed);
        }
    }
}

