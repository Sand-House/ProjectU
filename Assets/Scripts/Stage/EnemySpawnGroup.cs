using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemySpawnGroup
    {
        public enum SpawnLocation
        {
            Random,
            ArenaCenter
        }

        [SerializeField] private SpawnLocation location;
        [SerializeField] private EnemySpawnEntry[] enemies = Array.Empty<EnemySpawnEntry>();
        public SpawnLocation Location => location;
        public IReadOnlyList<EnemySpawnEntry> Enemies => enemies;

        public EnemySpawnGroup() { }

        public EnemySpawnGroup(params EnemySpawnEntry[] enemies) : this(SpawnLocation.Random, enemies) { }

        public EnemySpawnGroup(SpawnLocation location, params EnemySpawnEntry[] enemies)
        {
            this.location = location;
            this.enemies = (EnemySpawnEntry[])enemies?.Clone();
        }

        // Retain the existing dictionary input for callers that build batches in code.
        public EnemySpawnGroup(IReadOnlyDictionary<EnemyType, int> enemies)
        {
            if (enemies == null) return;
            this.enemies = new EnemySpawnEntry[enemies.Count];
            int index = 0;
            foreach (var entry in enemies)
                this.enemies[index++] = new EnemySpawnEntry(entry.Key, entry.Value);
        }

        public bool TryValidate(out string error, out int count)
        {
            error = null; count = 0;
            if (!Enum.IsDefined(typeof(SpawnLocation), location)) { error = "The spawn location must be defined."; return false; }
            if (enemies == null || enemies.Length == 0) { error = "A spawn group must contain enemies."; return false; }
            var types = new HashSet<EnemyType>();
            foreach (EnemySpawnEntry entry in enemies)
            {
                if (!Enum.IsDefined(typeof(EnemyType), entry.EnemyType))
                { error = "Each enemy type must be defined."; return false; }
                if (!types.Add(entry.EnemyType))
                { error = $"Duplicate enemy type in spawn group: {entry.EnemyType}."; return false; }
                if (entry.Count <= 0 || entry.Count > int.MaxValue - count)
                { error = "Enemy counts must be positive and fit in an integer."; return false; }
                count += entry.Count;
            }
            return true;
        }

        internal EnemySpawnGroup Copy() => new EnemySpawnGroup(location, enemies);
    }
}
