using UnityEngine;

namespace ProjectU
{
    // Only solid world geometry occludes sight and melee. Units and projectiles do not become walls.
    public static class WorldObstruction
    {
        private const float StartOverlapRadius = 0.01f;
        private const float MinRayDistanceSqr = 0.000001f;

        public static bool IsBlocked(Vector3 start, Vector3 end, int mask)
        {
            foreach (Collider collider in Physics.OverlapSphere(start, StartOverlapRadius, mask, QueryTriggerInteraction.Ignore))
                if (IsWorld(collider)) return true;
            Vector3 delta = end - start;
            if (delta.sqrMagnitude < MinRayDistanceSqr) return false;
            foreach (RaycastHit hit in Physics.RaycastAll(start, delta.normalized, delta.magnitude, mask, QueryTriggerInteraction.Ignore))
                if (IsWorld(hit.collider)) return true;
            return false;
        }

        internal static float DistanceToWorld(Vector3 origin, Vector3 direction, float distance, int mask)
        {
            float nearest = distance;
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, distance, mask, QueryTriggerInteraction.Ignore))
                if (hit.distance < nearest && IsWorld(hit.collider)) nearest = hit.distance;
            return nearest;
        }

        private static bool IsWorld(Collider collider)
            => collider != null && collider.GetComponentInParent<Combatant>() == null && !Hitbox.TryResolve(collider, out _, out _) &&
                collider.GetComponentInParent<ProjectileBase>() == null;
    }
}
