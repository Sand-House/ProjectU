using System;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyMeleeAttack : EnemyAttackAction
    {
        protected override void Initialize()
        {
            base.Initialize();
            EnemyUnitData unit = UnitData;
            if (unit == null) return;

            EnemyUnitData.AttackSettings settings = unit.FindAttack<MeleeAttackData>();
            if (settings == null)
            {
                Enabled = false;
                return;
            }

            if (!(Attack is MeleeAttack melee))
            {
                Enabled = false;
                return;
            }
            melee.SetData((MeleeAttackData)settings.Data);
            ConfigureAction(settings);
            Enabled = true;
        }
    }
}
