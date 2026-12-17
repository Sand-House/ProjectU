using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Enemy/Unit Data")]
    public sealed class EnemyUnitData : ScriptableObject
    {
        internal const float BaseAttackDamage = 1f;

        [Serializable]
        public sealed class AttackSettings
        {
            [SerializeField, Tooltip("Set the attack asset's damage to 1. Configure damage under the unit's Stats.")]
            private AttackDataBase data;
            [SerializeField, Min(0f)] private float windupTime = 0.5f;
            [SerializeField, Min(0f)] private float recoveryTime = 0.8f;
            [SerializeField, Min(0f)] private float cooldown = 1.2f;
            [SerializeField] private bool requiresGrounded = true;
            [SerializeField] private bool canMove;

            public AttackDataBase Data => data;
            public float WindupTime => windupTime;
            public float RecoveryTime => recoveryTime;
            public float Cooldown => cooldown;
            public bool RequiresGrounded => requiresGrounded;
            public bool CanMove => canMove;
        }

        [Header("Stats")]
        [SerializeField] private EnemyStatData stats = new EnemyStatData();
        [Header("Sight")]
        [SerializeField, Min(0f)] private float viewDistance = 12f;
        [SerializeField, Range(0f, 360f)] private float viewAngle = 120f;
        [SerializeField] private Vector3 eyeOffset = Vector3.up * 1.5f;
        [SerializeField, Min(0.02f)] private float scanInterval = 0.15f;
        [SerializeField] private LayerMask obstructionMask = ~0;
        [Header("Combat")]
        [SerializeField, Tooltip("First available attack wins. Assign at most one melee and one projectile attack.")]
        private AttackSettings[] attacks = { new AttackSettings() };
        [SerializeField, Min(0.1f)] private float projectileRange = 10f;
        [SerializeField, Range(0f, 180f)] private float facingTolerance = 30f;

        public EnemyStatData Stats => stats;
        public float ViewDistance => viewDistance;
        public float ViewAngle => viewAngle;
        public Vector3 EyeOffset => eyeOffset;
        public float ScanInterval => scanInterval;
        public LayerMask ObstructionMask => obstructionMask;
        public IReadOnlyList<AttackSettings> Attacks => attacks;
        public float ProjectileRange => projectileRange;
        public float FacingTolerance => facingTolerance;

        internal AttackSettings FindAttack<T>() where T : AttackDataBase
        {
            if (attacks == null) return null;
            foreach (AttackSettings settings in attacks)
                if (settings?.Data is T) return settings;
            return null;
        }

        internal bool TryValidate(out ProjectileBase projectile)
        {
            projectile = null;
            if (stats == null || attacks == null || attacks.Length == 0) return false;
            bool hasMelee = false;
            foreach (AttackSettings settings in attacks)
            {
                AttackDataBase data = settings?.Data;
                if (data == null || data.Damage != BaseAttackDamage) return false;
                if (data is MeleeAttackData && !hasMelee)
                    hasMelee = true;
                else if (data is ProjectileAttackData ranged && projectile == null && ranged.ProjectilePrefab != null)
                    projectile = ranged.ProjectilePrefab;
                else
                    return false;
            }
            return true;
        }
    }
}
