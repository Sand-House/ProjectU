using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(50)]
    public sealed class SoilderAnimation : PlayerAnimationBase
    {
        private const float DashBlendInTime = 0.035f;
        private const float UpperBodySkillBlendTime = 0.045f;
        private const float RifleAimBlendTime = 0.05f;

        private const int UpperBodyLayer = 1;
        private static readonly int Fire = Animator.StringToHash("Fire");
        private static readonly int Reload = Animator.StringToHash("Reload");
        private static readonly int ReloadSpeedMultiplier = Animator.StringToHash("ReloadSpeedMultiplier");
        private static readonly int ReloadProgress = Animator.StringToHash("ReloadProgress");
        private static readonly int Reloading = Animator.StringToHash("Upper Body.Reloading");
        private static readonly int Skill1 = Animator.StringToHash("Skill1");
        private static readonly int TossGrenade = Animator.StringToHash("Toss Grenade");
        private static readonly int RifleAim = Animator.StringToHash("Upper Body.Rifle Aim");
        private static readonly int DashRoll = Animator.StringToHash("Base Layer.Dash Roll");
        private static readonly int Locomotion = Animator.StringToHash("Base Layer.Locomotion");
        private static readonly int StunState = Animator.StringToHash("Base Layer.Stun");
        private static readonly int MoveSpeedMultiplier = Animator.StringToHash("MoveSpeedMultiplier");
        private static readonly int AttackSpeedMultiplier = Animator.StringToHash("AttackSpeedMultiplier");
        private static readonly int DashX = Animator.StringToHash("DashX");
        private static readonly int DashZ = Animator.StringToHash("DashZ");
        private static readonly int DashProgress = Animator.StringToHash("DashProgress");
        private static readonly int firstAidState = Animator.StringToHash("Upper Body.First Aid");
        private static readonly int firstAidProgress = Animator.StringToHash("FirstAidProgress");
        private static readonly int overclockState = Animator.StringToHash("Upper Body.Overclock");
        private static readonly int overclockProgress = Animator.StringToHash("OverclockProgress");

        private const float FirstAidClipDuration = 1.1f;
        // The needle meets the arm at this key in the First Aid clip.
        private const float InjectionProgress = 0.48f / FirstAidClipDuration;
        private const float SyringeDrawProgress = 0.12f / FirstAidClipDuration;
        private const float SyringeStowProgress = 0.89f / FirstAidClipDuration;
        // The fingers meet the left side of the head at this key in the Overclock clip.
        private const float EarPressProgress = 0.30f / 0.70f;
        private const float DashBlendOutTime = 0.075f;

        [SerializeField] private GameObject firstAidSyringe;

        private PlayerStat stat;
        private PlayerMortal mortal;
        private bool reloadVisualActive;
        private bool hasFirstAidState;
        private bool hasOverclockState;
        private bool hasDashState;
        private bool hasStunState;
        private bool stunVisualActive;
        private bool dashVisualPending;
        private bool dashVisualActive;
        private float dashBlendOutRemaining;
        private float upperBodyWeight;
        private int activeCastState;

        public bool IsReloading => Combat != null && Combat.IsReloading;
        public float ReloadVisualProgress { get; private set; }
        public bool IsThrowingGrenade => AnimatorComponent != null &&
            (AnimatorComponent.GetCurrentAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade ||
             (AnimatorComponent.IsInTransition(UpperBodyLayer) &&
              AnimatorComponent.GetNextAnimatorStateInfo(UpperBodyLayer).shortNameHash == TossGrenade));
        public override bool CanApplyAimPose => base.CanApplyAimPose && !dashVisualActive && dashBlendOutRemaining <= 0f &&
            !IsReloading && !IsThrowingGrenade && activeCastState == 0;

        protected override bool InitializeCharacterAnimation()
        {
            stat = GetComponent<PlayerStat>();
            mortal = GetComponent<PlayerMortal>();
            if (stat != null && AnimatorComponent.isHuman && AnimatorComponent.layerCount > UpperBodyLayer)
            {
                hasFirstAidState = AnimatorComponent.HasState(UpperBodyLayer, firstAidState);
                hasOverclockState = AnimatorComponent.HasState(UpperBodyLayer, overclockState);
                hasDashState = AnimatorComponent.HasState(0, DashRoll);
                hasStunState = AnimatorComponent.HasState(0, StunState);
                upperBodyWeight = AnimatorComponent.GetLayerWeight(UpperBodyLayer);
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
            ResetStunVisual();
            ResetDashVisual();
            if (reloadVisualActive || activeCastState != 0) ReturnToRifleAim();
        }

        protected override void UpdateCharacterAnimation()
        {
            AnimatorComponent.SetFloat(MoveSpeedMultiplier, Owner != null ? Owner.CrowdControl.MoveSpeedMultiplier : 1f);
            AnimatorComponent.SetFloat(AttackSpeedMultiplier, Owner != null ? Owner.AttackSpeedMultiplier : 1f);
            if (Owner != null && Owner.IsStunned)
            {
                if (!stunVisualActive)
                {
                    ResetDashVisual();
                    ReturnToRifleAim();
                    if (hasStunState)
                    {
                        AnimatorComponent.SetLayerWeight(UpperBodyLayer, 0f);
                        AnimatorComponent.Play(StunState, 0, 0f);
                    }
                    stunVisualActive = true;
                }
                return;
            }
            if (stunVisualActive) ResetStunVisual();
            AnimatorComponent.SetFloat(ReloadSpeedMultiplier, stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier));
            if (Combat.GetAction(PlayerActionSlot.Reload) is SoilderReloadAction reload && reload.IsReloading)
            {
                ApplyReloadProgress(reload.Progress);
            }
            else if (IsReloading)
            {
                AnimatorStateInfo state = AnimatorComponent.GetCurrentAnimatorStateInfo(UpperBodyLayer);
                ApplyReloadProgress(state.fullPathHash == Reloading ? Mathf.Clamp01(state.normalizedTime) : 0f);
            }
            UpdateDashVisual();
            // Cancellation has no completion event and must never refill the magazine.
            if (reloadVisualActive && !IsReloading) ReturnToRifleAim();
            UpdateCastVisual();
        }

        private void UpdateDashVisual()
        {
            if (dashVisualPending)
            {
                dashVisualPending = false;
                ReturnToRifleAim();
            }

            if (hasDashState && Motor.IsDashing)
            {
                if (!dashVisualActive)
                {
                    Vector3 direction = Motor.DashLocalDirection;
                    AnimatorComponent.SetFloat(DashX, direction.x);
                    AnimatorComponent.SetFloat(DashZ, direction.z);
                    AnimatorComponent.SetLayerWeight(UpperBodyLayer, 0f);
                    AnimatorComponent.CrossFadeInFixedTime(DashRoll, DashBlendInTime, 0);
                    dashVisualActive = true;
                    dashBlendOutRemaining = 0f;
                }
                AnimatorComponent.SetFloat(DashProgress, Motor.DashMovementProgress);
                return;
            }

            if (dashVisualActive)
            {
                dashVisualActive = false;
                dashBlendOutRemaining = DashBlendOutTime;
                AnimatorComponent.CrossFadeInFixedTime(Locomotion, DashBlendOutTime, 0);
            }
            if (dashBlendOutRemaining > 0f)
            {
                dashBlendOutRemaining = Mathf.Max(0f, dashBlendOutRemaining - Time.deltaTime);
                AnimatorComponent.SetLayerWeight(UpperBodyLayer,
                    upperBodyWeight * (1f - dashBlendOutRemaining / DashBlendOutTime));
            }
        }

        private void ResetDashVisual()
        {
            dashVisualPending = false;
            if (!dashVisualActive && dashBlendOutRemaining <= 0f) return;
            dashVisualActive = false;
            dashBlendOutRemaining = 0f;
            AnimatorComponent.Play(Locomotion, 0, 0f);
            AnimatorComponent.SetLayerWeight(UpperBodyLayer, upperBodyWeight);
        }

        private void UpdateCastVisual()
        {
            if (hasFirstAidState && TryUpdateCast<SoilderSkill2Action>(PlayerActionSlot.Skill2,
                firstAidState, firstAidProgress, InjectionProgress, out float progress))
            {
                SetSyringeVisible(progress >= SyringeDrawProgress && progress < SyringeStowProgress);
                return;
            }

            SetSyringeVisible(false);
            if (hasOverclockState && TryUpdateCast<SoilderUltimateAction>(PlayerActionSlot.Ultimate,
                overclockState, overclockProgress, EarPressProgress, out _)) return;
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
                AnimatorComponent.CrossFadeInFixedTime(state, UpperBodySkillBlendTime, UpperBodyLayer);
            }

            // Keep contact aligned to successful execution even if the action timings are tuned.
            progress = action.Phase == ActionPhase.Windup
                ? executionProgress * action.WindupProgress
                : Mathf.Lerp(executionProgress, 1f, 1f - action.RecoveryRemaining / action.RecoveryTime);
            AnimatorComponent.SetFloat(progressParameter, progress);
            return true;
        }

        private void SetSyringeVisible(bool visible)
        {
            if (firstAidSyringe != null && firstAidSyringe.activeSelf != visible) firstAidSyringe.SetActive(visible);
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
            ResetStunVisual();
            ResetDashVisual();
            ReturnToRifleAim();
        }

        private void OnReloadStarted()
        {
            ClearCastVisual();
            reloadVisualActive = true;
            ApplyReloadProgress(Combat.GetAction(PlayerActionSlot.Reload) is SoilderReloadAction reload ? reload.Progress : 0f);
            AnimatorComponent.SetFloat(ReloadSpeedMultiplier, stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier));
            AnimatorComponent.ResetTrigger(Fire);
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.SetTrigger(Reload);
        }

        private void OnReloadCompleted() => ReturnToRifleAim();
        private void OnDashExecuted() => dashVisualPending = true;

        private void OnDeath(GameObject attacker)
        {
            ResetStunVisual();
            ResetDashVisual();
            if (reloadVisualActive || activeCastState != 0) ReturnToRifleAim();
        }

        private void ResetStunVisual()
        {
            if (!stunVisualActive) return;
            stunVisualActive = false;
            if (hasStunState)
            {
                AnimatorComponent.Play(Locomotion, 0, 0f);
                AnimatorComponent.SetLayerWeight(UpperBodyLayer, upperBodyWeight);
            }
        }

        private void ReturnToRifleAim()
        {
            reloadVisualActive = false;
            ClearCastVisual();
            AnimatorComponent.ResetTrigger(Fire);
            AnimatorComponent.ResetTrigger(Reload);
            AnimatorComponent.ResetTrigger(Skill1);
            AnimatorComponent.CrossFadeInFixedTime(RifleAim, RifleAimBlendTime, UpperBodyLayer);
        }

        private void ApplyReloadProgress(float progress)
        {
            ReloadVisualProgress = progress;
            AnimatorComponent.SetFloat(ReloadProgress, progress);
        }

        private void ClearCastVisual()
        {
            activeCastState = 0;
            SetSyringeVisible(false);
        }
    }
}
