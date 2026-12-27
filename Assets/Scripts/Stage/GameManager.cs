using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectU
{
    public enum StageState { BeforeStage, OnStage, AfterStage }
    public enum GameResult { None, Won, Lost, Stopped }

    [DefaultExecutionOrder(300), DisallowMultipleComponent]
    public sealed class GameManager : MonoBehaviour
    {
        internal const int RewardChoiceLimit = 3;

        [SerializeField] private StageData[] stages = Array.Empty<StageData>();
        [SerializeField] private StageRunner stageRunner;
        [SerializeField] private PlayerMortal player;
        [SerializeField] private StageIntro intro = new StageIntro();
        [SerializeField] private ProjectilePool[] projectilePools = Array.Empty<ProjectilePool>();
        [Tooltip("Weights apply to rarities with eligible cards. A zero weight excludes that rarity.")]
        [SerializeField] private RewardRarityChances rarityChances = new RewardRarityChances();
        private bool suspended;
        private float previousTimeScale;
        private bool rewardCompleted;
        private int rewardCompletedFrame;
        private long rewardSequence;
        private int sessionRevision;
        private bool startingStage;
        private bool stoppingGame;
        private readonly List<IPlayerStageSubscriber> playerSubscribers = new List<IPlayerStageSubscriber>();
#if UNITY_EDITOR
        private GameDebugPanel debugPanel;
        internal bool IsDebugPanelOpen => debugPanel != null && debugPanel.IsOpen;
#endif

        // Consumed once by the newly loaded scene. Direct scene play retains manual start.
        internal static GameMode? PendingMode { get; set; }
        public GameMode? Mode { get; private set; }
        public bool IsIntroducing => intro.IsPlaying;
        public IReadOnlyList<StageData> Stages => stages;
        public StageRunner StageRunner => stageRunner;
        public StageState State { get; private set; } = StageState.BeforeStage;
        public GameResult Result { get; private set; }
        public int CurrentStageIndex { get; private set; }
        public long PendingRewardId { get; private set; }
        public IReadOnlyList<AugmentationBase> RewardChoices { get; private set; } = Array.Empty<AugmentationBase>();
        public bool IsChoosingReward => PendingRewardId != 0;
        public bool IsRestarting { get; private set; }
        public bool IsGameplayEnabled { get; private set; } = true;
        public int StageClearSequence { get; private set; }
        public bool IsSpawnFailed => stageRunner != null && stageRunner.IsRunning && stageRunner.HasPendingWave;
        public string LastError { get; private set; }
        public event Action<StageState> OnStageStateChanged;
        public event Action<GameResult> OnResultChanged;
        public event Action<long> OnRewardRequested;
        public event Action<bool> OnGameplayEnabledChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPendingMode() => PendingMode = null;

        private void Awake()
        {
            Mode = PendingMode;
            PendingMode = null;
            if (Mode.HasValue) intro.Begin();
        }

        private void OnValidate()
        {
            rarityChances ??= new RewardRarityChances();
            rarityChances.Validate();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            // World cleanup precedes player recovery and presentation subscribers.
            OnStageStateChanged += HandleStageStateChanged;
            if (player != null)
            {
                foreach (MonoBehaviour component in player.GetComponents<MonoBehaviour>())
                    if (component is IPlayerStageSubscriber subscriber)
                        BindPlayerSubscriber(subscriber);
                if (player.TryGetComponent(out Combatant owner))
                    foreach (ActionBase action in owner.OwnedActions)
                        if (action is IPlayerStageSubscriber subscriber) BindPlayerSubscriber(subscriber);
            }
            PublishStageState(State);
            // Keep the pointer off the intro shot while the reader blocks combat input.
            if (IsIntroducing && Application.isFocused) UICursorRequest.SetGameplayCapture(true);
#if UNITY_EDITOR
            if (isActiveAndEnabled)
            {
                if (debugPanel == null) debugPanel = gameObject.AddComponent<GameDebugPanel>();
                debugPanel.Initialize(this, player);
                debugPanel.enabled = true;
            }
#endif
        }

        private void BindPlayerSubscriber(IPlayerStageSubscriber subscriber)
        {
            playerSubscribers.Add(subscriber);
            subscriber.BindStageEvents(this);
        }

        private void HandleStageStateChanged(StageState state)
        {
            if (state != State) return;
            if (state == StageState.AfterStage) ReturnProjectiles();
            else ResumeTime();
            SetGameplayEnabled(!IsIntroducing && !IsChoosingReward && Result != GameResult.Lost &&
                !(state == StageState.OnStage && IsSpawnFailed));
        }

        // The central device starts combat, including the first stage.
        public bool TryStartStage()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || startingStage || IsRestarting || IsIntroducing ||
                State != StageState.BeforeStage || (Result != GameResult.None && Result != GameResult.Stopped)) return false;
            if (stageRunner == null || !stageRunner.isActiveAndEnabled || player == null || !player.isActiveAndEnabled || !player.IsAlive)
                return Invalid("An active stage runner and a living player are required.");
            if (stageRunner.IsRunning) return Invalid("The stage runner already has a running or pending wave.");
            if (stages == null || stages.Length == 0) return Invalid("At least one stage is required.");
            foreach (StageData stage in stages)
                if (stage == null || !stage.TryValidate(out _)) return Invalid("Every stage must contain valid wave data.");
            return TrySpawnWave(retrySpawn: false);
        }

        private void LateUpdate()
        {
            if (Result != GameResult.None) return;
            // Death wins over both clearance and a queued reward completion.
            if (player == null || !player.IsAlive)
            {
                intro.End();
                ClearReward();
                SuspendGameplay();
                if (stageRunner != null) stageRunner.AbortStage();
                ReturnProjectiles();
                SetResult(GameResult.Lost);
                return;
            }
            if (stageRunner == null || !stageRunner.isActiveAndEnabled)
            { StopGame(); return; }
            if (!player.isActiveAndEnabled) { StopGame(); return; }
            if (IsIntroducing)
            {
                if (!intro.Advance()) return;
                intro.End();
                SetGameplayEnabled(true);
                return;
            }
            if (State == StageState.OnStage)
            {
                if (IsSpawnFailed)
                {
                    LastError = stageRunner.LastError;
                    SuspendGameplay();
                }
                else if (stageRunner.IsComplete) BeginAfterStage();
                else if (!stageRunner.IsRunning) StopGame();
            }
            else if (State == StageState.AfterStage && rewardCompleted && rewardCompletedFrame != Time.frameCount)
                FinishReward();
        }

        private void BeginAfterStage()
        {
            int revision = sessionRevision;
            SetStageState(StageState.AfterStage);
            if (revision != sessionRevision || !isActiveAndEnabled) return;
            if (!player.IsAlive)
            {
                SuspendGameplay();
                SetResult(GameResult.Lost);
                return;
            }
            if (revision == sessionRevision && !IsChoosingReward) TryOpenReward();
        }

        public bool TryOpenReward()
        {
            if (!isActiveAndEnabled || Result != GameResult.None || State != StageState.AfterStage ||
                IsChoosingReward || rewardCompleted || player == null || !player.isActiveAndEnabled || !player.IsAlive) return false;
            var augmentation = player.GetComponent<PlayerAugmentation>();
            var choices = augmentation != null ? augmentation.DrawRewards(rarityChances, RewardChoiceLimit) : Array.Empty<AugmentationBase>();
            if (choices.Length == 0)
            {
                QueueRewardCompletion();
                return true;
            }
            int revision = sessionRevision;
            long requestId = ++rewardSequence;
            PendingRewardId = requestId;
            RewardChoices = Array.AsReadOnly(choices);
            SetGameplayEnabled(false);
            if (revision != sessionRevision || !isActiveAndEnabled || PendingRewardId != requestId) return false;
            OnRewardRequested?.Invoke(requestId);
            return revision == sessionRevision && PendingRewardId == requestId;
        }

        public bool TrySelectReward(long requestId, AugmentationBase card)
        {
            if (!isActiveAndEnabled || Result != GameResult.None || State != StageState.AfterStage ||
                rewardCompleted || requestId == 0 || requestId != PendingRewardId || player == null ||
                !player.isActiveAndEnabled || !player.IsAlive || card == null || !RewardChoices.Contains(card)) return false;
            var augmentation = player.GetComponent<PlayerAugmentation>();
            if (augmentation == null) return false;
            // Reserve the request before applying. A rejected effect leaves the choices available.
            rewardCompleted = true;
            if (!augmentation.TryApply(card))
            {
                rewardCompleted = false;
                return false;
            }
            QueueRewardCompletion();
            return true;
        }

        private void QueueRewardCompletion()
        {
            rewardCompleted = true;
            rewardCompletedFrame = Time.frameCount;
        }

        // Presenter teardown releases input without granting a reward.
        public bool CancelRewardSelection(long requestId)
        {
            if (!isActiveAndEnabled || Result != GameResult.None || State != StageState.AfterStage ||
                rewardCompleted || requestId == 0 || requestId != PendingRewardId) return false;
            ClearReward();
            SetGameplayEnabled(true);
            return true;
        }

        private void FinishReward()
        {
            ClearReward();
            if (CurrentStageIndex == stages.Length - 1) SetResult(GameResult.Won);
            else CurrentStageIndex++;
            SetStageState(StageState.BeforeStage);
        }

        private void ClearReward()
        {
            PendingRewardId = 0;
            RewardChoices = Array.Empty<AugmentationBase>();
            rewardCompleted = false;
        }

        public bool TryRetrySpawn()
        {
            if (!isActiveAndEnabled || Result != GameResult.None || !IsSpawnFailed || startingStage ||
                player == null || !player.isActiveAndEnabled || !player.IsAlive || !stageRunner.isActiveAndEnabled) return false;
            return TrySpawnWave(retrySpawn: true);
        }

        private bool TrySpawnWave(bool retrySpawn)
        {
            int revision = sessionRevision;
            bool started;
            startingStage = true;
            try
            {
                if (!retrySpawn && Result == GameResult.Stopped)
                {
                    CurrentStageIndex = 0;
                    if (player.TryGetComponent(out PlayerAugmentation augmentation)) augmentation.ResetForNewRun();
                    else player.GetComponent<PlayerStat>()?.ResetForNewRun();
                    SetResult(GameResult.None);
                    if (revision != sessionRevision || !isActiveAndEnabled) return false;
                }
                started = retrySpawn ? stageRunner.TryRetrySpawn() : stageRunner.TryBeginStage(stages[CurrentStageIndex]);
            }
            finally { startingStage = false; }
            if (revision != sessionRevision || !isActiveAndEnabled) return false;
            LastError = stageRunner.LastError;
            if (!started) return false;
            if (retrySpawn && State == StageState.OnStage) ResumeGameplay(); // Retry does not change the stage phase.
            else SetStageState(StageState.OnStage);
            return revision == sessionRevision && Result == GameResult.None && State == StageState.OnStage;
        }

