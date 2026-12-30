using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardDashContactAttack : AttackBase
    {
        [SerializeField] private MeleeAttackData data;
        [SerializeField] private CapsuleCollider contactCollider;
        private readonly HashSet<Combatant> hitTargets = new HashSet<Combatant>();
        private DamageContext damage;

        public override AttackDataBase Data => data;
        protected override bool IsConfigured => contactCollider != null && contactCollider.enabled;
        internal Bounds ContactBounds => EnemyMotor.GetAttackCapsuleBounds(contactCollider);

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            hitTargets.Clear();
            damage = context;
            return true;
        }

        internal void Sweep(Bounds start, Vector3 direction, float travel, Collider contact)
        {
            float radius = start.extents.x;
            Vector3 halfSegment = Vector3.up * Mathf.Max(0f, start.extents.y - radius);
            Vector3 bottom = start.center - halfSegment;
            Vector3 top = start.center + halfSegment;
            foreach (Collider collider in Physics.OverlapCapsule(bottom, top, radius, data.HitMask, QueryTriggerInteraction.Collide))
                TryHit(collider);
            // The motor stops just short of a solid collider, so its contact can be outside the damage sweep.
            if (contact != null && (data.HitMask.value & (1 << contact.gameObject.layer)) != 0) TryHit(contact);
            if (travel <= 0f) return;
            foreach (RaycastHit hit in Physics.CapsuleCastAll(bottom, top, radius, direction,
                travel, data.HitMask, QueryTriggerInteraction.Collide))
                TryHit(hit.collider);
        }

        private void TryHit(Collider collider)
        {
            if (Hitbox.TryResolve(collider, out Combatant target, out bool critical) &&
                damage.CanHit(target) && hitTargets.Add(target))
                DamageResolver.Apply(damage, target, critical);
        }
    }
}
