using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardDashAction : VanguardSaberActionBase
    {
        private const int MaxDashes = 3;
        [SerializeField, Min(0.01f)] private float dashDistance = 10f;
        [SerializeField, Min(0.01f)] private float dashDuration = 0.42f;
        [SerializeField, Min(0f)] private float followUpPause = 0.2f;
        [SerializeField] private Animator animator;
        private Vector3 direction;
        private int dashesRemaining;
        private int dashIndex;
        private float elapsed;
        private bool followingUp;

        private VanguardDashContactAttack ContactAttack => (VanguardDashContactAttack)Attack;
        protected override EffectType SlashEffect => EffectType.VanguardForwardSlash;
        public override int AttackAlertStageCount => MaxDashes;
        public override string GetAttackAlertStageName(int index) => $"Dash {index + 1}";

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            dashesRemaining = UnityEngine.Random.Range(2, MaxDashes + 1);
            dashIndex = 0;
            followingUp = false;
            AimDash();
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!ExecuteOpening(Attack.Origin.position, direction)) return ActionResult.Failed;
            BeginDash();
            return ActionResult.Running;
        }

        private void AimDash()
        {
            direction = DirectionToTarget();
            FaceDirection(direction);
        }

        private void BeginDash()
        {
            elapsed = 0f;
            followingUp = false;
            HideAttackAlert();
            SetSabers(true);
            Vector3 center = OwnerTransform.position + Vector3.up * 1.75f;
            Brain.Effects.PlayEffectAtOnce(SlashEffect, new VanguardSlashEffect.Sweep(center, direction, 2.55f, OwnerTransform));
        }

        protected override void TickActive(float deltaTime)
        {
            float step = deltaTime * TimingSpeedMultiplier;
            if (followingUp)
            {
                elapsed += step;
                if (elapsed < WindupTime) return;
                if (ExecuteFollowUp(Attack.Origin.position, direction)) BeginDash();
                else Cancel(ActionCancelReason.Disabled);
                return;
            }

            float displacement = dashDistance * Mathf.Clamp(step, 0f, dashDuration - elapsed) / dashDuration;
            Bounds before = ContactAttack.ContactBounds;
            float travel = Motor.ApplyAttackMotion(direction * displacement, out Collider contact, limitToNavMesh: true);
            ContactAttack.Sweep(before, direction, travel, contact);
            if (Phase != ActionPhase.Active) return;
            elapsed += step;
            if (elapsed < dashDuration) return;
            if (--dashesRemaining == 0)
            {
                FinishSaberAttack();
                return;
            }

            dashIndex++;
            followingUp = true;
            elapsed = -followUpPause;
        }

        internal override void TickLate()
        {
            if (Phase == ActionPhase.Active && followingUp && elapsed < 0f &&
                elapsed + Time.deltaTime * TimingSpeedMultiplier >= 0f && CanRequest && IsValidTarget(Target))
            {
                AimDash();
                animator.Play(Animator.StringToHash(AnimationState), 0, 0f);
            }
            base.TickLate();
        }

        protected override bool TryGetAttackAlertProgress(out float progress)
        {
            if (!followingUp || Phase != ActionPhase.Active) return base.TryGetAttackAlertProgress(out progress);
            return TryGetTimedAttackAlertProgress(dashIndex, elapsed + Time.deltaTime * TimingSpeedMultiplier, WindupTime, out progress);
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            float radius = ContactAttack.ContactBounds.extents.x;
            area = new AttackAlertArea(AttackAlertShape.Rectangle, OwnerTransform.position - direction * radius,
                direction, dashDistance + radius * 2f, radius * 2f);
            return true;
        }
    }
}
