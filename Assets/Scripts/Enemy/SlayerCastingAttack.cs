using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SlayerCastingAttack : EnemyMeleeAttack
    {
        private EffectActivator charging;

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            if (WindupTime <= 0f) return;
            charging = Brain.Effects;
            charging.PlayEffect(EffectType.SlayerCharge, 0f, this);
        }

        protected override void StopPreparation()
        {
            base.StopPreparation();
            if (charging != null) charging.Stop(EffectType.SlayerCharge);
            charging = null;
        }

        protected override void OnExecutionSucceeded()
        {
            if (!(Attack is MeleeAttack melee) || !(melee.Data is MeleeAttackData data)) return;
            melee.GetVolume(melee.LastAttackPosition, CommittedDirection, out Vector3 origin, out Vector3 forward);
            origin.y = OwnerTransform.position.y;
            Brain.Effects.PlayEffectAtOnce(EffectType.SlayerImpact,
                new AttackAlertArea(AttackAlertShape.Rectangle, origin, forward, data.Range, data.Width));
        }
    }
}
