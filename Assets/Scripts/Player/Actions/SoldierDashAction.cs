using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class SoldierDashAction : PlayerActionBase
    {
        [SerializeField, Min(0f)] private float staminaCost = 25f;
        [SerializeField] private AudioClip dashSfx;
        private PlayerStamina stamina;
        private PlayerStamina Stamina => stamina != null ? stamina : (stamina = GetOwnerComponent<PlayerStamina>());

        public override PlayerActionSlot Slot => PlayerActionSlot.Dash;
        public override PlayerActionStage Stage => PlayerActionStage.BeforeMotor;
        protected override bool WaitForRecoveryTick => true;
        public float StaminaCost => AttackDataBase.FiniteAtLeast(staminaCost, 0f);

        protected override bool CheckRequirements(in ActionContext request)
            => Motor != null && Motor.CanDashIgnoringActionLock &&
                (!request.HasDirection || (AttackDataBase.IsFinite(request.Direction) &&
                    new Vector2(request.Direction.x, request.Direction.z).sqrMagnitude > PlayerCombat.MinDashDirectionSqrMagnitude)) &&
                (StaminaCost == 0f || (Stamina != null && Stamina.isActiveAndEnabled && Stamina.CanConsume(StaminaCost)));

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            Vector3 direction = request.HasDirection ? request.Direction :
                Combat != null ? Combat.DashDirection : OwnerTransform.forward;
            // No callbacks occur until both movement and resource changes are committed.
            if (!Motor.BeginDashMovement(this, direction)) return ActionResult.Failed;
            if (StaminaCost > 0f && !Stamina.TryConsumeWithoutNotification(StaminaCost))
            {
                Motor.StopDashMovement();
                return ActionResult.Failed;
            }
            return ActionResult.Running;
        }

        protected override void OnExecutionSucceeded()
        {
            Combat?.CancelReload();
            Motor.NotifyDashExecuted();
            if (StaminaCost > 0f) Stamina.PublishConsumption();
            SfxPlayer.Play2D(dashSfx);
        }

        protected override void Cleanup(ActionCancelReason reason) => Motor?.StopDashMovement();
        protected override void OnDisable()
        {
            base.OnDisable();
            ClearActionLock();
        }
        internal override void Validate()
        {
            base.Validate();
            staminaCost = StaminaCost;
        }
    }
}
