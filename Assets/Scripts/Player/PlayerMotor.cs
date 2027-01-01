using System;
using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(CharacterController), typeof(PlayerStat))]
    public sealed class PlayerMotor : MonoBehaviour, IPlayerStageSubscriber
    {
        private const float MinGravity = 0.1f;
        private const float MinDashDuration = 0.01f;

        private const float GroundStickSpeed = -2f;

        [Header("Movement")]
        [SerializeField, Min(0f), Tooltip("Jump height in meters.")]
        private float jumpHeight = 1.5f;
        [SerializeField, Min(MinGravity), Tooltip("Downward acceleration in meters per second squared.")]
        private float gravity = 25f;

        [Header("Dash")]
        [SerializeField, Min(MinDashDuration), Tooltip("Game seconds used to travel the dash distance.")]
        private float dashDuration = 0.6f;

        private CharacterController controller;
        private PlayerStat playerStat;
        private Combatant combatant;
        private float verticalSpeed;
        private Vector3 moveDirection;
        private float facingYaw;
        private bool hasMoveCommand;
        private bool jumpRequested;
        private Vector3 dashDirection;
        private Quaternion dashFacing;
        private float dashSpeed;
        private float dashTravelTime;
        private float dashRemaining;
        private PlayerActionBase movementAction;
        private PlayerCombat combat;
        private PlayerStageSubscription stageEvents;
        private PlayerStageSubscription StageEvents => stageEvents ?? (stageEvents = new PlayerStageSubscription(
            this, HandleStageStateChanged, HandleGameplayEnabledChanged));
        void IPlayerStageSubscriber.BindStageEvents(GameManager game) => StageEvents.Bind(game);
        void IPlayerStageSubscriber.UnbindStageEvents(GameManager game) => stageEvents?.Unbind(game);
        private void OnEnable() => stageEvents?.Enable();
        private void HandleStageStateChanged(StageState state)
        {
            if (StageEvents.IsCurrent(state) && state != StageState.OnStage) ResetMovementState();
        }
        private void HandleGameplayEnabledChanged(bool enabled) { if (!enabled) ResetMovementState(); }
        private PlayerActionBase DashAction
        {
            get
            {
                if (combat == null) combat = GetComponent<PlayerCombat>();
                PlayerActionBase bound = combat != null ? combat.GetAction(PlayerActionSlot.Dash) : null;
                if (bound != null) return bound;
                if (combatant != null)
                    foreach (ActionBase action in combatant.OwnedActions)
                        if (action is PlayerActionBase playerAction && playerAction.Slot == PlayerActionSlot.Dash)
                            return playerAction;
                return null;
            }
        }

        public bool IsGrounded => controller != null && controller.isGrounded;
        public float VerticalSpeed => verticalSpeed;
        public float MoveSpeed => playerStat.GetEffectiveValue(PlayerStatType.MoveSpeed) *
            (combatant != null ? combatant.MovementSpeedMultiplier : 1f);
        public Vector3 HorizontalVelocity { get; private set; }
        public bool IsDashing => dashRemaining > 0f;
        internal Vector3 DashLocalDirection => Quaternion.Inverse(dashFacing) * dashDirection;
        internal float DashMovementProgress => 1f - dashRemaining / dashTravelTime;
        public bool IsDashPostDelay => DashAction != null && DashAction.Phase == ActionPhase.Recovery;
        // Keep every consumer blocked on the last frame containing dash/recovery time.
        public bool IsDashActionLocked => DashAction != null && DashAction.Blocks(PlayerActionSlot.PrimaryFire);
        public bool CanPerformActions => combatant == null || (!combatant.IsStunned && !combatant.IsActionDelayLocked);
        public bool CanMove => combatant == null ||
            (!combatant.IsGameplayBlocked && !combatant.IsMovementLocked);
        // Jump requests ignore attack/dash recovery locks. Grounding is checked when moving.
        public bool CanJump => isActiveAndEnabled && controller != null && controller.enabled &&
            Time.timeScale > 0f && Time.deltaTime > 0f && !IsDashing && CanMove;
        public bool CanDash => DashAction != null && DashAction.CanStart;
        internal bool CanDashIgnoringActionLock => isActiveAndEnabled && controller != null && controller.enabled &&
            Time.timeScale > 0f && Time.deltaTime > 0f && IsPositiveFinite(playerStat.DashDistance) &&
            IsPositiveFinite(dashDuration) && IsPositiveFinite(playerStat.DashDistance / dashDuration);

        // Raised once after a dash has successfully entered its movement/action-lock state.
        public event Action OnDashExecuted;
        public event Action OnJumpExecuted;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            playerStat = GetComponent<PlayerStat>();
            combatant = GetComponent<Combatant>();
            combat = GetComponent<PlayerCombat>();
        }

        // Commands are world-space requests, valid for one Motor update only.
        public void SetMoveCommand(Vector3 worldDirection, float yaw)
        {
            if (!isActiveAndEnabled)
                return;
            worldDirection.y = 0f;
            moveDirection = Vector3.ClampMagnitude(worldDirection, 1f);
            facingYaw = yaw;
            hasMoveCommand = true;
        }

        public void RequestJump()
        {
            if (CanJump)
                jumpRequested = true;
        }

        // The caller checks action/resource availability before requesting movement.
        // Direction and settings are captured once; looking or steering cannot bend a dash.
        public bool TryDash(Vector3 worldDirection)
            => DashAction != null && DashAction.TryStart(ActionContext.Move(worldDirection));

        internal bool BeginDashMovement(PlayerActionBase action, Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (action == null || !action.IsExecuting || !action.IsAvailable || action.Owner != combatant ||
                IsDashing || !CanDashIgnoringActionLock || !IsPositiveFinite(worldDirection.sqrMagnitude))
                return false;

            dashDirection = worldDirection.normalized;
            // The Controller's heading for this frame may not have been applied yet.
            dashFacing = hasMoveCommand ? Quaternion.Euler(0f, facingYaw, 0f) : transform.rotation;
            dashSpeed = playerStat.DashDistance / dashDuration;
            dashRemaining = dashTravelTime = dashDuration;
            movementAction = action;
            jumpRequested = false;
            return true;
        }

        internal void NotifyDashExecuted() => OnDashExecuted?.Invoke();
        internal void StopDashMovement() => dashRemaining = 0f;

        private void Update()
        {
            DashAction?.Process(PlayerActionStage.BeforeMotor);
            Vector3 velocity = CanMove ? moveDirection * MoveSpeed : Vector3.zero;
            bool shouldJump = jumpRequested && CanJump;
            bool shouldRotate = hasMoveCommand && (combatant == null || !combatant.IsStunned);
            ClearCommands();
            if (Time.deltaTime <= 0f)
            {
                HorizontalVelocity = Vector3.zero;
                return;
            }

            if (IsDashing)
                transform.rotation = dashFacing;
            else if (shouldRotate)
                transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            bool wasDashing = IsDashing;
            float dashTime = Mathf.Min(dashRemaining, Time.deltaTime);
            Vector3 displacement = dashDirection * (dashSpeed * dashTime) + velocity * (Time.deltaTime - dashTime);
            dashRemaining = Mathf.Max(0f, dashRemaining - dashTime);

            if (controller.isGrounded && verticalSpeed < 0f)
                verticalSpeed = GroundStickSpeed;
            bool jumped = controller.isGrounded && shouldJump && jumpHeight > 0f;
            if (controller.isGrounded && shouldJump)
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);

            verticalSpeed -= gravity * Time.deltaTime;
            displacement.y = verticalSpeed * Time.deltaTime;
            Vector3 previousPosition = transform.position;
            CollisionFlags collisions = controller.Move(displacement);
            Vector3 actualVelocity = (transform.position - previousPosition) / Time.deltaTime;
            HorizontalVelocity = new Vector3(actualVelocity.x, 0f, actualVelocity.z);
            if ((collisions & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
                verticalSpeed = 0f;
            if ((collisions & CollisionFlags.Below) != 0 && verticalSpeed < 0f)
                verticalSpeed = GroundStickSpeed;
            if (jumped && actualVelocity.y > 0f) OnJumpExecuted?.Invoke();
            if (wasDashing && !IsDashing)
                movementAction?.FinishFromMovement(Time.timeAsDouble - (Time.deltaTime - dashTime));
        }

        private void ClearCommands()
        {
            moveDirection = Vector3.zero;
            hasMoveCommand = false;
            jumpRequested = false;
        }

        internal bool CanPlaceAt(Vector3 position)
        {
            if (controller == null || !controller.enabled || !AttackDataBase.IsFinite(position)) return false;
            Vector3 center = position + transform.TransformVector(controller.center);
            Vector3 scale = transform.lossyScale;
            float radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float axis = Mathf.Max(0f, controller.height * Mathf.Abs(scale.y) * 0.5f - radius);
            Vector3 extent = Vector3.up * axis;
            Collider[] overlaps = Physics.OverlapCapsule(center - extent, center + extent, radius,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider overlap in overlaps)
                if (!overlap.transform.IsChildOf(transform)) return false;
            return true;
        }

        internal void PlaceAt(Vector3 position, Quaternion rotation)
        {
            ResetMovementState();
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        public void ResetMovementState()
        {
            verticalSpeed = 0f;
            HorizontalVelocity = Vector3.zero;
            dashRemaining = 0f;
            movementAction?.CancelFromDependency();
            PlayerActionBase dash = DashAction;
            if (dash != movementAction) dash?.CancelFromDependency();
            ClearCommands();
        }

        private void OnDisable() { stageEvents?.Disable(); ResetMovementState(); }

        private void OnValidate()
        {
            jumpHeight = Mathf.Max(0f, jumpHeight);
            gravity = Mathf.Max(MinGravity, gravity);
            dashDuration = AttackDataBase.FiniteAtLeast(dashDuration, MinDashDuration);
        }

        private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);

    }
}
