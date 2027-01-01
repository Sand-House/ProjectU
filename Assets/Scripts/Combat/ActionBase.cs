using System;
using UnityEngine;

namespace ProjectU
{
    public interface IActionSettings
    {
        float WindupTime { get; }
        float RecoveryTime { get; }
        float Cooldown { get; }
        bool RequiresGrounded { get; }
        bool CanMove { get; }
    }

    // Only actions own request timing. Attack is a synchronous effect executor.
    [Serializable]
    public abstract class ActionBase
    {
        [SerializeField] private bool enabled = true;
        [SerializeField, Min(0f)] private float windupTime;
        [SerializeField, Min(0f)] private float recoveryTime;
        [SerializeField, Min(0f)] private float cooldown;
        [SerializeField, Tooltip("Require ground contact when accepting and executing this action.")]
        private bool requiresGrounded;
        [SerializeField, Tooltip("Allow normal movement and jumping during windup, active execution and recovery.")]
        private bool canMove = true;

        private bool activated;
        private bool pending, active, recoveryPending, completionPending;
        private bool executing;
        private double windupStartedAt, executeAt, recoveryEndsAt, cooldownEndsAt;
        private float executionRecovery;
        private float crowdControlAttackSpeed = 1f;
        private int lastBlockingFrame = -1, lastTickFrame = -1;
        private ActionContext context;
        private IActionSettings actionSettings;

        public virtual bool IsAttackAction => false;
        public virtual AttackBase Attack => null;
        public virtual int AttackCount => Attack == null ? 0 : 1;
        public virtual AttackBase GetAttack(int index)
        {
            if (index != 0 || Attack == null) throw new ArgumentOutOfRangeException(nameof(index));
            return Attack;
        }

