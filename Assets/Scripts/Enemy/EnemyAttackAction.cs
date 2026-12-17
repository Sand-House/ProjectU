using UnityEngine;

namespace ProjectU
{
    // The same adapter accepts melee, hitscan and projectile executors.
    public class EnemyAttackAction : EnemyActionBase
    {
        [SerializeField] private AttackBase attack;
        [SerializeField, Min(0f)] private float damageMultiplier = 1f;
        [SerializeField, Min(0.1f), Tooltip("Used by ranged attacks. Melee reads its actual attack volume.")]
        private float attackDistance = 10f;
        [SerializeField, Range(0f, 180f)] private float facingTolerance = 30f;
        [SerializeField] private LayerMask obstructionMask = ~0;
        private Vector3 committedDirection;
        private EnemyStat stat;
        protected EnemyUnitData UnitData => stat != null ? stat.UnitData : null;
        public AttackBase Attack => attack;
        public override bool IsAttackAction => true;
        public override float SpeedMultiplier => stat != null && stat.IsInitialized ? stat.AttackSpeed : base.SpeedMultiplier;
        private bool HasConfiguredAttack => attack != null && attack.gameObject == gameObject &&
            attack.IsConfiguredForExecution && attack.Origin != null;

        protected virtual void Awake() => stat = GetComponent<EnemyStat>();

        protected void ConfigureAttack(AttackBase executor, EnemyUnitData.AttackSettings settings)
        {
            attack = executor;
            damageMultiplier = settings.DamageMultiplier;
            ConfigureAction(settings.WindupTime, settings.RecoveryTime, settings.Cooldown,
                settings.RequiresGrounded, settings.CanMove);
        }

        protected void ConfigureRange(EnemyUnitData unit)
        {
            attackDistance = unit.ProjectileRange;
            facingTolerance = unit.FacingTolerance;
            obstructionMask = unit.ObstructionMask;
        }

        public override bool IsInPosition(Combatant candidate)
        {
            if (!base.IsInPosition(candidate) || !HasConfiguredAttack) return false;
            Vector3 origin = attack.Origin.position;
            if (attack is MeleeAttack melee)
                return melee.CanReach(candidate, origin, transform.forward);
            Vector3 targetPoint = EnemySensor.TargetPoint(candidate);
            Vector3 delta = targetPoint - origin;
            if (delta.sqrMagnitude > attackDistance * attackDistance) return false;
            if (Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(delta, Vector3.up)) > facingTolerance) return false;
            return !WorldObstruction.IsBlocked(origin, targetPoint, obstructionMask);
        }

        protected override bool CheckRequirements(in ActionContext request)
            => base.CheckRequirements(request) && (request.InPosition is bool inPosition
                ? inPosition && HasConfiguredAttack : IsInPosition(request.Target));
        // Once committed, a target may dodge. The actual Attack volume decides whether the strike lands.
        protected override bool CheckExecutionRequirements(in ActionContext request)
            => base.CheckRequirements(request) && attack != null && attack.Origin != null && attack.IsConfiguredForExecution;
        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            committedDirection = transform.forward;
        }
        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            Vector3 origin = attack.Origin.position;
            Vector3 aim = attack is MeleeAttack ? origin + committedDirection : EnemySensor.TargetPoint(request.Target);
            float multiplier = damageMultiplier * (stat != null && stat.IsInitialized ? stat.AttackMultiplier : 1f);
            return attack.TryExecute(this, origin, aim, multiplier) ? ActionResult.Completed : ActionResult.Failed;
        }
        protected override void OnValidate()
        {
            base.OnValidate();
            damageMultiplier = AttackDataBase.FiniteAtLeast(damageMultiplier, 0f);
            attackDistance = AttackDataBase.FiniteAtLeast(attackDistance, 0.1f);
            facingTolerance = Mathf.Clamp(AttackDataBase.FiniteAtLeast(facingTolerance, 0f), 0f, 180f);
        }
    }
}
