using System.Collections;
using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(SphereCollider))]
    public sealed class ProjectileGrenade : ProjectileBase
    {
        [SerializeField, Min(0.1f)] private float explosionRadius = 4f;
        [SerializeField] private Transform explosionVisual;
        [SerializeField] private Renderer bodyVisual;
        [SerializeField] private AudioClip bounceSfx;
        [SerializeField, Min(0f)] private float minimumBounceSpeed = 1f;
        [SerializeField, Min(0f)] private float bounceSoundInterval = 0.08f;
        private ParticleSystem explosionParticles;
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
                if (collision.contactCount > 0)
                {
                    ContactPoint contact = collision.GetContact(0);
                    ReportImpact(contact.point, contact.normal);
                }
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
            if (explosionVisual == null || !explosionVisual.TryGetComponent(out explosionParticles)) Despawn();
            else StartCoroutine(ShowExplosion());
        }

        private IEnumerator ShowExplosion()
        {
            // One local unit represents the blast radius, independent of the grenade's size and spin.
            explosionVisual.localScale = Vector3.one * (ExplosionRadius / transform.lossyScale.x);
            explosionVisual.rotation = Quaternion.identity;
            explosionVisual.gameObject.SetActive(true);
            explosionParticles.Play(true);
            yield return new WaitForSeconds(explosionParticles.main.duration);
            Despawn();
        }

        protected override void OnDisable()
        {
            if (explosionParticles != null && explosionParticles.gameObject.activeSelf)
            {
                explosionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                explosionVisual.gameObject.SetActive(false);
            }
            base.OnDisable();
        }
    }
}
