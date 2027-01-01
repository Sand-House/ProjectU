using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    // Combat actions finish at order 110. Evaluate progression once, after all those effects.
    [DefaultExecutionOrder(200), DisallowMultipleComponent]
    public sealed class StageRunner : MonoBehaviour
    {
        [SerializeField] private EnemySpawnManager spawnManager;
        private sealed class Subscription
        {
            public Mortal Health;
            public Action<GameObject> OnDead;
        }
        private readonly Dictionary<EnemyAI, Subscription> trackedEnemies = new Dictionary<EnemyAI, Subscription>();
        private readonly List<EnemyAI> stageEnemies = new List<EnemyAI>();
        private readonly List<EnemyAI[]> completedStages = new List<EnemyAI[]>();
        private readonly List<EnemyAI> removedEnemies = new List<EnemyAI>();
        private int pendingWaveIndex = -1;
        private int lastSpawnFrame = -1;
        private bool operationInProgress;
        private bool countChanged;
        private double? clearAt;

        public EnemySpawnManager SpawnManager => spawnManager;
        public StageData CurrentStage { get; private set; }
        public int CurrentWaveIndex { get; private set; } = -1;
        public int RemainingEnemyCount => trackedEnemies.Count;
        // The executor owns work, while GameManager owns the game phase.
        public bool IsRunning { get; private set; }
        public bool IsComplete { get; private set; }
        public bool HasPendingWave => pendingWaveIndex >= 0;
        internal bool IsFinishing => clearAt.HasValue;
        internal EnemyAI OutroBoss => stageEnemies.Find(enemy => enemy != null && enemy.gameObject.activeInHierarchy &&
            enemy.State == EnemyState.Dead && enemy.GetComponent<UnitDataContainer>().UnitData.IsBoss);
        public string LastError { get; private set; }
        public event Action<int> OnRemainingEnemyCountChanged;
        public event Action<int> OnWaveStarted;
        public event Action OnStageCleared;
        public event Action<string> OnSpawnFailed;

        public bool TryBeginStage(StageData data) => TryBeginStage(data, out _);

        internal bool TryBeginStage(StageData data, out EnemyAI[] spawned)
        {
            spawned = Array.Empty<EnemyAI>();
            if (!Application.isPlaying || !isActiveAndEnabled || operationInProgress ||
                IsRunning) return false;
            CurrentStage = data;
            CurrentWaveIndex = -1;
            pendingWaveIndex = 0;
            IsRunning = true;
            IsComplete = false;
            LastError = null;
            return TrySpawnPendingWave(out spawned);
        }

        public bool TryRetrySpawn() => TryRetrySpawn(out _);

        internal bool TryRetrySpawn(out EnemyAI[] spawned)
        {
            spawned = Array.Empty<EnemyAI>();
            return IsRunning && HasPendingWave && isActiveAndEnabled && !operationInProgress && TrySpawnPendingWave(out spawned);
        }

        private bool TrySpawnPendingWave(out EnemyAI[] spawned)
        {
            spawned = Array.Empty<EnemyAI>();
            operationInProgress = true;
            try
            {
                if (spawnManager == null) return SpawnFailed("Enemy spawn manager is missing.");
                if (!spawnManager.CanSpawnStage(CurrentStage, out string error)) return SpawnFailed(error);
                if (!spawnManager.TrySpawnWave(CurrentStage.Waves[pendingWaveIndex], out EnemyAI[] enemies))
                    return SpawnFailed(spawnManager.LastError);
                // Register the complete batch before listeners can observe or kill any of it.
                foreach (EnemyAI enemy in enemies)
                {
                    Mortal health = enemy.GetComponent<Mortal>();
                    Action<GameObject> onDead = attacker => RemoveEnemy(enemy);
                    trackedEnemies.Add(enemy, new Subscription { Health = health, OnDead = onDead });
                    stageEnemies.Add(enemy);
                    health.OnDead += onDead;
                }
                CurrentWaveIndex = pendingWaveIndex;
                pendingWaveIndex = -1;
                lastSpawnFrame = Time.frameCount;
                LastError = null;
                countChanged = true;
                spawned = enemies;
                OnWaveStarted?.Invoke(CurrentWaveIndex);
                return true;
            }
            finally { operationInProgress = false; }
        }

        private bool SpawnFailed(string error)
        {
            LastError = error;
            OnSpawnFailed?.Invoke(error);
            return false;
        }

        private void RemoveEnemy(EnemyAI enemy)
        {
            if (!trackedEnemies.Remove(enemy, out Subscription subscription)) return;
            Unsubscribe(subscription);
            countChanged = true;
        }

        private void Unsubscribe(Subscription subscription)
        {
            if (subscription.Health != null) subscription.Health.OnDead -= subscription.OnDead;
        }

        private void LateUpdate()
        {
            RemoveCompletedStages();
            if (!IsRunning) return;
            // Also handle externally destroyed enemies and missed death notifications.
            removedEnemies.Clear();
            foreach (var entry in trackedEnemies)
                if (entry.Key == null || entry.Value.Health == null || entry.Value.Health.isDead)
                    removedEnemies.Add(entry.Key);
            foreach (EnemyAI enemy in removedEnemies) RemoveEnemy(enemy);
            if (countChanged)
            {
                countChanged = false;
                OnRemainingEnemyCountChanged?.Invoke(RemainingEnemyCount);
            }
            if (!IsRunning || HasPendingWave || operationInProgress || lastSpawnFrame == Time.frameCount ||
                Time.timeScale <= 0f || Time.deltaTime <= 0f) return;
            if (CurrentWaveIndex == CurrentStage.Waves.Count - 1)
            {
                if (RemainingEnemyCount != 0) return;
                if (CurrentStage.BossClearDelay > 0f)
                {
                    clearAt ??= Time.timeAsDouble + CurrentStage.BossClearDelay;
                    if (Time.timeAsDouble < clearAt.Value) return;
                }
                CompleteStage();
            }
            else if (RemainingEnemyCount <= CurrentStage.Waves[CurrentWaveIndex].NextWaveRemainingEnemyThreshold)
            {
                pendingWaveIndex = CurrentWaveIndex + 1;
                TrySpawnPendingWave(out _);
            }
        }

        private void CompleteStage()
        {
            clearAt = null;
            IsRunning = false;
            IsComplete = true;
            completedStages.Add(stageEnemies.ToArray());
            stageEnemies.Clear();
            RemoveCompletedStages();
            OnStageCleared?.Invoke();
        }

        private void RemoveCompletedStages()
        {
            for (int index = completedStages.Count - 1; index >= 0; index--)
            {
                EnemyAI[] enemies = completedStages[index];
                // Clearance follows death events. Allow the last death presentations to finish before disposal.
                if (Array.Exists(enemies, enemy => enemy != null && enemy.gameObject.activeInHierarchy)) continue;
                completedStages.RemoveAt(index);
                DestroyEnemies(enemies);
            }
        }

#if UNITY_EDITOR
        internal bool TryDebugClear()
        {
            if (!isActiveAndEnabled || !IsRunning || IsFinishing || operationInProgress) return false;
            operationInProgress = true;
            try
            {
                RemoveStageEnemies();
                if (!IsRunning) return false;
                CompleteStage();
                return true;
            }
            finally { operationInProgress = false; }
        }
#endif

        public void AbortStage()
        {
            clearAt = null;
            IsRunning = false;
            IsComplete = false; // Teardown must never look like a successful clear.
            RemoveStageEnemies();
        }

        private void RemoveStageEnemies()
        {
            var subscriptions = new List<Subscription>(trackedEnemies.Values);
            trackedEnemies.Clear();
            countChanged = false;
            pendingWaveIndex = -1;
            LastError = null;
            foreach (Subscription subscription in subscriptions) Unsubscribe(subscription);
            EnemyAI[] currentEnemies = stageEnemies.ToArray();
            stageEnemies.Clear();
            EnemyAI[][] finishedStages = completedStages.ToArray();
            completedStages.Clear();
            DestroyEnemies(currentEnemies);
            foreach (EnemyAI[] completedStage in finishedStages) DestroyEnemies(completedStage);
            if (subscriptions.Count > 0) OnRemainingEnemyCountChanged?.Invoke(0);
        }

        private void DestroyEnemies(IEnumerable<EnemyAI> enemies)
        {
            foreach (EnemyAI enemy in enemies)
            {
                if (enemy != null)
                {
                    enemy.gameObject.SetActive(false);
                    Destroy(enemy.gameObject);
                }
            }
        }

        private void OnDisable() => AbortStage();
    }
}
