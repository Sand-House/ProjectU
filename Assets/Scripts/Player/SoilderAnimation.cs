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
        private static readonly int overclockState = Animator.StringToHash("Upper Body.Overclock");
        private static readonly int overclockProgress = Animator.StringToHash("OverclockProgress");

        private const float FirstAidClipDuration = 1.4f;
        // The needle meets the arm at this key in the First Aid clip.
        private const float InjectionProgress = 0.55f / FirstAidClipDuration;
        private const float SyringeDrawProgress = 0.17f / FirstAidClipDuration;
        private const float SyringeStowProgress = 1.15f / FirstAidClipDuration;
        // The left fingers press the earpiece at 0.42 seconds in the 0.9-second clip.
        private const float CommsPressProgress = 0.42f / 0.9f;

        [SerializeField] private GameObject firstAidSyringe;
        [SerializeField] private GameObject overclockIndicator;

        private PlayerStat stat;
        private PlayerMortal mortal;
        private PlayerBuff buffs;
        private bool reloadVisualActive;
        private bool hasFirstAidState;
        private bool hasOverclockState;
        private int activeCastState;

        public bool IsReloading => Combat != null && Combat.IsReloading;
        public bool IsThrowingGrenade => AnimatorComponent != null &&
            (AnimatorComponent.GetCurrentAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade ||
             (AnimatorComponent.IsInTransition(UpperBodyLayer) &&
              AnimatorComponent.GetNextAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade));
        public override bool CanApplyAimPose => !IsReloading && !IsThrowingGrenade && activeCastState == 0;

        protected override bool InitializeCharacterAnimation()
        {
            stat = GetComponent<PlayerStat>();
            mortal = GetComponent<PlayerMortal>();
            buffs = GetComponent<PlayerBuff>();
            if (stat != null && AnimatorComponent.isHuman && AnimatorComponent.layerCount > UpperBodyLayer)
            {
                hasFirstAidState = AnimatorComponent.HasState(UpperBodyLayer, firstAidState);
                hasOverclockState = AnimatorComponent.HasState(UpperBodyLayer, overclockState);
                return true;
            }
            Debug.LogError("SoilderAnimation requires PlayerStat and a Humanoid Animator with an upper-body layer.", this);
            return false;
        }

        protected override void EnableCharacterAnimation()
        {
            Combat.OnReloadStarted += OnReloadStarted;
            Combat.OnReloadCompleted += OnReloadCompleted;
            Combat.ActionExecuted += OnActionExecuted;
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
            Combat.ActionExecuted -= OnActionExecuted;
            Motor.OnDashExecuted -= OnDashExecuted;
            if (mortal != null) mortal.OnDead -= OnDeath;
            reloadVisualActive = false;
            if (activeCastState != 0) ReturnToRifleAim();
            SetVisualActive(overclockIndicator, false);
        }

        protected override void UpdateCharacterAnimation()
        {
            AnimatorComponent.SetFloat(ReloadSpeedMultiplier, stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier));
            // Cancellation has no completion event and must never refill the magazine.
            if (reloadVisualActive && !IsReloading) ReturnToRifleAim();
            UpdateCastVisual();
            UpdateOverclockIndicator();
        }

        private void UpdateCastVisual()
        {
            if (hasFirstAidState && TryUpdateCast<SoilderSkill2Action>(PlayerActionSlot.Skill2,
                firstAidState, firstAidProgress, InjectionProgress, out float progress))
            {
                SetVisualActive(firstAidSyringe, progress >= SyringeDrawProgress && progress < SyringeStowProgress);
                return;
            }

            SetVisualActive(firstAidSyringe, false);
            if (hasOverclockState && TryUpdateCast<SoilderUltimateAction>(PlayerActionSlot.Ultimate,
                overclockState, overclockProgress, CommsPressProgress, out _)) return;
            if (activeCastState != 0) ReturnToRifleAim();
        }

        private bool TryUpdateCast<T>(PlayerActionSlot slot, int state, int progressParameter,
            float executionProgress, out float progress) where T : PlayerActionBase
        {
            // A replacement in the same key slot may use a different animation.
            progress = 0f;
            if (!Combat.isActiveAndEnabled || !(Combat.GetAction(slot) is T action) ||
                !action.isActiveAndEnabled || !action.Owner.IsAlive || action.Owner.IsGameplayBlocked ||
                !action.IsActive) return false;

            if (activeCastState != state)
            {
                activeCastState = state;
                AnimatorComponent.CrossFadeInFixedTime(state, 0.045f, UpperBodyLayer);
            }

            // Keep contact aligned to successful execution even if the action timings are tuned.
            progress = action.Phase == ActionPhase.Windup
                ? executionProgress * action.WindupProgress
                : Mathf.Lerp(executionProgress, 1f, 1f - action.RecoveryRemaining / action.RecoveryTime);
            AnimatorComponent.SetFloat(progressParameter, progress);
            return true;
        }

        private void OnActionExecuted(PlayerActionSlot slot)
        {
            if (slot == PlayerActionSlot.Ultimate) UpdateOverclockIndicator();
        }

        private void UpdateOverclockIndicator()
        {
            if (overclockIndicator != null)
                SetVisualActive(overclockIndicator, buffs != null && buffs.IsActive(PlayerBuffId.Overclock));
        }

        private static void SetVisualActive(GameObject visual, bool visible)
        {
            if (visual != null && visual.activeSelf != visible) visual.SetActive(visible);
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

        protected override void ResetCharacterAnimation()
        {
            ReturnToRifleAim();
            SetVisualActive(overclockIndicator, false);
        }

        private void OnReloadStarted()
        {
            ClearCastVisual();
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
            if (activeCastState != 0) ReturnToRifleAim();
            SetVisualActive(overclockIndicator, false);
        }

        private void ReturnToRifleAim()
        {
            reloadVisualActive = false;
            ClearCastVisual();
            AnimatorComponent.ResetTrigger(Fire);
            AnimatorComponent.ResetTrigger(Reload);
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.CrossFadeInFixedTime(RifleAim, 0.05f, UpperBodyLayer);
        }

        private void ClearCastVisual()
        {
            activeCastState = 0;
            SetVisualActive(firstAidSyringe, false);
        }
    }
}
