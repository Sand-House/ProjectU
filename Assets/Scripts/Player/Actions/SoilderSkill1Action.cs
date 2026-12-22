using System;

namespace ProjectU
{
    public sealed class SoilderSkill1Action : PlayerAttackActionBase, IProjectileLaunchModifier
    {
        private float explosionRadiusMultiplier = 1f;
        private double grenadeDamageMultiplier = 1d;
        private float lifetimeMultiplier = 1f;
        private ProjectileAttackData originalGrenadeData;

        public override PlayerActionSlot Slot => PlayerActionSlot.Skill1;
        public override float DamageMultiplier =>
            (float)Math.Min(float.MaxValue, (double)base.DamageMultiplier * grenadeDamageMultiplier);
        internal bool UsesGrenadeProjectile =>
            Attack is ProjectileAttack attack && attack != null && attack.gameObject == gameObject &&
            attack.IsConfiguredForExecution && attack.Data is ProjectileAttackData data &&
            data.ProjectilePrefab is ProjectileGrenade;

        internal void ApplyExplosionAugmentation(float radiusMultiplier, double damageMultiplier)
        {
            explosionRadiusMultiplier = (float)Math.Min(float.MaxValue, (double)explosionRadiusMultiplier * radiusMultiplier);
            grenadeDamageMultiplier = Math.Min(float.MaxValue, grenadeDamageMultiplier * damageMultiplier);
        }

        internal void ApplyLifetimeAugmentation(float multiplier) => lifetimeMultiplier = multiplier;

        internal void ApplyGrenadeChange(ProjectileAttackData replacement)
        {
            var attack = (ProjectileAttack)Attack;
            if (originalGrenadeData == null) originalGrenadeData = (ProjectileAttackData)attack.Data;
            attack.SetData(replacement);
        }

        internal override void ResetAugmentations()
        {
            base.ResetAugmentations();
            explosionRadiusMultiplier = 1f;
            grenadeDamageMultiplier = 1d;
            lifetimeMultiplier = 1f;
            if (originalGrenadeData != null)
            {
                ((ProjectileAttack)Attack).SetData(originalGrenadeData);
                originalGrenadeData = null;
            }
        }

        ProjectileLaunchData IProjectileLaunchModifier.ModifyProjectileLaunch(in ProjectileLaunchData launch)
        {
            float radiusMultiplier = (float)Math.Min(float.MaxValue,
                (double)launch.ExplosionRadiusMultiplier * explosionRadiusMultiplier);
            return new ProjectileLaunchData(launch.Damage, launch.PiercesEnemies, launch.Speed, launch.Lifetime,
                launch.SizeMultiplier, radiusMultiplier, launch.LifetimeMultiplier * lifetimeMultiplier, launch.ImpactSfx);
        }
    }
}

