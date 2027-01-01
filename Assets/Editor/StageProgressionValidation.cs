using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class StageProgressionValidation
    {
        private const string Running = "ProjectU.StageProgressionValidation";
        internal const string Automatic = "ProjectU.StageProgressionValidation.Automatic";
        internal const string SequenceOnly = "ProjectU.StageProgressionValidation.SequenceOnly";
        internal const string DebugPanel = "ProjectU.StageProgressionValidation.DebugPanel";
        internal const string BossIntroOnly = "ProjectU.StageProgressionValidation.BossIntroOnly";
        static StageProgressionValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Stage Progression Validation").AddComponent<StageProgressionValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Stage Progression")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameManager game = UnityEngine.Object.FindFirstObjectByType<GameManager>();
            if (game == null || game.StageRunner == null || game.Stages.Count == 0 || game.Stages.Any(stage => stage == null))
                throw new InvalidOperationException("Saved game flow references are incomplete.");
            if (UnityEngine.Object.FindFirstObjectByType<StageFlowUI>() == null)
                throw new InvalidOperationException("Saved dummy reward UI is missing.");
            SessionState.SetBool(Automatic, false);
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("ProjectU/Validation/Validate Saved Stage Sequence")]
        public static void RunStageSequence()
        {
            SessionState.SetBool(SequenceOnly, true);
            RunSavedScene();
        }

        [MenuItem("ProjectU/Validation/Validate Boss Intro")]
        public static void RunBossIntro()
        {
            SessionState.SetBool(BossIntroOnly, true);
            RunSavedScene();
        }

        public static void RunSavedScene()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            SessionState.SetBool(Automatic, true);
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("ProjectU/Validation/Validate Editor Debug Panel")]
        public static void RunDebugPanel()
        {
            SessionState.SetBool(DebugPanel, true);
            RunSavedScene();
        }

        public static void CompilePlayerScripts()
        {
            const string path = "Logs/DistributedStageSubscribers_20261106/PlayerScripts";
            System.IO.Directory.CreateDirectory(path);
            var settings = new ScriptCompilationSettings
            {
                group = BuildTargetGroup.Standalone,
                target = BuildTarget.StandaloneWindows64,
                options = ScriptCompilationOptions.None
            };
            ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, path);
            if (result.assemblies == null || !result.assemblies.Any(path => System.IO.Path.GetFileName(path) == "Assembly-CSharp.dll") ||
                !result.assemblies.Any(path => System.IO.Path.GetFileName(path) == "AYellowpaper.SerializedCollections.dll"))
                throw new InvalidOperationException("Player scripts did not compile.");
            Debug.Log("STAGE PLAYER SCRIPT COMPILATION PASSED: " + result.assemblies.Count + " assemblies.");
        }

        internal static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(DebugPanel, false);
            SessionState.SetBool(SequenceOnly, false);
            SessionState.SetBool(BossIntroOnly, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }

    [DefaultExecutionOrder(-300)]
    public sealed class StageProgressionValidationDriver : MonoBehaviour
    {
        private readonly List<StageData> fixtures = new List<StageData>();
        private GameManager game;
        private StageRunner runner;
        private PlayerMortal player;
        private Mortal health;
        private StageFlowUI ui;
        private StageFlowInputProbe probe;
        private Keyboard debugKeyboard;
        private InputSettings.UpdateMode previousInputUpdate;
        private InputSettings.BackgroundBehavior previousInputBackground;
        private InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
        private bool f8Held;
        private int checks;
        private double deadline;

        private IEnumerator Start()
        {
            deadline = EditorApplication.timeSinceStartup + 100d;
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator tests = SessionState.GetBool(StageProgressionValidation.DebugPanel, false) ? ValidateDebugPanel() :
                SessionState.GetBool(StageProgressionValidation.Automatic, false) ? ValidateSavedScene() : Validate();
            while (true)
            {
                bool more; object current = null;
                try
                {
                    if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Stage validation timed out.");
                    more = tests.MoveNext();
                    if (more) current = tests.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    Cleanup(); StageProgressionValidation.Finish(1); yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("STAGE PROGRESSION VALIDATION PASSED: " + checks + " checks.");
            Cleanup(); StageProgressionValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            game = FindFirstObjectByType<GameManager>();
            runner = game.StageRunner;
            player = FindFirstObjectByType<PlayerMortal>();
            health = player.GetComponent<Mortal>();
            ui = FindFirstObjectByType<StageFlowUI>();
            probe = gameObject.AddComponent<StageFlowInputProbe>();
            probe.Reader = player.GetComponent<PlayerInputReader>();
            var observedStates = new List<StageState>();
            bool statesMatchEvents = true;
            Action<StageState> stateListener = state => { observedStates.Add(state); statesMatchEvents &= game.State == state; };
            game.OnStageStateChanged += stateListener;
            int damageEvents = 0;
            Action<int, GameObject> damageListener = (amount, attacker) => damageEvents++;
            health.OnDamaged += damageListener;
            Check(health.IsInvincible, "initial BeforeStage protection is applied without a test override");
            Check(player.GetComponents<Mortal>().Length == 1 && health is PlayerMortal,
                "saved player has exactly one Mortal instance using the PlayerMortal subtype");
            var stageHandlers = ((Delegate)typeof(GameManager).GetField("OnStageStateChanged", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game)).GetInvocationList();
            var stageTargets = stageHandlers.Select(handler => handler.Target).ToArray();
            Check(stageTargets.Contains(player.GetComponent<PlayerController>()) && stageTargets.Contains(player.GetComponent<PlayerMotor>()) &&
                stageTargets.Contains(player.GetComponent<PlayerCombat>()) && stageTargets.Contains(player.GetComponent<PlayerAnimationBase>()) &&
                stageTargets.Contains(player.GetComponent<PlayerInputReader>()) && stageTargets.Contains(player),
                "player components subscribe their own handlers directly to the stage event");
            Check(player.GetComponent<Combatant>().ActionContainer.OwnedActions.All(action => stageTargets.Contains(action)),
                "each player action owns its own stage reset subscription");
            int protectedHP = health.HP;
            health.TakeDamage(int.MaxValue, null);
            Check(health.HP == protectedHP && !health.isDead && damageEvents == 0, "BeforeStage ignores lethal damage and damage notifications");
            game.enabled = false;
            Check(!health.IsInvincible, "disabled manager releases its stage protection to the original saved value");
            game.enabled = true;
            Check(health.IsInvincible && observedStates.Last() == StageState.BeforeStage,
                "manager reenable publishes current stage and restores preparation protection");
            Check(Enum.GetNames(typeof(StageState)).SequenceEqual(new[] { "BeforeStage", "OnStage", "AfterStage" }), "only three game phases exist");
            Check(game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0, "manual validation starts idle");
            Check(runner.SpawnManager != null && player != null, "saved runner and player references");
            Check(FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length == 0, "no saved enemies");
            StageData source = game.Stages[0];
            string serializedSource = EditorJsonUtility.ToJson(source);
            yield return null;
            for (int frame = 0; frame < 8; frame++) yield return null;
            Check(runner.RemainingEnemyCount == 0 && game.State == StageState.BeforeStage, "waiting never spawns the first wave automatically");
            Vector3 startPosition = player.transform.position;
            probe.Move = Vector2.right;
            for (int frame = 0; frame < 8; frame++) yield return null;
            probe.Move = Vector2.zero;
            Check(Vector3.Distance(startPosition, player.transform.position) > 0.25f, "real Controller and Motor allow movement in BeforeStage");
            Capture("BeforeStage");
            var disabledUIObject = new GameObject("Disabled UI Fixture");
            disabledUIObject.SetActive(false);
            var disabledCanvas = Instantiate(ui.Canvas.gameObject);
            disabledCanvas.transform.SetParent(disabledUIObject.transform, false);
            var disabledUI = disabledUIObject.AddComponent<StageFlowUI>();
            EditorUtility.CopySerialized(ui, disabledUI);
            var disabledView = new SerializedObject(disabledUI);
            var viewField = disabledView.GetIterator();
            while (viewField.NextVisible(true))
            {
                if (viewField.propertyType != SerializedPropertyType.ObjectReference) continue;
                var original = viewField.objectReferenceValue;
                var originalTransform = original is GameObject node ? node.transform : (original as Component)?.transform;
                if (originalTransform == null || !originalTransform.IsChildOf(ui.Canvas.transform)) continue;
                string path = AnimationUtility.CalculateTransformPath(originalTransform, ui.Canvas.transform);
                var copy = path.Length == 0 ? disabledCanvas.transform : disabledCanvas.transform.Find(path);
                viewField.objectReferenceValue = original is GameObject ? (UnityEngine.Object)copy.gameObject : copy.GetComponent(original.GetType());
            }
            disabledView.ApplyModifiedPropertiesWithoutUndo();
            disabledUI.enabled = false;
            disabledUIObject.SetActive(true);
            Check(disabledUI.Canvas != null && !disabledUI.Canvas.gameObject.activeInHierarchy,
                "presenter disabled before Awake hides its assigned scene Canvas");
            Destroy(disabledUIObject);

            StageData waveStage = Stage(new WaveData(1, Group(2), Group(2)), new WaveData(0, Group(2)), new WaveData(999, Group(1)));
            int cleared = 0, countNotifications = 0;
            Action clearListener = () => cleared++;
            Action<int> countListener = value => countNotifications++;
            runner.OnStageCleared += clearListener;
            runner.OnRemainingEnemyCountChanged += countListener;
            Check(runner.TryBeginStage(waveStage), "begin first wave through actual spawner");
            Check(runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 4, "entire first batch is tracked");
            EnemyAI[] first = Enemies();
            foreach (EnemyAI enemy in first) enemy.enabled = false;
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.RemainingEnemyCount == 4 && runner.CurrentWaveIndex == 0, "temporary AI disable preserves survivors");
            Check(!runner.TryBeginStage(source), "running stage cannot be replaced");
            first[0].GetComponent<Mortal>().Dead(player.gameObject);
            first[0].GetComponent<Mortal>().Dead(player.gameObject);
            Check(runner.RemainingEnemyCount == 3, "duplicate death removes the victim once rather than the attacker");
            first[1].GetComponent<Mortal>().Dead();
            first[2].GetComponent<Mortal>().Dead();
            Check(runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 1, "death callbacks do not spawn reentrantly");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.CurrentWaveIndex == 1 && runner.RemainingEnemyCount == 3, "threshold equality starts next wave including carryover");
            for (int frame = 0; frame < 240 && first[0].gameObject.activeSelf; frame++) yield return null;
            Check(first[0] != null && !first[0].gameObject.activeSelf && runner.IsRunning && runner.RemainingEnemyCount == 3,
                "dead enemies remain inactive and owned until the stage ends");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.CurrentWaveIndex == 2 && runner.RemainingEnemyCount == 1, "zero threshold advances with no survivors");
            Check(cleared == 0 && runner.IsRunning && !runner.HasPendingWave, "final wave ignores its threshold and waits for zero");
            EnemyAI final = Enemies().Single();
            final.gameObject.SetActive(false);
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.RemainingEnemyCount == 1, "inactive living object remains tracked");
            final.gameObject.SetActive(true);
            Destroy(final.gameObject);
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(runner.IsComplete && cleared == 1 && runner.RemainingEnemyCount == 0, "external destruction clears final wave once");
            for (int frame = 0; frame < 240 && first[0] != null; frame++) yield return null;
            Check(first.Take(3).All(enemy => enemy == null) && FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0,
                "stage clearance destroys the whole corpse batch after outstanding death fades");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(cleared == 1 && countNotifications >= 4, "clear is idempotent and count changes are published");

            EnemySpawner[] spawners = runner.SpawnManager.Spawners.ToArray();
            foreach (EnemySpawner spawner in spawners) spawner.enabled = false;
            Check(!runner.TryBeginStage(waveStage), "missing active spawners fail the initial wave");
            Check(runner.HasPendingWave && runner.CurrentWaveIndex == -1 && runner.RemainingEnemyCount == 0,
                "failed initial wave leaves index and count untouched");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.HasPendingWave && !runner.TryRetrySpawn(), "no automatic retry and explicit failure remains stable");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = true;
            Check(runner.TryRetrySpawn() && runner.RemainingEnemyCount == 4, "explicit retry commits the pending initial wave");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = false;
            foreach (EnemyAI enemy in Enemies().Take(3)) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.HasPendingWave && runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 1,
                "failed later wave preserves prior wave index and survivor");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = true;
            Check(runner.TryRetrySpawn() && runner.CurrentWaveIndex == 1 && runner.RemainingEnemyCount == 3,
                "later retry adds enemies without losing carryover");
            runner.AbortStage();
            Check(!runner.IsRunning && !runner.IsComplete && runner.RemainingEnemyCount == 0 && cleared == 1, "abort cleans ownership without clearing a stage");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(Enemies().Length == 0, "abort destroys only its owned surviving objects");
            Check(FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0,
                "abort also destroys the stage's dead and inactive enemies");
            runner.OnStageCleared -= clearListener;
            runner.OnRemainingEnemyCountChanged -= countListener;

            StageData oneWave = Stage(new WaveData(0, Group(1)));
            ConfigureGame(oneWave, oneWave);
            int resets = 0, rewards = 0, ultimateGauge = 75;
            bool resetsObserveCleanup = true;
            Action<StageState> resetListener = state =>
            {
                if (state != StageState.AfterStage) return;
                resets++; ultimateGauge = 0;
                resetsObserveCleanup &= game.State == StageState.AfterStage &&
                    FindObjectsByType<ProjectilePool>(FindObjectsSortMode.None).All(value => value.ActiveCount == 0);
            };
            Action<long> rewardListener = id => rewards++;
            game.OnStageStateChanged += resetListener;
            game.OnRewardRequested += rewardListener;
            Time.timeScale = 0.5f;
            Check(game.TryStartStage(), "game starts first configured stage");
            Check(game.CurrentStageIndex == 0 && game.State == StageState.OnStage, "game owns stage progression state");
            Check(!health.IsInvincible && observedStates.Last() == StageState.OnStage, "OnStage event removes preparation invincibility");
            health.TakeDamage(12, null);
            Check(health.HP == protectedHP - 12 && damageEvents == 1, "OnStage receives actual damage and publishes damage once");
            Check(health.TryRestoreHealth(player.GetComponent<PlayerStat>().MaxHealth), "damage probe restores the living player's fixture HP");
            Check(!game.TryStartStage(), "duplicate game start is rejected");
            foreach (EnemyAI enemy in Enemies()) enemy.enabled = false;
            PlayerCombat combat = player.GetComponent<PlayerCombat>();
            ActionBase grenade = combat.GetAction(PlayerActionSlot.Skill1);
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "real grenade action accepted before stage clear");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(grenade.CooldownRemaining > 0f, "real action has an earned cooldown");
            for (int frame = 0; frame < 130 && grenade.IsActive; frame++) yield return null;
            Check(!grenade.IsActive, "grenade recovery completes before next action");
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "primary fire consumes real ammo");
            for (int frame = 0; frame < 3; frame++) yield return null;
            int ammo = combat.CurrentAmmo;
            Check(ammo == combat.MaxAmmo - 1, "primary shot reduced magazine");
            for (int frame = 0; frame < 40 && combat.GetAction(PlayerActionSlot.PrimaryFire).IsActive; frame++) yield return null;
            Check(combat.TryReload() && combat.IsReloading, "reload is active when stage clears");
            ProjectilePool pool = FindFirstObjectByType<ProjectilePool>();
            ProjectileAttackData grenadeData = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/SoldierGrenadeAttack.asset");
            Check(pool.Spawn(grenadeData.ProjectilePrefab, player.gameObject, new Vector3(0f, 8f, 0f), Vector3.up,
                grenadeData.Speed, grenadeData.Lifetime) != null, "hazard exists before stage cleanup");
            health.IsInvincible = false;
            health.TakeDamage(37, null);
            Check(health.HP == player.GetComponent<PlayerStat>().MaxHealth - 37, "player carries damage during stage");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.State == StageState.AfterStage && game.CurrentStageIndex == 0, "stage clear enters reward wait");
            Check(health.IsInvincible && observedStates.Last() == StageState.AfterStage, "AfterStage event restores player invincibility");
            protectedHP = health.HP;
            int damagesBeforeReward = damageEvents;
            health.TakeDamage(int.MaxValue, null);
            Check(health.HP == protectedHP && damageEvents == damagesBeforeReward && !health.isDead,
                "AfterStage reward modal rejects lethal damage");
            int resetsBeforeReenable = resets;
            int eventsBeforeReenable = observedStates.Count;
            player.enabled = false;
            player.enabled = true;
            Check(health.IsInvincible && player.GetComponent<Combatant>().IsGameplayBlocked,
                "reenabled player policy synchronizes AfterStage protection and modal input gate");
            Check(resets == resetsBeforeReenable && observedStates.Count == eventsBeforeReenable,
                "policy reenable does not emit a stage transition");
            Check(resets == 1 && rewards == 1 && ultimateGauge == 0, "reset and future gauge extension run before one reward request");
            Check(health.HP == player.GetComponent<PlayerStat>().MaxHealth && combat.CurrentAmmo == combat.MaxAmmo,
                "entering AfterStage restores HP and fills the magazine before reward selection");
            Check(grenade.CooldownRemaining == 0f && grenade.Phase == ActionPhase.Ready, "stage clear resets cooldown and locks");
            Check(!combat.IsReloading, "stage clear cancels the pending reload");
            Check(pool.ActiveCount == 0 && Time.timeScale == 0.5f, "projectiles returned while reward preserves world time");
            Check(player.GetComponent<Combatant>().IsGameplayBlocked && !grenade.TryStart(), "gameplay gate rejects direct actions during reward");
            Check(ui.IsRewardVisible && ui.RewardButton.interactable, "actual reward button is visible and selectable");
            Check(player.GetComponent<PlayerController>().BufferedAction == PlayerActionSlot.None &&
                !player.GetComponent<PlayerMotor>().IsDashing, "modal clears buffered input and dash movement");
            Capture("AfterStage-Reward");
            startPosition = player.transform.position;
            probe.Move = Vector2.right;
            float rewardWorldTime = Time.time;
            for (int frame = 0; frame < 8; frame++) yield return null;
            Check(Vector3.Distance(startPosition, player.transform.position) < 0.05f && Time.time > rewardWorldTime,
                "reward blocks player movement while world time continues");
            probe.Move = Vector2.zero;
            PlayerInputReader reader = player.GetComponent<PlayerInputReader>();
            reader.enabled = false;
            reader.enabled = true;
            Check(Cursor.lockState == CursorLockMode.None, "reader reactivation cannot capture cursor during reward");
            long firstRewardId = game.PendingRewardId;
            AugmentationBase firstRewardCard = game.RewardChoices[0];
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(rewards == 1 && game.CurrentStageIndex == 0, "reward wait never advances on elapsed time");
            Check(!game.TrySelectReward(firstRewardId + 1, firstRewardCard), "wrong reward completion token rejected");
            ClickReward();
            Check(!ui.RewardButton.interactable && !game.TrySelectReward(firstRewardId, firstRewardCard), "real UI submits reward completion only once");
            Check(game.CurrentStageIndex == 0, "reward callback queues rather than recursively starts the stage");
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.State == StageState.BeforeStage && game.CurrentStageIndex == 1 && runner.RemainingEnemyCount == 0,
                "reward completion prepares next stage without spawning");
            Check(Time.timeScale == 0.5f && !player.GetComponent<Combatant>().IsGameplayBlocked, "resume restores previous time scale and gameplay gate");
            Check(health.IsInvincible && observedStates.Last() == StageState.BeforeStage, "reward completion keeps BeforeStage invulnerable");
            Check(!ui.IsRewardVisible && (bool)typeof(PlayerInputReader).GetField("suppressPrimaryFire", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(reader),
                "reward closes and its selection click cannot also shoot");
            Check(!game.TrySelectReward(firstRewardId, firstRewardCard), "prior-stage completion cannot affect the next stage");
            for (int frame = 0; frame < 8; frame++) yield return null;
            Check(runner.RemainingEnemyCount == 0, "next stage waits indefinitely for a fresh start interaction");
            yield return probe.WaitForStarter();
            probe.PlaceNearStarter();
            yield return probe.HoldInteract(probe.StartButton.HoldDuration);
            Check(game.State == StageState.OnStage && runner.RemainingEnemyCount == 1, "central hold starts the prepared next stage");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.State == StageState.AfterStage && game.PendingRewardId != firstRewardId, "last stage also has its own reward request");
            Check(!game.TrySelectReward(firstRewardId, firstRewardCard), "stale reward token cannot finish a newer request");
            long canceledReward = game.PendingRewardId;
            AugmentationBase canceledCard = game.RewardChoices[0];
            ui.enabled = false;
            Check(!game.IsChoosingReward && game.State == StageState.AfterStage && !player.GetComponent<Combatant>().IsGameplayBlocked,
                "presenter teardown releases input and preserves AfterStage");
            startPosition = player.transform.position;
            probe.Move = Vector2.right;
            for (int frame = 0; frame < 8; frame++) yield return null;
            probe.Move = Vector2.zero;
            Check(Vector3.Distance(startPosition, player.transform.position) > 0.1f, "real movement is allowed in AfterStage outside reward selection");
            Check(health.IsInvincible, "AfterStage protection remains active outside the reward modal");
            protectedHP = health.HP;
            health.TakeDamage(20, null);
            Check(health.HP == protectedHP, "freely moving AfterStage player ignores actual damage");
            Check(!game.TrySelectReward(canceledReward, canceledCard), "canceled reward token is rejected");
            ui.enabled = true;
            probe.Interact = true;
            yield return null;
            probe.Interact = false;
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(ui.IsRewardVisible && game.IsChoosingReward && game.PendingRewardId != canceledReward, "AfterStage interaction reopens reward with a fresh token");
            ClickReward();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.Result == GameResult.Won && game.State == StageState.BeforeStage && resets == 2 && rewards == 3,
                "last reward returns BeforeStage and records final victory once");
            Check(!player.GetComponent<Combatant>().IsGameplayBlocked && !game.TryStartStage(), "victory allows free movement but cannot start beyond configured stages");
            Check(health.IsInvincible, "final victory retains BeforeStage protection");
            Check(resetsObserveCleanup, "stage observers receive AfterStage after world projectile cleanup");
            game.StopGame();
            Check(game.Result == GameResult.Stopped && Time.timeScale == 0.5f && runner.RemainingEnemyCount == 0, "stop releases suspension and clears stage ownership");
            Check(!game.TrySelectReward(firstRewardId, firstRewardCard), "stopped run rejects old rewards");

            ConfigureGame(oneWave);
            Check(game.TryStartStage(), "placeholder reward game starts");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 7; frame++) yield return null;
            Check(game.State == StageState.AfterStage && game.Result == GameResult.None && ui.IsRewardVisible,
                "dummy reward never completes itself on elapsed time");
            long interruptedReward = game.PendingRewardId;
            AugmentationBase interruptedCard = game.RewardChoices[0];
            game.StopGame();
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(!ui.IsRewardVisible && !game.TrySelectReward(interruptedReward, interruptedCard), "stop closes reward UI and invalidates its token");

            foreach (EnemySpawner spawner in spawners) spawner.enabled = false;
            int eventsBeforeFailure = observedStates.Count;
            Check(!game.TryStartStage() && game.IsSpawnFailed, "game reports initial spawn failure");
            Check(health.IsInvincible && observedStates.Count == eventsBeforeFailure, "failed initial spawn preserves protection without emitting a fake phase change");
            Check(Time.timeScale == 0.5f && runner.CurrentWaveIndex == -1 && game.State == StageState.BeforeStage &&
                !player.GetComponent<Combatant>().IsGameplayBlocked, "initial spawn failure preserves free BeforeStage movement");
            Check(!game.TryStartStage(), "pending first wave requires explicit retry rather than duplicate start");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = true;
            probe.PlaceNearStarter();
            yield return null;
            Check(!probe.StartButton.IsAvailable, "pending first-wave failure releases G for the retry path");
            probe.Interact = true;
            yield return null;
            yield return null;
            Check(game.State == StageState.OnStage && Time.timeScale == 0.5f, "a fresh G press retries the pending first wave");
            Check(!health.IsInvincible, "successful first-wave retry removes protection through the OnStage event");
            for (int frame = 0; frame < 3; frame++) yield return null;
            ActionBase skill = combat.GetAction(PlayerActionSlot.Skill2);
            Check(combat.TryStartAction(PlayerActionSlot.Skill2) && skill.Phase == ActionPhase.Windup, "pending action exists before manual stop");
            game.StopGame();
            Check(skill.Phase == ActionPhase.Ready && combat.GetComponent<PlayerController>().BufferedAction == PlayerActionSlot.None,
                "manual stop clears accepted actions and buffered input");
            for (int frame = 0; frame < 3; frame++) yield return null;

            Action<int> stopOnWave = index => game.StopGame();
            runner.OnWaveStarted += stopOnWave;
            Check(!game.TryStartStage() && game.Result == GameResult.Stopped && runner.RemainingEnemyCount == 0,
                "stop from a wave listener cannot resurrect the run");
            runner.OnWaveStarted -= stopOnWave;
            for (int frame = 0; frame < 3; frame++) yield return null;

            Action<GameResult> stopOnResult = result => { if (result == GameResult.None) game.StopGame(); };
            game.OnResultChanged += stopOnResult;
            Check(!game.TryStartStage() && game.Result == GameResult.Stopped && runner.RemainingEnemyCount == 0,
                "stop from result listener cannot start a new stage reentrantly");
            game.OnResultChanged -= stopOnResult;
            Action<StageState> stopOnState = state => { if (state == StageState.OnStage) game.StopGame(); };
            game.OnStageStateChanged += stopOnState;
            Check(!game.TryStartStage() && game.Result == GameResult.Stopped && runner.RemainingEnemyCount == 0,
                "stop from phase listener cannot report a successful start");
            game.OnStageStateChanged -= stopOnState;
            for (int frame = 0; frame < 3; frame++) yield return null;

            ConfigureGame(Stage(new WaveData(0, Group(1)), new WaveData(0, Group(1))));
            Check(game.TryStartStage(), "later-wave failure fixture starts");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = false;
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.State == StageState.OnStage && game.IsSpawnFailed && runner.CurrentWaveIndex == 0,
                "later-wave failure keeps OnStage and the committed wave index");
            Check(Time.timeScale == 0f && player.GetComponent<Combatant>().IsGameplayBlocked,
                "later-wave failure suspends existing combat for explicit recovery");
            var stageView = new SerializedObject(ui);
            var retryPanel = (GameObject)stageView.FindProperty("retryPanel").objectReferenceValue;
            var stageStatus = (Text)stageView.FindProperty("status").objectReferenceValue;
            Check(retryPanel.activeInHierarchy && stageStatus.text == $"STAGE {game.CurrentStageIndex + 1} / {game.Stages.Count}",
                "spawn failure opens the retry panel and retains the stage-only display");
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.IsSpawnFailed && !runner.IsComplete, "empty survivors during failed spawn cannot clear or auto-retry");
            foreach (EnemySpawner spawner in spawners) spawner.enabled = true;
            int eventsBeforeRetry = observedStates.Count;
            Check(game.TryRetrySpawn() && runner.CurrentWaveIndex == 1 && runner.RemainingEnemyCount == 1 && Time.timeScale == 0.5f,
                "later-wave retry restores previous time and commits pending wave");
            Check(!health.IsInvincible && observedStates.Count == eventsBeforeRetry, "same-stage retry restores input without publishing a new stage phase");
            Check(!player.GetComponent<Combatant>().IsGameplayBlocked, "successful later-wave retry restores gameplay input");
            yield return null;
            Check(!retryPanel.activeInHierarchy && stageStatus.text == $"STAGE {game.CurrentStageIndex + 1} / {game.Stages.Count}",
                "wave start hides the retry panel without changing the stage-only display");
            game.StopGame();
            for (int frame = 0; frame < 3; frame++) yield return null;
            ConfigureGame(oneWave);

            int rewardsBeforeResetStop = rewards;
            Action<StageState> stopOnReset = state => { if (state == StageState.AfterStage) game.StopGame(); };
            game.OnStageStateChanged += stopOnReset;
            Check(game.TryStartStage(), "reset-listener stop fixture starts");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            game.OnStageStateChanged -= stopOnReset;
            Check(game.Result == GameResult.Stopped && game.State == StageState.BeforeStage && !game.IsChoosingReward &&
                rewards == rewardsBeforeResetStop && runner.RemainingEnemyCount == 0,
                "stop inside subscribed reset cancels superseded AfterStage and grants no reward");

            Check(game.TryStartStage(), "disabled-action subscription fixture starts");
            foreach (EnemyAI enemy in Enemies()) enemy.enabled = false;
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "fixture earns a real grenade cooldown");
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(grenade.CooldownRemaining > 0f, "cooldown exists before action unsubscribe");
            PlayerAnimationBase animation = player.GetComponent<PlayerAnimationBase>();
            animation.enabled = false;
            grenade.Enabled = false;
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(grenade.CooldownRemaining > 0f && game.State == StageState.AfterStage,
                "disabled action receives no hidden aggregate reset");
            grenade.Enabled = true;
            Check(grenade.CooldownRemaining == 0f && grenade.Phase == ActionPhase.Ready,
                "reenabled action catches up its missed clear exactly once");
            Check(game.CancelRewardSelection(game.PendingRewardId), "fixture releases reward input gate");
            for (int frame = 0; frame < 2; frame++) yield return null;
            Check(!ui.IsRewardVisible && game.State == StageState.AfterStage,
                "canceling a reward closes the presenter without a phase event");
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "fixture spends ammo after the clear for a later reload");
            ActionBase primaryFire = combat.GetAction(PlayerActionSlot.PrimaryFire);
            for (int frame = 0; frame < 40 && primaryFire.IsActive; frame++) yield return null;
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "free AfterStage can earn a new cooldown");
            for (int frame = 0; frame < 3; frame++) yield return null;
            grenade.Enabled = false;
            grenade.Enabled = true;
            Check(grenade.CooldownRemaining > 0f, "same-clear action reenable preserves newly earned cooldown");
            Check(combat.TryReload() && combat.IsReloading, "live reload starts while animation has a missed clear");
            animation.enabled = true;
            for (int frame = 0; frame < 12; frame++) yield return null;
            Animator animator = player.GetComponentInChildren<Animator>();
            int reloadState = Animator.StringToHash("Reloading");
            Check(animator.GetCurrentAnimatorStateInfo(1).shortNameHash == reloadState ||
                animator.GetNextAnimatorStateInfo(1).shortNameHash == reloadState,
                "animation catches up its missed clear before restoring the newer live reload visual");
            game.StopGame();
            for (int frame = 0; frame < 3; frame++) yield return null;

            int rewardsBeforeDeath = rewards, resetsBeforeDeath = resets;
            Check(game.TryStartStage(), "death-priority fixture starts");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            health.Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.Result == GameResult.Lost && rewards == rewardsBeforeDeath && resets == resetsBeforeDeath,
                "same-frame player death wins over clear and grants no recovery or reward");
            Check(health.isDead && health.HP == 0 && !health.TryRestoreHealth(100), "stage health recovery cannot revive player");
            Check(!game.TryStartStage() && !game.TryRetrySpawn(), "dead player cannot restart or retry");
            game.enabled = false;
            Check(Time.timeScale == 0.5f && game.Result == GameResult.Stopped, "manager disable releases its time-scale suspension");
            Check(EditorJsonUtility.ToJson(source) == serializedSource, "runtime progression preserves shared stage asset data");
            Check(statesMatchEvents && observedStates.Contains(StageState.BeforeStage) && observedStates.Contains(StageState.OnStage) &&
                observedStates.Contains(StageState.AfterStage), "stage event always reports the actual published phase");
            game.OnStageStateChanged -= resetListener;
            game.OnRewardRequested -= rewardListener;
            game.OnStageStateChanged -= stateListener;
            health.OnDamaged -= damageListener;
        }

        private IEnumerator ValidateSavedScene()
        {
            game = FindFirstObjectByType<GameManager>();
            runner = game.StageRunner;
            player = FindFirstObjectByType<PlayerMortal>();
            health = player.GetComponent<Mortal>();
            ui = FindFirstObjectByType<StageFlowUI>();
            probe = gameObject.AddComponent<StageFlowInputProbe>();
            probe.Reader = player.GetComponent<PlayerInputReader>();
            health.IsInvincible = true;
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.State == StageState.BeforeStage && game.CurrentStageIndex == 0 && runner.RemainingEnemyCount == 0,
                "saved SampleScene waits for interaction with no enemies");
            Check(game.Stages.Count == StageSetup.DefaultStagePaths.Length &&
                game.Stages.All(stage => stage != null && stage.TryValidate(out _)) &&
                game.Stages.Select(stage => AssetDatabase.GetAssetPath(stage)).SequenceEqual(StageSetup.DefaultStagePaths),
                "saved stages are valid and registered in campaign order");
            StageData vanguardStage = game.Stages.Last();
            Check(vanguardStage.PlayBossIntro && Mathf.Approximately(vanguardStage.BossSpawnDelay, 3f) &&
                Mathf.Approximately(vanguardStage.BossClearDelay, 4f) &&
                game.Stages.Take(game.Stages.Count - 1).All(stage => !stage.PlayBossIntro && stage.BossClearDelay == 0f) &&
                vanguardStage.Waves.Count == 1 && vanguardStage.Waves[0].SpawnGroups.Count == 1 &&
                vanguardStage.Waves[0].SpawnGroups[0].Enemies.Count == 1 &&
                vanguardStage.Waves[0].SpawnGroups[0].Enemies[0].EnemyType == EnemyType.Vanguard &&
                vanguardStage.Waves[0].SpawnGroups[0].Enemies[0].Count == 1 &&
                vanguardStage.Waves[0].SpawnGroups[0].Location == EnemySpawnGroup.SpawnLocation.ArenaCenter,
                "only VanguardTestStage has boss cinematics and one Vanguard assigned to the arena center");
            if (SessionState.GetBool(StageProgressionValidation.BossIntroOnly, false))
            {
                IEnumerator lifecycle = ValidateBossIntroLifecycle(vanguardStage);
                while (lifecycle.MoveNext()) yield return lifecycle.Current;
                yield break;
            }
            if (SessionState.GetBool(StageProgressionValidation.SequenceOnly, false))
            {
                IEnumerator sequence = PlaySavedStages(0);
                while (sequence.MoveNext()) yield return sequence.Current;
                yield break;
            }
            Check(ui != null && !ui.IsRewardVisible && !player.GetComponent<Combatant>().IsGameplayBlocked, "saved UI leaves preparation freely controllable");
            InputAction interaction = (InputAction)typeof(PlayerInputReader).GetField("interact", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(probe.Reader);
            Check(interaction.bindings.Any(binding => binding.path == "<Keyboard>/g"), "start interaction is bound to G without changing skill keys");
            Check(!typeof(StageFlowUI).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Any(field => field.FieldType == typeof(PlayerInputReader) || field.FieldType == typeof(PlayerCombat)),
                "stage presenter has no player input or combat dependency");
            Check(new SerializedObject(ui).FindProperty("input") == null,
                "stage presenter exposes no saved player input reference");
            PlayerController controller = player.GetComponent<PlayerController>();
            Check(new SerializedObject(controller).FindProperty("game") == null,
                "controller needs no new Inspector game binding");
            GameStarter starter = FindFirstObjectByType<GameStarter>();
            ButtonTrigger button = probe.StartButton;
            PlayerInteraction playerInteraction = player.GetComponent<PlayerInteraction>();
            PlayerHUD hud = player.GetComponent<PlayerHUD>();
            var prompt = hud.Canvas.GetComponentInChildren<InteractionPrompt>().GetComponent<UnityEngine.UI.Text>();
            var starterSettings = new SerializedObject(starter);
            var body = (Transform)starterSettings.FindProperty("deviceBody").objectReferenceValue;
            var bodyCollider = (Collider)starterSettings.FindProperty("bodyCollider").objectReferenceValue;
            float travelDuration = starterSettings.FindProperty("travelDuration").floatValue;
            MeshFilter[] meshes = starter.GetComponentsInChildren<MeshFilter>();
            MeshRenderer[] renderers = starter.GetComponentsInChildren<MeshRenderer>();
            const string devicePath = "Assets/Environment/Central Start Device/Central Start Device";
            Material deviceMaterial = AssetDatabase.LoadAssetAtPath<Material>(devicePath + ".mat");
            Check(starter.transform.position == Vector3.zero && meshes.Length > 0 &&
                meshes.All(mesh => AssetDatabase.GetAssetPath(mesh.sharedMesh) == devicePath + ".fbx") &&
                renderers.All(renderer => renderer.sharedMaterial == deviceMaterial) &&
                deviceMaterial != null && deviceMaterial.shader.name == "Toon/Toon" && deviceMaterial.GetTexture("_MainTex") != null &&
                deviceMaterial.GetTexture("_NormalMap") != null && deviceMaterial.GetTexture("_Set_HighColorMask") != null,
                "the saved device uses the imported FBX and its textured toon material");
            var bodyRenderer = renderers.Single(renderer => renderer.name == "DeviceBody");
            var frameRenderer = renderers.Single(renderer => renderer.name == "DeviceFrame");
            Bounds frameBounds = frameRenderer.bounds;
            bool FrameIsFixed() => frameRenderer.enabled && frameRenderer.gameObject.activeInHierarchy &&
                frameRenderer.bounds == frameBounds;
            Check(body == bodyRenderer.transform && bodyCollider != null && bodyCollider.transform == body &&
                !frameRenderer.transform.IsChildOf(body) && frameBounds.min.y >= -0.001f && frameBounds.max.y > 0f,
                "only DeviceBody owns the moving collider and DeviceFrame sits independently on the floor");
            Check(bodyCollider.enabled && !bodyCollider.isTrigger &&
                button.IsAvailable && button.TriggerRange is SphereCollider { radius: 3f } &&
                button.InputMode == ButtonTriggerInputMode.Hold && button.HoldDuration == 1f,
                "the device starts raised and solid with the saved three-meter, one-second hold range");
            Vector3 raisedPosition = body.position;
            float retractDistance = starterSettings.FindProperty("retractDistance").floatValue;
            Check(button.OnTriggered.GetPersistentEventCount() == 1 && button.OnTriggered.GetPersistentTarget(0) == starter &&
                button.OnTriggered.GetPersistentMethodName(0) == nameof(GameStarter.StartGame),
                "the saved button event targets the central GameStarter");
            Check(!button.Contains(playerInteraction.InteractionPosition) && !prompt.enabled,
                "the player spawns outside the range and the central prompt is hidden");
            yield return probe.HoldInteract(button.HoldDuration);
            Check(game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0,
                "G held outside the range cannot start combat");
            probe.Move = Vector2.up;
            for (int frame = 0; frame < 90 && !button.Contains(playerInteraction.InteractionPosition); frame++) yield return null;
            probe.Move = Vector2.zero;
            yield return null;
            yield return null;
            Check(button.Contains(playerInteraction.InteractionPosition) && playerInteraction.CurrentButton == button &&
                prompt.enabled && prompt.text.Contains("길게 누르기"), "walking into range shows the hold instructions");
            Check(game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0,
                "range entry does not start combat");
            Check(!hud.Canvas.transform.Find("Crosshair").gameObject.activeSelf && !prompt.raycastTarget,
                "the center prompt is readable and does not intercept input");
            Check(!hud.Canvas.transform.Find("Safe Area/Interaction Prompt").gameObject.activeSelf,
                "the approach instruction hides once the center prompt is visible");
            Capture("Central-Device-Ready", hud.Canvas);
            probe.InteractHeld = true;
            probe.Interact = true;
            yield return new WaitForSeconds(button.HoldDuration * 0.4f);
            Check(game.State == StageState.BeforeStage && playerInteraction.IsHolding && prompt.text.Contains("%"),
                "a partial hold shows progress and keeps the stage ready");
            Capture("Central-Device-Holding", hud.Canvas);
            probe.InteractHeld = false;
            yield return new WaitForSeconds(button.HoldDuration);
            Check(game.State == StageState.BeforeStage && playerInteraction.HoldProgress == 0f,
                "releasing early resets progress and does not start combat");
            controller.enabled = false;
            yield return probe.HoldInteract(button.HoldDuration);
            Check(game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0,
                "enabled UI cannot execute G while the controller is disabled");
            controller.enabled = true;
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(game.State == StageState.BeforeStage,
                "controller reenable does not replay an ignored interaction");
            game.enabled = false;
            yield return probe.HoldInteract(button.HoldDuration);
            Check(runner.RemainingEnemyCount == 0, "unbound controller cannot start a disabled game");
            game.enabled = true;
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0,
                "manager rebind waits for a fresh G input");
            ui.enabled = false;
            yield return probe.HoldInteract(button.HoldDuration);
            Check(game.State == StageState.OnStage, "the saved hold event starts combat");
            Check(!button.IsAvailable && !prompt.enabled && hud.Canvas.transform.Find("Crosshair").gameObject.activeSelf,
                "combat disables the start device, hides the prompt and restores the crosshair");
            Check(runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 4, "saved first wave spawns four enemies");
            CheckWaveAssets(game.Stages[0].Waves[0], Enemies());
            Check(!ui.enabled && !ui.Canvas.gameObject.activeInHierarchy,
                "the central device starts combat independently of the disabled presenter");
            ui.enabled = true;
            for (int frame = 0; frame < 2; frame++) yield return null;
            Check(game.State == StageState.OnStage && runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 4,
                "presenter reenable does not repeat the start interaction");
            foreach (EnemyAI enemy in Enemies()) enemy.enabled = false;
            probe.Interact = probe.InteractHeld = true;
            yield return new WaitForSeconds(travelDuration * 0.35f);
            float descendingY = body.position.y;
            Check(descendingY < raisedPosition.y && bodyRenderer.bounds.max.y > frameBounds.max.y && FrameIsFixed() &&
                !bodyCollider.enabled && !button.TriggerRange.enabled && !playerInteraction.IsHolding,
                "DeviceBody descends through the stationary frame with both colliders and G disabled");
            Capture("Central-Device-Descending", hud.Canvas);
            Time.timeScale = 0f;
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(body.position.y == descendingY, "pausing game time stops the device animation");
            Time.timeScale = 1f;
            probe.InteractHeld = false;
            yield return new WaitForSeconds(travelDuration);
            Check(body.position == raisedPosition + Vector3.down * retractDistance &&
                bodyRenderer.bounds.max.y < frameBounds.min.y && FrameIsFixed() &&
                !bodyCollider.enabled && !button.TriggerRange.enabled,
                "DeviceBody travels vertically below the floor while DeviceFrame remains visible during combat");
            Capture("Central-Device-Retracted", hud.Canvas);
            foreach (EnemyAI enemy in Enemies().Take(3)) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(runner.CurrentWaveIndex == 0 && runner.RemainingEnemyCount == 1, "first wave waits for its last enemy");
            Enemies().Single().GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(runner.CurrentWaveIndex == 1 && runner.RemainingEnemyCount == 6, "saved second wave adds six after a full clear");
            foreach (EnemyAI enemy in Enemies()) enemy.enabled = false;
            foreach (EnemyAI enemy in Enemies().Take(5)) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(runner.CurrentWaveIndex == 2 && runner.RemainingEnemyCount == 9, "saved third wave adds eight to one carryover");
            foreach (EnemyAI enemy in Enemies()) enemy.GetComponent<Mortal>().Dead();
            for (int frame = 0; frame < 7; frame++) yield return null;
            Check(game.State == StageState.AfterStage && runner.IsComplete && runner.RemainingEnemyCount == 0 && ui.IsRewardVisible,
                "saved stage clears and shows the reward UI");
            Check(Time.timeScale == 1f && player.GetComponent<Combatant>().IsGameplayBlocked, "saved reward blocks input without pausing world time");
            float retractedY = body.position.y;
            Check(bodyRenderer.bounds.max.y < frameBounds.min.y && FrameIsFixed() && !bodyCollider.enabled && !button.IsAvailable,
                "only the frame remains above the floor until reward selection");
            Capture("Saved-AfterStage-Reward");
            ClickReward();
            for (int frame = 0; frame < 4; frame++) yield return null;
            Check(game.Result == GameResult.None && game.CurrentStageIndex == 1 &&
                game.State == StageState.BeforeStage && !ui.IsRewardVisible,
                "saved reward selection closes UI and prepares the second stage");
            Check(!player.GetComponent<Combatant>().IsGameplayBlocked && Time.timeScale == 1f, "saved completion restores gameplay input");
            probe.PlaceNearStarter();
            probe.Interact = probe.InteractHeld = true;
            starter.StartGame();
            yield return new WaitForSeconds(travelDuration * 0.35f);
            Check(body.position.y > retractedY && body.position.y < raisedPosition.y && FrameIsFixed() &&
                !bodyCollider.enabled && !button.TriggerRange.enabled && !playerInteraction.IsHolding &&
                game.State == StageState.BeforeStage && runner.RemainingEnemyCount == 0,
                "the body rises through the stationary frame and rejects G and direct start requests");
            Capture("Central-Device-Rising", hud.Canvas);
            yield return probe.WaitForStarter();
            Check(body.position == raisedPosition && FrameIsFixed() &&
                bodyCollider.enabled && button.TriggerRange.enabled && button.IsAvailable,
                "the body returns to its original position within the frame and restores collision and interaction");
            yield return new WaitForSeconds(button.HoldDuration + 0.1f);
            Check(game.State == StageState.BeforeStage && !playerInteraction.IsHolding,
                "holding G throughout the rise never starts the next stage");
            probe.InteractHeld = false;
            yield return null;
            Capture("Saved-Completed");

            IEnumerator remainingStages = PlaySavedStages(1);
            while (remainingStages.MoveNext()) yield return remainingStages.Current;
            yield return new WaitForSeconds(travelDuration);
            Check(bodyRenderer.bounds.max.y < frameBounds.min.y && FrameIsFixed() && !bodyCollider.enabled && !button.IsAvailable,
                "final victory leaves the frame in place and the body retracted and unavailable");
        }

        private IEnumerator PlaySavedStages(int firstStage)
        {
            for (int index = firstStage; index < game.Stages.Count; index++)
            {
                StageData stage = game.Stages[index];
                probe.PlaceNearStarter();
                yield return probe.WaitForStarter();
                Check(game.Result == GameResult.None && game.CurrentStageIndex == index &&
                    game.State == StageState.BeforeStage && probe.StartButton.IsAvailable, $"{stage.name} ready");
                if (stage.PlayBossIntro)
                {
                    IEnumerator entrance = PlayBossEntrance(stage);
                    while (entrance.MoveNext()) yield return entrance.Current;
                }
                else yield return probe.HoldInteract(probe.StartButton.HoldDuration);
                Check(game.State == StageState.OnStage && runner.CurrentStage == stage, $"{stage.name} starts through G");

                EnemyAI[] survivors = Array.Empty<EnemyAI>();
                for (int waveIndex = 0; waveIndex < stage.Waves.Count; waveIndex++)
                {
                    WaveData wave = stage.Waves[waveIndex];
                    int count = wave.SpawnGroups.Sum(group => group.Enemies.Sum(entry => entry.Count));
                    EnemyAI[] alive = Enemies();
                    Check(!game.IsSpawnFailed && runner.CurrentWaveIndex == waveIndex &&
                        runner.RemainingEnemyCount == count + survivors.Length && alive.Length == count + survivors.Length &&
                        survivors.All(alive.Contains), $"{stage.name} wave {waveIndex + 1} spawns {count} with {survivors.Length} survivors");
                    CheckWaveAssets(wave, alive.Except(survivors).ToArray());
                    if (stage == game.Stages.Last())
                    {
                        EnemySpawnManager manager = runner.SpawnManager;
                        EnemySpawner center = manager.ArenaCenterSpawner;
                        Vector3 delta = alive[0].transform.position - center.transform.position;
                        Check(manager.LastUsedSpawners.Single() == center &&
                            Mathf.Abs(delta.x) < center.HalfExtent && Mathf.Abs(delta.z) < center.HalfExtent &&
                            alive[0].Motor.Agent.isOnNavMesh,
                            "Vanguard appears on the NavMesh inside the center spawn area after the G hold");
                    }

                    int threshold = waveIndex + 1 < stage.Waves.Count ? wave.NextWaveRemainingEnemyThreshold : 0;
                    if (stage.BossClearDelay > 0f && waveIndex == stage.Waves.Count - 1)
                    {
                        IEnumerator outro = PlayBossOutro(stage, alive.Single());
                        while (outro.MoveNext()) yield return outro.Current;
                        continue;
                    }
                    survivors = alive.Take(threshold).ToArray();
                    foreach (EnemyAI enemy in alive) enemy.enabled = false;
                    foreach (EnemyAI enemy in alive.Skip(threshold)) enemy.GetComponent<Mortal>().Dead();
                    for (int frame = 0; frame < 7; frame++) yield return null;
                }

                Check(game.State == StageState.AfterStage && runner.IsComplete && runner.RemainingEnemyCount == 0 &&
                    ui.IsRewardVisible, $"{stage.name} clears and opens the reward");
                ClickReward();
                for (int frame = 0; frame < 4; frame++) yield return null;
                Check(!ui.IsRewardVisible, $"{stage.name} reward accepted");
            }
            Check(game.Result == GameResult.Won && game.CurrentStageIndex == game.Stages.Count - 1,
                "selecting the last stage reward finishes the run");
        }

        private IEnumerator PlayBossOutro(StageData stage, EnemyAI boss)
        {
            var lens = FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            Canvas hud = player.GetComponent<PlayerHUD>().Canvas;
            float gameplayFieldOfView = lens.fieldOfView;
            int clearSequence = game.StageClearSequence;
            Animator animator = boss.GetComponentInChildren<Animator>();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            float standingHeight = hips.position.y;
            double killedAt = Time.timeAsDouble;
            var health = boss.GetComponent<Mortal>();
            health.TakeDamage(health.HP, player.gameObject);
            yield return null;
            Check(health.isDead && boss.State == EnemyState.Dead && boss.gameObject.activeInHierarchy &&
                boss.GetComponentsInChildren<Collider>().All(collider => !collider.enabled),
                "lethal damage immediately stops Vanguard and leaves the death animation visible");
            Check(runner.IsRunning && runner.RemainingEnemyCount == 0 && !runner.IsComplete &&
                game.IsEndingBossStage && !game.IsGameplayEnabled && !hud.enabled &&
                game.State == StageState.OnStage && !ui.IsRewardVisible && game.StageClearSequence == clearSequence,
                "zero enemies starts the boss outro with input and rewards gated");
            Vector3 opening = lens.transform.position;
            yield return null;
            AnimationClip death = animator.GetCurrentAnimatorClipInfo(0).Single().clip;
            AnimatorStateInfo deathState = animator.GetCurrentAnimatorStateInfo(0);
            Check(deathState.IsName("Base Layer.Dead") &&
                death.name == "mid_boss_death" && death.humanMotion && !death.isLooping &&
                Mathf.Approximately(death.length, 3.9f) && Mathf.Approximately(deathState.speed, 1.3f),
                "Vanguard plays the full imported Sword And Shield Death clip at the outro's playback speed");
            Capture("Boss-Death-Opening");
            yield return new WaitForSeconds(1.5f);
            Capture("Boss-Death-Fall");

            Time.timeScale = 0f;
            // Let Unity apply the new time scale before recording the paused frame.
            yield return null;
            yield return null;
            float normalizedTime = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Vector3 pausedPosition = lens.transform.position;
            for (int frame = 0; frame < 8; frame++) yield return null;
            Check(game.IsEndingBossStage && !ui.IsRewardVisible &&
                Mathf.Approximately(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, normalizedTime) &&
                Vector3.Distance(lens.transform.position, pausedPosition) < 0.01f,
                "pausing game time also pauses the death pose and camera travel");
            Time.timeScale = 1f;

            while (animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f && game.IsEndingBossStage)
                yield return null;
            Vector3 framed = lens.WorldToViewportPoint(hips.position);
            Check(animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1f &&
                hips.position.y < standingHeight - 0.3f && boss.gameObject.activeInHierarchy &&
                Vector3.Distance(opening, lens.transform.position) > 0.5f &&
                framed.z > 0f && Mathf.Abs(framed.x - 0.5f) < 0.2f && Mathf.Abs(framed.y - 0.5f) < 0.2f &&
                Mathf.Approximately(lens.fieldOfView, 38f),
                "the camera moves with Vanguard and keeps the fallen body framed");
            Capture("Boss-Death-Landed");

            while (game.IsEndingBossStage && Time.timeAsDouble - killedAt < stage.BossClearDelay + 0.1d)
                yield return null;
            double elapsed = Time.timeAsDouble - killedAt;
            Check(elapsed >= stage.BossClearDelay && elapsed < stage.BossClearDelay + 0.08d &&
                game.StageClearSequence == clearSequence + 1 && !game.IsEndingBossStage && ui.IsRewardVisible &&
                hud.enabled && Mathf.Approximately(lens.fieldOfView, gameplayFieldOfView),
                "the stage clears once at the configured time, then restores HUD and the gameplay lens");
            Capture("Boss-Death-Reward");
        }

        private IEnumerator PlayBossEntrance(StageData stage)
        {
            double acceptedAt = -1d;
            double spawnedAt = -1d;
            int starts = 0;
            var camera = FindFirstObjectByType<PlayerCamera>();
            var lens = camera.GetComponent<Camera>();
            float gameplayFieldOfView = lens.fieldOfView;
            game.OnGameplayEnabledChanged += OnGameplayChanged;
            runner.OnWaveStarted += OnWaveStarted;
            void OnGameplayChanged(bool enabled)
            {
                if (!enabled && acceptedAt < 0d) acceptedAt = Time.timeAsDouble;
            }
            void OnWaveStarted(int wave)
            {
                spawnedAt = Time.timeAsDouble;
                starts++;
            }
            try
            {
                Vector3 before = player.transform.position;
                yield return probe.HoldInteract(probe.StartButton.HoldDuration);
                Check(game.IsPreparingBossIntro && game.State == StageState.BeforeStage && !game.IsGameplayEnabled &&
                    !probe.StartButton.IsAvailable && !game.TryStartStage() && runner.RemainingEnemyCount == 0,
                    "boss start is reserved once while the player and device are locked");
                yield return new WaitForSeconds(2.5f);
                Check(game.IsPreparingBossIntro && starts == 0 && Enemies().Length == 0 &&
                    Vector3.Distance(before, player.transform.position) < 0.1f, "no boss or player relocation during the three-second wait");
                for (int frame = 0; frame < 90 && game.IsPreparingBossIntro; frame++) yield return null;
                Check(!game.IsPreparingBossIntro && game.IsIntroducing && !game.IsGameplayEnabled && starts == 1 &&
                    spawnedAt - acceptedAt >= stage.BossSpawnDelay && spawnedAt - acceptedAt < stage.BossSpawnDelay + 0.08d,
                    "one actual wave starts on the first frame at the three-second delay");

                EnemyAI boss = Enemies().Single();
                var animator = boss.GetComponentInChildren<Animator>();
                Canvas hud = player.GetComponent<PlayerHUD>().Canvas;
                Vector3 root = boss.transform.position;
                Vector3 openingPosition = camera.transform.position;
                var marker = GameObject.Find("Boss Intro Player Start").transform;
                yield return null;
                Check(Vector3.Distance(player.transform.position, marker.position) < 0.1f &&
                    Vector3.Distance(player.transform.position, boss.transform.position) >= 12f &&
                    !hud.enabled && !boss.CanAct && boss.State == EnemyState.Land,
                    "at the camera cut the player is placed twelve meters away, HUD hidden and boss held in Land");
                Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Land") &&
                    animator.GetCurrentAnimatorClipInfo(0).Any(info => info.clip.name == "mid_boss_entrance") &&
                    boss.GetComponentInChildren<LandingPlasmaEffect>(true) == null,
                    "the saved entrance clip plays without a spawn plasma instance");
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Check(hips.position.y > root.y + 5f && camera.transform.right.y < -0.06f &&
                    Mathf.Approximately(lens.fieldOfView, 36f), "the first shot tracks the airborne entrance with the preview lens and roll");
                Capture("Boss-Entrance");

                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 1.22d);
                Vector3 flightPosition = camera.transform.position;
                Check(Vector3.Distance(openingPosition, flightPosition) > 3f && camera.transform.right.y < 0f,
                    "the camera tracks in during the opening flyby");
                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 1.3d);
                Check(Vector3.Distance(flightPosition, camera.transform.position) > 3f && camera.transform.right.y > 0.06f,
                    "the descent cuts to the side angle with opposite roll");
                Capture("Boss-Descent");

                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 2.45d);
                Check(game.IsIntroducing && !game.IsGameplayEnabled && !boss.CanAct &&
                    Vector3.Distance(root, boss.transform.position) < 0.01f && boss.Motor.Agent.isOnNavMesh &&
                    Vector3.Distance(hips.position, camera.transform.position) < 2.85f,
                    "the braking cut closes in while the boss root stays on its reserved NavMesh point");
                Capture("Boss-Landed");

                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 3.45d);
                Check(Vector3.Distance(hips.position, camera.transform.position) > 5.5f &&
                    Mathf.Approximately(lens.fieldOfView, 36f), "the camera widens as the boss raises the weapon");
                Capture("Boss-Weapon-Raise");
                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 3.85d);
                Check(Vector3.Distance(hips.position, camera.transform.position) < 3.6f &&
                    Mathf.Approximately(lens.fieldOfView, 22f), "the push-in reaches the close-up as the weapon levels");
                Capture("Boss-Aim");
                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 4.9d);
                Check(lens.fieldOfView < 26f && game.IsIntroducing && !boss.CanAct && !hud.enabled,
                    "the camera stays tight through the extended aim while combat remains locked");
                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 5.65d);
                Check(Vector3.Distance(hips.position, camera.transform.position) > 5.9f &&
                    Mathf.Abs(lens.fieldOfView - 36f) < 0.1f, "the final pullback restores the wide arena shot before the handoff");
                Capture("Boss-Pullback");

                yield return new WaitUntil(() => Time.timeAsDouble - spawnedAt >= 6.18d);
                Check(game.IsIntroducing && !game.IsGameplayEnabled && lens.fieldOfView > 36f &&
                    lens.fieldOfView < gameplayFieldOfView, "the shoulder handoff blends the lens while input remains locked");
                Capture("Boss-Handoff");
                for (int frame = 0; frame < 300 && game.IsIntroducing; frame++) yield return null;
                Vector3 toBoss = boss.transform.position + Vector3.up * 1.35f - camera.transform.position;
                Check(!game.IsIntroducing && game.IsGameplayEnabled && hud.enabled && starts == 1 &&
                    Vector3.Dot(camera.transform.forward, toBoss.normalized) > 0.99f &&
                    Mathf.Approximately(lens.fieldOfView, gameplayFieldOfView),
                    "the camera returns to the shoulder with the gameplay lens before restoring input");
                yield return null;
                Check(boss.CanAct && boss.State != EnemyState.Land, "the boss can act after the camera return");
                Capture("Boss-Combat-Start");
            }
            finally
            {
                game.OnGameplayEnabledChanged -= OnGameplayChanged;
                runner.OnWaveStarted -= OnWaveStarted;
            }
        }

        private IEnumerator ValidateBossIntroLifecycle(StageData stage)
        {
            typeof(GameManager).GetField("stages", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, new[] { stage });
            probe.PlaceNearStarter();
            yield return probe.WaitForStarter();
            yield return probe.HoldInteract(probe.StartButton.HoldDuration);
            Check(game.IsPreparingBossIntro && !game.IsGameplayEnabled, "boss entrance queued from the saved central device");
            game.StopGame();
            yield return new WaitForSeconds(stage.BossSpawnDelay + 0.1f);
            Check(game.Result == GameResult.Stopped && !game.IsIntroducing && game.IsGameplayEnabled &&
                !runner.IsRunning && Enemies().Length == 0 && probe.StartButton.IsAvailable,
                "stopping during the reservation cancels the spawn and restores the device");

            var center = runner.SpawnManager.ArenaCenterSpawner;
            var lens = FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            float gameplayFieldOfView = lens.fieldOfView;
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.transform.position = center.transform.position + Vector3.up;
            blocker.transform.localScale = Vector3.one * (2f * center.HalfExtent);
            Vector3 before = player.transform.position;
            Canvas hud = player.GetComponent<PlayerHUD>().Canvas;
            yield return probe.HoldInteract(probe.StartButton.HoldDuration);
            for (int frame = 0; frame < 240 && game.IsPreparingBossIntro; frame++) yield return null;
            Check(game.IsSpawnFailed && game.State == StageState.BeforeStage && !game.IsIntroducing &&
                game.IsGameplayEnabled && hud.enabled && Enemies().Length == 0 &&
                Vector3.Distance(before, player.transform.position) < 0.1f,
                "a blocked center reports the spawn failure without moving the player or taking over the camera");

            blocker.SetActive(false);
            Destroy(blocker);
            hud.enabled = false;
            probe.Interact = true;
            yield return null;
            yield return null;
            Check(!game.IsPreparingBossIntro && game.IsIntroducing && !game.IsGameplayEnabled &&
                !game.IsSpawnFailed && runner.RemainingEnemyCount == 1 && Enemies().Length == 1 &&
                Mathf.Approximately(lens.fieldOfView, 36f),
                "G retries the pending spawn and starts the cinematic once");

            game.StopGame();
            yield return null;
            Check(!game.IsIntroducing && game.IsGameplayEnabled && !hud.enabled &&
                game.State == StageState.BeforeStage && !runner.IsRunning && Enemies().Length == 0 &&
                Mathf.Approximately(lens.fieldOfView, gameplayFieldOfView),
                "stopping during the cinematic restores the prior HUD state and lens and clears the boss");
            hud.enabled = true;

            IEnumerator ending = ReachBossOutro(stage);
            while (ending.MoveNext()) yield return ending.Current;
            game.StopGame();
            yield return new WaitForSeconds(stage.BossClearDelay + 0.05f);
            Check(game.Result == GameResult.Stopped && !game.IsEndingBossStage && game.IsGameplayEnabled &&
                !runner.IsRunning && !runner.IsComplete && !ui.IsRewardVisible && hud.enabled &&
                Mathf.Approximately(lens.fieldOfView, gameplayFieldOfView),
                "stopping the boss outro restores the view and cancels delayed clearance");

            ending = ReachBossOutro(stage);
            while (ending.MoveNext()) yield return ending.Current;
            player.Dead();
            yield return null;
            Check(game.Result == GameResult.Lost && !game.IsEndingBossStage && !game.IsGameplayEnabled &&
                !runner.IsRunning && !runner.IsComplete && !ui.IsRewardVisible && hud.enabled &&
                Mathf.Approximately(lens.fieldOfView, gameplayFieldOfView),
                "player death during the outro cancels clearance and restores the view before defeat");
        }

        private IEnumerator ReachBossOutro(StageData stage)
        {
            probe.PlaceNearStarter();
            yield return probe.WaitForStarter();
            yield return probe.HoldInteract(probe.StartButton.HoldDuration);
            yield return new WaitForSeconds(stage.BossSpawnDelay + 7f);
            Check(!game.IsIntroducing && game.State == StageState.OnStage, "boss combat starts before testing outro cancellation");
            Enemies().Single().GetComponent<Mortal>().Dead();
            yield return null;
            Check(game.IsEndingBossStage && !game.IsGameplayEnabled, "boss outro is active before cancellation");
        }

        private void CheckWaveAssets(WaveData wave, EnemyAI[] enemies)
        {
            var entries = wave.SpawnGroups.SelectMany(group => group.Enemies).ToArray();
            Check(enemies.Length == entries.Sum(entry => entry.Count), "all enemies in the new batch are present");
            foreach (var group in entries.GroupBy(entry => entry.EnemyType))
            {
                string name = group.Key.ToString().Replace("Upgrade", " Upgrade");
                var data = AssetDatabase.LoadAssetAtPath<EnemyUnitData>($"Assets/Data/Enemies/{name}.asset");
                EnemyAI[] matching = enemies.Where(enemy => enemy.GetComponent<UnitDataContainer>().UnitData == data).ToArray();
                Check(data != null && matching.Length == group.Sum(entry => entry.Count), $"wave contains {matching.Length} {name}");
                if (group.Key == EnemyType.Slayer) continue;
                string unit = name.Split(' ')[0];
                string variant = name.EndsWith(" Upgrade") ? "Upgrade" : "Tripo";
                string materialPath = group.Key == EnemyType.Vanguard
                    ? "Assets/Characters/MidBoss/Mid Boss.mat"
                    : $"Assets/Characters/{unit}/{unit} {variant}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                Check(material != null && matching.All(enemy => enemy.GetComponentsInChildren<Renderer>(true)
                    .Any(renderer => renderer.sharedMaterials.Contains(material))), $"{name} uses its own material");
            }
            Check(enemies.All(enemy =>
            {
                EnemyUnitData data = enemy.GetComponent<UnitDataContainer>().UnitData;
                return enemy.GetComponent<Mortal>().HP == data.MaxHealth &&
                    Mathf.Approximately(enemy.Motor.Agent.speed, data.MoveSpeed) &&
                    enemy.Combat.Actions.All(action => action is EnemyAttackAction attack &&
                        Mathf.Approximately(attack.AttackMultiplier, data.AttackMultiplier));
            }), "spawned enemies initialize health, movement speed and damage from their unit data");
        }

        private IEnumerator ValidateDebugPanel()
        {
            game = FindFirstObjectByType<GameManager>();
            runner = game.StageRunner;
            player = FindFirstObjectByType<PlayerMortal>();
            health = player.GetComponent<Mortal>();
            ui = FindFirstObjectByType<StageFlowUI>();
            InputSettings inputSettings = InputSystem.settings;
            previousInputUpdate = inputSettings.updateMode;
            previousInputBackground = inputSettings.backgroundBehavior;
            previousEditorInput = inputSettings.editorInputBehaviorInPlayMode;
            inputSettings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            inputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            inputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            debugKeyboard = InputSystem.AddDevice<Keyboard>();
            Check(PlayerSettings.runInBackground && Application.runInBackground,
                "the saved player settings enable simulation in the background");
            Check(game.GetComponents<MonoBehaviour>().Any(component => component.GetType().Name == "GameDebugPanel" &&
                component.isActiveAndEnabled), "the game installs an active editor panel controller");
            var stageNumber = ui.Canvas.transform.Find("Stage Number").GetComponent<Text>();
            Check(GameObject.Find("Game Debug Canvas") == null && stageNumber.enabled && stageNumber.text == "STAGE 1 / 2",
                "debug canvas starts closed and normal stage label is visible");

            float openingTime = Time.time;
            yield return PressF8();
            GameObject canvas = GameObject.Find("Game Debug Canvas");
            Check(canvas != null && canvas.GetComponent<Canvas>().renderMode == RenderMode.ScreenSpaceOverlay,
                "F8 opens the debug UGUI canvas");
            Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "debug UI releases and shows the cursor");
            Check(game.IsGameplayEnabled && Time.timeScale == 1f && Time.time > openingTime &&
                !player.GetComponent<PlayerInputReader>().IsGameplayInputEnabled,
                "debug UI consumes player input while the simulation advances");
            var stageStatus = canvas.transform.Find("Stage Status/Status").GetComponent<Text>();
            Check(!stageNumber.enabled && stageStatus.text.Contains("준비") && stageStatus.text.Contains("STAGE 1"),
                "debug mode replaces the stage-only label with the detailed upper-left status");

            var stage = canvas.transform.Find("Debug Panel/Advance Stage").GetComponent<Button>();
            var godMode = canvas.GetComponentInChildren<Toggle>();
            var fillUltimate = canvas.transform.Find("Debug Panel/Fill Ultimate Gauge").GetComponent<Button>();
            var cards = canvas.GetComponentInChildren<Dropdown>();
            var apply = canvas.transform.Find("Debug Panel/Apply Augmentation").GetComponent<Button>();
            var gauge = player.GetComponent<PlayerUltimateGauge>();
            var ultimateNumber = player.GetComponent<PlayerHUD>().Canvas.GetComponentsInChildren<Text>()
                .Single(text => text.name == "Ultimate Percentage");
            Check(fillUltimate.interactable && gauge.Current == 0, "the debug control is available before combat");
            ClickDebugControl(fillUltimate);
            yield return null;
            Check(gauge.IsFull && ultimateNumber.text == "100%" &&
                ultimateNumber.transform.parent.Find("Ultimate").gameObject.activeInHierarchy,
                "the debug control fills the gauge and shows the icon without enabling Q before combat");
            Check(cards.options.Any(option => option.text == "common_move_speed") &&
                cards.options.Any(option => option.text == "rare_primary_fire_damage"),
                "card IDs include common and character catalog entries");
            Capture("DebugPanel", canvas.GetComponent<Canvas>());
            ClickDebugControl(cards);
            yield return null;
            Check(cards.transform.Find("Dropdown List") != null, "the dropdown expands through the EventSystem");
            cards.Hide();
            yield return new WaitForSecondsRealtime(0.2f);
            cards.value = cards.options.FindIndex(option => option.text == "common_move_speed");
            var stats = player.GetComponent<PlayerStat>();
            var augmentation = player.GetComponent<PlayerAugmentation>();
            float initialSpeed = stats.MoveSpeed;
            ClickDebugControl(apply);
            Check(stats.MoveSpeed == initialSpeed + 2f && augmentation.GetAcquisitionCount("common_move_speed") == 1,
                "the apply button grants the selected card through the acquisition path");
            for (int attempt = 0; attempt < 5; attempt++) ClickDebugControl(apply);
            Check(stats.MoveSpeed == 12f && augmentation.GetAcquisitionCount("common_move_speed") == 3,
                "debug card application respects the post-apply stat cap");

            ClickDebugControl(godMode);
            ClickDebugControl(godMode);
            int protectedHp = health.HP;
            health.TakeDamage(1, null);
            Check(!godMode.isOn && health.IsInvincible && health.HP == protectedHp,
                "turning the toggle off in BeforeStage preserves inherent protection");
            ClickDebugControl(godMode);
            ClickDebugControl(stage);
            Check(game.State == StageState.OnStage && game.CurrentStageIndex == 0 && runner.RemainingEnemyCount > 0,
                "advance in BeforeStage starts the prepared stage and spawns its first wave");
            stats.MaxUltimateGauge += 500;
            Check(gauge.Current < gauge.Max, "increasing capacity leaves the gauge partially charged");
            ClickDebugControl(fillUltimate);
            yield return null;
            Check(gauge.Current == stats.MaxUltimateGauge && ultimateNumber.text == "100%" &&
                ultimateNumber.transform.parent.Find("Ultimate").gameObject.activeInHierarchy,
                "the debug control uses the current capacity and makes Q ready in combat");
            Check(stageStatus.text.Contains("전투") && stageStatus.text.Contains("WAVE 1") &&
                stageStatus.text.Contains($"남은 적 {runner.RemainingEnemyCount}"),
                "debug status displays the live combat wave and remaining enemies");
            health.TakeDamage(1, null);
            Check(health.HP == protectedHp && godMode.isOn, "debug invincibility protects against actual combat damage");

            int waveStarts = 0;
            int clearEvents = 0;
            runner.OnWaveStarted += _ => waveStarts++;
            runner.OnStageCleared += () => clearEvents++;
            ClickDebugControl(stage);
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(runner.IsComplete && !runner.IsRunning && !runner.HasPendingWave && Enemies().Length == 0 &&
                clearEvents == 1 && waveStarts == 0, "debug clearance removes enemies and skips unspawned waves once");
            Check(game.State == StageState.AfterStage && ui.IsRewardVisible && !stage.interactable,
                "debug clearance enters the normal reward flow");

            yield return PressF8();
            Check(!canvas.activeSelf && stageNumber.enabled && Cursor.visible && Cursor.lockState == CursorLockMode.None,
                "closing debug UI restores the stage-only label and leaves the reward cursor available");
            ClickReward();
            for (int frame = 0; frame < 3; frame++) yield return null;
            Check(game.State == StageState.BeforeStage && game.CurrentStageIndex == 1 && !ui.IsRewardVisible,
                "the reward closes and advances to the next stage");
            Check(Cursor.lockState == (Application.isFocused ? CursorLockMode.Locked : CursorLockMode.None),
                "closing the reward restores the input reader's focus-dependent cursor state");

            yield return PressF8();
            Check(canvas.activeSelf && godMode.isOn, "reopening the panel preserves the invincibility toggle");
            ClickDebugControl(stage);
            Check(game.State == StageState.OnStage && game.CurrentStageIndex == 1 && health.IsInvincible,
                "debug invincibility persists into the next combat stage");
            ClickDebugControl(godMode);
            int combatHp = health.HP;
            health.TakeDamage(1, null);
            Check(!health.IsInvincible && health.HP == combatHp - 1, "turning the toggle off in combat restores damage");

            typeof(UICursorRequest).GetMethod("SetGameplayCapture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { true });
            var anotherUI = new GameObject("Additional Cursor Request", typeof(UICursorRequest));
            yield return PressF8();
            Check(!canvas.activeSelf && Cursor.visible && Cursor.lockState == CursorLockMode.None,
                "a separate UI request keeps the cursor visible after F8 closes the panel");
            anotherUI.SetActive(false);
            Destroy(anotherUI);
            bool cursorRequested = (bool)typeof(UICursorRequest)
                .GetProperty("IsRequested", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Check(!cursorRequested && (!Application.isFocused || Cursor.lockState == CursorLockMode.Locked),
                "releasing the final request leaves capture to gameplay and Game view focus");
        }

        private IEnumerator PressF8()
        {
            f8Held = true;
            yield return null;
            f8Held = false;
            yield return null;
        }

        private void Update()
        {
            if (debugKeyboard == null) return;
            // Supply input before the panel reads it, including in a batch Game view without focus.
            InputSystem.QueueStateEvent(debugKeyboard, f8Held ? new KeyboardState(Key.F8) : new KeyboardState());
            InputSystem.Update();
            debugKeyboard.MakeCurrent();
        }

        private void ClickDebugControl(Selectable control)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)control.transform;
            var click = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(click, hits);
            Check(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == control.gameObject,
                control.name + " receives clicks through its canvas");
            click.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(control.gameObject, click, ExecuteEvents.pointerClickHandler);
        }

        private StageData Stage(params WaveData[] waves)
        {
            StageData data = ScriptableObject.CreateInstance<StageData>();
            typeof(StageData).GetField("waves", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(data, waves);
            fixtures.Add(data);
            return data;
        }

        private static EnemySpawnGroup Group(int count)
            => new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.Striker, count));

        private static EnemyAI[] Enemies()
            => FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(enemy => !enemy.GetComponent<Mortal>().isDead).ToArray();

        private void ConfigureGame(params StageData[] stages)
        {
            var settings = new SerializedObject(game);
            SerializedProperty list = settings.FindProperty("stages"); list.arraySize = stages.Length;
            for (int index = 0; index < stages.Length; index++) list.GetArrayElementAtIndex(index).objectReferenceValue = stages[index];
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private void ClickReward()
        {
            Check(ui.IsRewardVisible && EventSystem.current != null, "reward has an active UI event system");
            Canvas.ForceUpdateCanvases();
            var rectangle = ui.RewardButton.GetComponent<RectTransform>();
            var click = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, rectangle.TransformPoint(rectangle.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(click, hits);
            Check(hits.Count > 0 && hits[0].gameObject == ui.RewardButton.gameObject, "reward button is the top raycast target at its visible center");
            click.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(ui.RewardButton.gameObject, click, ExecuteEvents.pointerClickHandler);
        }

        private void Capture(string name, Canvas hudCanvas = null)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || ui == null) return;
            string folder = SessionState.GetBool(StageProgressionValidation.DebugPanel, false) ? "Logs/DebugPanel_20261207/Screenshots" :
                SessionState.GetBool(StageProgressionValidation.Automatic, false) ? "Logs/StageProgressionValidation/Screenshots" :
                "Logs/StageFlowRefactor_20261106/Screenshots";
            Directory.CreateDirectory(folder);
            Camera camera = player.GetComponent<PlayerController>().GetComponentInChildren<Camera>();
            if (camera == null) camera = FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            Canvas canvas = hudCanvas != null ? hudCanvas : ui.Canvas;
            var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            bool scalerEnabled = scaler.enabled;
            float previousScale = canvas.scaleFactor;
            float previousPlaneDistance = canvas.planeDistance;
            scaler.enabled = false;
            canvas.scaleFactor = 1f;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + 0.1f;
            var target = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(folder + "/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                canvas.planeDistance = previousPlaneDistance;
                canvas.scaleFactor = previousScale;
                scaler.enabled = scalerEnabled;
                target.Release();
                Destroy(target);
                Destroy(pixels);
            }
        }

        private void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("STAGE CHECK FAILED: " + label);
            checks++; Debug.Log("STAGE CHECK PASSED: " + label);
        }

        private void Cleanup()
        {
            if (debugKeyboard != null)
            {
                InputSystem.RemoveDevice(debugKeyboard);
                debugKeyboard = null;
                InputSettings inputSettings = InputSystem.settings;
                inputSettings.updateMode = previousInputUpdate;
                inputSettings.backgroundBehavior = previousInputBackground;
                inputSettings.editorInputBehaviorInPlayMode = previousEditorInput;
            }
            if (game != null) game.StopGame();
            if (runner != null) runner.AbortStage();
            foreach (StageData data in fixtures) if (data != null) Destroy(data);
        }
    }

    // Exercise the real Controller/Motor and stage interaction after Reader.Update.
    [DefaultExecutionOrder(-150)]
    public sealed class StageFlowInputProbe : MonoBehaviour
    {
        public PlayerInputReader Reader;
        public Vector2 Move;
        public bool Interact;
        public bool InteractHeld;
        public ButtonTrigger StartButton => FindFirstObjectByType<GameStarter>().GetComponent<ButtonTrigger>();
        private static readonly ConstructorInfo Button = typeof(ButtonInputState).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();

        public void PlaceNearStarter()
        {
            var range = (SphereCollider)StartButton.TriggerRange;
            Vector3 position = range.transform.TransformPoint(range.center) + Vector3.back * 2.5f;
            position.y = Reader.transform.position.y;
            Reader.transform.position = position;
            Physics.SyncTransforms();
        }

        public IEnumerator WaitForStarter()
        {
            ButtonTrigger button = StartButton;
            for (int frame = 0; frame < 240 && !button.IsAvailable; frame++) yield return null;
        }

        public IEnumerator HoldInteract(float duration)
        {
            Interact = InteractHeld = true;
            yield return new WaitForSeconds(duration + 0.1f);
            InteractHeld = false;
            yield return null;
        }

        private void Update()
        {
            if (Reader == null || Reader.GetComponent<Combatant>().IsGameplayBlocked || Reader.GetComponent<Mortal>().isDead) return;
            typeof(PlayerInputReader).GetProperty("IsGameplayInputEnabled").SetValue(Reader, true);
            typeof(PlayerInputReader).GetProperty("Move").SetValue(Reader, Move);
            typeof(PlayerInputReader).GetProperty("Interact").SetValue(Reader, Button.Invoke(new object[] { Interact, Interact || InteractHeld, false }));
            Interact = false;
        }
    }
}
