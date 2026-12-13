namespace ProjectU
{
    public sealed class SoilderUltimateAction : PlayerActionBase
    {
        private PlayerBuff buffs;
        private PlayerUltimateGauge gauge;
        private PlayerBuff Buffs => buffs != null ? buffs : (buffs = GetComponent<PlayerBuff>());
        private PlayerUltimateGauge Gauge => gauge != null ? gauge : (gauge = GetComponent<PlayerUltimateGauge>());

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
    }
}

