using UnityEngine;

namespace ProjectU
{
    // The same adapter accepts melee, hitscan and projectile executors.
    public class EnemyAttackAction : EnemyActionBase
    {
        [SerializeField] private AttackBase attack;
        [SerializeField, Min(0.1f), Tooltip("Used by ranged attacks. Melee reads its actual attack volume.")]
        private float attackDistance = 10f;
        [SerializeField, Range(0f, 180f)] private float facingTolerance = 30f;
        [SerializeField] private LayerMask obstructionMask = ~0;
        [SerializeField, Tooltip("3D sound during the attack windup.")] private AudioClip preparationSfx;
        private Vector3 committedDirection;
        private EnemyUnitData unitData;
        private long preparationPlayback;
        protected EnemyUnitData UnitData => unitData;
        public AttackBase Attack => attack;
        public float AttackMultiplier => unitData != null ? unitData.AttackMultiplier : 1f;
        public override bool IsAttackAction => true;
        public override float SpeedMultiplier => (unitData != null ? unitData.AttackSpeed : 1f) * base.SpeedMultiplier;
        private bool HasConfiguredAttack => attack != null && attack.gameObject == gameObject &&
            attack.IsConfiguredForExecution && attack.Origin != null &&
            (UnitData == null || attack.Data.Damage == EnemyUnitData.BaseAttackDamage);

        protected virtual void Awake()
        {
            if (TryGetComponent(out UnitDataContainer container)) unitData = container.UnitData;
        }

        protected void ConfigureAttack(AttackBase executor, EnemyUnitData.AttackSettings settings)
        {
            attack = executor;
            ConfigureAction(settings);
        }

        public override bool IsInPosition(Combatant candidate)
        {
            if (!base.IsInPosition(candidate) || !HasConfiguredAttack) return false;
            Vector3 origin = attack.Origin.position;
            if (attack is MeleeAttack melee)
                return melee.CanReach(candidate, origin, transform.forward);
            Vector3 targetPoint = EnemySensor.TargetPoint(candidate);
            Vector3 delta = targetPoint - origin;
            float distance = unitData != null ? unitData.ProjectileRange : attackDistance;
            if (delta.sqrMagnitude > distance * distance) return false;
            float tolerance = unitData != null ? unitData.FacingTolerance : facingTolerance;
            if (Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(delta, Vector3.up)) > tolerance) return false;
            return !WorldObstruction.IsBlocked(origin, targetPoint, unitData != null ? unitData.ObstructionMask : obstructionMask);
        }

        protected override bool CheckRequirements(in ActionContext request)
            => base.CheckRequirements(request) && (request.InPosition is bool inPosition
                ? inPosition && HasConfiguredAttack : IsInPosition(request.Target));
        // Once committed, a target may dodge. The actual Attack volume decides whether the strike lands.
        protected override bool CheckExecutionRequirements(in ActionContext request)
            => base.CheckRequirements(request) && HasConfiguredAttack;
        protected override void OnAccepted(in ActionContext request)
        {
            committedDirection = transform.forward;
            preparationPlayback = SfxPlayer.Play3D(preparationSfx, attack.Origin.position);
        }
        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            StopPreparation();
            Vector3 origin = attack.Origin.position;
            Vector3 aim = attack is MeleeAttack ? origin + committedDirection : EnemySensor.TargetPoint(request.Target);
            return attack.TryExecute(this, origin, aim, AttackMultiplier) ? ActionResult.Completed : ActionResult.Failed;
        }

        protected override void Cleanup(ActionCancelReason reason) => StopPreparation();

        private void StopPreparation()
        {
            SfxPlayer.Stop(preparationPlayback);
            preparationPlayback = 0;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            OnFailed += StopPreparation;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            OnFailed -= StopPreparation;
            StopPreparation();
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            attackDistance = AttackDataBase.FiniteAtLeast(attackDistance, 0.1f);
            facingTolerance = Mathf.Clamp(AttackDataBase.FiniteAtLeast(facingTolerance, 0f), 0f, 180f);
        }
    }
}
