using System;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyProjectileAttack : EnemyAttackAction
    {
        internal void BindPool(ProjectilePool pool)
        {
            pool.Register(((ProjectileAttackData)Attack.Data).ProjectilePrefab);
            ((ProjectileAttack)Attack).Pool = pool;
        }

        protected override void Initialize()
        {
            base.Initialize();
            EnemyUnitData unit = UnitData;
            if (unit == null) return;

            EnemyUnitData.AttackSettings settings = unit.FindAttack<ProjectileAttackData>();
            if (settings == null)
            {
                Enabled = false;
                return;
            }

            if (!(Attack is ProjectileAttack projectile))
            {
                Enabled = false;
                return;
            }
            projectile.SetData((ProjectileAttackData)settings.Data);
            ConfigureAction(settings);
            Enabled = true;
        }
    }
}
