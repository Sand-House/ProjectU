using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SoilderSkill2Action : PlayerActionBase
    {
        [SerializeField] private AudioClip firstAid;
        private PlayerBuff buffs;
        private PlayerBuff Buffs => buffs != null ? buffs : (buffs = GetOwnerComponent<PlayerBuff>());

        public override PlayerActionSlot Slot => PlayerActionSlot.Skill2;

        protected override bool CheckRequirements(in ActionContext request) => Buffs != null && Buffs.CanApply(PlayerBuffId.FirstAid);
        protected override void OnAccepted(in ActionContext request) => Combat?.CancelReload();
        protected override ActionResult ExecuteCore(in ActionContext request) =>
            Buffs.TryApply(PlayerBuffId.FirstAid) ? ActionResult.Completed : ActionResult.Failed;
        protected override void OnExecutionSucceeded() => SfxPlayer.Play2D(firstAid);
    }
}

