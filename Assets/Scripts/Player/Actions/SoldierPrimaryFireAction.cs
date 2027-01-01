using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SoldierPrimaryFireAction : PlayerAttackActionBase
    {
        public override PlayerActionSlot Slot => PlayerActionSlot.PrimaryFire;
        private PlayerCamera aimView;
        private PlayerADS ads;
        private PlayerADS ADS => ads != null ? ads : (ads = GetOwnerComponent<PlayerADS>());

        protected override void OnExecutionSucceeded()
        {
            base.OnExecutionSucceeded();
            EffectActivator effects = GetOwnerComponent<EffectActivator>();
            if (Attack is HitscanAttack rifle && effects != null)
                effects.PlayEffectAtOnce(EffectType.PulseRifle, rifle);
        }

        protected override bool CheckRequirements(in ActionContext request)
        {
            Camera camera = Combat != null ? Combat.AimCamera : null;
            if (camera != null && (aimView == null || aimView.gameObject != camera.gameObject))
                aimView = camera.GetComponent<PlayerCamera>();
            return (camera == null || aimView == null || !aimView.IsAimTransitioning) && base.CheckRequirements(request);
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!(Attack is HitscanAttack hitscan)) return base.ExecuteCore(request);
            float previousOffset = hitscan.SpreadAngleOffset;
            float previousMultiplier = hitscan.SpreadAngleMultiplier;
            hitscan.SpreadAngleOffset = Stat?.GetEffectiveValue(PlayerStatType.PrimaryFireSpreadOffset) ?? 0f;
            hitscan.SpreadAngleMultiplier = previousMultiplier * (ADS != null && ADS.IsAiming ? ADS.SpreadAngleMultiplier : 1f);
            try { return base.ExecuteCore(request); }
            finally
            {
                hitscan.SpreadAngleOffset = previousOffset;
                hitscan.SpreadAngleMultiplier = previousMultiplier;
            }
        }
    }
}

