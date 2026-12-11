using UnityEngine;

namespace ProjectU
{
    public sealed class SoilderPrimaryFireAction : PlayerAttackActionBase
    {
        public override PlayerActionSlot Slot => PlayerActionSlot.PrimaryFire;
        private PlayerCamera aimView;
        private PlayerADS ads;
        private PlayerStat stat;
        private PlayerADS ADS => ads != null ? ads : (ads = GetComponent<PlayerADS>());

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
            if (stat == null) TryGetComponent(out stat);
            float previousOffset = hitscan.SpreadAngleOffset;
            float previousMultiplier = hitscan.SpreadAngleMultiplier;
            hitscan.SpreadAngleOffset = stat != null ? stat.GetEffectiveValue(PlayerStatType.PrimaryFireSpreadOffset) : 0f;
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

