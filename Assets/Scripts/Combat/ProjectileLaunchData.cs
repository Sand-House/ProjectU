using UnityEngine;

namespace ProjectU
{
    internal interface IProjectileLaunchModifier
    {
        ProjectileLaunchData ModifyProjectileLaunch(in ProjectileLaunchData launch);
    }

    public readonly struct ProjectileLaunchData
    {
        public DamageContext Damage { get; }
        public bool PiercesEnemies { get; }
        public float SizeMultiplier { get; }
        public float ExplosionRadiusMultiplier { get; }
        public float Lifetime { get; }
        public float LifetimeMultiplier { get; }
        public float Speed { get; }
        public AudioClip ImpactSfx { get; }
        public bool IsValid => Damage.IsValid;
        internal bool HasFlightData => Speed >= ProjectileAttackData.MinSpeed && Lifetime >= ProjectileAttackData.MinLifetime;

        public ProjectileLaunchData(in DamageContext damage, bool piercesEnemies, float speed, float lifetime,
            float sizeMultiplier = 1f, float explosionRadiusMultiplier = 1f, float lifetimeMultiplier = 1f, AudioClip impactSfx = null)
        {
            Damage = damage;
            PiercesEnemies = piercesEnemies;
            SizeMultiplier = AttackDataBase.FiniteAtLeast(sizeMultiplier, ProjectileAttackData.MinScaleMultiplier);
            ExplosionRadiusMultiplier = AttackDataBase.FiniteAtLeast(explosionRadiusMultiplier, ProjectileAttackData.MinScaleMultiplier);
            Speed = AttackDataBase.FiniteAtLeast(speed, ProjectileAttackData.MinSpeed);
            Lifetime = AttackDataBase.FiniteAtLeast(lifetime, ProjectileAttackData.MinLifetime);
            ImpactSfx = impactSfx;
            LifetimeMultiplier = float.IsFinite(lifetimeMultiplier) && lifetimeMultiplier > 0f ? lifetimeMultiplier : 1f;
        }
    }
}
