using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyStatData
    {
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField, Min(0f), Tooltip("Horizontal movement speed in meters per second.")]
        private float moveSpeed = 3.5f;
        [SerializeField, Min(0f)] private float acceleration = 16f;
        [SerializeField, Min(0f)] private float turnSpeed = 540f;
        [SerializeField, Min(0f)] private float stoppingDistance = 1.6f;
        [SerializeField, Min(0.02f)] private float repathInterval = 0.2f;
        [SerializeField, Min(0.1f)] private float sampleDistance = 2f;
        [SerializeField, Min(0f), Tooltip("Damage dealt by this unit's attacks, which have a base damage of 1.")]
        private float attackMultiplier = 1f;
        [SerializeField, Min(0.01f), Tooltip("Divides attack windup, recovery and cooldown. 1 uses the action's base timings.")]
        private float attackSpeed = 1f;

        public int MaxHealth => Mathf.Max(1, maxHealth);
        public float MoveSpeed => AttackDataBase.FiniteAtLeast(moveSpeed, 0f);
        public float Acceleration => acceleration;
        public float TurnSpeed => turnSpeed;
        public float StoppingDistance => stoppingDistance;
        public float RepathInterval => repathInterval;
        public float SampleDistance => sampleDistance;
        public float AttackMultiplier => AttackDataBase.FiniteAtLeast(attackMultiplier, 0f);
        public float AttackSpeed => AttackDataBase.FiniteAtLeast(attackSpeed, 0.01f);
    }
}
