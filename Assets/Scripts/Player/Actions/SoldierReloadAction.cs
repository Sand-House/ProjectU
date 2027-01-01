using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SoldierReloadAction : PlayerActionBase, IPlayerReloadAction
    {
        internal const float MagazineRemovedProgress = 0.38f;
        internal const float MagazineInsertedProgress = 0.81f;

        [Header("SFX")]
        [SerializeField] private AudioClip magazineRemove;
        [SerializeField] private AudioClip magazineInsert;
        [SerializeField] private AudioClip reloadComplete;

        private PlayerStat stat;
        private float totalWork;
        private float workRemaining;
        private bool magazineRemoved;
        private bool magazineInserted;
        private PlayerStat Stat => stat != null ? stat : (stat = GetOwnerComponent<PlayerStat>());
        private float ReloadSpeed => Stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier);
        public override PlayerActionSlot Slot => PlayerActionSlot.Reload;
        public override PlayerActionStage Stage => PlayerActionStage.CombatLateUpdate;
        protected override bool UsesDelayLock => false;
        public bool IsReloading => Phase == ActionPhase.Active;
        public float ReloadRemaining => IsReloading ? workRemaining / ReloadSpeed : 0f;
        public float Progress => IsReloading ? 1f - workRemaining / totalWork : 0f;

        protected override bool BlocksCore(PlayerActionSlot slot)
            => slot == PlayerActionSlot.PrimaryFire || slot == PlayerActionSlot.SecondaryFire || slot == PlayerActionSlot.Reload;

        protected override bool CheckRequirements(in ActionContext request)
            => Combat != null && Combat.isActiveAndEnabled && Stat != null && Combat.CurrentAmmo < Combat.MaxAmmo;

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            totalWork = Stat.ReloadDuration;
            workRemaining = totalWork;
            return ActionResult.Running;
        }

        protected override void OnExecutionSucceeded()
        {
            magazineRemoved = false;
            magazineInserted = false;
            Combat.NotifyReloadStarted();
        }

        protected override void TickActive(float deltaTime)
        {
            if (Combat == null || !Combat.isActiveAndEnabled || Owner.BlocksAction(Slot, false, this))
            {
                Cancel();
                return;
            }
            workRemaining = Mathf.Max(0f, workRemaining - deltaTime * ReloadSpeed);
            PlayReloadProgress(Progress);
            if (workRemaining > 0f) return;
            FinishActive();
            Combat.CompleteReload();
            SfxPlayer.Play2D(reloadComplete);
        }

        private void PlayReloadProgress(float progress)
        {
            if (!magazineRemoved && progress >= MagazineRemovedProgress)
            {
                magazineRemoved = true;
                SfxPlayer.Play2D(magazineRemove);
            }
            if (!magazineInserted && progress >= MagazineInsertedProgress)
            {
                magazineInserted = true;
                SfxPlayer.Play2D(magazineInsert);
            }
        }

        protected override void Cleanup(ActionCancelReason reason) => workRemaining = 0f;
    }
}
