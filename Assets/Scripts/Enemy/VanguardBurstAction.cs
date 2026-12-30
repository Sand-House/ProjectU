using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardBurstAction : VanguardRangedActionBase
    {
        private const int ShotCount = 6;
        private const float MinimumFocusDistance = 6f;
        [SerializeReference] private ProjectileAttack rightShot;
        [SerializeField, Min(0.01f)] private float shotInterval = 0.3f;
        [SerializeField, Min(0.1f)] private float warningWidth = 3.8f;

        private Vector3 direction;
        private Vector3 aimPoint;
        private int fired;
        private float elapsed;

        public override int AttackCount => 2;
        public override AttackBase GetAttack(int index) => index == 0 ? Attack : rightShot;
        protected override AttackBase CurrentAttack => Phase == ActionPhase.Active && fired % 2 == 1 ? rightShot : Attack;

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            direction = DirectionToTarget();
            float focusDistance = Mathf.Max(MinimumFocusDistance, Vector3.Dot(Target.transform.position - OwnerTransform.position, direction));
            aimPoint = OwnerTransform.position + direction * focusDistance;
            FaceDirection(direction);
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            Vector3 origin = ProjectileOrigin(Attack);
            if (!ExecuteOpening(origin, PlanarAim(origin, aimPoint, direction))) return ActionResult.Failed;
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
                Vector3 origin = ProjectileOrigin(CurrentAttack);
                if (!ExecuteFollowUp(origin, PlanarAim(origin, aimPoint, direction)))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                fired++;
            }
            if (fired == ShotCount) FinishActive();
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            var projectile = (ProjectileAttackData)Attack.Data;
            float travel = projectile.Speed * projectile.Lifetime;
            float distance = Vector3.Dot(aimPoint - OwnerTransform.position, direction);
            area = new AttackAlertArea(AttackAlertShape.Rectangle, OwnerTransform.position, direction,
                travel, warningWidth * Mathf.Max(1f, travel / distance - 1f));
            return true;
        }
    }
}
