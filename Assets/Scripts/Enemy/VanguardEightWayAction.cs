using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardEightWayAction : VanguardRangedActionBase
    {
        private static readonly float[] TurnAngles = { 0f, 90f, -135f, -90f };
        [SerializeReference] private ProjectileAttack leftShot;
        [SerializeReference] private MeleeAttack finisher;
        [SerializeField, Min(0.01f)] private float volleyInterval = 0.4f;
        [SerializeField, Min(0.01f)] private float finisherDelay = 1.7f;
        [SerializeField, Min(0f), Tooltip("Seconds at normal attack speed to hold the finisher aim before firing.")]
        private float finisherLockedAimTime = VanguardChargedShotAction.DefaultLockedAimTime;
        [SerializeField, Min(0.01f)] private float turnDuration = 0.24f;
        [SerializeField] private Transform beamMuzzle;
        [SerializeField, Min(0f)] private float beamIntensity = 0.85f;
        [SerializeField, Min(0.1f)] private float beamWidth = 1.15f;

        private AttackBase currentAttack;
        private int volleys;
        private float elapsed;
        private Quaternion lastVolleyRotation;
        private bool finisherAimLocked;

        public override int AttackCount => 3;
        public override int AttackAlertStageCount => TurnAngles.Length + 1;
        public float FinisherLockedAimTime => AttackDataBase.FiniteAtLeast(finisherLockedAimTime, 0f);
        public override string GetAttackAlertStageName(int index) => index == TurnAngles.Length ? "Finisher" : $"Volley {index + 1}";
        public override AttackBase GetAttack(int index) => index switch
        {
            0 => Attack,
            1 => leftShot,
            _ => finisher
        };
        protected override AttackBase CurrentAttack => Phase == ActionPhase.Active ? currentAttack ?? Attack : Attack;

        internal override void TickLate()
        {
            if (Time.deltaTime > 0f && CanRequest && !Owner.IsGameplayBlocked && IsValidTarget(Target))
            {
                if (Phase == ActionPhase.Windup) OwnerTransform.rotation = OpeningRotation();
                else if (Phase == ActionPhase.Active && volleys == TurnAngles.Length)
                    UpdateFinisherAim(AlertSampleTime);
            }
            base.TickLate();
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            currentAttack = Attack;
            Vector3 direction = DirectionToTarget();
            OwnerTransform.rotation = OpeningRotation();
            Vector3 origin = Attack.Origin.position;
            if (!ExecuteOpening(origin, PlanarAim(origin, Target.transform.position, direction))) return ActionResult.Failed;
            lastVolleyRotation = OwnerTransform.rotation;
            elapsed = 0f;
            volleys = 0;
            finisherAimLocked = false;
            return ActionResult.Running;
        }

        protected override void OnExecutionSucceeded()
        {
            if (!FireProjectile(leftShot, -OwnerTransform.right)) Cancel(ActionCancelReason.Disabled);
            else volleys = 1;
        }

        protected override void TickActive(float deltaTime)
        {
            elapsed += deltaTime * TimingSpeedMultiplier;
            bool enteringFinisher = volleys < TurnAngles.Length;
            while (volleys < TurnAngles.Length)
            {
                float sinceShot = elapsed - (volleys - 1) * volleyInterval;
                Quaternion turn = Quaternion.AngleAxis(TurnAngles[volleys] * Mathf.Clamp01(sinceShot / turnDuration), Vector3.up);
                OwnerTransform.rotation = turn * lastVolleyRotation;
                if (sinceShot < volleyInterval) return;

                lastVolleyRotation = Quaternion.AngleAxis(TurnAngles[volleys], Vector3.up) * lastVolleyRotation;
                OwnerTransform.rotation = lastVolleyRotation;
                if (!FireProjectile((ProjectileAttack)Attack, OwnerTransform.right) || !FireProjectile(leftShot, -OwnerTransform.right))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                volleys++;
            }

            float sinceLastVolley = ElapsedSincePreviousVolley(elapsed);
            if (enteringFinisher) UpdateFinisherAim(sinceLastVolley, enteringFinisher: true);
            if (sinceLastVolley < finisherDelay) return;

            currentAttack = finisher;
            if (ExecuteFollowUp(finisher.Origin.position, OwnerTransform.forward))
            {
                HideAttackAlert();
                VanguardBeamEffect.Play(Brain.Effects, finisher, beamMuzzle, OwnerTransform.forward, beamIntensity, beamWidth);
                FinishActive();
            }
            else Cancel(ActionCancelReason.Disabled);
        }

        private Quaternion OpeningRotation() => Quaternion.LookRotation(Quaternion.AngleAxis(-90f, Vector3.up) * DirectionToTarget());

        private void UpdateFinisherAim(float sinceLastVolley, bool enteringFinisher = false)
        {
            if (finisherAimLocked) return;

            float trackingTime = Mathf.Max(0f, finisherDelay - FinisherLockedAimTime);
            finisherAimLocked = sinceLastVolley >= trackingTime;
            if (finisherAimLocked && !enteringFinisher) return;

            float turnTime = Mathf.Min(turnDuration, trackingTime);
            float progress = turnTime > 0f ? Mathf.Clamp01(sinceLastVolley / turnTime) : 1f;
            OwnerTransform.rotation = Quaternion.Slerp(lastVolleyRotation, Quaternion.LookRotation(DirectionToTarget()), progress);
        }

        private float ElapsedSincePreviousVolley(float time) => time - (volleys - 1) * volleyInterval;

        private float AlertSampleTime => ElapsedSincePreviousVolley(elapsed + Time.deltaTime * TimingSpeedMultiplier);

        protected override bool TryGetAttackAlertProgress(out float progress)
        {
            if (Phase != ActionPhase.Active) return base.TryGetAttackAlertProgress(out progress);

            float timeToHit = volleys == TurnAngles.Length ? finisherDelay : volleyInterval;
            return TryGetTimedAttackAlertProgress(volleys, AlertSampleTime, timeToHit, out progress, showsByDefault: false);
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            if (Phase == ActionPhase.Active && volleys == TurnAngles.Length)
            {
                Vector3 origin = finisher.GetExecutionOrigin(finisher.Origin.position);
                return TryBuildAttackAlert(finisher, origin, OwnerTransform.forward, out area);
            }

            return TryGetVolleyAlert(Attack, Vector3.right, out area);
        }

        protected override bool TryGetSecondaryAttackAlert(out AttackAlertArea area)
        {
            area = default;
            return (Phase == ActionPhase.Windup || volleys < TurnAngles.Length) &&
                TryGetVolleyAlert(leftShot, Vector3.left, out area);
        }

        private bool TryGetVolleyAlert(AttackBase shot, Vector3 side, out AttackAlertArea area)
        {
            Quaternion rotation = Phase == ActionPhase.Windup ? OpeningRotation() :
                Quaternion.AngleAxis(TurnAngles[volleys], Vector3.up) * lastVolleyRotation;
            Vector3 origin = OriginAtRotation(shot, rotation);
            Vector3 direction = rotation * side;
            if (Phase == ActionPhase.Windup && shot == Attack)
                direction = PlanarAim(origin, Target.transform.position, direction);
            return TryBuildAttackAlert(shot, origin, direction, out area);
        }

        private Vector3 OriginAtRotation(AttackBase shot, Quaternion rotation)
        {
            Quaternion turn = rotation * Quaternion.Inverse(OwnerTransform.rotation);
            return shot.GetExecutionOrigin(OwnerTransform.position + turn * (shot.Origin.position - OwnerTransform.position));
        }

        private bool FireProjectile(ProjectileAttack executor, Vector3 direction)
        {
            currentAttack = executor;
            return ExecuteFollowUp(executor.Origin.position, direction);
        }
    }
}
