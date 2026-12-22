using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectU
{
    public enum PlayerStatType
    {
        MoveSpeed = 0, AttackMultiplier = 1, MaxHealth = 2, MaxStamina = 3, AttackSpeed = 4,
        MaxMagazine = 5, ReloadDuration = 6, ReloadSpeedMultiplier = 7, DashDistance = 8,
        PrimaryFireSpreadOffset = 9, MaxUltimateGauge = 10
    }

    [DefaultExecutionOrder(-150), DisallowMultipleComponent]
    [RequireComponent(typeof(Mortal))]
    public sealed class PlayerStat : MonoBehaviour
    {
        private const float MinPositiveStatValue = 0.01f;

        [Serializable]
        private struct AugmentationLimit
        {
            public PlayerStatType stat;
            [FormerlySerializedAs("maximum")]
            public double value;

            public AugmentationLimit(PlayerStatType stat, double value)
            {
                this.stat = stat;
                this.value = value;
            }
        }

        [SerializeField, Min(0f), Tooltip("Attack power multiplier. 1 means the weapon's base damage.")]
        [FormerlySerializedAs("attackPowerMultiplier")]
        private float attackMultiplier = 1f;
        [SerializeField, Min(1), Tooltip("Base maximum HP used to initialize Mortal when the player spawns.")]
        private int maxHealth = 100;
        [SerializeField, Min(0f)] private float maxStamina = 100f;
        [SerializeField, Min(MinPositiveStatValue), Tooltip("Attack speed multiplier. 1 means the weapon's base fire rate.")]
        private float attackSpeedMultiplier = 1f;
        [SerializeField, Min(0f), Tooltip("Horizontal movement speed in meters per second.")]
        private float moveSpeed = 6f;
        [SerializeField, Min(1)] private int maxMagazine = 30;
        [SerializeField, Min(MinPositiveStatValue), Tooltip("Character's base reload duration in game seconds.")]
        private float reloadDuration = 3.3f;
        [SerializeField, Min(MinPositiveStatValue), Tooltip("Reload speed multiplier. Reload time is duration divided by this value.")]
        private float reloadSpeedMultiplier = 1f;
        [SerializeField, Min(MinPositiveStatValue), Tooltip("Dash distance in meters, before collision limits.")]
        private float dashDistance = 5f;
        [SerializeField, Tooltip("Degrees added to the primary fire spread angle before ADS scaling.")]
        private float primaryFireSpreadOffset;
        [SerializeField, Min(1), Tooltip("Base number of charge points required to use an ultimate.")]
        private int maxUltimateGauge = 3000;
        [SerializeField, Tooltip("Minimum stat values enforced when a card decreases a stat.")]
        private AugmentationLimit[] augmentationMinimums =
        {
            new(PlayerStatType.MoveSpeed, 4),
            new(PlayerStatType.MaxHealth, 50),
            new(PlayerStatType.MaxMagazine, 20),
            new(PlayerStatType.DashDistance, 3),
            new(PlayerStatType.PrimaryFireSpreadOffset, -2)
        };
        [SerializeField, Tooltip("Maximum stat values enforced when a card increases a stat.")]
        [FormerlySerializedAs("augmentationLimits")]
        private AugmentationLimit[] augmentationMaximums =
        {
            new(PlayerStatType.MoveSpeed, 12),
            new(PlayerStatType.AttackMultiplier, 1.5),
            new(PlayerStatType.MaxHealth, 300),
            new(PlayerStatType.MaxStamina, 125),
            new(PlayerStatType.AttackSpeed, 1.5),
            new(PlayerStatType.MaxMagazine, 40),
            new(PlayerStatType.ReloadSpeedMultiplier, 2),
            new(PlayerStatType.DashDistance, 11)
        };

        private StatValues current;
        private PlayerBuff buffs;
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
        public int MaxUltimateGauge
        {
            get => Values.MaxUltimateGauge;
            set
            {
                int maximum = LimitInteger(value);
                if (MaxUltimateGauge == maximum) return;
                Runtime.MaxUltimateGauge = maximum;
                if (TryGetComponent(out PlayerUltimateGauge gauge)) gauge.ClampToMaximum(maximum);
            }
        }

        public bool TryGetAugmentationMinimum(PlayerStatType stat, out double minimum) =>
            TryGetLimit(augmentationMinimums, stat, out minimum);

        public bool TryGetAugmentationMaximum(PlayerStatType stat, out double maximum) =>
            TryGetLimit(augmentationMaximums, stat, out maximum);

        public bool TryGetAugmentationLimit(PlayerStatType stat, out double maximum) =>
            TryGetAugmentationMaximum(stat, out maximum);

        private static bool TryGetLimit(AugmentationLimit[] limits, PlayerStatType stat, out double value)
        {
            foreach (AugmentationLimit limit in limits ?? Array.Empty<AugmentationLimit>())
            {
                if (limit.stat != stat || !double.IsFinite(limit.value)) continue;
                value = limit.value;
                return true;
            }

            value = default;
            return false;
        }

        // Augmentations read the stored run stats even when gameplay applies a temporary modifier.
        public double GetAugmentedValue(PlayerStatType stat)
        {
            StatValues values = Values;
            return stat switch
            {
                PlayerStatType.MoveSpeed => values.MoveSpeed,
                PlayerStatType.AttackMultiplier => values.AttackMultiplier,
                PlayerStatType.MaxHealth => values.MaxHealth,
                PlayerStatType.MaxStamina => values.MaxStamina,
                PlayerStatType.AttackSpeed => values.AttackSpeed,
                PlayerStatType.MaxMagazine => values.MaxMagazine,
                PlayerStatType.ReloadDuration => values.ReloadDuration,
                PlayerStatType.ReloadSpeedMultiplier => values.ReloadSpeedMultiplier,
                PlayerStatType.DashDistance => values.DashDistance,
                PlayerStatType.PrimaryFireSpreadOffset => values.PrimaryFireSpreadOffset,
                PlayerStatType.MaxUltimateGauge => values.MaxUltimateGauge,
                _ => double.NaN
            };
        }

        public float GetEffectiveValue(PlayerStatType stat)
        {
            double value = GetAugmentedValue(stat);
            if (double.IsNaN(value)) return float.NaN;
            if (buffs == null) TryGetComponent(out buffs);
            if (buffs != null) value += buffs.GetStatModifier(stat);
            return LimitFloat(stat, (float)Math.Clamp(value, -float.MaxValue, float.MaxValue));
        }

        internal bool TryResolveAugmentationValue(PlayerStatType stat, double proposed, out double resolved)
        {
            resolved = proposed;
            double currentValue = GetAugmentedValue(stat);
            if (proposed > currentValue && TryGetAugmentationMaximum(stat, out double maximum))
            {
                if (currentValue >= maximum || CompareValues(stat, proposed, maximum) > 0) return false;
                resolved = Math.Min(proposed, maximum);
            }
            else if (proposed < currentValue && TryGetAugmentationMinimum(stat, out double minimum))
            {
                if (currentValue <= minimum || CompareValues(stat, proposed, minimum) < 0) return false;
                resolved = Math.Max(proposed, minimum);
            }
            return true;
        }

        internal bool CanApplyAugmentation(IReadOnlyDictionary<PlayerStatType, double> changes)
        {
            foreach (var (stat, value) in changes)
                if (!TryResolveAugmentationValue(stat, value, out _)) return false;
            return true;
        }

        internal bool TryApplyAugmentation(IReadOnlyDictionary<PlayerStatType, double> changes)
        {
            if (!CanApplyAugmentation(changes)) return false;

            foreach (var (stat, value) in changes)
            {
                TryResolveAugmentationValue(stat, value, out double resolved);
                SetAugmentedValue(stat, resolved);
            }

            return true;
        }

        private void SetAugmentedValue(PlayerStatType stat, double value)
        {
            StatValues values = Runtime;
            switch (stat)
            {
                case PlayerStatType.MoveSpeed: values.MoveSpeed = (float)value; break;
                case PlayerStatType.AttackMultiplier: values.AttackMultiplier = (float)value; break;
                case PlayerStatType.MaxHealth: values.MaxHealth = (int)value; break;
                case PlayerStatType.MaxStamina: values.MaxStamina = (float)value; break;
                case PlayerStatType.AttackSpeed: values.AttackSpeed = (float)value; break;
                case PlayerStatType.MaxMagazine: values.MaxMagazine = (int)value; break;
                case PlayerStatType.ReloadDuration: values.ReloadDuration = (float)value; break;
                case PlayerStatType.ReloadSpeedMultiplier: values.ReloadSpeedMultiplier = (float)value; break;
                case PlayerStatType.DashDistance: values.DashDistance = (float)value; break;
                case PlayerStatType.PrimaryFireSpreadOffset: values.PrimaryFireSpreadOffset = (float)value; break;
                case PlayerStatType.MaxUltimateGauge: MaxUltimateGauge = (int)value; break;
            }
        }

        private static bool IsInteger(PlayerStatType stat) =>
            stat is PlayerStatType.MaxHealth or PlayerStatType.MaxMagazine or PlayerStatType.MaxUltimateGauge;

        internal static int CompareValues(PlayerStatType stat, double value, double threshold)
        {
            if (!IsInteger(stat) && Math.Abs(threshold) <= float.MaxValue &&
                Mathf.Approximately((float)value, (float)threshold)) return 0;
            return value.CompareTo(threshold);
        }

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
                PlayerStatType.ReloadSpeedMultiplier or PlayerStatType.DashDistance ? MinPositiveStatValue : 0f;
            return AttackDataBase.FiniteAtLeast(value, minimum);
        }

        private void Awake()
        {
            // A repeated or late initialization must preserve existing damage and death.
            GetComponent<Mortal>().TryInitializeHealth(Runtime.MaxHealth);
        }

        internal void ResetForNewRun()
        {
            if (TryGetComponent(out PlayerUltimateGauge gauge)) gauge.ClearCharge();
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
            maxUltimateGauge = settings.MaxUltimateGauge;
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
            public int MaxUltimateGauge;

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
                MaxUltimateGauge = LimitInteger(settings.maxUltimateGauge);
            }
        }
    }
}
