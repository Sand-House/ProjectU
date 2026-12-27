using System;
using UnityEngine;

namespace ProjectU
{
    internal interface IMeleeSectorModifier
    {
        float SectorAngleScale { get; }
    }

    [Serializable]
    public sealed class MeleeAttack : AttackBase
    {
        [SerializeField] private MeleeAttackData data;
        public override AttackDataBase Data => data;
        internal float SectorAngle => data.SectorAngle *
            (OwningAction is IMeleeSectorModifier modifier ? modifier.SectorAngleScale : 1f);
        internal void SetData(MeleeAttackData value) => data = value;

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            if (data.Shape != MeleeShape.Circle && data.Shape != MeleeShape.Sector && data.Shape != MeleeShape.Rectangle) return false;
            Collider[] candidates = FindCandidates(origin, direction, out Vector3 center, out Vector3 forward);
            DamageResolver.ApplyArea(context, candidates, collider => IsInsideAndVisible(collider, center, forward));
            return true;
        }

        // AI uses the same volume as the actual strike, including target collider size and vertical reach.
        public bool CanReach(Combatant target, Vector3 origin, Vector3 direction)
        {
            if (!IsConfiguredForExecution || target == null || !Owner.CanTarget(target, data.TargetRule)) return false;
            foreach (Collider collider in FindCandidates(origin, direction, out Vector3 center, out Vector3 forward))
                if (Hitbox.TryResolve(collider, out Combatant resolved, out _) && resolved == target &&
                    IsInsideAndVisible(collider, center, forward)) return true;
            return false;
        }

        private Collider[] FindCandidates(Vector3 origin, Vector3 direction, out Vector3 center, out Vector3 forward)
        {
            GetVolume(origin, direction, out center, out forward);
            // Keep the near edge as the sight-test origin, even for a long rectangle.
            if (data.Shape == MeleeShape.Rectangle)
                return Physics.OverlapBox(center + forward * (data.Range * 0.5f),
                    new Vector3(data.Width, data.Height, data.Range) * 0.5f,
                    Quaternion.LookRotation(forward), data.HitMask, QueryTriggerInteraction.Collide);
            return Physics.OverlapBox(center, new Vector3(data.Range, data.Height * 0.5f, data.Range),
                Quaternion.LookRotation(forward.normalized), data.HitMask, QueryTriggerInteraction.Collide);
        }

        internal void GetVolume(Vector3 origin, Vector3 direction, out Vector3 center, out Vector3 forward)
        {
            forward = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (forward.sqrMagnitude < MinDirectionSqrMagnitude)
                forward = Vector3.ProjectOnPlane(OwnerTransform != null ? OwnerTransform.forward : Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < MinDirectionSqrMagnitude) forward = Vector3.forward;
            Quaternion rotation = Quaternion.LookRotation(forward.normalized);
            center = origin + rotation * data.OriginOffset;
        }

        private bool IsInsideAndVisible(Collider collider, Vector3 center, Vector3 forward)
        {
            Vector3 point = collider.ClosestPoint(center);
            if (data.Shape == MeleeShape.Rectangle)
                return !WorldObstruction.IsBlocked(center, point, data.ObstructionMask);
            Vector3 offset = Vector3.ProjectOnPlane(point - center, Vector3.up);
            if (offset.sqrMagnitude > data.Range * data.Range) return false;
            if (data.Shape != MeleeShape.Circle && offset.sqrMagnitude > MinDirectionSqrMagnitude &&
                Vector3.Angle(forward, offset) > SectorAngle * 0.5f) return false;
            return !WorldObstruction.IsBlocked(center, point, data.ObstructionMask);
        }
    }
}