        // Attack stays the opening executor. A running sequence can select a different strike.
        protected virtual AttackBase CurrentAttack => Attack;
        protected virtual bool UsesDelayLock => true;
        protected virtual bool WaitForRecoveryTick => false;
        public ActionContainerBase Container { get; private set; }
        public Combatant Owner => Container != null ? Container.Owner : null;
        protected Transform OwnerTransform => Owner != null ? Owner.transform : null;
        protected T GetOwnerComponent<T>() where T : Component => Owner != null ? Owner.GetComponent<T>() : null;
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (Container != null) SetContainerActive(Container.IsRunning);
            }
        }
        public bool IsAvailable => activated && Container != null && Container.IsRunning && Owner != null;
        protected Combatant Target => context.Target;
        public float WindupTime => AttackDataBase.FiniteAtLeast(actionSettings?.WindupTime ?? windupTime, 0f);
        public float RecoveryTime => AttackDataBase.FiniteAtLeast(actionSettings?.RecoveryTime ?? recoveryTime, 0f);
        public float Cooldown => AttackDataBase.FiniteAtLeast(actionSettings?.Cooldown ?? cooldown, 0f);
        public bool RequiresGrounded => actionSettings?.RequiresGrounded ?? requiresGrounded;
        public bool CanMove => actionSettings?.CanMove ?? canMove;
        public bool BlocksMovement => !CanMove && HasActionLock;
        public virtual float SpeedMultiplier => IsAttackAction && Owner != null ? Owner.AttackSpeedMultiplier : 1f;
        public float TimingSpeedMultiplier { get; private set; } = 1f;
        public ActionPhase Phase => pending ? ActionPhase.Windup :
            active ? ActionPhase.Active :
            recoveryPending && (WaitForRecoveryTick || Time.timeAsDouble < recoveryEndsAt)
                ? ActionPhase.Recovery : ActionPhase.Ready;
        public bool IsActive => Phase != ActionPhase.Ready;
        internal float WindupProgress => pending && executeAt > windupStartedAt
            ? Mathf.Clamp01((float)((Time.timeAsDouble - windupStartedAt) / (executeAt - windupStartedAt)))
            : 1f;
        internal float RecoveryProgress => executionRecovery > 0f ? 1f - RecoveryRemaining / executionRecovery : 1f;
        public float CooldownRemaining => (float)Math.Max(0d, cooldownEndsAt - Time.timeAsDouble);
        public float RecoveryRemaining => (float)Math.Max(0d, recoveryEndsAt - Time.timeAsDouble);
        public bool CanStart => CanStartWithContext(default);
        internal bool IsExecuting => executing;
        internal bool HasPendingCompletion => completionPending;
        internal bool IsDelayLocked => UsesDelayLock && HasActionLock;
        protected bool HasActionLock => IsAvailable && Owner.IsAlive &&
            (IsActive || lastBlockingFrame == Time.frameCount);

        public event Action OnStarted;
        public event Action OnExecuted;
        public event Action OnCompleted;
        public event Action OnFailed;
        public event Action<ActionCancelReason> OnCancelled;

        internal void Attach(ActionContainerBase container)
        {
            for (int i = 0; i < AttackCount; i++) GetAttack(i)?.Attach(this);
            Container = container;
            Initialize();
        }

        internal void SetContainerActive(bool containerActive)
        {
            bool next = enabled && containerActive;
            if (next == activated) return;
            activated = next;
            if (next) OnEnable();
            else
            {
                OnDisable();
                for (int i = 0; i < AttackCount; i++) GetAttack(i)?.Deactivate();
            }
        }

        internal void Detach()
        {
            SetContainerActive(false);
            OnDestroy();
            for (int i = 0; i < AttackCount; i++) GetAttack(i)?.Detach();
            Container = null;
        }

        protected virtual void Initialize() { }
        internal virtual void TickLate() { }
        protected virtual void OnDestroy() { }

        protected void ConfigureAction(IActionSettings settings)
        {
            actionSettings = settings;
        }

        public bool Blocks(ActionBase requested) => HasActionLock && BlocksCore(requested);
        protected virtual bool BlocksCore(ActionBase requested) => true;
        public bool CanStartWithContext(in ActionContext request) => Evaluate(request, false);

        protected bool Evaluate(in ActionContext request, bool ignoreDelay)
            => IsAvailable && CanRequest &&
                Time.timeScale > 0f && Time.deltaTime > 0f &&
                Owner.IsAlive && !Owner.IsGameplayBlocked && !Owner.IsStunned && CooldownRemaining <= 0f &&
                (ignoreDelay ? (UsesDelayLock || (!pending && !active)) :
                    (!IsActive && lastBlockingFrame != Time.frameCount)) &&
                MeetsGroundRequirement && CheckRequirements(request) && !Owner.BlocksAction(this, ignoreDelay);

        protected virtual bool CanRequest => true;
        protected virtual bool IsGrounded => false;
        protected virtual bool ExecuteImmediately => false;
        private bool MeetsGroundRequirement => !RequiresGrounded || IsGrounded;

        public bool TryStart() => TryStart(default);

        public bool TryStart(in ActionContext request)
        {
            if (!CanStartWithContext(request)) return false;
            context = request;
            pending = true;
            completionPending = true;
            windupStartedAt = Time.timeAsDouble;
            TimingSpeedMultiplier = SpeedMultiplier;
            executeAt = windupStartedAt + WindupTime / TimingSpeedMultiplier;
            OnAccepted(request);
            OnStarted?.Invoke();
            // Dash must enter before Motor.Update; public reload requests start immediately.
            if (ExecuteImmediately && WindupTime <= 0f) ExecutePending();
            return true;
        }

        protected virtual void OnAccepted(in ActionContext request) { }
        protected abstract bool CheckRequirements(in ActionContext request);
        protected virtual bool CheckExecutionRequirements(in ActionContext request) => CheckRequirements(request);
        protected abstract ActionResult ExecuteCore(in ActionContext request);
        protected virtual void TickActive(float deltaTime) { }
        protected virtual void OnExecutionSucceeded() { }
        protected virtual void Cleanup(ActionCancelReason reason) { }

        protected void ProcessAction()
        {
            if (!IsAvailable) return;
            if (!Owner.IsAlive) { Cancel(ActionCancelReason.Death); return; }
            if (Owner.IsGameplayBlocked) { CancelAndClear(ActionCancelReason.StageTransition); return; }
            if (Owner.IsStunned) return;
            if (Time.timeScale <= 0f || Time.deltaTime <= 0f) return;
            if (lastTickFrame == Time.frameCount) return;
            lastTickFrame = Time.frameCount;
            if (WaitForRecoveryTick && recoveryPending) lastBlockingFrame = Time.frameCount;
            ExecutePending();
            if (active && lastBlockingFrame != Time.frameCount) TickActive(Time.deltaTime);
            if (recoveryPending && Time.timeAsDouble >= recoveryEndsAt) recoveryPending = false;
            if (completionPending && !pending && !active && !recoveryPending)
            {
                completionPending = false;
                OnCompleted?.Invoke();
            }
        }

        private bool CanExecuteEffect()
            => Owner.IsAlive && !Owner.IsGameplayBlocked && !Owner.IsStunned && MeetsGroundRequirement &&
                CheckExecutionRequirements(context) && !Owner.BlocksAction(this, false, this);

        private void ExecutePending()
        {
            if (!pending || !IsAvailable || Time.timeScale <= 0f ||
                Time.timeAsDouble < executeAt) return;
            pending = false;
            lastBlockingFrame = Time.frameCount;
            if (!CanExecuteEffect())
            {
                completionPending = false;
                OnFailed?.Invoke();
                return;
            }
            executing = true;
            float executionSpeed = SpeedMultiplier;
            float previousCrowdControlSpeed = crowdControlAttackSpeed;
            ActionResult result;
            try { result = ExecuteCore(context); }
            finally { executing = false; }
            if (result == ActionResult.Failed || !IsAvailable || !Owner.IsAlive)
            {
                completionPending = false;
                OnFailed?.Invoke();
                return;
            }
            executionSpeed *= crowdControlAttackSpeed / previousCrowdControlSpeed;
            TimingSpeedMultiplier = executionSpeed;
            executionRecovery = RecoveryTime / executionSpeed;
            cooldownEndsAt = Time.timeAsDouble + Cooldown / executionSpeed;
            active = result == ActionResult.Running;
            if (!active) BeginRecovery(Time.timeAsDouble);
            OnExecutionSucceeded();
            OnExecuted?.Invoke();
            if (Owner.IsStunned) CancelAndClear(ActionCancelReason.Stunned);
        }

        // Authorize only the additional hit, without accepting another request or restarting cooldown.
        protected bool TryExecuteActiveAttack(Vector3 origin, Vector3 aimPoint, float damageMultiplier)
        {
            if (!active || executing || !IsAvailable || CurrentAttack == null || !CanRequest || !CanExecuteEffect()) return false;

            executing = true;
            try { return CurrentAttack.TryExecute(this, origin, aimPoint, damageMultiplier); }
            finally { executing = false; }
        }

        protected void FinishActive() => FinishActive(Time.timeAsDouble);
        protected void FinishActive(double completedAt)
        {
            if (!active) return;
            active = false;
            lastBlockingFrame = Time.frameCount;
            BeginRecovery(completedAt);
        }

        private void BeginRecovery(double completedAt)
        {
            recoveryEndsAt = completedAt + executionRecovery;
            recoveryPending = executionRecovery > 0f;
        }

        // Dependency teardown may release a lock without resetting an earned cooldown.
        protected void ClearActionLock()
        {
            recoveryPending = completionPending = false;
            recoveryEndsAt = 0d;
            lastBlockingFrame = -1;
        }

        internal void FinishFromMovement(double completedAt) => FinishActive(completedAt);
        internal void CancelFromDependency()
        {
            Cancel(ActionCancelReason.Disabled);
            ClearActionLock();
        }

        public bool Cancel(ActionCancelReason reason = ActionCancelReason.Explicit)
        {
            if (!pending && !active) return false;
            pending = active = completionPending = false;
            Cleanup(reason);
            OnCancelled?.Invoke(reason);
            return true;
        }

        protected virtual void OnEnable()
        {
            if (Owner == null) return;
            Owner.Mortal.OnDead += HandleDeath;
            Owner.CrowdControl.OnChanged += HandleCrowdControlChanged;
            HandleCrowdControlChanged();
        }

        private void HandleCrowdControlChanged()
        {
            float speed = IsAttackAction ? Owner.AttackSpeedMultiplier : 1f;
            if (speed != crowdControlAttackSpeed)
            {
                // Preserve elapsed work and scale the remaining work at the new speed.
                double now = Time.timeAsDouble;
                float ratio = crowdControlAttackSpeed / speed;
                if (pending && executeAt > now)
                {
                    windupStartedAt = now - (now - windupStartedAt) * ratio;
                    executeAt = now + (executeAt - now) * ratio;
                }
                if (recoveryPending && recoveryEndsAt > now)
                    recoveryEndsAt = now + (recoveryEndsAt - now) * ratio;
                if (cooldownEndsAt > now) cooldownEndsAt = now + (cooldownEndsAt - now) * ratio;
                executionRecovery *= ratio;
                TimingSpeedMultiplier /= ratio;
                crowdControlAttackSpeed = speed;
            }
            if (Owner.IsStunned) CancelAndClear(ActionCancelReason.Stunned);
        }
        private void HandleDeath(GameObject attacker) => CancelAndClear(ActionCancelReason.Death);
        internal void CancelAndClear(ActionCancelReason reason)
        {
            Cancel(reason);
            ClearActionLock();
        }

        public void ResetForStage()
        {
            CancelAndClear(ActionCancelReason.StageTransition);
            windupStartedAt = executeAt = cooldownEndsAt = 0d;
            executionRecovery = 0f;
            context = default;
            lastTickFrame = -1;
        }
        protected virtual void OnDisable()
        {
            if (Owner != null)
            {
                if (Owner.Mortal != null) Owner.Mortal.OnDead -= HandleDeath;
                if (Owner.CrowdControl != null) Owner.CrowdControl.OnChanged -= HandleCrowdControlChanged;
            }
            CancelAndClear(ActionCancelReason.Disabled);
        }

        internal virtual void Validate()
        {
            windupTime = AttackDataBase.FiniteAtLeast(windupTime, 0f);
            recoveryTime = AttackDataBase.FiniteAtLeast(recoveryTime, 0f);
            cooldown = AttackDataBase.FiniteAtLeast(cooldown, 0f);
        }
    }
}
