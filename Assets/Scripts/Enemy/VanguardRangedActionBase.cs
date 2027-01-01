using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class VanguardRangedActionBase : EnemyPatternActionBase
    {
        protected static Vector3 PlanarAim(Vector3 origin, Vector3 point, Vector3 fallback)
        {
            Vector3 direction = Vector3.ProjectOnPlane(point - origin, Vector3.up);
            return direction.sqrMagnitude > AttackBase.MinDirectionSqrMagnitude ? direction.normalized : fallback;
        }
    }
}
