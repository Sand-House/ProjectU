using UnityEngine;

namespace ProjectU
{
    public sealed class StunStarsEffect : ParticleEffectBase
    {
        private const float MinOrbitRadius = 0.25f;
        private const float OrbitRadiusPerHeight = 0.24f;
        private const float MinHeadOffset = 0.30f;
        private const float HeadOffsetPerHeight = 0.32f;
        private const float FallbackHeadOffsetMultiplier = 1.1f;
        [SerializeField, Range(0f, 90f)] private float orbitTilt = 25f;
        private Transform head;

        protected override void OnPlay() => head = Activator.FindHead();

        protected override void UpdatePose(float progress)
        {
            Bounds bounds = Activator.BodyBounds;
            float radius = Mathf.Max(MinOrbitRadius, bounds.size.y * OrbitRadiusPerHeight);
            Vector3 position = head != null
                ? head.position + Vector3.up * Mathf.Max(MinHeadOffset, bounds.size.y * HeadOffsetPerHeight)
                : new Vector3(bounds.center.x, bounds.max.y + radius * FallbackHeadOffsetMultiplier, bounds.center.z);
            Place(position, radius);
            // Tilt the orbit toward the player so two stars don't overlap at eye level.
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 direction = position - view.transform.position;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction, view.transform.up) * Quaternion.Euler(orbitTilt, 0f, 0f);
        }
    }
}
