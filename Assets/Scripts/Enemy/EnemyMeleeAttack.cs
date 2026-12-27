using System;

namespace ProjectU
{
    [Serializable]
    public class EnemyMeleeAttack : EnemyAttackAction
    {
        internal void Bind(EnemyUnitData.AttackSettings settings)
        {
            ((MeleeAttack)Attack).SetData((MeleeAttackData)settings.Data);
            ConfigureAction(settings);
            Enabled = true;
        }
    }
}
