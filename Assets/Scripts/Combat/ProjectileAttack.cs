using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class ProjectileAttack : AttackBase
    {
        [SerializeField] private ProjectileAttackData data;
        [SerializeField] private ProjectilePool pool;

        public override AttackDataBase Data => data;
        internal void SetData(ProjectileAttackData value) => data = value;
        public ProjectilePool Pool { get => pool; set => pool = value; }
        public ProjectileBase LastProjectile { get; private set; }
        protected override bool IsConfigured => data != null && data.ProjectilePrefab != null && pool != null && pool.isActiveAndEnabled;

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            direction = GetLaunchDirection(direction);
            var launch = new ProjectileLaunchData(context, data.PiercesEnemies, data.Speed, data.Lifetime,
                data.SizeMultiplier, data.ExplosionRadiusMultiplier, impactSfx: data.ImpactSfx);
            if (action is IProjectileLaunchModifier modifier)
                launch = modifier.ModifyProjectileLaunch(launch);
            LastProjectile = pool.Spawn(data.ProjectilePrefab, Owner.gameObject, origin, direction, launch);
            return LastProjectile != null;
        }

        internal Vector3 GetLaunchDirection(Vector3 direction)
        {
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            if (right.sqrMagnitude < MinDirectionSqrMagnitude)
                right = OwnerTransform != null ? OwnerTransform.right : Vector3.right;
            return Quaternion.AngleAxis(-data.LaunchAngle, right.normalized) * direction;
        }
    }
}
