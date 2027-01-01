using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectU
{
    public enum AttackAlertStageMode { UseDefault, Show, Hide }

    // The same adapter accepts melee, hitscan and projectile executors.
    [Serializable]
    public class EnemyAttackAction : EnemyActionBase
    {
        private const float MinAttackDistance = 0.1f;

        [SerializeReference] private AttackBase attack;
        [SerializeField, Min(MinAttackDistance), Tooltip("Used by ranged attacks. Melee reads its actual attack volume.")]
        private float attackDistance = 10f;
        [SerializeField, Range(0f, 180f)] private float facingTolerance = 30f;
        [SerializeField] private LayerMask obstructionMask = ~0;
        [SerializeField, Tooltip("Default warning behavior for stages set to Use Default.")]
        private bool useAttackAlert;
        [SerializeField, Tooltip("Use a specific lead time instead of warning throughout the preparation for each hit.")]
        private bool overrideAttackAlertLeadTime;
        [FormerlySerializedAs("landingAlertLeadTime")]
        [SerializeField, Min(0f), Tooltip("Game seconds before each hit to show the warning when overriding. Zero hides the warning.")]
        private float attackAlertLeadTime;
        [SerializeField] private AttackAlertStageMode[] attackAlertStages = Array.Empty<AttackAlertStageMode>();
        [SerializeField, Tooltip("Full layer 0 Animator state path for the complete attack. Defaults to Base Layer.Combat.")]
        private string animationState;
        [SerializeField, Tooltip("Consume horizontal movement from this Animator state through EnemyMotor.")]
        private bool useRootMotion;
        [SerializeField, Tooltip("3D sound during the attack windup.")] private AudioClip preparationSfx;
        private AttackAlert attackAlert;
        private AttackAlert secondaryAttackAlert;
        protected Vector3 CommittedDirection { get; private set; }
        private EnemyUnitData unitData;
        private long preparationPlayback;
        protected EnemyUnitData UnitData => unitData;
        public override AttackBase Attack => attack;
        public bool UseAttackAlert => useAttackAlert;
        public virtual int AttackAlertStageCount => 1;
        public virtual string GetAttackAlertStageName(int index) => $"Hit {index + 1}";
        public float AttackAlertLeadTime => overrideAttackAlertLeadTime
            ? AttackDataBase.FiniteAtLeast(attackAlertLeadTime, 0f) : -1f;
        public string AnimationState => animationState;
        public bool UseRootMotion => useRootMotion;
        public float AttackMultiplier => unitData != null ? unitData.AttackMultiplier : 1f;
        public float DamageMultiplier => AttackMultiplier;
        public override bool IsAttackAction => true;
        public override float SpeedMultiplier => (unitData != null ? unitData.AttackSpeed : 1f) * base.SpeedMultiplier;
        private bool IsConfigured(AttackBase executor) => executor != null && executor.OwningAction == this &&
            executor.IsConfiguredForExecution && executor.Origin != null;

        protected override void Initialize()
        {
            unitData = GetOwnerComponent<UnitDataContainer>()?.UnitData;
        }

        internal void BindSettings(EnemyUnitData.AttackSettings value)
        {
            ConfigureAction(value);
            Enabled = true;
        }

        internal void BindProjectilePool(ProjectilePool pool)
        {
            for (int index = 0; index < AttackCount; index++)
                if (GetAttack(index) is ProjectileAttack projectile && projectile.Data is ProjectileAttackData data)
                {
                    pool.Register(data.ProjectilePrefab);
                    projectile.Pool = pool;
                }
        }

        public override bool IsInPosition(Combatant candidate)
        {
            if (!base.IsInPosition(candidate) || !IsConfigured(Attack)) return false;
            Vector3 origin = Attack.Origin.position;
            if (Attack is MeleeAttack melee)
                return melee.CanReach(candidate, origin, OwnerTransform.forward);
            Vector3 targetPoint = EnemySensor.TargetPoint(candidate);
            Vector3 delta = targetPoint - origin;
            float distance = unitData != null ? unitData.ProjectileRange : attackDistance;
            if (delta.sqrMagnitude > distance * distance) return false;
            float tolerance = unitData != null ? unitData.FacingTolerance : facingTolerance;
            if (Vector3.Angle(OwnerTransform.forward, Vector3.ProjectOnPlane(delta, Vector3.up)) > tolerance) return false;
            return !WorldObstruction.IsBlocked(origin, targetPoint, unitData != null ? unitData.ObstructionMask : obstructionMask);
        }

        protected override bool CheckRequirements(in ActionContext request)
            => base.CheckRequirements(request) && (request.InPosition is bool inPosition
                ? inPosition && IsConfigured(Attack) : IsInPosition(request.Target));
        // Once committed, a target may dodge. The actual Attack volume decides whether the strike lands.
        protected override bool CheckExecutionRequirements(in ActionContext request)
            => base.CheckRequirements(request) && IsConfigured(CurrentAttack);
        protected override void OnAccepted(in ActionContext request)
        {
            CommittedDirection = OwnerTransform.forward;
            preparationPlayback = SfxPlayer.Play3D(preparationSfx, Attack.Origin.position);
        }
        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            StopPreparation();
            Vector3 origin = Attack.Origin.position;
            Vector3 aim = GetAimPoint(Attack, origin, request.Target);
            return Attack.TryExecute(this, origin, aim, DamageMultiplier) ? ActionResult.Completed : ActionResult.Failed;
        }

        private Vector3 GetAimPoint(AttackBase executor, Vector3 origin, Combatant target)
            => executor is MeleeAttack ? origin + CommittedDirection : EnemySensor.TargetPoint(target);

        protected virtual bool TryGetAttackAlert(out AttackAlertArea area)
        {
            area = default;
            AttackBase executor = CurrentAttack;
            if (!IsConfigured(executor) || Target == null) return false;
            Vector3 origin = executor.Origin.position;
            Vector3 aim = GetAimPoint(executor, origin, Target);
            origin = executor.GetExecutionOrigin(origin);
            Vector3 direction = aim - origin;
            if (direction.sqrMagnitude < AttackBase.MinDirectionSqrMagnitude) direction = OwnerTransform.forward;
            direction.Normalize();

            return TryBuildAttackAlert(executor, origin, direction, out area);
        }

        protected static bool TryBuildAttackAlert(AttackBase executor, Vector3 origin, Vector3 direction, out AttackAlertArea area)
        {
            area = default;

            if (executor is MeleeAttack melee && melee.Data is MeleeAttackData meleeData)
            {
                melee.GetVolume(origin, direction, out Vector3 center, out Vector3 forward);
                AttackAlertShape shape = meleeData.Shape switch
                {
                    MeleeShape.Circle => AttackAlertShape.Circle,
                    MeleeShape.Rectangle => AttackAlertShape.Rectangle,
                    _ => AttackAlertShape.Sector
                };
                area = new AttackAlertArea(shape, center, forward, meleeData.Range, meleeData.Width, melee.SectorAngle);
                return true;
            }

            if (executor is ProjectileAttack projectile && projectile.Data is ProjectileAttackData projectileData &&
                projectileData.ProjectilePrefab != null)
            {
                GameObject prefab = projectileData.ProjectilePrefab.gameObject;
                float diameter;
                if (prefab.TryGetComponent(out CapsuleCollider capsule) && capsule.direction == 1)
                    diameter = capsule.radius * 2f * Mathf.Max(capsule.transform.localScale.x, capsule.transform.localScale.z);
                else if (prefab.TryGetComponent(out SphereCollider sphere))
                {
                    Vector3 scale = sphere.transform.localScale;
                    diameter = sphere.radius * 2f * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                }
                else return false;

                Vector3 horizontal = Vector3.ProjectOnPlane(projectile.GetLaunchDirection(direction), Vector3.up);
                area = new AttackAlertArea(AttackAlertShape.Rectangle, origin, horizontal,
                    projectileData.Speed * projectileData.Lifetime * horizontal.magnitude, diameter * projectileData.SizeMultiplier);
                return true;
            }
            return false;
        }

        protected virtual bool TryGetSecondaryAttackAlert(out AttackAlertArea area)
        {
            area = default;
            return false;
        }

        internal override void TickLate()
        {
            // The execution frame samples 100%; recovery hides the alert on the next tick.
            UpdateAttackAlert();
            base.TickLate();
        }

        protected virtual bool TryGetAttackAlertProgress(out float progress)
        {
            progress = 0f;
            return Phase == ActionPhase.Windup &&
                TryGetTimedAttackAlertProgress(0, WindupProgress * WindupTime, WindupTime, out progress);
        }

        protected bool TryGetTimedAttackAlertProgress(int stage, float elapsed, float impactTime, out float progress,
            bool showsByDefault = true, float? leadReferenceTime = null)
        {
            progress = 0f;
            float leadTime = AttackAlertLeadTime;
            AttackAlertStageMode mode = attackAlertStages != null && stage < attackAlertStages.Length
                ? attackAlertStages[stage] : AttackAlertStageMode.UseDefault;
            bool show = mode switch
            {
                AttackAlertStageMode.Show => true,
                AttackAlertStageMode.Hide => false,
                _ => useAttackAlert && showsByDefault
            };
            if (!show || leadTime == 0f || impactTime <= 0f) return false;

            // The attack supplies clip time. An explicit lead is measured in game seconds.
            float startsAt = leadTime < 0f ? 0f :
                Mathf.Max(0f, (leadReferenceTime ?? impactTime) - leadTime * TimingSpeedMultiplier);
            if (elapsed < startsAt) return false;

            progress = Mathf.InverseLerp(startsAt, impactTime, elapsed);
            return true;
        }

        private void UpdateAttackAlert()
        {
            if (!CanRequest || !IsValidTarget(Target) || !TryGetAttackAlertProgress(out float progress) ||
                !TryGetAttackAlert(out AttackAlertArea area))
            {
                HideAttackAlert();
                return;
            }

            if (attackAlert == null) attackAlert = new AttackAlert(OwnerTransform);
            attackAlert.Show(area, progress);
            if (TryGetSecondaryAttackAlert(out AttackAlertArea secondaryArea))
            {
                if (secondaryAttackAlert == null) secondaryAttackAlert = new AttackAlert(OwnerTransform);
                secondaryAttackAlert.Show(secondaryArea, progress);
            }
            else secondaryAttackAlert?.Hide();
        }

        protected void HideAttackAlert()
        {
            attackAlert?.Hide();
            secondaryAttackAlert?.Hide();
        }

        protected override void Cleanup(ActionCancelReason reason)
        {
            StopPreparation();
            HideAttackAlert();
        }

        protected virtual void StopPreparation()
        {
            SfxPlayer.Stop(preparationPlayback);
            preparationPlayback = 0;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            OnStarted += UpdateAttackAlert;
            OnFailed += HideAttackAlert;
            OnFailed += StopPreparation;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            OnStarted -= UpdateAttackAlert;
            OnFailed -= HideAttackAlert;
            OnFailed -= StopPreparation;
            HideAttackAlert();
            StopPreparation();
        }

        protected override void OnDestroy()
        {
            attackAlert?.Dispose();
            secondaryAttackAlert?.Dispose();
        }

        internal override void Validate()
        {
            base.Validate();
            attackDistance = AttackDataBase.FiniteAtLeast(attackDistance, MinAttackDistance);
            attackAlertLeadTime = AttackDataBase.FiniteAtLeast(attackAlertLeadTime, 0f);
            facingTolerance = Mathf.Clamp(AttackDataBase.FiniteAtLeast(facingTolerance, 0f), 0f, 180f);
        }
    }
}
