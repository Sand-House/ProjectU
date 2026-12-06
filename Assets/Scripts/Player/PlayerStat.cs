using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectU
{
    internal enum PlayerStatType
    {
        MoveSpeed = 0, AttackMultiplier = 1, MaxHealth = 2, MaxStamina = 3, AttackSpeed = 4,
        MaxMagazine = 5, ReloadDuration = 6, ReloadSpeedMultiplier = 7, DashDistance = 8,
        PrimaryFireSpreadOffset = 9
    }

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
        [SerializeField, Tooltip("Degrees added to the primary fire spread angle before ADS scaling.")]
        private float primaryFireSpreadOffset;

        private StatValues current;
        private StatValues Values => current ?? new StatValues(this);
        private StatValues Runtime => current ??= new StatValues(this);

        public float AttackMultiplier
        {
            get => Values.AttackMultiplier;
            set => Runtime.AttackMultiplier = LimitFloat(PlayerStatType.AttackMultiplier, value);
        }
        public int MaxHealth
        {
            get => Values.MaxHealth;
            set => Runtime.MaxHealth = LimitInteger(value);
        }
        public float MaxStamina
        {
            get => Values.MaxStamina;
            set => Runtime.MaxStamina = LimitFloat(PlayerStatType.MaxStamina, value);
        }
        public float AttackSpeed
        {
            get => Values.AttackSpeed;
            set => Runtime.AttackSpeed = LimitFloat(PlayerStatType.AttackSpeed, value);
        }
        public float MoveSpeed
        {
            get => Values.MoveSpeed;
            set => Runtime.MoveSpeed = LimitFloat(PlayerStatType.MoveSpeed, value);
        }
        public int MaxMagazine
        {
            get => Values.MaxMagazine;
            set => Runtime.MaxMagazine = LimitInteger(value);
        }
        public float ReloadDuration
        {
            get => Values.ReloadDuration;
            set => Runtime.ReloadDuration = LimitFloat(PlayerStatType.ReloadDuration, value);
        }
        public float ReloadSpeedMultiplier
        {
            get => Values.ReloadSpeedMultiplier;
            set => Runtime.ReloadSpeedMultiplier = LimitFloat(PlayerStatType.ReloadSpeedMultiplier, value);
        }
        public float DashDistance
        {
            get => Values.DashDistance;
            set => Runtime.DashDistance = LimitFloat(PlayerStatType.DashDistance, value);
        }
        public float PrimaryFireSpreadOffset
        {
            get => Values.PrimaryFireSpreadOffset;
            set => Runtime.PrimaryFireSpreadOffset = LimitFloat(PlayerStatType.PrimaryFireSpreadOffset, value);
        }

        internal double GetValue(PlayerStatType stat) => stat switch
        {
            PlayerStatType.MoveSpeed => MoveSpeed,
            PlayerStatType.AttackMultiplier => AttackMultiplier,
            PlayerStatType.MaxHealth => MaxHealth,
            PlayerStatType.MaxStamina => MaxStamina,
            PlayerStatType.AttackSpeed => AttackSpeed,
            PlayerStatType.MaxMagazine => MaxMagazine,
            PlayerStatType.ReloadDuration => ReloadDuration,
            PlayerStatType.ReloadSpeedMultiplier => ReloadSpeedMultiplier,
            PlayerStatType.DashDistance => DashDistance,
            PlayerStatType.PrimaryFireSpreadOffset => PrimaryFireSpreadOffset,
            _ => double.NaN
        };

        internal void AddValue(PlayerStatType stat, float amount)
        {
            double value = CalculateChangedValue(stat, GetValue(stat), amount);
            switch (stat)
            {
                case PlayerStatType.MoveSpeed: MoveSpeed = (float)value; break;
                case PlayerStatType.AttackMultiplier: AttackMultiplier = (float)value; break;
                case PlayerStatType.MaxHealth: MaxHealth = (int)value; break;
                case PlayerStatType.MaxStamina: MaxStamina = (float)value; break;
                case PlayerStatType.AttackSpeed: AttackSpeed = (float)value; break;
                case PlayerStatType.MaxMagazine: MaxMagazine = (int)value; break;
                case PlayerStatType.ReloadDuration: ReloadDuration = (float)value; break;
                case PlayerStatType.ReloadSpeedMultiplier: ReloadSpeedMultiplier = (float)value; break;
                case PlayerStatType.DashDistance: DashDistance = (float)value; break;
                case PlayerStatType.PrimaryFireSpreadOffset: PrimaryFireSpreadOffset = (float)value; break;
            }
        }

        internal static bool IsInteger(PlayerStatType stat) => stat is PlayerStatType.MaxHealth or PlayerStatType.MaxMagazine;

        internal static double CalculateChangedValue(PlayerStatType stat, double currentValue, float amount)
        {
            double sum = currentValue + amount;
            if (IsInteger(stat))
                return LimitInteger((int)Math.Clamp(Math.Round(sum, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue));

            return LimitFloat(stat, (float)Math.Clamp(sum, -float.MaxValue, float.MaxValue));
        }

        private static int LimitInteger(int value) => Mathf.Max(1, value);

        private static float LimitFloat(PlayerStatType stat, float value)
        {
            if (stat == PlayerStatType.PrimaryFireSpreadOffset)
                return float.IsFinite(value) ? value : 0f;

            float minimum = stat is PlayerStatType.AttackSpeed or PlayerStatType.ReloadDuration or
                PlayerStatType.ReloadSpeedMultiplier or PlayerStatType.DashDistance ? 0.01f : 0f;
            return AttackDataBase.FiniteAtLeast(value, minimum);
        }

        private void Awake()
        {
            // A repeated or late initialization must preserve existing damage and death.
            GetComponent<Mortal>().TryInitializeHealth(Runtime.MaxHealth);
        }

        internal void ResetForNewRun()
        {
            current = new StatValues(this);
            ClampHealthToMaximum();
        }

        internal void ClampHealthToMaximum()
        {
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
            primaryFireSpreadOffset = settings.PrimaryFireSpreadOffset;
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
            public float PrimaryFireSpreadOffset;

            public StatValues(PlayerStat settings)
            {
                AttackMultiplier = LimitFloat(PlayerStatType.AttackMultiplier, settings.attackMultiplier);
                MaxHealth = LimitInteger(settings.maxHealth);
                MaxStamina = LimitFloat(PlayerStatType.MaxStamina, settings.maxStamina);
                AttackSpeed = LimitFloat(PlayerStatType.AttackSpeed, settings.attackSpeedMultiplier);
                MoveSpeed = LimitFloat(PlayerStatType.MoveSpeed, settings.moveSpeed);
                MaxMagazine = LimitInteger(settings.maxMagazine);
                ReloadDuration = LimitFloat(PlayerStatType.ReloadDuration, settings.reloadDuration);
                ReloadSpeedMultiplier = LimitFloat(PlayerStatType.ReloadSpeedMultiplier, settings.reloadSpeedMultiplier);
                DashDistance = LimitFloat(PlayerStatType.DashDistance, settings.dashDistance);
                PrimaryFireSpreadOffset = LimitFloat(PlayerStatType.PrimaryFireSpreadOffset, settings.primaryFireSpreadOffset);
            }
        }
    }
}
