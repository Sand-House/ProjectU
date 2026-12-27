using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public struct EnemySpawnEntry
    {
        [SerializeField] private EnemyType enemyType;
        [SerializeField, Min(1)] private int count;

        public EnemyType EnemyType => enemyType;
        public int Count => count;

        public EnemySpawnEntry(EnemyType enemyType, int count)
        {
            this.enemyType = enemyType;
            this.count = count;
        }
    }
}
