namespace ProjectU
{
    public sealed class SoilderSkill2Action : PlayerActionBase
    {
        private PlayerBuff buffs;
        private PlayerBuff Buffs => buffs != null ? buffs : (buffs = GetComponent<PlayerBuff>());

        public override PlayerActionSlot Slot => PlayerActionSlot.Skill2;

        protected override bool CheckRequirements(in ActionContext request) => Buffs != null && Buffs.CanApply(PlayerBuffId.FirstAid);
        protected override void OnAccepted(in ActionContext request) => Combat?.CancelReload();
        protected override ActionResult ExecuteCore(in ActionContext request) =>
            Buffs.TryApply(PlayerBuffId.FirstAid) ? ActionResult.Completed : ActionResult.Failed;
    }
}

