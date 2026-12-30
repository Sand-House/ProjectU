using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardSpinAction : VanguardSaberActionBase
    {
        [SerializeField, Min(0.01f)] private float spinDuration = 0.45f;
        private float remaining;

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!ExecuteOpening(Attack.Origin.position, OwnerTransform.forward)) return ActionResult.Failed;
            HideAttackAlert();
            SetSabers(true);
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
