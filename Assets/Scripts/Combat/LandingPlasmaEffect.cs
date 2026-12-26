using UnityEngine;

namespace ProjectU
{
    public sealed class LandingPlasmaEffect : ParticleEffectBase
    {
        private const float GroundOffset = 0.04f;
        private const float MinBodyRadius = 0.25f;
        private const float BodyRadiusMultiplier = 2.7f;
        private Vector3 landingPosition;
        private float landingRadius;

        protected override void OnPlay()
        {
            Bounds bounds = Activator.BodyBounds;
            landingPosition = new Vector3(bounds.center.x, bounds.min.y + GroundOffset, bounds.center.z);
            landingRadius = Mathf.Max(MinBodyRadius, Mathf.Max(bounds.extents.x, bounds.extents.z)) * BodyRadiusMultiplier;
        }

        protected override void UpdatePose(float progress)
        {
            // Keep the portal at the point of impact as the unit moves away.
            Place(landingPosition, landingRadius);
        }
    }
}
