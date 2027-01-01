using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(Rigidbody))]
    public abstract class ProjectileBase : MonoBehaviour
    {
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float MinSweepDistance = 0.0001f;

        [SerializeField] private bool useGravity;
        [SerializeField] private ParticleSystem impactEffect;
        [SerializeField] private CapsuleCollider capsuleHitCollider;

        // The projectile, contact point and outward normal are valid before the pool reclaims the shot.
        public event Action<ProjectileBase, Vector3, Vector3> OnImpacted;
        internal ParticleSystem ImpactEffect => impactEffect;
        public GameObject Owner { get; private set; }
        public bool IsActive { get; private set; }
        public float Speed => AttackInfo.Speed;
        public float MaxLifeTime => AttackInfo.Lifetime;
        public float EffectiveLifeTime => IsActive
            ? Mathf.Clamp(MaxLifeTime * AttackInfo.LifetimeMultiplier, ProjectileAttackData.MinLifetime, float.MaxValue) : 0f;
        public bool UseGravity => useGravity;
        public ProjectileLaunchData AttackInfo { get; private set; }
        public bool HasAttackData => AttackInfo.IsValid;
        protected Rigidbody Body { get; private set; }
        protected Collider HitCollider { get; private set; }
        private SphereCollider sphereHitCollider;
        private ProjectilePool pool;
        private float elapsed;
        private bool expired;
        private bool cachedScale;
        private Vector3 baseScale;
        private readonly List<Collider> ignoredColliders = new List<Collider>();
        private readonly HashSet<Combatant> damagedTargets = new HashSet<Combatant>();

        protected virtual void Awake() => CacheComponents();

        private void CacheComponents()
        {
            if (Body == null) Body = GetComponent<Rigidbody>();
            if (HitCollider == null)
            {
                if (capsuleHitCollider != null) HitCollider = capsuleHitCollider;
                else
                {
                    if (!TryGetComponent(out sphereHitCollider)) sphereHitCollider = gameObject.AddComponent<SphereCollider>();
                    HitCollider = sphereHitCollider;
                }
            }
            if (!cachedScale)
            {
                baseScale = transform.localScale;
                cachedScale = true;
            }
        }

        internal void AttachPool(ProjectilePool value)
        {
            CacheComponents();
            pool = value;
        }

        public void Launch(GameObject owner, Vector3 position, Vector3 direction, in ProjectileLaunchData attackInfo)
        {
            if (!attackInfo.HasFlightData) throw new ArgumentException("Projectile launch requires speed and lifetime.", nameof(attackInfo));
            CacheComponents();
            RestoreCollisions();
            damagedTargets.Clear();
            AttackInfo = attackInfo;
            transform.localScale = baseScale * (HasAttackData ? attackInfo.SizeMultiplier : 1f);
            Owner = owner;
            elapsed = 0f;
            expired = false;
            direction = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector3.forward;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            Body.position = position;
            Body.rotation = transform.rotation;
            Body.isKinematic = false;
            Body.useGravity = useGravity;
            HitCollider.enabled = true;
            IsActive = true;
            gameObject.SetActive(true);
            Body.linearVelocity = direction * Speed;
            Body.angularVelocity = Vector3.zero;
            if (owner != null)
                foreach (Collider target in owner.GetComponentsInChildren<Collider>())
                {
                    if (target == HitCollider) continue;
                    Physics.IgnoreCollision(HitCollider, target, true);
                    ignoredColliders.Add(target);
                }
            OnLaunched();
        }

        protected virtual void OnLaunched() { }

        // Sweep before physics advances. This also finds trigger hitboxes and lets piercing
        // shots ignore character collision pairs before the Rigidbody would be stopped.
        protected virtual void FixedUpdate()
        {
            if (!HasAttackData || !IsActive || expired || Time.timeScale <= 0f) return;
            Vector3 velocity = Body.linearVelocity;
            float distance = velocity.magnitude * Time.fixedDeltaTime;
            GetSweepShape(out Vector3 center, out float radius, out Vector3 halfSegment);
            int hitMask = AttackInfo.Damage.HitMask;
            bool useCapsule = capsuleHitCollider != null;
            Collider[] overlaps = useCapsule
                ? Physics.OverlapCapsule(center - halfSegment, center + halfSegment, radius, hitMask, QueryTriggerInteraction.Collide)
                : Physics.OverlapSphere(center, radius, hitMask, QueryTriggerInteraction.Collide);
            foreach (Collider overlap in overlaps)
                if (ProcessSweptContact(overlap)) return;
            if (distance <= MinSweepDistance) return;
            Vector3 direction = velocity.normalized;
            RaycastHit[] hits = useCapsule
                ? Physics.CapsuleCastAll(center - halfSegment, center + halfSegment, radius, direction, distance,
                    hitMask, QueryTriggerInteraction.Collide)
                : Physics.SphereCastAll(center, radius, direction, distance, hitMask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
                if (ProcessSweptContact(hit.collider, hit)) break;
        }

        private void GetSweepShape(out Vector3 center, out float radius, out Vector3 halfSegment)
        {
            Vector3 scale = transform.lossyScale;
            Vector3 absoluteScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            if (capsuleHitCollider == null)
            {
                center = transform.TransformPoint(sphereHitCollider.center);
                radius = sphereHitCollider.radius * Mathf.Max(absoluteScale.x, absoluteScale.y, absoluteScale.z);
                halfSegment = Vector3.zero;
                return;
            }

            // Read the current physics pose even when the rendered Rigidbody is interpolating.
            center = Body.position + Body.rotation * Vector3.Scale(capsuleHitCollider.center, scale);
            int axis = capsuleHitCollider.direction;
            radius = capsuleHitCollider.radius * Mathf.Max(absoluteScale[(axis + 1) % 3], absoluteScale[(axis + 2) % 3]);
            float halfLength = Mathf.Max(0f, capsuleHitCollider.height * absoluteScale[axis] * 0.5f - radius);
            Vector3 localSegment = Vector3.zero;
            localSegment[axis] = halfLength;
            halfSegment = Body.rotation * localSegment;
        }

        // True stops this sweep at the first blocking object.
        private bool ProcessSweptContact(Collider collider, RaycastHit hit = default)
        {
            if (collider == null || collider == HitCollider || BelongsToOwner(collider) ||
                collider.GetComponentInParent<ProjectileBase>() != null) return false;
            if (Hitbox.TryResolve(collider, out Combatant target, out _))
            {
                bool allowed = AttackInfo.Damage.CanHit(target);
                if (!allowed || AttackInfo.PiercesEnemies)
                {
                    foreach (Collider bodyCollider in target.GetComponentsInChildren<Collider>())
                        IgnoreCollider(bodyCollider);
                    if (!allowed) return false;
                }
            }
            else if (collider.isTrigger || IgnoreUnitCollision(collider)) return false;

            // Sphere casts starting inside a collider may report the world origin as their hit point.
            Vector3 point = hit.point;
            Vector3 normal = hit.normal;
            if (hit.distance <= 0f)
            {
                point = collider is MeshCollider mesh && !mesh.convex ? Body.position : collider.ClosestPoint(Body.position);
                normal = Body.position - point;
            }
            bool blocks = target == null || !AttackInfo.PiercesEnemies;
            OnContact(collider, point, normal);
            return blocks || !IsActive;
        }

        protected virtual void OnContact(Collider collider, Vector3 point, Vector3 normal) { }

        protected void ReportImpact(Vector3 point, Vector3 normal)
        {
            if (!IsActive) return;
            Vector3 outward = normal.sqrMagnitude > MinDirectionSqrMagnitude ? normal.normalized : -transform.forward;
            OnImpacted?.Invoke(this, point, outward);
        }

        protected virtual bool PassesThroughUnitCollision => false;

        private bool IgnoreUnitCollision(Collider collider)
        {
            Combatant target = collider.GetComponentInParent<Combatant>();
            if (target == null || (!PassesThroughUnitCollision && AttackInfo.Damage.CanHit(target))) return false;
            IgnoreCollider(collider);
            return true;
        }

        protected bool TryDamage(Collider collider)
        {
            if (!HasAttackData || !Hitbox.TryResolve(collider, out Combatant target, out bool critical) ||
                !AttackInfo.Damage.CanHit(target) || !damagedTargets.Add(target)) return false;
            DamageResolver.Apply(AttackInfo.Damage, target, critical);
            return true;
        }

        private void IgnoreCollider(Collider collider)
        {
            if (collider == null || collider == HitCollider || ignoredColliders.Contains(collider)) return;
            Physics.IgnoreCollision(HitCollider, collider, true);
            ignoredColliders.Add(collider);
        }

        protected virtual void Update()
        {
            if (!IsActive || expired) return;
            elapsed += Time.deltaTime;
            if (elapsed >= EffectiveLifeTime) EndFlight();
        }

        protected void EndFlight()
        {
            if (!IsActive || expired) return;
            expired = true;
            OnLifeTimeExpired();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsActive || expired || BelongsToOwner(collision.collider)) return;
            if (HasAttackData)
            {
                Collider collider = collision.collider;
                if ((AttackInfo.Damage.HitMask & (1 << collider.gameObject.layer)) == 0) return;
                if (Hitbox.TryResolve(collider, out Combatant target, out _))
                {
                    if (!AttackInfo.Damage.CanHit(target)) { IgnoreCollider(collider); return; }
                    if (AttackInfo.PiercesEnemies)
                    {
                        IgnoreCollider(collider);
                        ProcessContact(collision);
                        return;
                    }
                }
                else if (IgnoreUnitCollision(collider)) return;
            }
            OnImpact(collision);
        }

        protected bool BelongsToOwner(Collider target) => Owner != null &&
            (target.gameObject == Owner || target.transform.IsChildOf(Owner.transform));

        // Bouncing projectiles need the physical collision before deciding if they landed.
        protected virtual void OnImpact(Collision collision) => ProcessContact(collision);

        private void ProcessContact(Collision collision)
        {
            if (collision.contactCount == 0)
            {
                OnContact(collision.collider, Body.position, -transform.forward);
                return;
            }
            ContactPoint contact = collision.GetContact(0);
            OnContact(collision.collider, contact.point, contact.normal);
        }

        protected virtual void OnLifeTimeExpired() => Despawn();

        public void Despawn()
        {
            if (!IsActive) return;
            IsActive = false;
            if (pool != null) pool.Return(this);
            else gameObject.SetActive(false);
        }

        protected virtual void OnDisable()
        {
            StopAllCoroutines();
            RestoreCollisions();
            if (Body != null && !Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Owner = null;
            IsActive = false;
            AttackInfo = default;
            damagedTargets.Clear();
            if (cachedScale) transform.localScale = baseScale;
        }

        private void RestoreCollisions()
        {
            foreach (Collider target in ignoredColliders)
                if (target != null && HitCollider != null)
                    Physics.IgnoreCollision(HitCollider, target, false);
            ignoredColliders.Clear();
        }
    }
}
