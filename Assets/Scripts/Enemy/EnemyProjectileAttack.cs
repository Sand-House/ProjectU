using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(ProjectileAttack))]
    public sealed class EnemyProjectileAttack : EnemyAttackAction
    {
        internal void BindPool(ProjectilePool pool)
        {
            pool.Register(((ProjectileAttackData)Attack.Data).ProjectilePrefab);
            ((ProjectileAttack)Attack).Pool = pool;
        }

        protected override void Awake()
        {
            base.Awake();
            EnemyUnitData unit = UnitData;
            if (unit == null) return;

            EnemyUnitData.AttackSettings settings = unit.FindAttack<ProjectileAttackData>();
            if (settings == null)
            {
                enabled = false;
                return;
            }

            var projectile = GetComponent<ProjectileAttack>();
            projectile.SetData((ProjectileAttackData)settings.Data);
            ConfigureAttack(projectile, settings);
            ConfigureRange(unit);
            enabled = true;
        }
    }
}
