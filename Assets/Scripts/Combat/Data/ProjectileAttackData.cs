using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Combat/Projectile Attack")]
    public sealed class ProjectileAttackData : AttackDataBase
    {
        internal const float MinScaleMultiplier = 0.01f;
        internal const float MinSpeed = 0.01f;
        internal const float MinLifetime = 0.01f;
        private const float MaxLaunchAngle = 45f;

        [SerializeField] private ProjectileBase projectilePrefab;
        [SerializeField, Min(MinSpeed), Tooltip("Launch speed in meters per second.")] private float speed = 40f;
        [SerializeField, Min(MinLifetime), Tooltip("Base lifetime in game seconds.")] private float lifetime = 5f;
        [SerializeField] private bool piercesEnemies;
        [SerializeField, Min(MinScaleMultiplier)] private float sizeMultiplier = 1f;
        [SerializeField, Min(MinScaleMultiplier)] private float explosionRadiusMultiplier = 1f;
        [SerializeField, Range(0f, MaxLaunchAngle), Tooltip("Upward angle in degrees relative to the aim direction. Zero follows the aim direction.")]
        private float launchAngle;
        [SerializeField, Tooltip("3D sound at projectile impact or grenade detonation.")]
        private AudioClip impactSfx;

        public ProjectileBase ProjectilePrefab => projectilePrefab;
        public float Speed => FiniteAtLeast(speed, MinSpeed);
        public float Lifetime => FiniteAtLeast(lifetime, MinLifetime);
        public bool PiercesEnemies => piercesEnemies;
        public float SizeMultiplier => FiniteAtLeast(sizeMultiplier, MinScaleMultiplier);
        public float ExplosionRadiusMultiplier => FiniteAtLeast(explosionRadiusMultiplier, MinScaleMultiplier);
        public float LaunchAngle => Mathf.Min(MaxLaunchAngle, FiniteAtLeast(launchAngle, 0f));
        public AudioClip ImpactSfx => impactSfx;

        protected override void OnValidate()
        {
            base.OnValidate();
            speed = Speed;
            lifetime = Lifetime;
            sizeMultiplier = SizeMultiplier;
            explosionRadiusMultiplier = ExplosionRadiusMultiplier;
            launchAngle = LaunchAngle;
        }
    }
}
