using UnityEngine;

namespace ProjectU
{
    public sealed class ProjectileBullet : ProjectileBase
    {
        protected override bool PassesThroughUnitCollision => true;

        protected override void OnImpact(Collision collision)
        {
            TryDamage(collision.collider);
            SfxPlayer.Play3D(AttackInfo.ImpactSfx, collision.contactCount > 0 ? collision.GetContact(0).point : transform.position);
            Despawn();
        }

        protected override void OnSweptImpact(Collider collider)
        {
            bool isCharacter = Hitbox.TryResolve(collider, out _, out _);
            bool firstDamage = TryDamage(collider);
            bool stops = !isCharacter || !AttackInfo.PiercesEnemies;
            if (stops || firstDamage) SfxPlayer.Play3D(AttackInfo.ImpactSfx, collider.ClosestPoint(transform.position));
            if (stops) Despawn();
        }
    }
}
