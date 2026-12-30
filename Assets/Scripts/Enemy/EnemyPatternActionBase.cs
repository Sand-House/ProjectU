using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class EnemyPatternActionBase : EnemyAttackAction
    {
        [SerializeField, Min(0.1f)] private float engagementRange = 12f;

        public override bool IsInPosition(Combatant candidate)
        {
            if (!IsValidTarget(candidate) || Attack == null || !Attack.IsConfiguredForExecution) return false;
            Vector3 delta = Vector3.ProjectOnPlane(candidate.transform.position - OwnerTransform.position, Vector3.up);
            return delta.sqrMagnitude <= engagementRange * engagementRange &&
                Brain.Sensor.CanSee(candidate);
        }

        protected Vector3 DirectionToTarget()
        {
            Vector3 direction = Vector3.ProjectOnPlane(Target.transform.position - OwnerTransform.position, Vector3.up);
            return direction.sqrMagnitude > AttackBase.MinDirectionSqrMagnitude ? direction.normalized : OwnerTransform.forward;
        }

        protected void FaceDirection(Vector3 direction)
        {
            OwnerTransform.rotation = Quaternion.LookRotation(direction);
        }

        protected bool ExecuteOpening(Vector3 position, Vector3 direction)
        {
            StopPreparation();
            return Attack.TryExecute(this, position, Attack.GetExecutionOrigin(position) + direction, DamageMultiplier);
        }

        protected bool ExecuteFollowUp(Vector3 position, Vector3 direction)
        {
            return TryExecuteActiveAttack(position, CurrentAttack.GetExecutionOrigin(position) + direction, DamageMultiplier);
        }
    }
}
