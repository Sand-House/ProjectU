using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardBurstAction : VanguardRangedActionBase
    {
        private const int ShotCount = 6;
        [SerializeReference] private ProjectileAttack rightShot;
        [SerializeField, Min(0.01f)] private float shotInterval = 0.3f;
        [SerializeField, Min(0.1f)] private float warningWidth = 3.8f;

        private int fired;
        private float elapsed;

        public override int AttackCount => 2;
        public override int AttackAlertStageCount => ShotCount;
        public override string GetAttackAlertStageName(int index) => $"Shot {index + 1}";
        public override AttackBase GetAttack(int index) => index == 0 ? Attack : rightShot;
        protected override AttackBase CurrentAttack => Phase == ActionPhase.Active && fired % 2 == 1 ? rightShot : Attack;

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            FaceDirection(DirectionToTarget());
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!ExecuteOpening(Attack.Origin.position, OwnerTransform.forward)) return ActionResult.Failed;
            HideAttackAlert();
            elapsed = 0f;
            fired = 1;
            return ActionResult.Running;
        }

        protected override void TickActive(float deltaTime)
        {
            elapsed += deltaTime * TimingSpeedMultiplier;
            while (fired < ShotCount && elapsed >= fired * shotInterval)
            {
                if (!ExecuteFollowUp(CurrentAttack.Origin.position, OwnerTransform.forward))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                fired++;
            }
            if (fired == ShotCount) FinishActive();
        }

        protected override bool TryGetAttackAlertProgress(out float progress)
        {
            if (Phase != ActionPhase.Active) return base.TryGetAttackAlertProgress(out progress);

            float sinceLastShot = elapsed + Time.deltaTime * TimingSpeedMultiplier - (fired - 1) * shotInterval;
            return TryGetTimedAttackAlertProgress(fired, sinceLastShot, shotInterval, out progress, showsByDefault: false);
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            if (Phase == ActionPhase.Active)
            {
                AttackBase shot = CurrentAttack;
                return TryBuildAttackAlert(shot, shot.GetExecutionOrigin(shot.Origin.position), OwnerTransform.forward, out area);
            }

            var projectile = (ProjectileAttackData)Attack.Data;
            float travel = projectile.Speed * projectile.Lifetime;
            area = new AttackAlertArea(AttackAlertShape.Rectangle, OwnerTransform.position, OwnerTransform.forward,
                travel, warningWidth);
            return true;
        }
    }
}
