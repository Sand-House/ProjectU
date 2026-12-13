using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(50)]
    public sealed class SoilderAnimation : PlayerAnimationBase
    {
        private const int UpperBodyLayer = 1;
        private static readonly int Fire = Animator.StringToHash("Fire");
        private static readonly int Reload = Animator.StringToHash("Reload");
        private static readonly int ReloadSpeedMultiplier = Animator.StringToHash("ReloadSpeedMultiplier");
        private static readonly int Skill1 = Animator.StringToHash("Skill1");
        private static readonly int TossGrenade = Animator.StringToHash("Toss Grenade");
        private static readonly int RifleAim = Animator.StringToHash("Upper Body.Rifle Aim");
        private static readonly int firstAidState = Animator.StringToHash("Upper Body.First Aid");
        private static readonly int firstAidProgress = Animator.StringToHash("FirstAidProgress");

        private const float FirstAidClipDuration = 1.4f;
        // The needle meets the arm at this key in the First Aid clip.
        private const float InjectionProgress = 0.55f / FirstAidClipDuration;
        private const float SyringeDrawProgress = 0.17f / FirstAidClipDuration;
        private const float SyringeStowProgress = 1.15f / FirstAidClipDuration;

        [SerializeField] private GameObject firstAidSyringe;

        private PlayerStat stat;
        private PlayerMortal mortal;
        private bool reloadVisualActive;
        private bool hasFirstAidState;
        private bool firstAidVisualActive;

        public bool IsReloading => Combat != null && Combat.IsReloading;
        public bool IsThrowingGrenade => AnimatorComponent != null &&
            (AnimatorComponent.GetCurrentAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade ||
             (AnimatorComponent.IsInTransition(UpperBodyLayer) &&
              AnimatorComponent.GetNextAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade));
        public override bool CanApplyAimPose => !IsReloading && !IsThrowingGrenade && !firstAidVisualActive;

        protected override bool InitializeCharacterAnimation()
        {
            stat = GetComponent<PlayerStat>();
            mortal = GetComponent<PlayerMortal>();
            if (stat != null && AnimatorComponent.isHuman && AnimatorComponent.layerCount > UpperBodyLayer)
            {
                hasFirstAidState = AnimatorComponent.HasState(UpperBodyLayer, firstAidState);
                return true;
            }
            Debug.LogError("SoilderAnimation requires PlayerStat and a Humanoid Animator with an upper-body layer.", this);
            return false;
        }

        protected override void EnableCharacterAnimation()
        {
            Combat.OnReloadStarted += OnReloadStarted;
            Combat.OnReloadCompleted += OnReloadCompleted;
            if (Combat.IsReloading) OnReloadStarted();
            Motor.OnDashExecuted += OnDashExecuted;
            // Catch up if this visual component was disabled when the dash began.
            if (Motor.IsDashActionLocked) OnDashExecuted();
            if (mortal != null) mortal.OnDead += OnDeath;
        }

        protected override void DisableCharacterAnimation()
        {
            Combat.OnReloadStarted -= OnReloadStarted;
            Combat.OnReloadCompleted -= OnReloadCompleted;
            Motor.OnDashExecuted -= OnDashExecuted;
            if (mortal != null) mortal.OnDead -= OnDeath;
            reloadVisualActive = false;
            if (firstAidVisualActive) ReturnToRifleAim();
        }

        protected override void UpdateCharacterAnimation()
        {
            AnimatorComponent.SetFloat(ReloadSpeedMultiplier, stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier));
            // Cancellation has no completion event and must never refill the magazine.
            if (reloadVisualActive && !IsReloading) ReturnToRifleAim();
            if (hasFirstAidState) UpdateFirstAidVisual();
        }

        private void UpdateFirstAidVisual()
        {
            // A replacement in the same key slot may use a different animation.
            if (!Combat.isActiveAndEnabled || !(Combat.GetAction(PlayerActionSlot.Skill2) is SoilderSkill2Action action) ||
                !action.isActiveAndEnabled || !action.Owner.IsAlive || action.Owner.IsGameplayBlocked ||
                !action.IsActive)
            {
                if (firstAidVisualActive) ReturnToRifleAim();
                return;
            }

            if (!firstAidVisualActive)
            {
                firstAidVisualActive = true;
                AnimatorComponent.CrossFadeInFixedTime(firstAidState, 0.045f, UpperBodyLayer);
            }

            // Keep contact aligned to successful execution even if the action timings are tuned.
            float progress = action.Phase == ActionPhase.Windup
                ? InjectionProgress * action.WindupProgress
                : Mathf.Lerp(InjectionProgress, 1f, 1f - action.RecoveryRemaining / action.RecoveryTime);
            AnimatorComponent.SetFloat(firstAidProgress, progress);
            SetSyringeVisible(progress >= SyringeDrawProgress && progress < SyringeStowProgress);
        }

        private void SetSyringeVisible(bool visible)
        {
            if (firstAidSyringe != null && firstAidSyringe.activeSelf != visible)
                firstAidSyringe.SetActive(visible);
        }

        protected override void HandleAttackExecuted(PlayerActionSlot slot)
        {
            if (slot == PlayerActionSlot.Skill1)
            {
                // Visual playback only: the attack has already launched its grenade.
                reloadVisualActive = false;
                AnimatorComponent.ResetTrigger(Fire);
                AnimatorComponent.ResetTrigger(Reload);
                AnimatorComponent.SetTrigger(Skill1);
                return;
            }
            if (slot != PlayerActionSlot.PrimaryFire) return;
            reloadVisualActive = false;
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.ResetTrigger(Reload);
            AnimatorComponent.SetTrigger(Fire);
        }

        protected override void ResetCharacterAnimation() => ReturnToRifleAim();

        private void OnReloadStarted()
        {
            ClearFirstAidVisual();
            reloadVisualActive = true;
            AnimatorComponent.SetFloat(ReloadSpeedMultiplier, stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier));
            AnimatorComponent.ResetTrigger(Fire);
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.SetTrigger(Reload);
        }

        private void OnReloadCompleted() => ReturnToRifleAim();
        private void OnDashExecuted() => ReturnToRifleAim();

        private void OnDeath(GameObject attacker)
        {
            if (firstAidVisualActive) ReturnToRifleAim();
        }

        private void ReturnToRifleAim()
        {
            reloadVisualActive = false;
            ClearFirstAidVisual();
            AnimatorComponent.ResetTrigger(Fire);
            AnimatorComponent.ResetTrigger(Reload);
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.CrossFadeInFixedTime(RifleAim, 0.05f, UpperBodyLayer);
        }

        private void ClearFirstAidVisual()
        {
            firstAidVisualActive = false;
            SetSyringeVisible(false);
        }
    }
}
