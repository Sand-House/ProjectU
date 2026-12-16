using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(MeleeAttack))]
    public sealed class EnemyMeleeAttack : EnemyAttackAction
    {
        protected override void Awake()
        {
            base.Awake();
            EnemyUnitData unit = UnitData;
            if (unit == null) return;

            EnemyUnitData.AttackSettings settings = unit.FindAttack<MeleeAttackData>();
            if (settings == null)
            {
                enabled = false;
                return;
            }

            var melee = GetComponent<MeleeAttack>();
            melee.SetData((MeleeAttackData)settings.Data);
            ConfigureAttack(melee, settings);
            enabled = true;
        }
    }
}
