using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class MainMenuValidation
    {
        private const string Running = "ProjectU.MainMenuValidation";

        static MainMenuValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                SessionState.SetBool(Running, false);
                new GameObject("Menu Validation").AddComponent<MainMenuValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Main Menu")]
        public static void Run()
        {
            const string path = "Assets/Scenes/MainMenu.unity";
            if (SceneUtility.GetBuildIndexByScenePath(path) != 0)
                throw new InvalidOperationException("MainMenu must be the first scene.");
            EditorSceneManager.OpenScene(path);
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }
    }

    public sealed class MainMenuValidationDriver : MonoBehaviour
    {
        private Mouse mouse;
        private int checks;

        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            InputSettings settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorInput = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            mouse = InputSystem.AddDevice<Mouse>();
            double deadline = EditorApplication.timeSinceStartup + 90;
            IEnumerator tests = Validate();
            int result = 0;
            try
            {
                while (true)
                {
                    try
                    {
                        if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException();
                        if (!tests.MoveNext()) break;
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                        result = 1;
                        break;
                    }
                    yield return tests.Current;
                }
            }
            finally
            {
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorInput;
                InputSystem.RemoveDevice(mouse);
                Time.captureDeltaTime = 0f;
            }
            if (result == 0) Debug.Log($"MAIN MENU VALIDATION PASSED: {checks} checks.");
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }

        private void Point(string target, bool press = false)
        {
            var rect = (RectTransform)GameObject.Find(target).transform;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var state = new MouseState { position = center };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, press));
        }

        private IEnumerator Validate()
        {
            yield return null;
            yield return null;
            Check(GameObject.Find("Modes") == null && GameObject.Find("Quit").GetComponent<Button>()
                .onClick.GetPersistentMethodName(0) == nameof(MainMenu.Quit), "Home and quit binding");
            Point("Settings", true);
            yield return null;
            Point("Settings");
            yield return null;
            Check(GameObject.Find("Close") && !GameObject.Find("Home"), "Settings panel");
            Point("Close", true);
            yield return null;
            Point("Close");
            yield return null;
            Check(GameObject.Find("Home") && !GameObject.Find("Close"), "Close settings");
            Point("Start");
            yield return null;
            Point("Settings");
            yield return new WaitForSeconds(0.3f);
            Check(!GameObject.Find("Modes"), "Leaving the start group dismisses modes");
            Point("Start");
            yield return null;
            Check(GameObject.Find("Normal") && !GameObject.Find("Story") &&
                !GameObject.Find("Endless").GetComponent<Button>().interactable, "Normal and locked endless only");
            Point("Endless", true);
            yield return null;
            Point("Endless");
            yield return null;
            Check(!GameObject.Find("Classes"), "Endless is unavailable");
            Point("Normal", true);
            yield return null;
            Point("Normal");
            yield return null;
            Point("Back", true);
            yield return null;
            Point("Back");
            yield return null;
            Check(GameObject.Find("Home") && !GameObject.Find("Classes"), "Back cancels the reveal");

            Transform camera = FindFirstObjectByType<MenuCamera>().transform;
            Vector3 start = camera.position;
            Point("Start");
            yield return null;
            Point("Normal");
            yield return new WaitForSeconds(0.25f);
            Check(Vector3.Distance(camera.position, start) > 0.01f && FindFirstObjectByType<GameManager>() == null,
                "Menu camera moves independently of gameplay");
            Point("Normal", true);
            yield return null;
            Point("Normal");
            yield return null;
            CanvasGroup[] columns = FindFirstObjectByType<ClassSelection>().GetComponentsInChildren<CanvasGroup>();
            Check(columns.Length == 3 && !columns[0].interactable, "Three columns start gated");
            yield return new WaitForSecondsRealtime(0.23f);
            Check(columns[0].alpha > columns[1].alpha && columns[1].alpha > columns[2].alpha,
                "Staggered class entrance");
            yield return new WaitForSecondsRealtime(0.65f);
            var portrait = GameObject.Find("Portrait Camera");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Check(!portrait, "Headless runs skip the portrait render target");
            else
            {
                var animator = portrait.transform.parent.GetComponentInChildren<Animator>();
                Check(portrait.GetComponent<Camera>().targetTexture.IsCreated() &&
                    animator.GetCurrentAnimatorStateInfo(0).IsName("Rifle Idle") &&
                    animator.GetCurrentAnimatorStateInfo(0).normalizedTime > 0f, "Live Soilder preview");
            }
            for (int i = 0; i < columns.Length; i++)
            {
                RectTransform rect = (RectTransform)columns[i].transform;
                Check(columns[i].alpha == 1f && rect.anchoredPosition == Vector2.zero &&
                    Mathf.Abs(rect.rect.width * 3f - ((RectTransform)rect.parent).rect.width) < 0.1f &&
                    columns[i].GetComponent<Button>().interactable == (i == 0), "Full-width thirds and class locks");
            }
            Point("Locked 2", true);
            yield return null;
            Point("Locked 2");
            yield return null;
            Check(GameObject.Find("Classes"), "Locked class ignored");
            Point("Soilder", true);
            yield return null;
            Point("Soilder");
            yield return null;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                Time.captureDeltaTime = 1f / 30f;
                while (FindFirstObjectByType<GameManager>() == null) yield return null;
                yield return null;
                GameManager game = FindFirstObjectByType<GameManager>();
                var input = FindFirstObjectByType<PlayerInputReader>();
                Canvas hud = FindFirstObjectByType<PlayerHUD>().Canvas;
                Canvas status = FindFirstObjectByType<StageFlowUI>().Canvas;
                Transform view = FindFirstObjectByType<PlayerCamera>().transform;
                Check(game.Mode == GameMode.Normal && game.IsIntroducing && !game.IsGameplayEnabled &&
                    !input.IsGameplayInputEnabled && !hud.enabled && !status.enabled && !game.TryStartStage() &&
                    !game.StageRunner.IsRunning, "Intro blocks gameplay and hides HUD");
                Vector3 initial = view.position;
                yield return new WaitForSeconds(1.5f);
                Check(game.IsIntroducing && Vector3.Distance(initial, view.position) > 3f, "Camera travel");
                while (game.IsIntroducing) yield return null;
                yield return new WaitForSeconds(0.5f);
                Check(game.State == StageState.BeforeStage && game.CurrentStageIndex == 0 &&
                    !game.StageRunner.IsRunning && game.StageRunner.RemainingEnemyCount == 0 &&
                    game.IsGameplayEnabled && hud.enabled && status.enabled && view.position.y < 4f,
                    "BeforeStage waits for device interaction");
                var probe = input.gameObject.AddComponent<StageFlowInputProbe>();
                probe.Reader = input;
                probe.PlaceNearStarter();
                yield return null;
                yield return null;
                Check(probe.StartButton.IsAvailable && game.State == StageState.BeforeStage, "Device ready");
                yield return probe.HoldInteract(probe.StartButton.HoldDuration);
                Check(game.State == StageState.OnStage && game.StageRunner.CurrentWaveIndex == 0 &&
                    game.StageRunner.RemainingEnemyCount == 4, "G starts the first wave");
                if (attempt == 0)
                {
                    var health = FindFirstObjectByType<PlayerMortal>();
                    health.TakeDamage(health.HP, null);
                    yield return null;
                    Check(game.TryRestartGame(), "Normal restart");
                    while (game != null) yield return null;
                }
            }
        }
    }
}
