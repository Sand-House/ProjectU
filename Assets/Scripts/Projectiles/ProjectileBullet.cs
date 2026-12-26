using UnityEngine;

namespace ProjectU
{
    public sealed class ProjectileBullet : ProjectileBase
    {
        [SerializeField] private ParticleSystem flightParticles;

        protected override bool PassesThroughUnitCollision => true;

        protected override void OnLaunched()
        {
            if (flightParticles == null) return;
            flightParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            flightParticles.Play(true);
        }

        protected override void OnDisable()
        {
            if (flightParticles != null)
                flightParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            base.OnDisable();
        }

        protected override void OnContact(Collider collider, Vector3 point, Vector3 normal)
        {
            bool isCharacter = Hitbox.TryResolve(collider, out _, out _);
            bool firstDamage = TryDamage(collider);
            bool stops = !isCharacter || !AttackInfo.PiercesEnemies;
            if (stops || firstDamage)
            {
                SfxPlayer.Play3D(AttackInfo.ImpactSfx, point);
                ReportImpact(point, normal);
            }
            if (stops) Despawn();
        }
    }
}
