using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SoilderUltimateAction : PlayerActionBase
    {
        [SerializeField] private AudioClip overclockActivate;
        [SerializeField] private AudioClip overclockEnd;
        private PlayerBuff buffs;
        private PlayerUltimateGauge gauge;
        private PlayerBuff Buffs => buffs != null ? buffs : (buffs = GetOwnerComponent<PlayerBuff>());
        private PlayerUltimateGauge Gauge => gauge != null ? gauge : (gauge = GetOwnerComponent<PlayerUltimateGauge>());

        public override PlayerActionSlot Slot => PlayerActionSlot.Ultimate;

        protected override bool CheckRequirements(in ActionContext request) =>
            Gauge != null && Gauge.CanUse && Buffs != null && Buffs.CanApply(PlayerBuffId.Overclock);
        protected override void OnAccepted(in ActionContext request) => Combat?.CancelReload();
        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            PlayerBuff activeBuffs = Buffs;
            if (activeBuffs == null || !activeBuffs.TryApply(PlayerBuffId.Overclock)) return ActionResult.Failed;
            Gauge.ConsumeCharge(() => activeBuffs != null && activeBuffs.IsActive(PlayerBuffId.Overclock));
            return ActionResult.Completed;
        }

        protected override void OnExecutionSucceeded()
        {
            SfxPlayer.Play2D(overclockActivate);
            if (!Buffs.IsActive(PlayerBuffId.Overclock)) return;
            Buffs.OnEffectsEnded -= HandleEffectsEnded;
            Buffs.OnEffectsEnded += HandleEffectsEnded;
        }

        private void HandleEffectsEnded()
        {
            if (Buffs.IsActive(PlayerBuffId.Overclock)) return;
            Buffs.OnEffectsEnded -= HandleEffectsEnded;
            if (Owner != null && Owner.IsAlive) SfxPlayer.Play2D(overclockEnd);
        }

        protected override void OnDestroy()
        {
            if (buffs != null) buffs.OnEffectsEnded -= HandleEffectsEnded;
        }
    }
}

