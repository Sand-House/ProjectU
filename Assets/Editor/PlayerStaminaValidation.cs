using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerStaminaValidation
    {
        private const string Running = "ProjectU.PlayerStaminaValidation";

        static PlayerStaminaValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Stamina Validation Driver").AddComponent<PlayerStaminaValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Stamina")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            var hudSettings = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<PlayerHUD>());
            hudSettings.FindProperty("game").objectReferenceValue = null;
            hudSettings.ApplyModifiedPropertiesWithoutUndo();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        public static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
            else
                EditorApplication.ExitPlaymode();
        }
    }

    // Inject snapshots after Reader.Update, so batch focus cannot hide Controller behavior.
    [DefaultExecutionOrder(-150)]
    public sealed class PlayerStaminaValidationDriver : MonoBehaviour
    {
        private PlayerInputReader input;
        private PlayerStamina stamina;
        private PlayerStat stat;
        private PlayerMotor motor;
        private PlayerHUD hud;
        private RectTransform staminaWidget;
        private Image staminaFill;
        private Camera staminaCamera;
        private IEnumerator gaugeChecks;
        private Vector3 initialPosition;
        private int phase;
        private int frames;
        private int notifications;
        private float phaseTime;
        private float previous;
        private float pauseRemaining;
        private double wallStarted;
        private bool finished;

        private void Start()
        {
            EnemyValidationIsolation.DisableDemoEnemies();
            try
            {
                wallStarted = EditorApplication.timeSinceStartup;
                Time.captureDeltaTime = 1f / 60f;
                input = UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>();
                stamina = input.GetComponent<PlayerStamina>();
                stat = input.GetComponent<PlayerStat>();
                motor = input.GetComponent<PlayerMotor>();
                hud = input.GetComponent<PlayerHUD>();
                var hudSettings = new SerializedObject(hud);
                staminaWidget = (RectTransform)hudSettings.FindProperty("staminaWidget").objectReferenceValue;
                staminaFill = (Image)hudSettings.FindProperty("staminaFill").objectReferenceValue;
                staminaCamera = (Camera)hudSettings.FindProperty("staminaCamera").objectReferenceValue;
                Check(staminaWidget != null && !staminaWidget.gameObject.activeSelf &&
                    staminaFill != null && staminaFill.sprite != null && staminaCamera != null,
                    "Saved stamina gauge is connected and starts hidden.");
                // Isolate resource timing from the full dash/post-delay validation.
                var motorSettings = new SerializedObject(motor);
                stat.DashDistance = 0.1f;
                motorSettings.FindProperty("dashDuration").floatValue = 0.01f;
                PlayerActionValidationUtility.Set(input.GetComponent<Combatant>().ActionContainer.GetAction<SoldierDashAction>(), "recoveryTime", 0f);
                motorSettings.ApplyModifiedPropertiesWithoutUndo();
                Check(stamina != null && stat != null && stamina.enabled, "Saved scene resource components.");
                foreach (Transform item in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject) == 0, "Missing script: " + item.name);
                var controller = new SerializedObject(input.GetComponent<PlayerController>());
                controller.FindProperty("maxInputBufferTime").floatValue = 0f;
                controller.ApplyModifiedPropertiesWithoutUndo();
                var actions = (UnityEngine.InputSystem.InputActionMap)typeof(PlayerInputReader)
                    .GetField("actions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(input);
                var dash = actions.FindAction("Dash", true);
                Check(dash.bindings.Count == 2 && dash.bindings[0].path == "<Keyboard>/leftShift" &&
                    dash.bindings[1].path == "<Keyboard>/rightShift", "Both Shift bindings.");
                Check(stat.AttackMultiplier == 1f && stat.MaxHealth == 100 && stat.MaxMagazine == 30 &&
                    stat.AttackSpeed == 1f && stat.MoveSpeed == 6f && stamina.Current == 100f && stamina.Max == 100f,
                    "Scene defaults and six stats.");

                // Use an isolated resource to check API edge cases without altering scene defaults.
                var unit = new GameObject("Stamina API Validation");
                unit.SetActive(false);
                var testStat = unit.AddComponent<PlayerStat>();
                var resource = unit.AddComponent<PlayerStamina>();
                var serialized = new SerializedObject(resource);
                serialized.FindProperty("current").floatValue = 40f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                unit.SetActive(true);
                Check(resource.Current == 40f, "Inspector starting amount is preserved.");
                Check(resource.CanConsume(25f) && resource.Current == 40f, "Validation is read-only.");
                foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                    Check(!resource.CanConsume(invalid) && !resource.TryConsume(invalid) && resource.Recover(invalid) == 0f,
                        "Invalid amount is ignored.");
                Check(resource.TryConsume(25f) && resource.Current == 15f, "Exact resource consumption.");
                float wait = resource.RecoveryDelayRemaining;
                Check(!resource.TryConsume(25f) && resource.Current == 15f && resource.RecoveryDelayRemaining == wait,
                    "Insufficient resource preserves amount and wait.");
                Check(resource.Recover(200f) == 85f && resource.Current == 100f && resource.RecoveryDelayRemaining == wait,
                    "Explicit recovery clamps to max and preserves wait.");
                Check(resource.TryConsume(100f) && resource.Current == 0f, "Exact depletion.");
                resource.enabled = false;
                resource.Recover(10f);
                Check(!resource.TryConsume(1f) && resource.Current == 10f, "Disabled component rejects consumption.");
                resource.enabled = true;
                testStat.MaxStamina = 5f;
                Check(resource.Current == 5f && resource.Max == 5f, "Lower maximum clamps reads immediately.");
                // One update commits the clamp before increasing the maximum again.
                typeof(PlayerStamina).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(resource, null);
                testStat.MaxStamina = 150f;
                Check(resource.Current == 5f, "Higher maximum does not refill.");
                var invalidUnit = new GameObject("Invalid Stat Settings Validation");
                invalidUnit.SetActive(false);
                var invalidStat = invalidUnit.AddComponent<PlayerStat>();
                PlayerActionValidationUtility.Set(invalidStat, "attackMultiplier", -1f);
                PlayerActionValidationUtility.Set(invalidStat, "maxHealth", 0);
                PlayerActionValidationUtility.Set(invalidStat, "maxMagazine", 0);
                PlayerActionValidationUtility.Set(invalidStat, "maxStamina", float.NaN);
                PlayerActionValidationUtility.Set(invalidStat, "moveSpeed", -1f);
                PlayerActionValidationUtility.Set(invalidStat, "attackSpeedMultiplier", float.PositiveInfinity);
                invalidUnit.SetActive(true);
                resource.RecoveryDelay = -1f;
                resource.RecoveryRate = float.NaN;
                Check(invalidStat.AttackMultiplier == 0f && invalidStat.MaxHealth == 1 &&
                    invalidStat.MaxMagazine == 1 && invalidStat.MaxStamina == 0f && invalidStat.MoveSpeed == 0f &&
                    invalidStat.AttackSpeed == 0.01f && resource.RecoveryDelay == 0f && resource.RecoveryRate == 0f,
                    "Invalid stat and recovery settings are clamped.");
                UnityEngine.Object.Destroy(invalidUnit);
                UnityEngine.Object.Destroy(unit);

                stamina.OnChanged += (current, max) =>
                {
                    notifications++;
                    Check(current >= 0f && current <= max && current == stamina.Current, "Consistent change notification.");
                };
                phaseTime = Time.time;
            }
            catch (Exception exception) { Fail(exception); }
        }

        private void Update()
        {
            if (finished)
                return;
            try
            {
                Check(EditorApplication.timeSinceStartup - wallStarted < 60, "Validation timed out.");
                SetInput("IsGameplayInputEnabled", input.isActiveAndEnabled && Time.timeScale > 0f);
                SetInput("Move", Vector2.zero);
                SetInput("Jump", default(ButtonInputState));
                SetInput("Dash", default(ButtonInputState));
                SetInput("PrimaryFire", default(ButtonInputState));
                SetInput("SecondaryFire", default(ButtonInputState));
                if (phase == 0 && Time.time - phaseTime > 0.2f)
                {
                    initialPosition = input.transform.position;
                    stamina.RecoveryDelay = 0.3f;
                    stamina.RecoveryRate = 40f;
                    SetInput("Dash", Snapshot(true, true, false));
                    phase = 1;
                    frames = 0;
                }
                else if (phase == 1)
                    SetInput("Dash", Snapshot(false, true, false));
                else if (phase == 2 && Time.time - phaseTime > 0.15f)
                {
                    Check(stamina.Current == 75f, "No recovery before wait.");
                    SetInput("Dash", Snapshot(true, true, false));
                    phase = 3;
                    frames = 0;
                }
                else if (phase == 6 && Time.time - phaseTime > 0.4f)
                {
                    previous = stamina.Current;
                    phase = 7;
                    phaseTime = Time.time;
                }
            }
            catch (Exception exception) { Fail(exception); }
        }

        private void LateUpdate()
        {
            if (finished)
                return;
            try
            {
                if (gaugeChecks != null)
                {
                    if (gaugeChecks.MoveNext()) return;
                    Debug.Log("PLAYER STAMINA VALIDATION PASSED: resource API, Shift dashes, recovery and pause, consumption-driven HUD placement, fill, timeout and death.");
                    finished = true;
                    PlayerStaminaValidation.Finish(0);
                    return;
                }
                frames++;
                if (phase == 1)
                {
                    Check(stamina.Current == 75f, "Press consumes once; holding does not repeat.");
                    // Headless batches can run three frames before the short dash finishes.
                    if (frames >= 3 && motor.CanPerformActions)
                    {
                        Check(staminaWidget.gameObject.activeInHierarchy && Mathf.Approximately(staminaFill.fillAmount, 0.75f),
                            "A successful Shift dash reveals its spent stamina.");
                        Vector3 displacement = input.transform.position - initialPosition;
                        displacement.y = 0f;
                        Check(Mathf.Abs(displacement.magnitude - 0.1f) < 0.02f, "Shift also requests the configured dash displacement.");
                        phase = 2;
                        phaseTime = Time.time;
                    }
                }
                else if (phase == 3)
                {
                    Check(stamina.Current == 50f && stamina.RecoveryDelayRemaining == stamina.RecoveryDelay,
                        "Second press consumes without cooldown and restarts wait.");
                    phase = 4;
                    phaseTime = Time.time;
                }
                else if (phase == 4)
                {
                    Check(stamina.Current == 50f, "Second consumption resets recovery delay.");
                    if (Time.time - phaseTime > 0.15f)
                    {
                        previous = stamina.Current;
                        pauseRemaining = stamina.RecoveryDelayRemaining;
                        Time.timeScale = 0f;
                        phase = 5;
                        frames = 0;
                    }
                }
                else if (phase == 5)
                {
                    Check(stamina.Current == previous && stamina.RecoveryDelayRemaining == pauseRemaining,
                        "Pause freezes amount and remaining delay.");
                    Check(staminaWidget.gameObject.activeSelf, "Pause keeps the active stamina gauge visible.");
                    if (frames >= 5)
                    {
                        Time.timeScale = 1f;
                        phase = 6;
                        phaseTime = Time.time;
                    }
                }
                else if (phase == 7 && Time.time - phaseTime >= 0.5f)
                {
                    float expected = (Time.time - phaseTime) * stamina.RecoveryRate;
                    Check(stamina.Current > previous && Mathf.Abs((stamina.Current - previous) - expected) < 3f,
                        "Automatic recovery follows configured game-time rate.");
                    Check(stamina.TryConsume(25f), "Can consume during recovery.");
                    stamina.RecoveryDelay = 0f;
                    stamina.RecoveryRate = 0f;
                    previous = stamina.Current;
                    phase = 8;
                    phaseTime = Time.time;
                }
                else if (phase == 8 && Time.time - phaseTime > 0.4f)
                {
                    Check(stamina.Current == previous, "Zero rate disables automatic recovery.");
                    stamina.RecoveryRate = 10000f;
                    phase = 9;
                }
                else if (phase == 9 && stamina.Current == stamina.Max)
                {
                    stat.MoveSpeed = 3f;
                    Check(motor.MoveSpeed == 3f, "Motor uses PlayerStat.MoveSpeed.");
                    Check(notifications >= 4, "Resource changes emit notifications.");
                    gaugeChecks = ValidateGauge();
                }
            }
            catch (Exception exception) { Fail(exception); }
        }

        private IEnumerator ValidateGauge()
        {
            float displaySeconds = new SerializedObject(hud).FindProperty("staminaDisplaySeconds").floatValue;
            stamina.RecoveryRate = 0f;
            Check(stamina.TryConsume(25f), "Direct stamina consumption is accepted.");
            double firstSpend = Time.timeAsDouble;
            yield return null;

            Vector3 playerPoint = staminaCamera.WorldToScreenPoint(input.transform.position + Vector3.up * 0.26f);
            Vector2 gaugePoint = RectTransformUtility.WorldToScreenPoint(null, staminaWidget.position);
            Check(staminaWidget.gameObject.activeInHierarchy && gaugePoint.x > playerPoint.x &&
                Mathf.Abs(gaugePoint.y - playerPoint.y) < 1f, "Gauge is drawn to the player's right at torso height.");
            while (Time.timeAsDouble < firstSpend + 0.75 * displaySeconds) yield return null;

            Check(stamina.TryConsume(25f), "Another successful spend extends the display.");
            double secondSpend = Time.timeAsDouble;
            yield return null;
            stat.MaxStamina = 125f;
            stamina.Recover(10f);
            yield return null;
            Check(Mathf.Approximately(staminaFill.fillAmount, 60f / 125f),
                "Gauge uses both the restored amount and the new maximum.");

            while (Time.timeAsDouble < firstSpend + displaySeconds + 0.05) yield return null;
            Check(staminaWidget.gameObject.activeSelf, "Gauge stays visible past the first spend's deadline.");
            while (Time.timeAsDouble < secondSpend + 0.75 * displaySeconds) yield return null;
            Check(!stamina.TryConsume(stamina.Max), "An unaffordable spend is rejected.");
            stamina.RecoveryRate = 5f;
            while (Time.timeAsDouble < secondSpend + displaySeconds + 0.05) yield return null;
            Check(!staminaWidget.gameObject.activeSelf, "Gauge times out during recovery despite a rejected spend.");

            stamina.Recover(1000f);
            yield return null;
            Check(!staminaWidget.gameObject.activeSelf, "Recovery alone leaves the gauge hidden.");
            Check(stamina.TryConsume(25f), "A later successful spend reveals the gauge again.");
            yield return null;
            Check(staminaWidget.gameObject.activeSelf, "Gauge returns after a successful spend.");
            input.GetComponent<Mortal>().Dead();
            yield return null;
            Check(!staminaWidget.gameObject.activeSelf, "Death clears the gauge.");
        }

        private void SetInput(string name, object value)
        {
            typeof(PlayerInputReader).GetProperty(name).SetValue(input, value);
        }

        private static ButtonInputState Snapshot(bool pressed, bool held, bool released)
        {
            return (ButtonInputState)Activator.CreateInstance(typeof(ButtonInputState),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { pressed, held, released }, null);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private void Fail(Exception exception)
        {
            finished = true;
            Debug.LogException(exception);
            PlayerStaminaValidation.Finish(1);
        }
    }
}
