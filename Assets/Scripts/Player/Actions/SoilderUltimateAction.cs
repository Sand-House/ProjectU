namespace ProjectU
{
    public sealed class SoilderUltimateAction : PlayerActionBase
    {
        private PlayerBuff buffs;
        private PlayerBuff Buffs => buffs != null ? buffs : (buffs = GetComponent<PlayerBuff>());

        public override PlayerActionSlot Slot => PlayerActionSlot.Ultimate;

        protected override bool CheckRequirements(in ActionContext request) => Buffs != null && Buffs.CanApply(PlayerBuffId.Overclock);
        protected override void OnAccepted(in ActionContext request) => Combat?.CancelReload();
        protected override ActionResult ExecuteCore(in ActionContext request) =>
            Buffs.TryApply(PlayerBuffId.Overclock) ? ActionResult.Completed : ActionResult.Failed;
    }
}

