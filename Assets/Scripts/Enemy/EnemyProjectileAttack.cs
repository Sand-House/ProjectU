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

        internal void Bind(EnemyUnitData.AttackSettings settings)
        {
            ((ProjectileAttack)Attack).SetData((ProjectileAttackData)settings.Data);
            ConfigureAction(settings);
            Enabled = true;
        }
    }
}
