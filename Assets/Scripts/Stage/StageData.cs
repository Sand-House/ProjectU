using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(fileName = "StageData", menuName = "ProjectU/Stage Data")]
    public sealed class StageData : ScriptableObject
    {
        [SerializeField] private WaveData[] waves = Array.Empty<WaveData>();
        [SerializeField] private bool playBossIntro;
        [SerializeField, Min(0f)] private float bossSpawnDelay = 3f;
        [SerializeField, Min(0f), Tooltip("Game time between the final enemy's death and stage clear. A positive value enables the boss outro.")]
        private float bossClearDelay;
        public IReadOnlyList<WaveData> Waves => waves;
        public bool PlayBossIntro => playBossIntro;
        public float BossSpawnDelay => bossSpawnDelay;
        public float BossClearDelay => bossClearDelay;

        public bool TryValidate(out string error)
        {
            error = null;
            if (waves == null || waves.Length == 0) { error = "A stage must contain at least one wave."; return false; }
            if (playBossIntro && (float.IsNaN(bossSpawnDelay) || float.IsInfinity(bossSpawnDelay) || bossSpawnDelay < 0f))
            { error = "The boss spawn delay must be finite and nonnegative."; return false; }
            if (float.IsNaN(bossClearDelay) || float.IsInfinity(bossClearDelay) || bossClearDelay < 0f)
            { error = "The boss clear delay must be finite and nonnegative."; return false; }
            for (int index = 0; index < waves.Length; index++)
            {
                if (waves[index] == null) { error = $"Wave {index + 1} is missing."; return false; }
                if (!waves[index].TryValidate(index == waves.Length - 1, out error))
                { error = $"Wave {index + 1}: {error}"; return false; }
            }
            return true;
        }

    }
}
