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
        private const string SettingsPrefabPath = "Assets/Prefabs/Settings Canvas.prefab";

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
            ValidateSettingsPrefab(EditorSceneManager.OpenScene(path));
            Scene gameplay = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");
            try { ValidateSettingsPrefab(gameplay); }
            finally { EditorSceneManager.ClosePreviewScene(gameplay); }
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        private static void ValidateSettingsPrefab(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent(out SettingsView view)) continue;
                if (!view.gameObject.activeSelf &&
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == SettingsPrefabPath)
                    return;
            }
            throw new InvalidOperationException($"{scene.name} must contain the shared settings Canvas prefab, initially inactive.");
        }
    }

    public sealed class MainMenuValidationDriver : MonoBehaviour
    {
        private Mouse mouse;
        private Keyboard keyboard;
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
            keyboard = InputSystem.AddDevice<Keyboard>();
            const string settingsKey = "ProjectU.Settings.v2";
            string originalSettings = PlayerPrefs.GetString(settingsKey);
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
                InputSystem.RemoveDevice(keyboard);
                if (originalSettings.Length == 0) PlayerPrefs.DeleteKey(settingsKey);
                else PlayerPrefs.SetString(settingsKey, originalSettings);
                PlayerPrefs.Save();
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

        private IEnumerator Click(string target)
        {
            Point(target, true);
            yield return null;
            Point(target);
            yield return null;
        }

        private IEnumerator Escape()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Validate()
        {
            yield return null;
            yield return null;
            CheckSavedSettingsCanvas();
            Check(GameObject.Find("Modes") == null && GameObject.Find("Quit").GetComponent<Button>()
                .onClick.GetPersistentMethodName(0) == nameof(MainMenu.Quit), "Home and quit binding");
            Point("Settings", true);
            yield return null;
            Point("Settings");
            yield return null;
            Check(GameObject.Find("Close") && !GameObject.Find("Home"), "Settings panel");
            Check(GameObject.Find("화면 모드") && GameObject.Find("그래픽 품질"), "Graphics controls");
            yield return Click("해상도");
            Check(GameObject.Find("Choices"), "Resolution dropdown");
            yield return Click("1280 × 720");
            if (!GameObject.Find("Apply").GetComponent<Button>().interactable)
            {
                yield return Click("해상도");
                yield return Click("1920 × 1080");
            }
            yield return Click("Apply");
            Check(GameObject.Find("Confirmation"), "Display change confirmation");
            yield return Escape();
            Check(!GameObject.Find("Confirmation") && !GameObject.Find("Apply").GetComponent<Button>().interactable,
                "Escape reverts display changes");
            yield return Click("화면 모드");
            yield return Click("창 모드");
            if (!GameObject.Find("Apply").GetComponent<Button>().interactable)
            {
                yield return Click("화면 모드");
                yield return Click("전체 화면");
            }
            yield return Click("Apply");
            Check(GameObject.Find("Confirmation"), "Display mode starts a timed preview");
            yield return new WaitForSecondsRealtime(15.1f);
            Check(!GameObject.Find("Confirmation") && !GameObject.Find("Apply").GetComponent<Button>().interactable,
                "Display mode reverts after 15 seconds");
            yield return Click("그래픽 품질");
            yield return Click("낮음");
            yield return Click("최대 프레임");
            yield return Click("60 FPS");
            if (GameObject.Find("수직 동기화 (VSync)").GetComponentInChildren<Text>().text == "켜짐")
                yield return Click("수직 동기화 (VSync)");
            yield return Click("오디오");
            Check(GameObject.Find("Options").GetComponentsInChildren<Slider>().Length == 4, "Four volume sliders");
            yield return Click("전체 음량");
            Check(Mathf.Abs(GameObject.Find("전체 음량").GetComponent<Slider>().value - 50f) <= 1f,
                "Volume slider accepts pointer input");
            GameObject.Find("효과음").GetComponent<Slider>().value = 37;
            yield return Click("게임");
            Check(GameObject.Find("Options").GetComponentsInChildren<Slider>().Length == 2 &&
                GameObject.Find("조준점 표시") && !GameObject.Find("상하 시점 반전") && !GameObject.Find("화면 흔들림 강도"),
                "Two sensitivities and crosshair only");
            yield return Click("Defaults");
            yield return Click("마우스 감도 입력");
            var sensitivity = GameObject.Find("마우스 감도 입력").GetComponent<InputField>();
            var sensitivitySlider = GameObject.Find("마우스 감도").GetComponent<Slider>();
            Check(sensitivity.isFocused && sensitivity.text == "50.00", "Sensitivity field accepts focus and displays two decimals");
            sensitivity.selectionAnchorPosition = 0;
            sensitivity.selectionFocusPosition = sensitivity.text.Length;
            foreach (char digit in "42.128")
                sensitivity.ProcessEvent(new Event { type = EventType.KeyDown, character = digit });
            Check(Mathf.Approximately(sensitivitySlider.value, 42.13f), "Typing sensitivity updates the slider with two decimals");
            yield return Click("Apply");
            Check(sensitivity.text == "42.13", "Clicking Apply commits and formats the active field");
            yield return Click("정밀 조준 감도 입력");
            var aimSensitivity = GameObject.Find("정밀 조준 감도 입력").GetComponent<InputField>();
            var aimSlider = GameObject.Find("정밀 조준 감도").GetComponent<Slider>();
            aimSensitivity.text = "125";
            aimSensitivity.DeactivateInputField();
            Check(aimSensitivity.text == "100.00" && aimSlider.value == 100f, "Sensitivity input clamps above the maximum");
            aimSlider.value = 1f;
            Check(aimSensitivity.text == "1.00", "Moving the slider updates the input field");
            yield return Click("정밀 조준 감도 입력");
            aimSensitivity.text = "";
            aimSensitivity.DeactivateInputField();
            Check(aimSensitivity.text == "1.00", "Empty input restores the last valid value");
            yield return Click("정밀 조준 감도 입력");
            aimSensitivity.text = "37.505";
            yield return Click("Apply");
            Check(aimSensitivity.text == "37.51", "Aim sensitivity commits independently");
            Check(Mathf.Abs(AudioListener.volume - 0.5f) < 0.02f, "Master volume reaches the listener");
            Check(Mathf.Approximately(SfxPlayer.EffectsVolume, 0.37f), "Apply retains changes in other tabs");
            var pipeline = QualitySettings.renderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Check(pipeline != null && Mathf.Approximately(pipeline.renderScale, 0.7f) &&
                QualitySettings.vSyncCount == 0 && Application.targetFrameRate == 60, "Quality and frame limit");
            yield return Click("그래픽");
            yield return Click("그래픽 품질");
            yield return Click("높음");
            yield return Click("Apply");
            Check(QualitySettings.renderPipeline != pipeline, "High quality restores original pipeline");
            yield return Click("게임");
            yield return Click("조준점 표시");
            yield return Escape();
            Check(GameObject.Find("Confirmation"), "Unsaved changes prompt");
            yield return Click("Reject");
            yield return Click("조준점 표시");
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
                CheckSavedSettingsCanvas();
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
                probe.enabled = false;
                yield return Escape();
                Check(GameObject.Find("Game Menu") && GameObject.Find("Return Home") &&
                    !input.IsGameplayInputEnabled && game.IsGameplayEnabled && Time.timeScale == 1f, "Live game menu");
                yield return Click("Open Settings");
                float openedAt = Time.time;
                yield return new WaitForSecondsRealtime(0.1f);
                Check(GameObject.Find("Settings Panel") && !input.IsGameplayInputEnabled &&
                    Time.time > openedAt && game.StageRunner.IsRunning && Time.timeScale == 1f, "Combat continues in settings");
                yield return Click("오디오");
                Check(GameObject.Find("효과음").GetComponent<Slider>().value == 37, "Settings survive scene changes");
                yield return Click("게임");
                Check(GameObject.Find("마우스 감도 입력").GetComponent<InputField>().text == "42.13" &&
                    GameObject.Find("정밀 조준 감도 입력").GetComponent<InputField>().text == "37.51",
                    "Both saved sensitivities are restored when opening settings in gameplay");
                if (attempt == 0)
                {
                    yield return Click("조준점 표시");
                    yield return Click("Apply");
                    yield return null;
                    Check(!GameObject.Find("Crosshair"), "Hide the active HUD crosshair");
                    yield return Click("조준점 표시");
                    yield return Click("Apply");
                    yield return null;
                    Check(GameObject.Find("Crosshair"), "Restore the active HUD crosshair");
                }
                yield return Escape();
                Check(GameObject.Find("Game Menu") && !GameObject.Find("Settings Panel"), "Settings back to menu");
                yield return Escape();
                Check(!GameObject.Find("Game Menu") && game.IsGameplayEnabled, "Escape closes game menu");
                yield return Escape();
                if (attempt == 0)
                {
                    yield return Click("Open Settings");
                    var health = FindFirstObjectByType<PlayerMortal>();
                    health.TakeDamage(health.HP, null);
                    yield return null;
                    Check(!GameObject.Find("Settings Panel") && FindFirstObjectByType<StageFlowUI>().IsDeathVisible,
                        "Death takes precedence over settings");
                    Check(game.TryRestartGame(), "Normal restart");
                    while (game != null) yield return null;
                }
                else
                {
                    yield return Click("Return Home");
                    while (game != null) yield return null;
                    yield return null;
                    Check(GameObject.Find("Home") && !FindFirstObjectByType<GameManager>() &&
                        Time.timeScale == 1f, "Return to main menu unloads the run");
                }
            }
        }

        private void CheckSavedSettingsCanvas()
        {
            var view = FindFirstObjectByType<SettingsView>(FindObjectsInactive.Include);
            Check(view != null && !view.gameObject.activeSelf, "Scene starts with the saved settings Canvas hidden");
        }
    }
}
