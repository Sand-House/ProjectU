using System;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyProjectileAttack : EnemyAttackAction
    {
        internal void BindPool(ProjectilePool pool) => BindProjectilePool(pool);

        internal void Bind(EnemyUnitData.AttackSettings settings)
        {
            ((ProjectileAttack)Attack).SetData((ProjectileAttackData)settings.Data);
            BindSettings(settings);
        }
    }
}
