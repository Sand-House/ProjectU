using System;

namespace ProjectU
{
    [Serializable]
    public class EnemyMeleeAttack : EnemyAttackAction
    {
        internal void Bind(EnemyUnitData.AttackSettings settings)
        {
            if (!settings.UseComboAttacks) ((MeleeAttack)Attack).SetData((MeleeAttackData)settings.Data);
            BindSettings(settings);
        }
    }
}
