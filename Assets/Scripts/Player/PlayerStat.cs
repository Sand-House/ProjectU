using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectU
{
    [DefaultExecutionOrder(-150), DisallowMultipleComponent]
    [RequireComponent(typeof(Mortal))]
    public sealed class PlayerStat : MonoBehaviour
    {
        [SerializeField, Min(0f), Tooltip("Attack power multiplier. 1 means the weapon's base damage.")]
        [FormerlySerializedAs("attackPowerMultiplier")]
        private float attackMultiplier = 1f;
        [SerializeField, Min(1), Tooltip("Base maximum HP used to initialize Mortal when the player spawns.")]
        private int maxHealth = 100;
        [SerializeField, Min(0f)] private float maxStamina = 100f;
        [SerializeField, Min(0.01f), Tooltip("Attack speed multiplier. 1 means the weapon's base fire rate.")]
        private float attackSpeedMultiplier = 1f;
        [SerializeField, Min(0f), Tooltip("Horizontal movement speed in meters per second.")]
        private float moveSpeed = 6f;
        [SerializeField, Min(1)] private int maxMagazine = 30;
        [SerializeField, Min(0.01f), Tooltip("Character's base reload duration in game seconds.")]
        private float reloadDuration = 3.3f;
        [SerializeField, Min(0.01f), Tooltip("Reload speed multiplier. Reload time is duration divided by this value.")]
        private float reloadSpeedMultiplier = 1f;
        [SerializeField, Min(0.01f), Tooltip("Dash distance in meters, before collision limits.")]
        private float dashDistance = 5f;

        private StatValues current;
        private StatValues Values => current ?? new StatValues(this);
        private StatValues Runtime => current ??= new StatValues(this);

        public float AttackMultiplier
        {
            get => Values.AttackMultiplier;
            set => Runtime.AttackMultiplier = AttackDataBase.FiniteAtLeast(value, 0f);
        }
        public int MaxHealth
        {
            get => Values.MaxHealth;
            set => Runtime.MaxHealth = Mathf.Max(1, value);
        }
        public float MaxStamina
        {
            get => Values.MaxStamina;
            set => Runtime.MaxStamina = AttackDataBase.FiniteAtLeast(value, 0f);
        }
        public float AttackSpeed
        {
            get => Values.AttackSpeed;
            set => Runtime.AttackSpeed = AttackDataBase.FiniteAtLeast(value, 0.01f);
        }
        public float MoveSpeed
        {
            get => Values.MoveSpeed;
            set => Runtime.MoveSpeed = AttackDataBase.FiniteAtLeast(value, 0f);
        }
        public int MaxMagazine
        {
            get => Values.MaxMagazine;
            set => Runtime.MaxMagazine = Mathf.Max(1, value);
        }
        public float ReloadDuration
        {
            get => Values.ReloadDuration;
            set => Runtime.ReloadDuration = AttackDataBase.FiniteAtLeast(value, 0.01f);
        }
        public float ReloadSpeedMultiplier
        {
            get => Values.ReloadSpeedMultiplier;
            set => Runtime.ReloadSpeedMultiplier = AttackDataBase.FiniteAtLeast(value, 0.01f);
        }
        public float DashDistance
        {
            get => Values.DashDistance;
            set => Runtime.DashDistance = AttackDataBase.FiniteAtLeast(value, 0.01f);
        }

        private void Awake()
        {
            // A repeated or late initialization must preserve existing damage and death.
            GetComponent<Mortal>().TryInitializeHealth(Runtime.MaxHealth);
        }

        internal void ResetForNewRun()
        {
            current = new StatValues(this);
            var mortal = GetComponent<Mortal>();
            if (mortal.HP > MaxHealth) mortal.TryRestoreHealth(MaxHealth);
        }

        private void OnValidate()
        {
            var settings = new StatValues(this);
            attackMultiplier = settings.AttackMultiplier;
            maxHealth = settings.MaxHealth;
            maxStamina = settings.MaxStamina;
            attackSpeedMultiplier = settings.AttackSpeed;
            moveSpeed = settings.MoveSpeed;
            maxMagazine = settings.MaxMagazine;
            reloadDuration = settings.ReloadDuration;
            reloadSpeedMultiplier = settings.ReloadSpeedMultiplier;
            dashDistance = settings.DashDistance;
        }

        private sealed class StatValues
        {
            public float AttackMultiplier;
            public int MaxHealth;
            public float MaxStamina;
            public float AttackSpeed;
            public float MoveSpeed;
            public int MaxMagazine;
            public float ReloadDuration;
            public float ReloadSpeedMultiplier;
            public float DashDistance;

            public StatValues(PlayerStat settings)
            {
                AttackMultiplier = AttackDataBase.FiniteAtLeast(settings.attackMultiplier, 0f);
                MaxHealth = Mathf.Max(1, settings.maxHealth);
                MaxStamina = AttackDataBase.FiniteAtLeast(settings.maxStamina, 0f);
                AttackSpeed = AttackDataBase.FiniteAtLeast(settings.attackSpeedMultiplier, 0.01f);
                MoveSpeed = AttackDataBase.FiniteAtLeast(settings.moveSpeed, 0f);
                MaxMagazine = Mathf.Max(1, settings.maxMagazine);
                ReloadDuration = AttackDataBase.FiniteAtLeast(settings.reloadDuration, 0.01f);
                ReloadSpeedMultiplier = AttackDataBase.FiniteAtLeast(settings.reloadSpeedMultiplier, 0.01f);
                DashDistance = AttackDataBase.FiniteAtLeast(settings.dashDistance, 0.01f);
            }
        }
    }
}
