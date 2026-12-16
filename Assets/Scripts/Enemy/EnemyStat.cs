using UnityEngine;
using UnityEngine.AI;

namespace ProjectU
{
    // Initialize shared combat stats and health before the enemy AI wakes up.
    [DefaultExecutionOrder(-150), DisallowMultipleComponent]
    [RequireComponent(typeof(Mortal), typeof(NavMeshAgent))]
    public sealed class EnemyStat : MonoBehaviour
    {
        [SerializeField] private EnemyUnitData unitData;
        [SerializeField, HideInInspector] private EnemyStatData data; // Legacy stat-only prefabs.

        public EnemyUnitData UnitData => unitData;
        public EnemyStatData Data => unitData != null ? unitData.Stats : data;
        public bool IsInitialized { get; private set; }
        public int MaxHealth { get; private set; }
        public float MoveSpeed { get; private set; }
        public float AttackMultiplier { get; private set; }
        public float AttackSpeed { get; private set; }

        private void Awake()
        {
            EnemyStatData stats = Data;
            if (stats == null)
            {
                Debug.LogError("Enemy requires valid stats.", this);
                return;
            }

            MaxHealth = stats.MaxHealth;
            MoveSpeed = stats.MoveSpeed;
            AttackMultiplier = stats.AttackMultiplier;
            AttackSpeed = stats.AttackSpeed;
            if (!GetComponent<Mortal>().TryInitializeHealth(MaxHealth))
            {
                Debug.LogError("EnemyStat must initialize before the first damage or death.", this);
                return;
            }

            // Legacy stat-only prefabs can drive the agent without an EnemyMotor.
            if (unitData == null && !TryGetComponent<EnemyMotor>(out _))
                GetComponent<NavMeshAgent>().speed = MoveSpeed;
            IsInitialized = true;
        }
    }
}
