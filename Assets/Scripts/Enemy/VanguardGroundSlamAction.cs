using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardGroundSlamAction : EnemyPatternActionBase
    {
        private const float TakeoffTime = 0.3f;
        private const float TouchdownTime = 88f / 60f;
        private const float FollowUpDelay = 1.2f;

        [SerializeField, Min(0.1f)] private float leapHeight = 2.5f;
        [SerializeField, Range(0f, 1f)] private float followUpChance = 0.7f;
        [SerializeField] private Animator animator;

        private Vector3 landingPoint;
        private bool repeat, hasLanding, hasTakenOff, hasLanded;
        private float followUpElapsed;

        public float LandingAlertLeadTime => AttackAlertLeadTime;
        public override int AttackAlertStageCount => 2;
        public override string GetAttackAlertStageName(int index) => $"Landing {index + 1}";

        public override bool IsInPosition(Combatant candidate)
        {
            return base.IsInPosition(candidate) && Motor.TryGetAttackLanding(candidate.transform.position, out _);
        }

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            repeat = UnityEngine.Random.value < followUpChance;
            followUpElapsed = 0f;
            PlanLanding();
        }

        private void PlanLanding()
        {
            hasTakenOff = hasLanded = false;
            hasLanding = Motor.TryGetAttackLanding(Target.transform.position, out landingPoint);
            if (hasLanding) FaceDirection(DirectionToTarget());
        }

        internal override void TickLate()
        {
            if (Time.deltaTime > 0f && CanRequest && !Owner.IsGameplayBlocked && IsValidTarget(Target))
            {
                if (Phase == ActionPhase.Windup)
                    SampleLeap(WindupProgress * WindupTime);
                else if (Phase == ActionPhase.Active)
                    UpdateFollowUp();
            }
            base.TickLate();
        }

        private void UpdateFollowUp()
        {
            followUpElapsed += Time.deltaTime * TimingSpeedMultiplier;
            float jumpTime = followUpElapsed - FollowUpDelay;
            if (jumpTime < 0f) return;

            if (!hasLanding)
            {
                PlanLanding();
                if (!hasLanding)
                {
                    FinishActive();
                    return;
                }
                animator.Play(Animator.StringToHash(AnimationState), 0, 0f);
            }
            SampleLeap(jumpTime);
        }

        private void SampleLeap(float time)
        {
            if (!hasLanding || hasLanded || time < TakeoffTime) return;
            if (!hasTakenOff)
            {
                hasTakenOff = Motor.BeginAttackLeap(landingPoint);
                if (!hasTakenOff)
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
            }

            float progress = Mathf.InverseLerp(TakeoffTime, TouchdownTime, time);
            float travel = Mathf.SmoothStep(0f, 1f, progress);
            Motor.SampleAttackLeap(travel, leapHeight * Mathf.Sin(progress * Mathf.PI));
            if (progress < 1f) return;
            hasLanded = Motor.LandAttackLeap();
            if (!hasLanded) Cancel(ActionCancelReason.Disabled);
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!hasLanded || !ExecuteOpening(Attack.Origin.position, OwnerTransform.forward)) return ActionResult.Failed;
            ShowImpact();
            hasLanding = false;
            return repeat ? ActionResult.Running : ActionResult.Completed;
        }

        protected override void TickActive(float deltaTime)
        {
            if (followUpElapsed < FollowUpDelay + WindupTime) return;
            if (!hasLanded || !ExecuteFollowUp(Attack.Origin.position, OwnerTransform.forward))
            {
                Cancel(ActionCancelReason.Disabled);
                return;
            }
            ShowImpact();
            FinishActive();
        }

        private void ShowImpact()
        {
            HideAttackAlert();
            var data = (MeleeAttackData)Attack.Data;
            Brain.Effects.PlayEffectAtOnce(EffectType.VanguardGroundSlam,
                new VanguardGroundSlamEffect.Impact(OwnerTransform.position, data.Range));
        }

        protected override bool TryGetAttackAlertProgress(out float progress)
        {
            progress = 0f;
            ActionPhase phase = Phase;
            if (!hasLanding || (phase != ActionPhase.Windup && phase != ActionPhase.Active)) return false;

            float elapsed = phase == ActionPhase.Windup ? WindupProgress * WindupTime : followUpElapsed - FollowUpDelay;
            int stage = phase == ActionPhase.Windup ? 0 : 1;
            return TryGetTimedAttackAlertProgress(stage, elapsed, WindupTime, out progress, leadReferenceTime: TouchdownTime);
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            var data = (MeleeAttackData)Attack.Data;
            area = new AttackAlertArea(AttackAlertShape.Circle, landingPoint, OwnerTransform.forward,
                data.Range, groundHeight: landingPoint.y);
            return hasLanding;
        }

        protected override void Cleanup(ActionCancelReason reason)
        {
            Motor?.CancelAttackLeap();
            base.Cleanup(reason);
        }
    }
}
