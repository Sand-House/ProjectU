using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class AttackBase
    {
        internal const float MinDirectionSqrMagnitude = 0.0001f;
        private const float MinOriginDistance = 0.0001f;
        private const float ObstacleClearance = 0.2f;

        [SerializeField] private Transform origin;
        [SerializeField] private bool enabled = true;
        public abstract AttackDataBase Data { get; }
        public Transform Origin => origin;
        public ActionBase OwningAction { get; private set; }
        public Combatant Owner => OwningAction?.Owner;
        protected Transform OwnerTransform => Owner != null ? Owner.transform : null;
        public bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value) return;
                enabled = value;
                if (!enabled) Deactivate();
            }
        }
        public Vector3 WorldAttackPosition { get; private set; }
        public Vector3 LastAttackPosition { get; private set; }
        public bool IsConfiguredForExecution => Enabled && Owner != null && Owner.IsAlive &&
            Data != null && IsConfigured;
        protected virtual bool IsConfigured => true;
        public event Action OnExecuted;

        internal void Attach(ActionBase action)
        {
            if (OwningAction != null && OwningAction != action)
                throw new InvalidOperationException("An attack can only belong to one action.");
            OwningAction = action;
        }

        internal void Detach()
        {
            Dispose();
            OwningAction = null;
        }

        internal virtual void Tick() { }
        internal virtual void Deactivate() { }
        protected virtual void Dispose() { }

        // Action timing and authorization precede this synchronous effect call.
        internal bool TryExecute(ActionBase action, Vector3 position, Vector3 worldAimPoint, float damageMultiplier,
            float flatDamage = 0f, float criticalMultiplierOverride = 0f, int bonusEnemyPenetration = 0)
        {
            if (action == null || action != OwningAction || !action.IsExecuting || !action.IsAvailable ||
                !IsConfiguredForExecution || Time.timeScale <= 0f ||
                !AttackDataBase.IsFinite(position) || !AttackDataBase.IsFinite(worldAimPoint)) return false;
            WorldAttackPosition = position;
            Vector3 origin = GetExecutionOrigin(position);
            LastAttackPosition = origin;
            Vector3 direction = worldAimPoint - origin;
            if (direction.sqrMagnitude < MinDirectionSqrMagnitude) direction = OwnerTransform.forward;
            AttackDataBase data = Data;
            AudioClip executionSfx = data.ExecutionSfx;
            var context = new DamageContext(Owner, data, damageMultiplier, flatDamage, criticalMultiplierOverride);
            if (!ExecuteAttack(action, origin, direction.normalized, context, bonusEnemyPenetration)) return false;
            if (context.SourceFaction == Faction.Player) SfxPlayer.Play2D(executionSfx);
            else SfxPlayer.Play3D(executionSfx, origin);
            OnExecuted?.Invoke();
            return true;
        }

        protected abstract bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration);

        internal Vector3 GetExecutionOrigin(Vector3 origin)
        {
            Transform ownerTransform = OwnerTransform;
            Vector3 local = ownerTransform.InverseTransformPoint(origin);
            Vector3 start = ownerTransform.TransformPoint(new Vector3(0f, local.y, 0f));
            Vector3 offset = origin - start;
            float distance = offset.magnitude;
            if (distance < MinOriginDistance || Data == null) return origin;
            RaycastHit[] hits = Physics.RaycastAll(start, offset / distance, distance, Data.HitMask, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(ownerTransform) || hit.collider.GetComponentInParent<ProjectileBase>() != null ||
                    hit.collider.GetComponentInParent<Combatant>() != null) continue;
                return hit.point - offset / distance * Mathf.Min(ObstacleClearance, hit.distance);
            }
            return origin;
        }
    }
}
