using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class VanguardRangedActionBase : EnemyPatternActionBase
    {
        [SerializeField, Min(0f), Tooltip("Fixed projectile height above the boss's grounded root.")]
        private float projectileHeight = 1.2f;

        protected Vector3 ProjectileOrigin(AttackBase executor)
        {
            Vector3 origin = executor.Origin.position;
            origin.y = OwnerTransform.position.y + projectileHeight;
            return origin;
        }

        protected static Vector3 PlanarAim(Vector3 origin, Vector3 point, Vector3 fallback)
        {
            Vector3 direction = Vector3.ProjectOnPlane(point - origin, Vector3.up);
            return direction.sqrMagnitude > AttackBase.MinDirectionSqrMagnitude ? direction.normalized : fallback;
        }
    }
}
