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
        [SerializeField, Min(0.01f)] private float turnDuration = 0.24f;

        private AttackBase currentAttack;
        private int volleys;
        private float elapsed;
        private Quaternion lastVolleyRotation;

        public override int AttackCount => 3;
        public override AttackBase GetAttack(int index) => index switch
        {
            0 => Attack,
            1 => leftShot,
            _ => finisher
        };
        protected override AttackBase CurrentAttack => currentAttack ?? Attack;

        internal override void TickLate()
        {
            if (Phase == ActionPhase.Windup && IsValidTarget(Target) && Time.deltaTime > 0f)
                FaceDirection(Quaternion.AngleAxis(-90f, Vector3.up) * DirectionToTarget());
            base.TickLate();
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            currentAttack = Attack;
            Vector3 direction = DirectionToTarget();
            FaceDirection(Quaternion.AngleAxis(-90f, Vector3.up) * direction);
            Vector3 origin = ProjectileOrigin(Attack);
            if (!ExecuteOpening(origin, PlanarAim(origin, Target.transform.position, direction))) return ActionResult.Failed;
            lastVolleyRotation = OwnerTransform.rotation;
            elapsed = 0f;
            volleys = 0;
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

            float sinceLastVolley = elapsed - (TurnAngles.Length - 1) * volleyInterval;
            Quaternion aim = Quaternion.LookRotation(DirectionToTarget());
            OwnerTransform.rotation = Quaternion.Slerp(lastVolleyRotation, aim, Mathf.Clamp01(sinceLastVolley / turnDuration));
            if (sinceLastVolley < finisherDelay) return;

            currentAttack = finisher;
            if (ExecuteFollowUp(finisher.Origin.position, OwnerTransform.forward))
            {
                VanguardChargedShotAction.ShowImpact(Brain, finisher, OwnerTransform.forward);
                FinishActive();
            }
            else Cancel(ActionCancelReason.Disabled);
        }

        private bool FireProjectile(ProjectileAttack executor, Vector3 direction)
        {
            currentAttack = executor;
            return ExecuteFollowUp(ProjectileOrigin(executor), direction);
        }
    }
}
