using System.Collections;
using UnityEngine;

namespace ProjectU
{
    public sealed class ProjectileGrenade : ProjectileBase
    {
        private const float ExplosionVisualDuration = 0.2f;
        private const float InitialExplosionScale = 0.1f;

        [SerializeField, Min(0.1f)] private float explosionRadius = 4f;
        [SerializeField] private Transform explosionVisual;
        [SerializeField] private Renderer bodyVisual;
        [SerializeField] private AudioClip bounceSfx;
        [SerializeField, Min(0f)] private float minimumBounceSpeed = 1f;
        [SerializeField, Min(0f)] private float bounceSoundInterval = 0.08f;
        private double nextBounceSoundAt;
        public float ExplosionRadius => explosionRadius * (HasAttackData ? AttackInfo.ExplosionRadiusMultiplier : 1f);

        protected override void OnLaunched()
        {
            if (explosionVisual != null) explosionVisual.gameObject.SetActive(false);
            if (bodyVisual != null) bodyVisual.enabled = true;
            Body.angularVelocity = transform.right * 8f;
            nextBounceSoundAt = Time.timeAsDouble;
        }

        protected override void OnImpact(Collision collision)
        {
            if (HasAttackData && AttackInfo.Damage.CanHit(collision.collider.GetComponentInParent<Combatant>()))
            {
                EndFlight();
                return;
            }
            if (bounceSfx == null || Time.timeAsDouble < nextBounceSoundAt ||
                collision.relativeVelocity.magnitude < minimumBounceSpeed) return;
            nextBounceSoundAt = Time.timeAsDouble + bounceSoundInterval;
            SfxPlayer.Play3D(bounceSfx, collision.contactCount > 0 ? collision.GetContact(0).point : transform.position);
        }

        protected override void OnLifeTimeExpired()
        {
            Vector3 position = Body.position;
            if (!Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            transform.position = position;
            HitCollider.enabled = false;
            if (bodyVisual != null) bodyVisual.enabled = false;
            SfxPlayer.Play3D(AttackInfo.ImpactSfx, position);
            if (HasAttackData)
                DamageResolver.ApplyArea(AttackInfo.Damage, Physics.OverlapSphere(position, ExplosionRadius,
                    AttackInfo.Damage.HitMask, QueryTriggerInteraction.Collide));
            if (!IsActive) return;
            if (explosionVisual == null) Despawn();
            else StartCoroutine(ShowExplosion());
        }

        private IEnumerator ShowExplosion()
        {
            explosionVisual.gameObject.SetActive(true);
            float time = 0f;
            while (time < ExplosionVisualDuration)
            {
                // Account for the prefab root scale: the displayed radius is world-space.
                float diameter = ExplosionRadius * 2f * Mathf.Lerp(InitialExplosionScale, 1f, time / ExplosionVisualDuration);
                explosionVisual.localScale = Vector3.one * diameter / transform.lossyScale.x;
                time += Time.deltaTime;
                yield return null;
            }
            explosionVisual.gameObject.SetActive(false);
            Despawn();
        }
    }
}
