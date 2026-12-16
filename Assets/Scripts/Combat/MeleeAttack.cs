using UnityEngine;

namespace ProjectU
{
    public sealed class MeleeAttack : AttackBase
    {
        [SerializeField] private MeleeAttackData data;
        public override AttackDataBase Data => data;
        internal void SetData(MeleeAttackData value) => data = value;

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            if (data.Shape != MeleeShape.Circle && data.Shape != MeleeShape.Sector) return false;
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
            forward = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            Quaternion rotation = Quaternion.LookRotation(forward.normalized);
            center = origin + rotation * data.OriginOffset;
            return Physics.OverlapBox(center, new Vector3(data.Range, data.Height * 0.5f, data.Range),
                rotation, data.HitMask, QueryTriggerInteraction.Collide);
        }

        private bool IsInsideAndVisible(Collider collider, Vector3 center, Vector3 forward)
        {
            Vector3 point = collider.ClosestPoint(center);
            Vector3 offset = Vector3.ProjectOnPlane(point - center, Vector3.up);
            if (offset.sqrMagnitude > data.Range * data.Range) return false;
            if (data.Shape != MeleeShape.Circle && offset.sqrMagnitude > 0.0001f &&
                Vector3.Angle(forward, offset) > data.SectorAngle * 0.5f) return false;
            return !WorldObstruction.IsBlocked(center, point, data.ObstructionMask);
        }
    }
}
