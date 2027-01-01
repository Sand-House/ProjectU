using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardSpinAction : VanguardSaberActionBase
    {
        [SerializeField, Min(0.01f)] private float spinDuration = 0.45f;
        private float remaining;
        protected override EffectType SlashEffect => EffectType.VanguardSpinSlash;

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!ExecuteOpening(Attack.Origin.position, OwnerTransform.forward)) return ActionResult.Failed;
            HideAttackAlert();
            SetSabers(true);
            var strike = (MeleeAttack)Attack;
            strike.GetVolume(strike.LastAttackPosition, OwnerTransform.forward, out Vector3 center, out Vector3 forward);
            Brain.Effects.PlayEffectAtOnce(SlashEffect,
                new VanguardSlashEffect.Sweep(center, forward, ((MeleeAttackData)strike.Data).Range, null));
            remaining = spinDuration;
            return ActionResult.Running;
        }

        protected override void TickActive(float deltaTime)
        {
            remaining -= deltaTime * TimingSpeedMultiplier;
            if (remaining <= 0f) FinishSaberAttack();
        }
    }
}
