using UnityEngine;

namespace ProjectU
{
    public sealed class ProjectileAttack : AttackBase
    {
        [SerializeField] private ProjectileAttackData data;
        [SerializeField] private ProjectilePool pool;

        public override AttackDataBase Data => data;
        public ProjectilePool Pool { get => pool; set => pool = value; }
        public ProjectileBase LastProjectile { get; private set; }
        protected override bool IsConfigured => data != null && data.ProjectilePrefab != null && pool != null && pool.isActiveAndEnabled;

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            if (right.sqrMagnitude < 0.0001f) right = transform.right;
            direction = Quaternion.AngleAxis(-data.LaunchAngle, right.normalized) * direction;
            var launch = new ProjectileLaunchData(context, data.PiercesEnemies, data.SizeMultiplier, data.ExplosionRadiusMultiplier);
            if (action is IProjectileLaunchModifier modifier)
                launch = modifier.ModifyProjectileLaunch(launch);
            LastProjectile = pool.Spawn(data.ProjectilePrefab, Owner.gameObject, origin, direction, launch);
            return LastProjectile != null;
        }
    }
}
