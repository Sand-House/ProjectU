using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Combat/Projectile Attack")]
    public sealed class ProjectileAttackData : AttackDataBase
    {
        [SerializeField] private ProjectileBase projectilePrefab;
        [SerializeField, Min(0f), Tooltip("Zero uses the projectile prefab speed.")] private float speed;
        [SerializeField, Min(0f), Tooltip("Zero uses the projectile prefab lifetime.")] private float lifetime;
        [SerializeField] private bool piercesEnemies;
        [SerializeField, Min(0.01f)] private float sizeMultiplier = 1f;
        [SerializeField, Min(0.01f)] private float explosionRadiusMultiplier = 1f;
        [SerializeField, Range(0f, 45f), Tooltip("Upward angle in degrees relative to the aim direction. Zero follows the aim direction.")]
        private float launchAngle;
        [SerializeField, Tooltip("3D sound at projectile impact or grenade detonation.")]
        private AudioClip impactSfx;

        public ProjectileBase ProjectilePrefab => projectilePrefab;
        public float Speed => FiniteAtLeast(speed, 0f);
        public float Lifetime => FiniteAtLeast(lifetime, 0f);
        public bool PiercesEnemies => piercesEnemies;
        public float SizeMultiplier => FiniteAtLeast(sizeMultiplier, 0.01f);
        public float ExplosionRadiusMultiplier => FiniteAtLeast(explosionRadiusMultiplier, 0.01f);
        public float LaunchAngle => Mathf.Min(45f, FiniteAtLeast(launchAngle, 0f));
        public AudioClip ImpactSfx => impactSfx;

        protected override void OnValidate()
        {
            base.OnValidate();
            sizeMultiplier = SizeMultiplier;
            explosionRadiusMultiplier = ExplosionRadiusMultiplier;
            launchAngle = LaunchAngle;
        }
    }
}
