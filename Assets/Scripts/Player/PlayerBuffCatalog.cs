using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public enum PlayerBuffId { None = 0, FirstAid = 1, Overclock = 2 }

    [Serializable]
    public struct BuffStatChange
    {
        [SerializeField] private PlayerStatType stat;
        [SerializeField] private float amount;
        [SerializeField] private bool relativeToAugmentedValue;

        public PlayerStatType Stat => stat;
        public float Amount => amount;
        public bool RelativeToAugmentedValue => relativeToAugmentedValue;

        public BuffStatChange(PlayerStatType stat, float amount, bool relativeToAugmentedValue = false)
        {
            this.stat = stat;
            this.amount = amount;
            this.relativeToAugmentedValue = relativeToAugmentedValue;
        }
    }

    [CreateAssetMenu(menuName = "ProjectU/Player/Buff Catalog")]
    public sealed class PlayerBuffCatalog : ScriptableObject
    {
        [Serializable]
        internal struct Definition
        {
            [SerializeField] private PlayerBuffId id;
            [SerializeField, Min(0f)] private float durationSeconds;
            [SerializeField] private bool canStack;
            [SerializeField] private BuffStatChange[] statChanges;
            [SerializeField, Min(0)] private int extraHealth;
            [SerializeField, Min(0)] private int healingOverTime;

            public PlayerBuffId Id => id;
            public float DurationSeconds => durationSeconds;
            public bool CanStack => canStack;
            public IReadOnlyList<BuffStatChange> StatChanges => statChanges;
            public int ExtraHealth => extraHealth;
            public int HealingOverTime => healingOverTime;
        }

        [SerializeField] private Definition[] definitions = Array.Empty<Definition>();

        internal bool TryGetDefinition(PlayerBuffId id, out Definition definition)
        {
            definition = default;
            if (id == PlayerBuffId.None || !Enum.IsDefined(typeof(PlayerBuffId), id) || definitions == null)
                return false;

            bool found = false;
            foreach (Definition entry in definitions)
            {
                if (entry.Id != id) continue;
                if (found) return false;
                definition = entry;
                found = true;
            }
            return found;
        }
    }
}
