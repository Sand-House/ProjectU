using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Enemy/Unit Data")]
    public sealed class EnemyUnitData : ScriptableObject
    {
        private const float MinAttackSpeedMultiplier = 0.01f;

        [Serializable]
        public sealed class AttackSettings : IActionSettings
        {
            [SerializeField, Tooltip("Use the combo action's own melee attacks. Leave Data empty for a combo.")]
            private bool useComboAttacks;
            [SerializeField, Tooltip("Use the next pattern action and its own attack assets. Leave Data empty.")]
            private bool usePatternAttacks;
            [SerializeField, Tooltip("Base attack asset for a single strike.")]
            private AttackDataBase data;
            [SerializeField, Min(0f)] private float windupTime = 0.5f;
            [SerializeField, Min(0f)] private float recoveryTime = 0.8f;
            [SerializeField, Min(0f)] private float cooldown = 1.2f;
            [SerializeField] private bool requiresGrounded = true;
            [SerializeField] private bool canMove;

            public bool UseComboAttacks => useComboAttacks;
            public bool UsePatternAttacks => usePatternAttacks;
            public AttackDataBase Data => data;
            public float WindupTime => windupTime;
            public float RecoveryTime => recoveryTime;
            public float Cooldown => cooldown;
            public bool RequiresGrounded => requiresGrounded;
            public bool CanMove => canMove;
        }

        [Header("Stats")]
        [SerializeField, Tooltip("Boss units are immune to crowd control.")]
        private bool isBoss;
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField, Min(0f), Tooltip("Horizontal movement speed in meters per second.")]
        private float moveSpeed = 3.5f;
        [SerializeField, Min(0f), Tooltip("Multiplies the base damage of every attack. 1 keeps the attack asset's damage.")]
        private float attackMultiplier = 1f;
        [SerializeField, Min(MinAttackSpeedMultiplier), Tooltip("Divides attack windup, recovery and cooldown. 1 uses the action's base timings.")]
        private float attackSpeed = 1f;
        [Header("Spawn")]
        [SerializeField, Min(0f)] private float landDuration = 0.6f;
        [SerializeField] private bool playSpawnPlasma = true;
        [Header("Sight")]
        [SerializeField, Min(0f)] private float viewDistance = 12f;
        [SerializeField, Range(0f, 360f)] private float viewAngle = 120f;
        [SerializeField] private Vector3 eyeOffset = Vector3.up * 1.5f;
        [SerializeField, Min(0.02f)] private float scanInterval = 0.15f;
        [SerializeField] private LayerMask obstructionMask = ~0;
        [Header("Combat")]
        [SerializeField, Tooltip("First available attack wins. Each entry uses the next action of its kind in EnemyActionContainer.")]
        private AttackSettings[] attacks = { new AttackSettings() };
        [SerializeField, Min(0.1f)] private float projectileRange = 10f;
        [SerializeField, Range(0f, 180f)] private float facingTolerance = 30f;

        public bool IsBoss => isBoss;
        public int MaxHealth => Mathf.Max(1, maxHealth);
        public float MoveSpeed => AttackDataBase.FiniteAtLeast(moveSpeed, 0f);
        public float AttackMultiplier => AttackDataBase.FiniteAtLeast(attackMultiplier, 0f);
        public float AttackSpeed => AttackDataBase.FiniteAtLeast(attackSpeed, MinAttackSpeedMultiplier);
        public float LandDuration => AttackDataBase.FiniteAtLeast(landDuration, 0f);
        public bool PlaySpawnPlasma => playSpawnPlasma;
        public float ViewDistance => viewDistance;
        public float ViewAngle => viewAngle;
        public Vector3 EyeOffset => eyeOffset;
        public float ScanInterval => scanInterval;
        public LayerMask ObstructionMask => obstructionMask;
        public IReadOnlyList<AttackSettings> Attacks => attacks;
        public float ProjectileRange => projectileRange;
        public float FacingTolerance => facingTolerance;

        internal bool TryValidate(out bool requiresPool)
        {
            requiresPool = false;
            if (attacks == null || attacks.Length == 0) return false;
            foreach (AttackSettings settings in attacks)
            {
                if (settings == null) return false;
                AttackDataBase data = settings.Data;
                if (settings.UseComboAttacks || settings.UsePatternAttacks)
                {
                    if (data != null || (settings.UseComboAttacks && settings.UsePatternAttacks)) return false;
                    continue;
                }
                if (data == null) return false;
                if (data is MeleeAttackData) continue;
                if (!(data is ProjectileAttackData ranged) || ranged.ProjectilePrefab == null) return false;
                requiresPool = true;
            }
            return true;
        }
    }
}
