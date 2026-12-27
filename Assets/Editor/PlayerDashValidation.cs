using System.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerDashValidation
    {
        private const string Running = "ProjectU.PlayerDashValidation";

        static PlayerDashValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Dash Validation Driver").AddComponent<PlayerDashValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Dash")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        internal static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }

    // Feed snapshots after Reader.Update; inspect outcomes after all LateUpdate consumers.
    [DefaultExecutionOrder(-150)]
    public sealed class PlayerDashValidationDriver : MonoBehaviour
    {
        private const float ExpectedDashDistance = 5f;
        private const float ExpectedDashDuration = 0.25f;
        private const float ExpectedDashRecovery = 0.12f;
        private const float RollMiddleProgress = 0.45f;
        private static readonly Vector3 DashTestPosition = new Vector3(-12f, 1.05f, -12f);

        private PlayerInputReader input;
        private PlayerMotor motor;
        private PlayerStamina stamina;
        private SoilderAnimation animationController;
        private PlayerCombat attacks;
        private PlayerCamera cameraController;
        private Vector2 movement;
        private bool dashPress;
        private bool dashHeld;
        private bool otherActions;
        private bool reloadPress;
        private bool grenadePress;
        private bool fireHeld;
        private int executed;
        private int grenadeExecutions;
        private int cancelled;
        private int dashExecutions;
        private bool dashEventStateValid = true;
        private double started;
        private readonly List<string> checks = new List<string>();

        private IEnumerator Start()
        {
            EnemyValidationIsolation.DisableDemoEnemies();
            IEnumerator validation = Validate();
            while (true)
            {
                bool more;
                object current = null;
                try
                {
                    more = validation.MoveNext();
                    if (more) current = validation.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    PlayerDashValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("PLAYER DASH VALIDATION PASSED: " + checks.Count + " checks; " + string.Join(", ", checks));
            PlayerDashValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            started = EditorApplication.timeSinceStartup;
            Time.captureDeltaTime = 1f / 60f;
            input = UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>();
            motor = input.GetComponent<PlayerMotor>();
            stamina = input.GetComponent<PlayerStamina>();
            animationController = input.GetComponent<SoilderAnimation>();
            attacks = input.GetComponent<PlayerCombat>();
            PlayerActionValidationUtility.UseSecondaryAttackFixture(attacks);
            cameraController = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            Animator animator = input.GetComponentInChildren<Animator>();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var settings = new SerializedObject(motor);
            var dashAction = input.GetComponent<Combatant>().ActionContainer.GetAction<SoilderDashAction>();
            float dashDuration = settings.FindProperty("dashDuration").floatValue;
            Check(Mathf.Approximately(input.GetComponent<PlayerStat>().DashDistance, ExpectedDashDistance) &&
                Mathf.Approximately(dashDuration, ExpectedDashDuration) &&
                Mathf.Approximately(dashAction.RecoveryTime, ExpectedDashRecovery), "saved Inspector dash settings");
            AnimationClip[] rolls = animator.runtimeAnimatorController.animationClips
                .Where(clip => clip.name.StartsWith("Dash Roll ", StringComparison.Ordinal)).Distinct().ToArray();
            Check(rolls.Length == 3 && rolls.All(clip => clip.humanMotion && !clip.isLooping &&
                clip.length > 0f && Mathf.Approximately(clip.length, rolls[0].length)),
                "three nonlooping Humanoid clips have matching authored durations");
            var animatorController = animator.runtimeAnimatorController as AnimatorController;
            AnimatorState rollState = animatorController?.layers[0].stateMachine.states.Select(child => child.state)
                .FirstOrDefault(state => state.name == "Dash Roll");
            Check(rollState != null && rollState.timeParameterActive && rollState.timeParameter == "DashProgress",
                "roll samples normalized movement progress independently of clip length");
            // Retain the immediate-lock probes; buffered follow-ups have their own suite.
            SetField(input.GetComponent<PlayerController>(), "maxInputBufferTime", 0f);
            stamina.RecoveryRate = 0f;
            motor.OnDashExecuted += () =>
            {
                dashExecutions++;
                dashEventStateValid &= motor.IsDashing && !motor.CanPerformActions;
            };
            attacks.AttackExecuted += slot =>
            {
                executed++;
                if (slot == PlayerActionSlot.Skill1) grenadeExecutions++;
            };
            foreach (PlayerActionBinding binding in attacks.ActionBindings.Where(item => item.Attack != null).ToList())
                PlayerActionValidationUtility.For(binding.Attack).OnCancelled += reason => cancelled++;
            gameObject.AddComponent<PlayerDashValidationObserver>().Driver = this;
            yield return new WaitForSeconds(0.2f);

            // Reject both input and direct requests throughout a jump without deferring to landing.
            stamina.Recover(100f);
            int airborneDashBaseline = dashExecutions;
            motor.RequestJump();
            yield return null;
            Check(!motor.IsGrounded && motor.VerticalSpeed > 0f, "airborne dash probe starts with an actual jump");
            Check(!motor.TryDash(Vector3.forward) && dashExecutions == airborneDashBaseline,
                "direct dash is rejected while rising without an event");
            float airborneRecoveryDelay = stamina.RecoveryDelayRemaining;
            dashPress = dashHeld = true;
            yield return null;
            Check(!motor.IsDashing && stamina.Current == 100f &&
                stamina.RecoveryDelayRemaining <= airborneRecoveryDelay &&
                input.GetComponent<PlayerController>().BufferedAction == PlayerActionSlot.None,
                "rising dash input spends no stamina and leaves no reservation");
            while (motor.VerticalSpeed > 0f) yield return null;
            Check(!motor.IsGrounded && !motor.TryDash(Vector3.forward), "direct dash is rejected while falling");
            dashPress = true;
            yield return null;
            Check(!motor.IsDashing && stamina.Current == 100f && dashExecutions == airborneDashBaseline,
                "falling dash input spends no stamina and emits no event");
            while (!motor.IsGrounded) yield return null;
            yield return null;
            Check(motor.CanDash && !motor.IsDashing && stamina.Current == 100f &&
                dashExecutions == airborneDashBaseline, "holding rejected airborne input never dashes on landing");
            dashPress = true;
            yield return null;
            Check(motor.IsDashing && stamina.Current == 75f && dashExecutions == airborneDashBaseline + 1,
                "a fresh grounded press starts exactly one dash after landing");
            dashHeld = false;
            while (!motor.CanPerformActions) yield return null;

            // Verify idle/forward/left/back/right/diagonal with rotated camera headings.
            Vector2[] directions = { Vector2.zero, Vector2.up, Vector2.left, Vector2.down, Vector2.right,
                new Vector2(-1f, -1f).normalized, new Vector2(1f, 1f).normalized };
            foreach (Vector2 direction in directions)
            {
                ResetPosition();
                stamina.Recover(100f);
                float yaw = direction == Vector2.zero ? 90f : 35f;
                typeof(PlayerCamera).GetProperty("Yaw").SetValue(cameraController, yaw);
                movement = direction;
                Vector3 expected = Quaternion.Euler(0f, yaw, 0f) *
                    (direction == Vector2.zero ? Vector3.forward : new Vector3(direction.x, 0f, direction.y));
                Vector3 before = input.transform.position;
                int dashBaseline = dashExecutions;
                dashPress = dashHeld = true;
                yield return null;
                Check(motor.IsDashing && !motor.CanPerformActions && !motor.CanJump && stamina.Current == 75f,
                    "press starts one dash and consumes 25: " + direction);
                Check(dashExecutions == dashBaseline + 1 && dashEventStateValid,
                    "OnDashExecuted fires once after dash state is initialized: " + direction);
                double dashStarted = Time.timeAsDouble - (dashDuration - GetField<float>(motor, "dashRemaining"));
                // Stop normal movement, then turn the camera mid-dash to prove direction is captured.
                movement = Vector2.zero;
                typeof(PlayerCamera).GetProperty("Yaw").SetValue(cameraController, yaw + 80f);
                bool leanedTowardTravel = false;
                while (motor.IsDashing && animator.GetFloat("DashProgress") < RollMiddleProgress)
                {
                    if (IsRolling(animator) && Vector3.Dot(hips.up, expected) > 0.1f)
                        leanedTowardTravel = true;
                    yield return null;
                }
                Check(leanedTowardTravel,
                    "roll leans toward actual travel, including the mirrored side: " + direction);
                Vector2 localDirection = direction == Vector2.zero ? Vector2.up : direction;
                Check(motor.IsDashing && IsRolling(animator) && animator.GetLayerWeight(1) == 0f && !animationController.CanApplyAimPose &&
                    Mathf.Abs(animator.GetFloat("DashX") - localDirection.x) < 0.01f &&
                    Mathf.Abs(animator.GetFloat("DashZ") - localDirection.y) < 0.01f &&
                    Mathf.Abs(Mathf.DeltaAngle(input.transform.eulerAngles.y, yaw)) < 0.1f,
                    "roll uses the committed heading and suppresses upper body aim: " + direction);
                AnimatorClipInfo[] playing = animator.GetCurrentAnimatorClipInfo(0);
                string[] activeClips = playing.Where(info => info.weight > 0.05f).Select(info => info.clip.name).ToArray();
                Check(activeClips.Contains(localDirection.y < 0f ? "Dash Roll Backward" : "Dash Roll Forward") ==
                        (Mathf.Abs(localDirection.y) > 0.01f) &&
                    activeClips.Contains("Dash Roll Side") == (Mathf.Abs(localDirection.x) > 0.01f),
                    "cardinal or adjacent diagonal roll clips: " + direction);
                Check(Mathf.Abs(animator.GetFloat("DashProgress") - (1f - GetField<float>(motor, "dashRemaining") / dashDuration)) < 0.01f,
                    "roll progress follows the actual dash duration: " + direction);
                bool invertedPose = hips.up.y < -0.75f;
                while (motor.IsDashing)
                {
                    yield return null;
                    if (motor.IsDashing && hips.up.y < -0.75f) invertedPose = true;
                }
                Check(invertedPose, "full-body roll passes through an inverted pose: " + direction);
                Vector3 displacement = input.transform.position - before;
                displacement.y = 0f;
                Check(Vector3.Distance(displacement, expected * ExpectedDashDistance) < 0.03f &&
                    Math.Abs(Time.timeAsDouble - dashStarted - dashDuration) <= 2f * Time.deltaTime,
                    "five-meter fixed direction: " + direction + " actual=" + displacement);
                Check(motor.IsDashPostDelay && !motor.CanPerformActions && motor.CanJump,
                    "post-delay permits jump while blocking other actions");
                while (!motor.CanPerformActions) yield return null;
                Check(animationController.CanApplyAimPose && animator.GetLayerWeight(1) == 1f && !IsRolling(animator),
                    "full upper body and aim return by the end of recovery: " + direction);
                yield return new WaitForSeconds(0.1f);
                Check(stamina.Current == 75f && dashExecutions == dashBaseline + 1,
                    "held Shift never repeats or emits another dash event after recovery");
                dashHeld = false;
            }

            // Same-frame priority, pending attack/reload cancellation, spam and recovery movement.
            ResetPosition();
            stamina.Recover(100f);
            SetField(attacks, "currentAmmo", attacks.MaxAmmo - 1);
            reloadPress = true;
            yield return null;
            yield return null;
            Check(animationController.IsReloading, "reload begins before dash");
            AttackBase primary = attacks.GetBinding(PlayerActionSlot.PrimaryFire).Attack;
            var windupData = Instantiate((HitscanAttackData)primary.Data);
            SetField(windupData, "windupTime", 0.1f);
            SetField(primary, "data", windupData);
            Check(!PlayerActionValidationUtility.For(primary).TryStart(attacks.GetBinding(PlayerActionSlot.PrimaryFire).Origin,
                attacks.GetAimPoint()) && PlayerActionValidationUtility.For(primary).Phase != ActionPhase.Windup,
                "reload rejects a direct primary action before accepting windup");
            int baseline = executed;
            int eventBaseline = dashExecutions;
            dashPress = dashHeld = otherActions = true;
            yield return null;
            yield return null;
            Check(!animationController.IsReloading && PlayerActionValidationUtility.For(primary).Phase != ActionPhase.Windup && cancelled == 0,
                "dash cancels reload after its primary guard rejected pending fire");
            Check(motor.VerticalSpeed <= 0f && stamina.Current == 75f && executed == baseline,
                "dash wins over simultaneous jump, fire, grenade, reload and repeated Shift");
            while (motor.IsDashing) yield return null;
            Check(animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Rifle Aim"),
                "dash event transitions the upper-body animation to rifle aim");
            float aimTime = animator.GetCurrentAnimatorStateInfo(1).normalizedTime;
            Vector3 recoveryStart = input.transform.position;
            movement = Vector2.right;
            float recoveryStarted = Time.time;
            Check(motor.CanJump, "dash post-delay accepts jump requests");
            motor.RequestJump();
            yield return null;
            Check(motor.IsDashPostDelay && motor.VerticalSpeed > 0f && executed == baseline &&
                stamina.Current == 75f && !animationController.IsReloading,
                "jump executes during dash post-delay without unlocking attacks reload or another dash");
            while (!motor.CanPerformActions) yield return null;
            Check(Time.time - recoveryStarted >= 0.1f &&
                Vector3.ProjectOnPlane(input.transform.position - recoveryStart, Vector3.up).magnitude > 0.5f &&
                executed == baseline && stamina.Current == 75f && !animationController.IsReloading,
                "post-delay permits WASD and jump while rejecting other actions without spending stamina");
            Check(dashExecutions == eventBaseline + 1 &&
                animator.GetCurrentAnimatorStateInfo(1).normalizedTime > aimTime,
                "rejected dash presses emit no event and rifle aim continues without restarting");
            otherActions = false;
            movement = Vector2.zero;
            dashHeld = false;
            fireHeld = true;
            yield return new WaitForSeconds(0.2f);
            Check(executed > baseline, "held fire resumes after action lock");
            fireHeld = false;
            while (!motor.CanPerformActions) yield return null;
            stamina.Recover(100f);
            while (!PlayerActionValidationUtility.For(primary).CanStart) yield return null;
            Check(PlayerActionValidationUtility.For(primary).TryStart(attacks.GetBinding(PlayerActionSlot.PrimaryFire).Origin, attacks.GetAimPoint()) &&
                PlayerActionValidationUtility.For(primary).Phase == ActionPhase.Windup, "primary windup is accepted after reload cancellation");
            int cancellationsBeforeDash = cancelled;
            dashPress = true;
            yield return null;
            Check(!motor.IsDashing && stamina.Current == 100f, "attack windup rejects a dash without spending stamina");
            yield return null;
            Check(PlayerActionValidationUtility.For(primary).Phase == ActionPhase.Windup && cancelled == cancellationsBeforeDash,
                "rejected dash preserves the accepted primary windup");
            while (!motor.CanPerformActions) yield return null;
            dashPress = true;
            yield return null;
            Check(motor.IsDashing && stamina.Current == 75f, "fresh dash press succeeds after attack recovery");
            while (!motor.CanPerformActions) yield return null;

            ResetPosition();
            stamina.TryConsume(stamina.Current - 10f);
            float wait = stamina.RecoveryDelayRemaining;
            Vector3 insufficientStart = input.transform.position;
            eventBaseline = dashExecutions;
            dashPress = true;
            yield return null;
            Vector3 insufficientDisplacement = input.transform.position - insufficientStart;
            insufficientDisplacement.y = 0f;
            Check(!motor.IsDashing && stamina.Current == 10f &&
                insufficientDisplacement.magnitude < 0.02f &&
                stamina.RecoveryDelayRemaining <= wait && dashExecutions == eventBaseline,
                "insufficient stamina rejects dash without displacement or event");

            // Isolate visual interruption from the saved grenade's recovery/cooldown.
            AttackBase grenade = attacks.GetBinding(PlayerActionSlot.Skill1).Attack;
            var visualGrenadeData = Instantiate((ProjectileAttackData)grenade.Data);
            SetField(visualGrenadeData, "recoveryTime", 0f);
            SetField(visualGrenadeData, "cooldown", 0f);
            SetField(grenade, "data", visualGrenadeData);
            // A dash cancels grenade visuals once the gameplay action lock has ended.
            ResetPosition();
            typeof(PlayerCamera).GetProperty("Yaw").SetValue(cameraController, 0f);
            stamina.Recover(100f);
            int grenadeBaseline = grenadeExecutions;
            grenadePress = true;
            yield return new WaitForSeconds(0.12f);
            Check(grenadeExecutions == grenadeBaseline + 1 && animationController.IsThrowingGrenade,
                "Skill1 still launches once and starts the grenade animation");
            dashPress = true;
            yield return new WaitForSeconds(0.12f);
            Check(!animationController.IsThrowingGrenade &&
                animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Rifle Aim") &&
                grenadeExecutions == grenadeBaseline + 1,
                "dash interrupts an active grenade animation without another launch");
            while (!motor.CanPerformActions) yield return null;
            grenadePress = true;
            yield return new WaitForSeconds(0.12f);
            Check(grenadeExecutions == grenadeBaseline + 2 && animationController.IsThrowingGrenade,
                "a fresh Skill1 press works after dash recovery");

            // A launch in LateUpdate can leave Skill1 pending until the next Animator evaluation.
            animator.SetTrigger("Skill1");
            Check(motor.TryDash(Vector3.forward), "dash accepts a pending grenade visual trigger");
            yield return new WaitForSeconds(0.12f);
            Check(!animationController.IsThrowingGrenade &&
                animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Rifle Aim"),
                "dash clears the pending Skill1 trigger instead of replaying the throw");
            while (!motor.CanPerformActions) yield return null;
            Check(!animationController.IsThrowingGrenade && grenadeExecutions == grenadeBaseline + 2,
                "grenade animation and launch do not replay after dash recovery");

            // CharacterController must stop at walls, even when duration is shorter than one frame.
            ResetPosition();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Dash Validation Wall";
            Vector3 shortDashStart = input.transform.position;
            wall.transform.position = shortDashStart + new Vector3(0f, 1f, 2f);
            wall.transform.localScale = new Vector3(10f, 5f, 0.2f);
            Physics.SyncTransforms();
            typeof(PlayerCamera).GetProperty("Yaw").SetValue(cameraController, 0f);
            SetField(motor, "dashDuration", 0.005f);
            SetField(dashAction, "recoveryTime", 0f);
            stamina.Recover(100f);
            dashPress = true;
            yield return null;
            yield return null;
            float shortDashDistance = input.transform.position.z - shortDashStart.z;
            Check(shortDashDistance > 0.5f && shortDashDistance < 1.8f &&
                motor.CanPerformActions, "short dash respects wall collision and zero post-delay");
            Destroy(wall);
            yield return null;

            // Capture distance/time settings at start, and freeze both phases when paused.
            ResetPosition();
            stamina.Recover(100f);
            var stat = input.GetComponent<PlayerStat>();
            stat.DashDistance = 3f;
            SetField(motor, "dashDuration", 0.4f);
            SetField(dashAction, "recoveryTime", 0.25f);
            Vector3 customDashStart = input.transform.position;
            dashPress = true;
            yield return null;
            Vector3 pausePosition = input.transform.position;
            float remaining = GetField<float>(motor, "dashRemaining");
            float progressBeforePause = animator.GetFloat("DashProgress");
            Time.timeScale = 0f;
            eventBaseline = dashExecutions;
            Check(!motor.TryDash(Vector3.forward) && dashExecutions == eventBaseline,
                "paused dash request emits no event");
            for (int i = 0; i < 4; i++) yield return null;
            Check(input.transform.position == pausePosition && GetField<float>(motor, "dashRemaining") == remaining &&
                animator.GetFloat("DashProgress") == progressBeforePause &&
                !motor.CanPerformActions, "pause freezes dash position and duration");
            Time.timeScale = 1f;
            while (motor.IsDashing) yield return null;
            Check(Mathf.Abs(input.transform.position.z - customDashStart.z - 3f) < 0.03f, "custom distance and longer duration");
            remaining = motor.GetComponent<Combatant>().ActionContainer.GetAction<SoilderDashAction>().RecoveryRemaining;
            Time.timeScale = 0f;
            for (int i = 0; i < 4; i++) yield return null;
            Check(motor.GetComponent<Combatant>().ActionContainer.GetAction<SoilderDashAction>().RecoveryRemaining == remaining && !motor.CanPerformActions && !motor.CanJump,
                "pause freezes post-delay");
            Time.timeScale = 1f;
            while (!motor.CanPerformActions) yield return null;

            // An inactive visual component must unsubscribe, then synchronize on re-enable.
            animationController.enabled = false;
            animator.Play("Upper Body.Reloading", 1, 0f);
            animator.Update(0f);
            stamina.Recover(100f);
            dashPress = true;
            yield return null;
            Check(animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Reloading"),
                "disabled animation controller does not receive dash events");
            animationController.enabled = true;
            yield return new WaitForSeconds(0.08f);
            Check(IsRolling(animator) && animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Rifle Aim") &&
                Mathf.Abs(animator.GetFloat("DashProgress") - (1f - GetField<float>(motor, "dashRemaining") / 0.4f)) < 0.01f,
                "reenabled animation controller synchronizes an ongoing dash");
            while (!motor.CanPerformActions) yield return null;

            // The event may arrive before Animation.Update re-enables a paused Animator.
            reloadPress = true;
            yield return null;
            yield return null;
            Check(animationController.IsReloading, "reload begins before paused dash-event probe");
            Time.timeScale = 0f;
            for (int i = 0; i < 3; i++) yield return null;
            stamina.Recover(100f);
            dashPress = true;
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.08f);
            Check(!animationController.IsReloading && animator.enabled && IsRolling(animator) &&
                animator.GetCurrentAnimatorStateInfo(1).IsName("Upper Body.Rifle Aim"),
                "dash event on the resume frame cancels reload and restores rifle aim");
            while (!motor.CanPerformActions) yield return null;
            stamina.Recover(100f);
            dashPress = true;
            yield return null;
            motor.enabled = false;
            Check(!motor.IsDashing && !motor.IsDashPostDelay && motor.CanPerformActions && !motor.CanJump,
                "disabling motor clears dash and action lock");
            eventBaseline = dashExecutions;
            Check(!motor.TryDash(Vector3.forward) && dashExecutions == eventBaseline,
                "disabled motor rejects dash without an event");
            yield return new WaitForSeconds(0.09f);
            Check(!IsRolling(animator) && animator.GetLayerWeight(1) == 1f && animationController.CanApplyAimPose,
                "cancelling movement returns the Animator and aim to normal");
            Time.captureDeltaTime = 0f;
        }

        private void Update()
        {
            if (input == null) return;
            bool actionPress = otherActions && (!motor.CanPerformActions || dashPress);
            SetInput("IsGameplayInputEnabled", input.isActiveAndEnabled && Time.timeScale > 0f);
            SetInput("Move", movement);
            SetInput("Dash", Snapshot(dashPress || actionPress, dashHeld || actionPress));
            SetInput("Jump", Snapshot(actionPress, actionPress));
            SetInput("Reload", Snapshot(reloadPress || actionPress, actionPress));
            SetInput("PrimaryFire", Snapshot(actionPress, fireHeld || actionPress));
            SetInput("SecondaryFire", Snapshot(actionPress, actionPress));
            SetInput("Skill1", Snapshot(grenadePress || actionPress, actionPress));
            SetInput("Skill2", Snapshot(actionPress, actionPress));
            SetInput("Ultimate", Snapshot(actionPress, actionPress));
            dashPress = reloadPress = grenadePress = false;
        }

        internal void Observe()
        {
            if (input == null) return;
            if (EditorApplication.timeSinceStartup - started > 90d)
            {
                Debug.LogError("Dash validation timed out.");
                PlayerDashValidation.Finish(1);
            }
        }

        private void ResetPosition()
        {
            CharacterController body = input.GetComponent<CharacterController>();
            body.enabled = false;
            input.transform.position = DashTestPosition;
            body.enabled = true;
            Physics.SyncTransforms();
            SetField(motor, "verticalSpeed", 0f);
            body.Move(Vector3.down * 0.1f);
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks.Add(message);
        }

        private static bool IsRolling(Animator animator) => animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Dash Roll");

        private void SetInput(string name, object value) => typeof(PlayerInputReader).GetProperty(name).SetValue(input, value);

        private static ButtonInputState Snapshot(bool pressed, bool held) =>
            (ButtonInputState)Activator.CreateInstance(typeof(ButtonInputState), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { pressed, held, false }, null);

        private static void SetField(object target, string name, object value)
        { PlayerActionValidationUtility.Set(target, name, value); }

        private static T GetField<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    [DefaultExecutionOrder(200)]
    public sealed class PlayerDashValidationObserver : MonoBehaviour
    {
        internal PlayerDashValidationDriver Driver;
        private void LateUpdate() => Driver.Observe();
    }
}