#if UNITY_EDITOR
        internal bool CanDebugAdvanceStage => isActiveAndEnabled && !startingStage && !IsRestarting &&
            player != null && player.isActiveAndEnabled && player.IsAlive &&
            (State == StageState.BeforeStage && (Result == GameResult.None || Result == GameResult.Stopped) ||
             State == StageState.OnStage && Result == GameResult.None && stageRunner != null && stageRunner.IsRunning);

        internal bool TryDebugAdvanceStage()
        {
            if (!CanDebugAdvanceStage) return false;
            if (State == StageState.BeforeStage) return IsSpawnFailed ? TryRetrySpawn() : TryStartStage();

            int revision = sessionRevision;
            if (!stageRunner.TryDebugClear() || revision != sessionRevision) return false;
            LastError = null;
            ResumeTime();
            return true;
        }
#endif

        private void SuspendGameplay()
        {
            if (!suspended)
            {
                previousTimeScale = Time.timeScale;
                suspended = true;
                Time.timeScale = 0f;
            }
            SetGameplayEnabled(false);
        }

        private void ResumeGameplay()
        {
            ResumeTime();
            SetGameplayEnabled(true);
        }

        private void SetGameplayEnabled(bool enabled)
        {
            enabled = enabled && player != null && player.IsAlive;
            if (player != null) player.GetComponent<Combatant>()?.SetGameplayBlocked(!enabled);
            if (IsGameplayEnabled == enabled) return;
            IsGameplayEnabled = enabled;
            int revision = sessionRevision;
            Delegate[] listeners = OnGameplayEnabledChanged?.GetInvocationList();
            if (listeners == null) return;
            foreach (Action<bool> listener in listeners)
            {
                if (IsGameplayEnabled != enabled || revision != sessionRevision) break;
                listener(enabled);
            }
        }

        private void ResumeTime()
        {
            if (suspended) { Time.timeScale = previousTimeScale; suspended = false; }
        }

        private void ReturnProjectiles()
        {
            if (projectilePools == null) return;
            foreach (ProjectilePool pool in projectilePools) if (pool != null) pool.ReturnAll();
        }

        // Reload the saved gameplay scene so a new run also resets resources and runtime upgrades.
        public bool TryRestartGame()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || IsRestarting || Result != GameResult.Lost) return false;
            string scenePath = gameObject.scene.path;
            if (string.IsNullOrEmpty(scenePath) || !Application.CanStreamedLevelBeLoaded(scenePath))
                return Invalid("The gameplay scene must be saved and enabled in Build Settings to restart.");

            IsRestarting = true;
            sessionRevision++;
            ClearReward();
            float resumeScale = suspended ? previousTimeScale : Time.timeScale;
            if (resumeScale <= 0f || float.IsNaN(resumeScale) || float.IsInfinity(resumeScale)) resumeScale = 1f;
            suspended = false;
            Time.timeScale = resumeScale;
            try
            {
                if (SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single) == null)
                    throw new InvalidOperationException("Unity could not begin loading the gameplay scene.");
                PendingMode = Mode;
                LastError = null;
                return true;
            }
            catch (Exception exception)
            {
                IsRestarting = false;
                SuspendGameplay();
                return Invalid("Could not restart the game: " + exception.Message);
            }
        }

        public void StopGame()
        {
            if (stoppingGame) return;
            stoppingGame = true;
            try
            {
                intro.End();
                sessionRevision++;
                ClearReward();
                SetGameplayEnabled(false);
                if (stageRunner != null) stageRunner.AbortStage();
                ReturnProjectiles();
                ResumeGameplay();
                SetResult(GameResult.Stopped);
                SetStageState(StageState.BeforeStage);
            }
            finally { stoppingGame = false; }
        }

        private void SetStageState(StageState state)
        {
            if (State == state) return;
            if (state == StageState.AfterStage) StageClearSequence++;
            State = state;
            PublishStageState(state);
        }

        private void PublishStageState(StageState state)
        {
            int revision = sessionRevision;
            Delegate[] listeners = OnStageStateChanged?.GetInvocationList();
            if (listeners == null) return;
            foreach (Action<StageState> listener in listeners)
            {
                // A listener can stop the run; do not deliver the superseded phase afterwards.
                if (State != state || revision != sessionRevision) break;
                listener(state);
            }
        }

        private void SetResult(GameResult result)
        {
            if (Result == result) return;
            Result = result;
            OnResultChanged?.Invoke(result);
        }

        private bool Invalid(string error) { LastError = error; return false; }
        private void OnDisable()
        {
#if UNITY_EDITOR
            if (debugPanel != null) debugPanel.enabled = false;
#endif
            if (Application.isPlaying) StopGame();
            foreach (IPlayerStageSubscriber subscriber in playerSubscribers) subscriber.UnbindStageEvents(this);
            playerSubscribers.Clear();
            OnStageStateChanged -= HandleStageStateChanged;
        }
    }
}
