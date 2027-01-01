using System;
using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(80), DisallowMultipleComponent]
    [RequireComponent(typeof(Combatant), typeof(EnemySensor), typeof(EnemyMotor))]
    [RequireComponent(typeof(EnemyCombat), typeof(UnitDataContainer))]
    public sealed class EnemyAI : MonoBehaviour
    {
        private Combatant owner;
        private EnemyStateBase[] states;
        private EnemyStateBase current;
        private VanguardEvasion evasion;
        private bool stateEntered;
        private bool evasionRequested;
        public bool IsInitialized { get; private set; }
        public EnemySensor Sensor { get; private set; }
        public EnemyMotor Motor { get; private set; }
        public EnemyCombat Combat { get; private set; }
        public EffectActivator Effects { get; private set; }
        public Combatant Target { get; private set; }
        public EnemyState State => current != null ? current.Kind : EnemyState.Idle;
        internal bool IsLandingHeld { get; private set; }
        public bool CanAct => isActiveAndEnabled && !IsLandingHeld && owner != null && owner.IsAlive && !owner.IsStunned &&
            State != EnemyState.Land && State != EnemyState.Stun && State != EnemyState.Dead;
        public bool HasTarget => Target != null && Target.Faction == Faction.Player && owner.CanTarget(Target);
        public event Action<EnemyState> OnStateChanged;

        internal void SetLandingHeld(bool held) => IsLandingHeld = held;

        private void Awake()
        {
            owner = GetComponent<Combatant>();
            Sensor = GetComponent<EnemySensor>();
            Motor = GetComponent<EnemyMotor>();
            Combat = GetComponent<EnemyCombat>();
            Effects = GetComponent<EffectActivator>();
            EnemyUnitData unitData = TryGetComponent(out UnitDataContainer container) ? container.UnitData : null;
            evasion = GetComponent<VanguardEvasion>();
            states = new EnemyStateBase[] { new EnemyIdleState(this), new EnemyChaseState(this), new EnemyCombatState(this),
                new EnemyDeadState(this), new EnemyLandState(this, unitData), new EnemyStunState(this),
                evasion != null ? new VanguardEvasionState(this, evasion) : null };
            // Death must also stop an enemy whose AI component was temporarily disabled.
            owner.Mortal.OnDead += HandleDeath;
            if (unitData == null)
            {
                Debug.LogError("Enemy requires valid unit data.", this);
                return;
            }
            if (!owner.Mortal.TryInitializeHealth(unitData.MaxHealth))
            {
                Debug.LogError("Enemy health must initialize before the first damage or death.", this);
                return;
            }
            IsInitialized = true;
        }
        private void OnEnable()
        {
            if (PreventDeadActivation()) return;
            if (!IsInitialized || !Combat.IsInitialized)
            {
                enabled = false;
                return;
            }
            owner.Mortal.OnDamaged += HandleDamaged;
            owner.CrowdControl.OnChanged += HandleCrowdControlChanged;
            Target = null;
            ChangeState(owner.IsStunned ? EnemyState.Stun : current == null ? EnemyState.Land : EnemyState.Idle);
        }

        internal bool PreventDeadActivation()
        {
            if (!owner.Mortal.isDead) return false;
            gameObject.SetActive(false);
            return true;
        }

        private void Update()
        {
            if (State == EnemyState.Dead || IsLandingHeld || Time.timeScale <= 0f || Time.deltaTime <= 0f) return;
            if ((State == EnemyState.Chase || State == EnemyState.Combat) && !HasTarget)
            {
                Target = null;
                Combat.CancelAll(ActionCancelReason.TargetLost);
                ChangeState(EnemyState.Idle);
            }
            if (evasionRequested)
            {
                if (CanRequestEvasion())
                {
                    // Give the reserved evasion priority over the next attack while the current one finishes.
                    ChangeState(EnemyState.Evasion);
                    return;
                }
                evasionRequested = false;
            }
            current?.Tick();
        }

        private void HandleCrowdControlChanged()
        {
            if (!owner.IsAlive) return;
            if (owner.IsStunned) ChangeState(EnemyState.Stun);
            else if (State == EnemyState.Stun)
            {
                if (!HasTarget) Target = null;
                ChangeState(HasTarget ? EnemyState.Chase : EnemyState.Idle);
            }
        }
        public bool AcquireTarget(Combatant candidate)
        {
            if (!isActiveAndEnabled || State == EnemyState.Dead || owner.Mortal.HP <= 0 || candidate == null ||
                candidate.Faction != Faction.Player || !owner.CanTarget(candidate)) return false;
            Target = candidate;
            if (State == EnemyState.Idle && CanAct) ChangeState(EnemyState.Chase);
            return true;
        }
        internal void ChangeState(EnemyState next)
        {
            if (current != null && (current.Kind == EnemyState.Dead || (stateEntered && current.Kind == next))) return;
            if (next == EnemyState.Evasion && (!CanRequestEvasion() || Combat.HasUnfinishedAction)) return;
            if (next != EnemyState.Chase && next != EnemyState.Combat) evasionRequested = false;
            ExitCurrentState();
            current = states[(int)next];
            stateEntered = true;
            current.Enter();
            OnStateChanged?.Invoke(next);
        }

        private void ExitCurrentState()
        {
            if (!stateEntered) return;
            stateEntered = false;
            current.Exit();
        }
        private void HandleDamaged(int amount, GameObject attacker)
        {
            if (owner.Mortal.HP <= 0) return;
            bool wasFighting = State == EnemyState.Chase || State == EnemyState.Combat;
            if (attacker != null) AcquireTarget(attacker.GetComponentInParent<Combatant>());
            if (amount > 0 && wasFighting && CanRequestEvasion()) evasionRequested = true;
        }

        private bool CanRequestEvasion() => evasion != null && evasion.IsReady && CanAct && !owner.IsGameplayBlocked &&
            HasTarget && (State == EnemyState.Chase || State == EnemyState.Combat);

        private void HandleDeath(GameObject attacker)
        {
            Target = null;
            try { ChangeState(EnemyState.Dead); }
            catch
            {
                gameObject.SetActive(false);
                throw;
            }
        }
        private void OnDisable()
        {
            IsLandingHeld = false;
            evasionRequested = false;
            if (owner != null)
            {
                owner.Mortal.OnDamaged -= HandleDamaged;
                owner.CrowdControl.OnChanged -= HandleCrowdControlChanged;
            }
            ExitCurrentState();
            if (State == EnemyState.Dead) return;
            if (Combat != null) Combat.CancelAll(ActionCancelReason.Disabled);
            if (Motor != null) Motor.Stop();
        }
        private void OnDestroy()
        {
            if (owner != null) owner.Mortal.OnDead -= HandleDeath;
        }
    }
}
