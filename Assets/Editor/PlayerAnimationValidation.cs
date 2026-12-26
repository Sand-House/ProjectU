using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerAnimationValidation
    {
        private const string Running = "ProjectU.PlayerAnimationValidation";

        static PlayerAnimationValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Animation Validation Driver").AddComponent<PlayerAnimationValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Animation")]
        public static void Run()
        {
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
                GameFlowValidationUtility.DisableAutomaticGameFlow();
                AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                    "Assets/Characters/Soldier/Animator/Soldier.controller");
                Check(controller != null && controller.layers.Length == 2, "Two Animator layers.");
                AvatarMask mask = controller.layers[1].avatarMask;
                Check(mask != null && mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body) &&
                    !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Root) &&
                    !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg) &&
                    !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), "Upper-body mask excludes root/legs.");
                Check(controller.animationClips.Distinct().Count() == 16,
                    "The eleven imported clips, First Aid, Overclock and three dash rolls are used.");
                AnimationClip toss = controller.animationClips.Single(clip => clip.name == "Toss Grenade");
                Check(toss.humanMotion && !toss.isLooping && toss.events.Length == 0,
                    "Grenade clip is a one-shot Humanoid animation without launch events.");
                AnimatorState tossState = controller.layers[1].stateMachine.states
                    .Single(child => child.state.name == toss.name).state;
                Check(tossState.motion == toss && tossState.mirror && !tossState.mirrorParameterActive,
                    "The upper-body toss mirrors the throw to the left hand.");
                CheckCastClip(controller.layers[1].stateMachine, "First Aid", "FirstAidProgress",
                    UnityEngine.Object.FindFirstObjectByType<SoilderSkill2Action>());
                CheckCastClip(controller.layers[1].stateMachine, "Overclock", "OverclockProgress",
                    UnityEngine.Object.FindFirstObjectByType<SoilderUltimateAction>());
                foreach (Transform transform in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) == 0,
                        "Missing script: " + transform.name);
                SessionState.SetBool(Running, true);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        private static void CheckCastClip(AnimatorStateMachine upperBody, string name, string progress, PlayerActionBase action)
        {
            AnimatorState state = upperBody.states.Single(child => child.state.name == name).state;
            Check(state.motion is AnimationClip clip && clip.humanMotion && !clip.isLooping && clip.events.Length == 0 &&
                action != null && Mathf.Approximately(clip.length, action.WindupTime + action.RecoveryTime) &&
                state.timeParameterActive && state.timeParameter == progress,
                name + " is an upper-body Humanoid clip sampled by action phase without gameplay events.");
        }

        public static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        public static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
            else
                EditorApplication.ExitPlaymode();
        }
    }

    // Synthetic input is injected after Reader.Update so batch focus/cursor behavior
    // cannot hide the movement, animation or same-frame firing checks.
    [DefaultExecutionOrder(-150)]
    public sealed class PlayerAnimationValidationDriver : MonoBehaviour
    {
        private const int BackpedalCycleSampleCount = 13;
        private const int ForwardCycleSampleCount = 25;
        private static readonly Vector3[] IdleStockSamples = { Vector3.zero };
        private static readonly Vector3[] MovingStockSamples = { Vector3.zero, Vector3.up * 0.06f, Vector3.down * 0.06f };
        // Sample the raised rim and the sides of the butt plate as well as the center.
        private static readonly Vector3[] StockRimSamples =
        {
            Vector3.zero, new Vector3(0f, -0.058f, 0.014f),
            new Vector3(-0.019f, 0.091f, 0.006f), new Vector3(0.019f, 0.091f, 0.006f),
            new Vector3(-0.033f, 0.111f, 0.042f), new Vector3(0.033f, 0.111f, 0.042f)
        };

        [Serializable]
        private sealed class Report
        {
            public string unityVersion;
            public int shots;
            public int aimedFrames;
            public float maximumMuzzleAngle;
            public float maximumAttackAngle;
            public float maximumMuzzleOriginDistance;
            public float maximumLeftGripDistance;
            public float maximumRightGripDistance;
            public bool idleStockSeated;
            public int strafePoseChecks;
            public int strafeStockOcclusionChecks;
            public int backpedalPoseChecks;
            public int backpedalCycleSamples;
            public int forwardCycleSamples;
            public bool jumpUp;
            public bool jumpLoop;
            public bool jumpDown;
            public bool firing;
            public bool reload;
            public bool reloadInterrupted;
            public bool obstructedOrigin;
            public bool pauseStable;
            public bool nearWall;
            public bool cameraFlick;
            public bool reloadPauseResumed;
            public int grenades;
            public bool grenadeAnimation;
            public bool grenadeMovement;
            public bool grenadePauseResumed;
            public bool grenadeReturnedToAim;
            public int firstAidExecutions;
            public bool firstAidCancelled;
            public bool firstAidPauseResumed;
            public bool firstAidStowedDuringRecovery;
            public bool firstAidReturnedToAim;
            public float needleSurfaceOffset;
            public float firstAidWindup;
            public float firstAidRecovery;
            public int overclockExecutions;
            public Vector3 overclockPressPoint;
            public float overclockWindup;
            public float overclockRecovery;
            public bool overclockCancelled;
            public bool overclockReturnedToAim;
            public List<string> screenshots = new List<string>();
        }

        private readonly Report report = new Report();
        private PlayerInputReader input;
        private PlayerMotor motor;
        private PlayerCamera cameraController;
        private SoilderAnimation animationController;
        private PlayerAim aim;
        private PlayerCombat launcher;
        private HitscanAttackData alignmentAttackData;
        private ProjectilePool pool;
        private Animator animator;
        private Transform leftGrip;
        private Transform stockPad;
        private Quaternion leftWristOffset;
        private Quaternion rightWristOffset;
        private Vector3 leftStrafePosition;
        private Vector3 leftFiringPosition;
        private bool checkedMovingAim;
        private bool checkedMovingFire;
        private float locomotionCycleStart;
        private float backpedalFiredAt;
        private int phase;
        private float phaseStarted;
        private bool shotRequested;
        private int lastShotFrame = -1;
        private bool jumpRequested;
        private bool reloadRequested;
        private bool captured;
        private int pauseFrames;
        private float pausedTime;
        private Quaternion pausedSpine;
        private GameObject obstruction;
        private Camera observer;
        private double wallStarted;
        private bool finished;
        private bool positionedNearWall;
        private float nearWallInnerZ;
        private float pausedReloadTime;
        private bool postReloadShotRequested;
        private int grenadeRequestFrame;
        private float pausedGrenadeTime;
        private PlayerActionBase firstAid;
        private GameObject syringe;
        private Transform needleTip;
        private Quaternion pausedLeftHand;
        private float pausedFirstAidProgress;
        private bool firstAidCancelRequested;
        private double firstAidAcceptedAt;
        private double firstAidExecutedAt;
        private double firstAidCompletedAt;
        private int firstAidExecutionFrame;
        private PlayerActionBase overclock;
        private PlayerUltimateGauge gauge;
        private PlayerStat stat;
        private Transform head;
        private Transform indexTip;
        private Transform earContact;
        private float attackSpeedBeforeOverclock;
        private double overclockAcceptedAt, overclockExecutedAt, overclockCompletedAt;
        private int overclockExecutionFrame;
        private bool overclockCancelRequested;

        private void Start()
        {
            EnemyValidationIsolation.DisableDemoEnemies();
            try
            {
                // The forward run and grenade phases cross the raised start device at arena center.
                FindFirstObjectByType<GameStarter>().gameObject.SetActive(false);
                input = UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>();
                motor = input.GetComponent<PlayerMotor>();
                cameraController = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
                animationController = input.GetComponent<SoilderAnimation>();
                aim = input.GetComponent<PlayerAim>();
                launcher = input.GetComponent<PlayerCombat>();
                pool = UnityEngine.Object.FindFirstObjectByType<ProjectilePool>();
                animator = input.GetComponentInChildren<Animator>();
                firstAid = launcher.GetAction(PlayerActionSlot.Skill2);
                var animationSettings = new SerializedObject(animationController);
                syringe = (GameObject)animationSettings.FindProperty("firstAidSyringe").objectReferenceValue;
                Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Check(firstAid is SoilderSkill2Action && syringe != null && !syringe.activeSelf &&
                    syringe.transform.parent == leftHand && syringe.GetComponentsInChildren<Collider>(true).Length == 0,
                    "The saved F action has a hidden, visual-only syringe on the left hand.");
                needleTip = syringe.transform.Find("Needle Tip");
                Check(needleTip != null, "The prop defines its needle tip.");
                overclock = launcher.GetAction(PlayerActionSlot.Ultimate);
                gauge = input.GetComponent<PlayerUltimateGauge>();
                stat = input.GetComponent<PlayerStat>();
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                earContact = head != null ? head.Find("Overclock Ear Contact") : null;
                Check(overclock is SoilderUltimateAction && gauge != null && stat != null && head != null &&
                    earContact != null, "The saved Q cast has a contact marker on the character's head rig.");
                indexTip = animator.GetBoneTransform(HumanBodyBones.LeftIndexDistal).GetChild(0);
                leftGrip = aim.LeftGrip;
                var aimSettings = new SerializedObject(aim);
                stockPad = (Transform)aimSettings.FindProperty("stockPad").objectReferenceValue;
                leftWristOffset = aimSettings.FindProperty("leftHandRotationOffset").quaternionValue;
                rightWristOffset = aimSettings.FindProperty("rightHandRotationOffset").quaternionValue;
                Check(animationController != null && aim != null && animationController.enabled && aim.enabled && aim.Muzzle != null,
                    "Configured runtime components and muzzle.");
                Check(stockPad != null && stockPad.IsChildOf(aim.Muzzle.parent), "The saved rifle has a stock pad marker.");
                Check(animator.isHuman && !animator.applyRootMotion && animator.runtimeAnimatorController != null,
                    "Humanoid Animator with code-driven root motion.");
                SkinnedMeshRenderer[] skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>();
                Check(skins.Length == 1 && skins[0].enabled &&
                    AssetDatabase.GetAssetPath(skins[0].sharedMesh) == "Assets/Characters/Soldier/Models/Soldier Tripo.fbx",
                    "The visible Soldier uses the Tripo skinned mesh.");
                Check(!input.GetComponent<MeshRenderer>().enabled, "Prototype capsule hidden.");
                Check(input.transform.Find("Soldier Visual").GetComponentsInChildren<Collider>().Length == 0,
                    "Visuals must not add self-colliders.");
                // Isolate pose/origin alignment from the saved weapon's spread and fire interval.
                // PlayerAttackValidation covers the actual saved data and attack timing separately.
                AttackBase primary = launcher.GetBinding(PlayerActionSlot.PrimaryFire).Attack;
                alignmentAttackData = Instantiate((HitscanAttackData)primary.Data);
                var alignmentData = new SerializedObject(alignmentAttackData);
                alignmentData.FindProperty("spreadAngle").floatValue = 0f;
                PlayerActionValidationUtility.Set(alignmentData.targetObject, "windupTime", 0f);
                PlayerActionValidationUtility.Set(alignmentData.targetObject, "recoveryTime", 0f);
                PlayerActionValidationUtility.Set(alignmentData.targetObject, "cooldown", 0f);
                alignmentData.ApplyModifiedPropertiesWithoutUndo();
                var primaryComponent = new SerializedObject(primary);
                PlayerActionValidationUtility.Set(primaryComponent.targetObject, "data", alignmentAttackData);
                primaryComponent.ApplyModifiedPropertiesWithoutUndo();
                var controller = new SerializedObject(input.GetComponent<PlayerController>());
                controller.FindProperty("maxInputBufferTime").floatValue = 0f;
                controller.ApplyModifiedPropertiesWithoutUndo();
                launcher.AttackExecuted += slot => { if (slot == PlayerActionSlot.PrimaryFire) ValidateShot(); };
                launcher.AttackExecuted += slot => { if (slot == PlayerActionSlot.Skill1) ValidateGrenade(); };
                launcher.ActionExecuted += slot => { if (slot == PlayerActionSlot.Skill2) report.firstAidExecutions++; };
                firstAid.OnStarted += () => firstAidAcceptedAt = Time.timeAsDouble;
                firstAid.OnExecuted += () =>
                {
                    firstAidExecutedAt = Time.timeAsDouble;
                    firstAidExecutionFrame = Time.frameCount;
                };
                firstAid.OnCompleted += () => firstAidCompletedAt = Time.timeAsDouble;
                overclock.OnStarted += () => overclockAcceptedAt = Time.timeAsDouble;
                overclock.OnExecuted += () =>
                {
                    report.overclockExecutions++;
                    overclockExecutedAt = Time.timeAsDouble;
                    overclockExecutionFrame = Time.frameCount;
                };
                overclock.OnCompleted += () => overclockCompletedAt = Time.timeAsDouble;
                report.unityVersion = Application.unityVersion;
                phaseStarted = Time.time;
                wallStarted = EditorApplication.timeSinceStartup;
                gameObject.AddComponent<PlayerAnimationValidationObserver>().Driver = this;
                Directory.CreateDirectory("Logs/PlayerAnimationScreenshots");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    observer = new GameObject("Validation Observer").AddComponent<Camera>();
                    observer.enabled = false;
                    observer.fieldOfView = 45f;
                }
            }
            catch (Exception exception) { Fail(exception); }
        }

        private void Update()
        {
            if (finished || input == null)
                return;
            try
            {
                Check(EditorApplication.timeSinceStartup - wallStarted < 60d, "Validation timeout.");
                SetInput("IsGameplayInputEnabled", input.isActiveAndEnabled && Time.timeScale > 0f);
                SetInput("Move", Vector2.zero);
                SetInput("Look", Vector2.zero);
                SetInput("Jump", default(ButtonInputState));
                SetInput("Reload", default(ButtonInputState));
                SetInput("PrimaryFire", default(ButtonInputState));
                SetInput("SecondaryFire", default(ButtonInputState));
                SetInput("Skill1", default(ButtonInputState));
                SetInput("Skill2", default(ButtonInputState));
                SetInput("Ultimate", default(ButtonInputState));
                float elapsed = Time.time - phaseStarted;
                float yaw = 0f;
                float pitch = 0f;
                if (phase >= 1 && phase <= 6)
                {
                    Vector2[] moves = { Vector2.up, Vector2.down, Vector2.left, Vector2.right,
                        new Vector2(1f, 1f).normalized, new Vector2(-1f, 1f).normalized };
                    SetInput("Move", moves[phase - 1]);
                    if (phase == 6) yaw = 135f;
                }
                bool backpedalCycleComplete = phase == 2 && report.backpedalCycleSamples == BackpedalCycleSampleCount;
                bool strafeReady = (phase == 3 || phase == 4) && elapsed > 0.28f;
                if ((backpedalCycleComplete || strafeReady) && !shotRequested)
                {
                    SetInput("PrimaryFire", Pressed());
                    shotRequested = true;
                    if (phase == 2) backpedalFiredAt = elapsed;
                }
                if (phase >= 7 && phase <= 18)
                {
                    int angle = phase - 7;
                    yaw = (angle / 3) * 90f;
                    pitch = new[] { -40f, 0f, 70f }[angle % 3];
                    if (elapsed > 0.10f && !shotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                }
                if (phase == 19)
                {
                    SetInput("Move", new Vector2(0.4f, 0.8f));
                    pitch = -25f;
                    if (elapsed > 0.05f && !jumpRequested)
                    {
                        SetInput("Jump", Pressed());
                        jumpRequested = true;
                    }
                    if (elapsed > 0.22f && !shotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                }
                if (phase == 20)
                {
                    SetInput("Move", Vector2.right);
                    if (!reloadRequested)
                    {
                        SetInput("Reload", Pressed());
                        reloadRequested = true;
                    }
                    if (elapsed > 0.40f && !shotRequested)
                    {
                        Check(animationController.IsReloading && !animationController.CanApplyAimPose,
                            "Reload blocks procedural aim before testing blocked fire.");
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                    if (elapsed > 0.55f && !report.reloadInterrupted)
                    {
                        Check(animationController.IsReloading, "Primary input cannot interrupt reload.");
                        launcher.CancelReload();
                        report.reloadInterrupted = true;
                    }
                    if (elapsed > 0.65f && !postReloadShotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        postReloadShotRequested = true;
                    }
                }
                if (phase == 21 && pauseFrames == 0)
                {
                    pausedTime = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                    pausedSpine = animator.GetBoneTransform(HumanBodyBones.Spine).rotation;
                    Time.timeScale = 0f;
                }
                if (phase == 22)
                {
                    if (obstruction == null)
                    {
                        obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        obstruction.name = "Validation Muzzle Obstruction";
                        obstruction.transform.localScale = Vector3.one * 0.08f;
                        Physics.IgnoreCollision(obstruction.GetComponent<Collider>(), input.GetComponent<CharacterController>());
                    }
                    // Place a blocker between the character and the animated muzzle.
                    Vector3 muzzleLocal = input.transform.InverseTransformPoint(aim.Muzzle.position);
                    obstruction.transform.position = Vector3.Lerp(
                        input.transform.TransformPoint(new Vector3(0f, muzzleLocal.y, 0f)),
                        aim.Muzzle.position, 0.6f);
                    Physics.SyncTransforms();
                    if (elapsed > 0.10f && !shotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                }
                if (phase == 23)
                {
                    if (!positionedNearWall)
                    {
                        Destroy(obstruction);
                        obstruction = null;
                        CharacterController character = input.GetComponent<CharacterController>();
                        character.enabled = false;
                        nearWallInnerZ = GameObject.Find("North Wall").GetComponent<Collider>().bounds.min.z;
                        input.transform.position = new Vector3(0f, 1.05f, nearWallInnerZ - 0.51f);
                        character.enabled = true;
                        Physics.SyncTransforms();
                        positionedNearWall = true;
                    }
                    if (elapsed > 0.10f && !shotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                }
                if (phase == 24)
                {
                    yaw = 125f;
                    pitch = -35f;
                    SetInput("Move", Vector2.left);
                    if (!shotRequested)
                    {
                        SetInput("PrimaryFire", Pressed());
                        shotRequested = true;
                    }
                }
                if (phase == 25)
                {
                    if (!reloadRequested)
                    {
                        SetInput("Reload", Pressed());
                        reloadRequested = true;
                    }
                    if (elapsed > 0.20f && pauseFrames == 0)
                    {
                        Check(StateName(1) == "Reloading" && animationController.IsReloading, "Reload started before pausing.");
                        Time.timeScale = 0f;
                        pauseFrames = 1;
                    }
                }
                if (phase == 27)
                {
                    SetInput("Move", Vector2.up);
                    if (!shotRequested)
                    {
                        CharacterController character = input.GetComponent<CharacterController>();
                        character.enabled = false;
                        input.transform.position = new Vector3(0f, 1.05f, 0f);
                        character.enabled = true;
                        Physics.SyncTransforms();
                        SetInput("Skill1", Pressed());
                        grenadeRequestFrame = Time.frameCount;
                        shotRequested = true;
                    }
                    if (elapsed > 0.35f && pauseFrames == 0)
                    {
                        Check(animationController.IsThrowingGrenade && !animationController.CanApplyAimPose,
                            "Grenade animation blocks procedural aim before pause.");
                        Time.timeScale = 0f;
                        pauseFrames = 1;
                    }
                }
                if (phase == 28)
                    SetInput("Skill1", Held());
                if (phase == 29 || phase == 30)
                {
                    SetInput("Move", Vector2.up);
                    if (!shotRequested && launcher.CanStart(PlayerActionSlot.Skill2))
                    {
                        SetInput("Skill2", Pressed());
                        shotRequested = true;
                    }
                    if (phase == 29 && syringe.activeSelf && !firstAidCancelRequested)
                    {
                        Check(firstAid.Cancel(), "First Aid windup can be cancelled with the syringe visible.");
                        firstAidCancelRequested = true;
                    }
                    if (phase == 30 && syringe.activeSelf && pauseFrames == 0)
                    {
                        Check(firstAid.Phase == ActionPhase.Windup, "The first-aid motion starts during windup.");
                        Time.timeScale = 0f;
                        pauseFrames = 1;
                    }
                }
                if (phase == 31 || phase == 32)
                {
                    if (!shotRequested)
                    {
                        attackSpeedBeforeOverclock = stat.GetEffectiveValue(PlayerStatType.AttackSpeed);
                        SetPrivate(gauge, "current", gauge.Max);
                        Check(overclock.CanStart, "A full gauge allows Q in the saved combat stage.");
                        SetInput("Ultimate", Pressed());
                        shotRequested = true;
                    }
                    if (phase == 31 && !overclockCancelRequested && overclock.Phase == ActionPhase.Windup &&
                        animator.GetFloat("OverclockProgress") > .18f)
                    {
                        Check(overclock.Cancel(), "Overclock can be cancelled partway through the reach.");
                        overclockCancelRequested = true;
                    }
                }
                SetPrivate(cameraController, "<Yaw>k__BackingField", yaw);
                SetPrivate(cameraController, "pitch", pitch);
            }
            catch (Exception exception) { Fail(exception); }
        }

        public void ObserveLateFrame()
        {
            if (finished) return;
            try { CheckFrame(); }
            catch (Exception exception) { Fail(exception); }
        }

        private void CheckFrame()
        {
            if (lastShotFrame == Time.frameCount)
            {
                var rifle = (HitscanAttack)launcher.GetBinding(PlayerActionSlot.PrimaryFire).Attack;
                var pulse = input.GetComponentInChildren<SoilderPulseRifleEffect>();
                Check(pulse != null && Vector3.Distance(pulse.transform.position, rifle.LastAttackPosition) < 0.001f &&
                    Vector3.Angle(pulse.transform.forward, rifle.LastShotDirection) < 0.1f,
                    "Pulse matches the resolved origin and direction on the firing frame at phase " + phase);
            }
            float elapsed = Time.time - phaseStarted;
            string baseState = StateName(0);
            string upperState = StateName(1);
            report.jumpUp |= phase == 19 && baseState == "Jump Up";
            report.jumpLoop |= phase == 19 && baseState == "Jump Loop";
            report.jumpDown |= phase == 19 && baseState == "Jump Down";
            report.firing |= upperState == "Firing Rifle";
            report.reload |= upperState == "Reloading";
            report.grenadeAnimation |= upperState == "Toss Grenade";
            if (phase == 0 && elapsed > 0.17f && !report.idleStockSeated)
            {
                CheckStockOcclusion("idle", IdleStockSamples);
                report.idleStockSeated = true;
            }
            if (phase >= 2 && phase <= 4 && elapsed > 0.16f)
                CheckMovingRifle(upperState);
            if (baseState == "Locomotion" && upperState == "Rifle Aim" && elapsed > 0.24f && !shotRequested)
            {
                if (phase == 1)
                    CheckLocomotionCycle("forward", ref report.forwardCycleSamples, ForwardCycleSampleCount, 0.02f);
                if (phase == 2)
                    CheckLocomotionCycle("backward", ref report.backpedalCycleSamples, BackpedalCycleSampleCount, 0.035f);
            }
            if (animationController.IsThrowingGrenade)
            {
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Check(Vector3.Distance(rightHand.position, aim.RightGripPosition) < 0.001f,
                    "The rifle follows the right hand throughout the grenade animation.");
            }
            if (phase == 27 && elapsed > 0.15f && pauseFrames == 0)
            {
                Check(report.grenades == 1 && animationController.IsThrowingGrenade && !animationController.IsReloading,
                    "Successful E attack plays the toss and interrupts only visual reload.");
                Check(baseState == "Locomotion" && motor.HorizontalVelocity.magnitude > 2f,
                    "Grenade upper-body animation preserves movement.");
                report.grenadeMovement = true;
            }
            if (phase == 27 && pauseFrames > 0)
            {
                pauseFrames++;
                if (pauseFrames == 2)
                    pausedGrenadeTime = animator.GetCurrentAnimatorStateInfo(1).normalizedTime;
                if (pauseFrames >= 7)
                {
                    Check(Mathf.Abs(animator.GetCurrentAnimatorStateInfo(1).normalizedTime - pausedGrenadeTime) < 0.0001f,
                        "Grenade animation freezes during pause.");
                    Time.timeScale = 1f;
                    NextPhase();
                }
                return;
            }
            if (phase == 28)
            {
                Check(report.grenades == 1, "Holding E does not repeat the grenade or animation.");
                if (animationController.IsThrowingGrenade)
                {
                    Check(animator.GetCurrentAnimatorStateInfo(1).normalizedTime >= pausedGrenadeTime - 0.0001f,
                        "Grenade animation resumes from its paused time.");
                    report.grenadePauseResumed = true;
                }
                if (elapsed > 0.1f && !animationController.IsThrowingGrenade && upperState == "Rifle Aim")
                {
                    report.grenadeReturnedToAim = true;
                }
            }
            if (phase == 25 && pauseFrames > 0)
            {
                pauseFrames++;
                if (pauseFrames == 2)
                    pausedReloadTime = animator.GetCurrentAnimatorStateInfo(1).normalizedTime;
                if (pauseFrames >= 7)
                {
                    Check(Mathf.Abs(animator.GetCurrentAnimatorStateInfo(1).normalizedTime - pausedReloadTime) < 0.0001f,
                        "Reload animation stays at the paused time.");
                    Time.timeScale = 1f;
                    NextPhase();
                }
                return;
            }
            if (phase == 26)
            {
                Check(animationController.IsReloading && upperState == "Reloading", "Reload state resumes after pause.");
                Check(animator.GetCurrentAnimatorStateInfo(1).normalizedTime >= pausedReloadTime - 0.0001f,
                    "Reload resumes from the saved time instead of restarting.");
                report.reloadPauseResumed = true;
            }
            if (phase == 20 && elapsed > 0.46f && elapsed < 0.54f)
                Check(upperState == "Reloading", "Blocked fire preserves the reload animation.");
            // A late E success clears reload after Aim already used that frame's reload pose.
            if (phase >= 7 && animationController.CanApplyAimPose && phase != 21 &&
                !(phase == 27 && Time.frameCount == grenadeRequestFrame))
            {
                float angle = Vector3.Angle(aim.Muzzle.forward, aim.AimPoint - aim.Muzzle.position);
                report.maximumMuzzleAngle = Mathf.Max(report.maximumMuzzleAngle, angle);
                report.aimedFrames++;
                Check(angle < 0.1f, "Muzzle alignment at phase " + phase + ": " + angle);
                float gripDistance = Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.LeftHand).position, leftGrip.position);
                report.maximumLeftGripDistance = Mathf.Max(report.maximumLeftGripDistance, gripDistance);
                if (gripDistance >= 0.03f && observer != null)
                    Capture("failed-grip-" + phase);
                Check(gripDistance < 0.03f, "Left-hand grip at phase " + phase + ": " + gripDistance);
                float rightDistance = Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.RightHand).position, aim.RightGripPosition);
                report.maximumRightGripDistance = Mathf.Max(report.maximumRightGripDistance, rightDistance);
                Check(rightDistance < 0.03f, "Right-hand grip at phase " + phase + ": " + rightDistance);
            }
            if (phase >= 1 && phase <= 6 && elapsed > 0.32f)
            {
                Vector3 velocity = input.transform.InverseTransformDirection(motor.HorizontalVelocity);
                Check(velocity.magnitude > 2f, "Actual movement.");
                Check(Mathf.Abs(animator.GetFloat("MoveX") - velocity.x / motor.MoveSpeed) < 0.12f &&
                    Mathf.Abs(animator.GetFloat("MoveZ") - velocity.z / motor.MoveSpeed) < 0.12f,
                    "Animation follows camera-relative movement at phase " + phase +
                    ": velocity=" + velocity + ", params=" + animator.GetFloat("MoveX") + "," + animator.GetFloat("MoveZ") + ", elapsed=" + elapsed);
            }
            if (phase == 21)
            {
                pauseFrames++;
                if (pauseFrames == 1)
                {
                    pausedTime = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                    pausedSpine = animator.GetBoneTransform(HumanBodyBones.Spine).rotation;
                }
                if (pauseFrames > 1)
                    Check(Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - pausedTime) < 0.0001f &&
                        Quaternion.Angle(animator.GetBoneTransform(HumanBodyBones.Spine).rotation, pausedSpine) < 0.1f,
                        "Pause preserves animation and procedural pose: time delta=" +
                        (animator.GetCurrentAnimatorStateInfo(0).normalizedTime - pausedTime) + ", angle=" +
                        Quaternion.Angle(animator.GetBoneTransform(HumanBodyBones.Spine).rotation, pausedSpine));
                if (pauseFrames >= 6)
                {
                    report.pauseStable = true;
                    Time.timeScale = 1f;
                    NextPhase();
                }
                return;
            }
            if (observer != null && !captured &&
                ((phase == 8 && elapsed > 0.15f) || (phase == 7 && elapsed > 0.15f) ||
                 (phase == 9 && elapsed > 0.15f) || (phase == 19 && elapsed > 0.30f) ||
                 (phase == 20 && elapsed > 0.22f) || (phase == 23 && elapsed > 0.15f) ||
                 (phase == 27 && elapsed > 0.25f)))
            {
                Capture("phase-" + phase + "-" + baseState.Replace(" ", "-"));
                captured = true;
            }
            float duration = phase == 0 ? 0.20f : phase <= 6 ? 0.40f : phase == 19 ? 1.1f : phase == 20 ? 0.75f : 0.30f;
            if (phase == 1) duration = report.forwardCycleSamples == ForwardCycleSampleCount ? 0f : 2f;
            if (phase == 2) duration = shotRequested ? backpedalFiredAt + 0.4f : 2f;
            if (phase == 3 || phase == 4) duration = 0.68f;
            if (elapsed >= duration && phase < 27)
            {
                NextPhase();
            }
            if (phase == 28 && report.grenadeReturnedToAim)
            {
                GameManager game = FindFirstObjectByType<GameManager>();
                game.enabled = true;
                Check(game.TryStartStage(), "First Aid is tested in the saved combat stage.");
                foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
                NextPhase();
            }
            if (phase == 29 || phase == 30)
                CheckFirstAid(baseState, upperState);
            if (phase >= 31) CheckOverclock(upperState);
        }

        private void CheckStockOcclusion(string pose, Vector3[] samples, float minimumClearance = 0.01f)
        {
            SkinnedMeshRenderer skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            var probe = new GameObject("Stock Occlusion Probe") { layer = stockPad.gameObject.layer };
            probe.transform.SetParent(skin.transform, false);
            try
            {
                skin.BakeMesh(baked);
                var surface = probe.AddComponent<MeshCollider>();
                surface.sharedMesh = baked;
                Physics.SyncTransforms();
                Vector3 forward = input.transform.forward;
                for (int sample = 0; sample < samples.Length; sample++)
                {
                    Vector3 point = stockPad.TransformPoint(samples[sample]);
                    var rearViewRay = new Ray(point - forward * 0.5f, forward);
                    Check(surface.Raycast(rearViewRay, out _, 0.5f - minimumClearance),
                        $"The upper body hides stock sample {sample} with enough clearance during {pose}.");
                }
            }
            finally
            {
                DestroyImmediate(probe);
                Destroy(baked);
            }
        }

        private void CheckLocomotionCycle(string direction, ref int samples, int sampleCount, float minimumClearance)
        {
            float current = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            if (samples == 0) locomotionCycleStart = current;
            if (samples >= sampleCount || current - locomotionCycleStart < (float)samples / (sampleCount - 1)) return;

            CheckStockOcclusion($"{direction} locomotion cycle sample {samples + 1}", StockRimSamples, minimumClearance);
            samples++;
        }

        private void CheckMovingRifle(string upperState)
        {
            AnimatorStateInfo upperPose = animator.IsInTransition(1)
                ? animator.GetNextAnimatorStateInfo(1) : animator.GetCurrentAnimatorStateInfo(1);
            bool firing = shotRequested && upperState == "Firing Rifle" && upperPose.normalizedTime >= 0.35f && !checkedMovingFire;
            bool aiming = !shotRequested && upperState == "Rifle Aim" && !checkedMovingAim;
            if (!aiming && !firing) return;

            Transform weapon = aim.Muzzle.parent;
            Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            Check(Vector3.Angle(aim.Muzzle.forward, aim.AimPoint - aim.Muzzle.position) < 0.1f,
                "The moving rifle keeps the muzzle aligned to the aim point.");
            Check(Vector3.Distance(leftHand.position, leftGrip.position) < 0.03f &&
                Vector3.Distance(rightHand.position, aim.RightGripPosition) < 0.03f &&
                Quaternion.Angle(leftHand.rotation, leftGrip.rotation * leftWristOffset) < 0.1f &&
                Quaternion.Angle(rightHand.rotation, weapon.rotation * rightWristOffset) < 0.1f,
                "Both arm IK targets keep their grip position and rotation while moving.");
            string direction = phase == 2 ? "backward" : phase == 3 ? "left" : "right";
            CheckStockOcclusion($"{direction} movement {(firing ? "fire" : "aim")}", MovingStockSamples);
            checkedMovingAim |= aiming;
            checkedMovingFire |= firing;
            if (phase == 2)
            {
                report.backpedalPoseChecks++;
                return;
            }

            Vector3 upright = Vector3.ProjectOnPlane(input.transform.up, weapon.forward);
            float cant = Vector3.SignedAngle(upright, weapon.up, weapon.forward);
            Check((phase == 3 ? cant : -cant) > 3f, "The rifle tilts into both strafe directions: " + cant);
            Vector3 localPosition = input.transform.InverseTransformPoint(weapon.position);
            if (phase == 3)
            {
                if (firing) leftFiringPosition = localPosition;
                else leftStrafePosition = localPosition;
            }
            else
            {
                Vector3 oppositePosition = firing ? leftFiringPosition : leftStrafePosition;
                Check(Vector3.Distance(localPosition, oppositePosition) > 0.025f,
                    "The rifle has distinct left and right strafe positions.");
            }
            report.strafeStockOcclusionChecks++;
            report.strafePoseChecks++;
        }

        private void CheckFirstAid(string baseState, string upperState)
        {
            Check(Time.time - phaseStarted < 2f,
                $"First Aid phase {phase} timed out (requested {shotRequested}, action {firstAid.Phase}, animator {upperState}).");
            if (phase == 29 && firstAidCancelRequested)
            {
                Check(!syringe.activeSelf && animationController.CanApplyAimPose && report.firstAidExecutions == 0,
                    "Cancelled windup hides the syringe and restores aim without executing the heal.");
                report.firstAidCancelled = true;
                NextPhase();
                return;
            }
            if (phase != 30) return;

            if (pauseFrames > 0 && pauseFrames < 6)
            {
                if (++pauseFrames == 2) return;
                Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                float progress = animator.GetFloat("FirstAidProgress");
                if (pauseFrames == 3)
                {
                    pausedFirstAidProgress = progress;
                    pausedLeftHand = leftHand.localRotation;
                }
                Check(!animator.enabled && syringe.activeSelf && report.firstAidExecutions == 0 &&
                    progress == pausedFirstAidProgress && Quaternion.Angle(leftHand.localRotation, pausedLeftHand) < .1f,
                    "Pause freezes First Aid pose, prop and execution.");
                if (pauseFrames == 6) Time.timeScale = 1f;
                return;
            }
            if (upperState == "First Aid" && syringe.activeSelf)
            {
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Check(!animationController.CanApplyAimPose && Vector3.Distance(rightHand.position, aim.RightGripPosition) < .001f,
                    "The rifle follows the right hand while the left hand holds the syringe.");
                if (Time.frameCount == firstAidExecutionFrame)
                {
                    float contact = firstAid.WindupTime / (firstAid.WindupTime + firstAid.RecoveryTime);
                    report.firstAidWindup = (float)(firstAidExecutedAt - firstAidAcceptedAt);
                    Check(firstAid.Phase == ActionPhase.Recovery &&
                        Mathf.Approximately(animator.GetFloat("FirstAidProgress"), contact) &&
                        report.firstAidWindup >= firstAid.WindupTime - .001f &&
                        report.firstAidWindup <= firstAid.WindupTime + Time.deltaTime + .001f,
                        "The injection pose and effect occur on the same frame at the end of windup.");
                    Transform forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                    Vector3 arm = rightHand.position - forearm.position;
                    float along = Vector3.Dot(needleTip.position - forearm.position, arm) / arm.sqrMagnitude;
                    float distance = Vector3.Distance(needleTip.position, forearm.position + arm * Mathf.Clamp01(along));
                    report.needleSurfaceOffset = MeasureNeedleSurfaceOffset();
                    if (observer != null) Capture("first-aid-contact");
                    Check(along > .2f && along < .8f && distance < .075f && Mathf.Abs(report.needleSurfaceOffset) < .008f,
                        $"The needle reaches the right forearm skin at execution (along {along:F3}, skin offset {report.needleSurfaceOffset:F3} m).");
                    Check(baseState == "Locomotion" && motor.HorizontalVelocity.magnitude > 2f,
                        "The upper-body injection preserves base locomotion.");
                    report.firstAidPauseResumed = pauseFrames == 6 && animator.enabled && report.firstAidExecutions == 1;
                }
            }
            if (firstAid.Phase == ActionPhase.Recovery && report.firstAidPauseResumed && !syringe.activeSelf)
            {
                Check(upperState == "First Aid" && !animationController.CanApplyAimPose &&
                    firstAid.Blocks(PlayerActionSlot.PrimaryFire),
                    "Stowing the syringe keeps the action in recovery until the rifle is ready.");
                report.firstAidStowedDuringRecovery = true;
            }
            if (report.firstAidExecutions > 0 && firstAid.Phase == ActionPhase.Ready && upperState == "Rifle Aim")
            {
                report.firstAidRecovery = (float)(firstAidCompletedAt - firstAidExecutedAt);
                Check(!syringe.activeSelf && animationController.CanApplyAimPose &&
                    !firstAid.Blocks(PlayerActionSlot.PrimaryFire) &&
                    report.firstAidRecovery >= firstAid.RecoveryTime - .001f &&
                    report.firstAidRecovery <= firstAid.RecoveryTime + Time.deltaTime + .001f,
                    "Completing recovery restores the rifle grip and clears the action lock.");
                report.firstAidReturnedToAim = true;
                NextPhase();
            }
        }

        private void CheckOverclock(string upperState)
        {
            Check(Time.time - phaseStarted < 2f, $"Overclock phase {phase} timed out.");
            float attackSpeed = stat.GetEffectiveValue(PlayerStatType.AttackSpeed);
            if (phase == 31 && overclockCancelRequested)
            {
                Check(gauge.IsFull && Mathf.Approximately(attackSpeed, attackSpeedBeforeOverclock) && motor.CanMove &&
                    animationController.CanApplyAimPose && report.overclockExecutions == 0,
                    "Cancelling the reach restores aim and movement without consuming the gauge or granting the buff.");
                report.overclockCancelled = true;
                NextPhase();
                return;
            }
            if (phase == 33)
            {
                Check(Mathf.Approximately(attackSpeed, attackSpeedBeforeOverclock), "Stopping the run clears the Overclock buff.");
                Complete();
                return;
            }
            if (phase != 32) return;

            if (upperState == "Overclock" && overclock.IsActive)
            {
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Check(!animationController.CanApplyAimPose && !motor.CanMove &&
                    Vector3.Distance(rightHand.position, aim.RightGripPosition) < .001f,
                    "The right hand carries the rifle throughout the locked Overclock cast.");
            }
            if (Time.frameCount == overclockExecutionFrame)
            {
                float contact = overclock.WindupTime / (overclock.WindupTime + overclock.RecoveryTime);
                report.overclockWindup = (float)(overclockExecutedAt - overclockAcceptedAt);
                Vector3 press = report.overclockPressPoint = head.InverseTransformPoint(indexTip.position);
                float earDistance = Vector3.Distance(indexTip.position, earContact.position);
                if (observer != null) Capture("overclock-press");
                Check(upperState == "Overclock" && overclock.Phase == ActionPhase.Recovery &&
                    Mathf.Approximately(animator.GetFloat("OverclockProgress"), contact) &&
                    report.overclockWindup >= overclock.WindupTime - .001f &&
                    report.overclockWindup <= overclock.WindupTime + Time.deltaTime + .001f &&
                    earDistance < .012f && gauge.Current == 0 && attackSpeed > attackSpeedBeforeOverclock,
                    $"The left index finger reaches the left ear when Overclock fires (distance {earDistance:F3} m, head space {press:F3}).");
            }
            if (report.overclockExecutions == 1 && overclock.Phase == ActionPhase.Ready && upperState == "Rifle Aim")
            {
                report.overclockRecovery = (float)(overclockCompletedAt - overclockExecutedAt);
                Check(animationController.CanApplyAimPose && motor.CanMove && attackSpeed > attackSpeedBeforeOverclock &&
                    Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.LeftHand).position, leftGrip.position) < .03f &&
                    report.overclockRecovery >= overclock.RecoveryTime - .001f &&
                    report.overclockRecovery <= overclock.RecoveryTime + Time.deltaTime + .001f,
                    "Overclock recovery restores the rifle grip while the buff remains active.");
                report.overclockReturnedToAim = true;
                FindFirstObjectByType<GameManager>().StopGame();
                NextPhase();
            }
        }

        private float MeasureNeedleSurfaceOffset()
        {
            // Take a short ray down the needle axis against the current skinned pose.
            const float behindTip = .02f;
            var ray = new Ray(needleTip.position - syringe.transform.forward * behindTip, syringe.transform.forward);
            var target = new GameObject("First Aid Surface Probe") { layer = 2 };
            var collider = target.AddComponent<MeshCollider>();
            var mesh = new Mesh();
            float closest = float.PositiveInfinity;
            try
            {
                foreach (SkinnedMeshRenderer skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    target.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                    target.transform.localScale = skin.transform.lossyScale;
                    collider.sharedMesh = null;
                    skin.BakeMesh(mesh);
                    collider.sharedMesh = mesh;
                    Physics.SyncTransforms();
                    if (collider.Raycast(ray, out RaycastHit hit, behindTip + .01f))
                        closest = Mathf.Min(closest, hit.distance);
                }
            }
            finally
            {
                Destroy(target);
                Destroy(mesh);
            }
            return closest - behindTip;
        }

        private void ValidateGrenade()
        {
            try
            {
                PlayerActionBinding binding = launcher.GetBinding(PlayerActionSlot.Skill1);
                Check(phase == 27 && Time.frameCount == grenadeRequestFrame,
                    "Grenade still launches in the E input frame without waiting for the animation.");
                Check(binding.Origin == aim.Muzzle &&
                    Vector3.Distance(binding.Attack.LastAttackPosition, aim.Muzzle.position) < 0.001f,
                    "Grenade still launches from the existing same-frame Muzzle.");
                Check(binding.Origin.localPosition == new Vector3(0f, 0f, 0.665f), "Muzzle local offset is unchanged.");
                var data = (ProjectileAttackData)binding.Attack.Data;
                Check(PlayerActionValidationUtility.TimingFloat(data, "windupTime") == 0f && PlayerActionValidationUtility.TimingFloat(data, "recoveryTime") == 1f && PlayerActionValidationUtility.TimingFloat(data, "cooldown") == 6f && data.LaunchAngle == 12f,
                    "Saved grenade timing and launch angle remain unchanged.");
                report.grenades++;
            }
            catch (Exception exception) { Fail(exception); }
        }

        private void ValidateShot()
        {
            try
            {
                HitscanAttack primary = (HitscanAttack)launcher.GetBinding(PlayerActionSlot.PrimaryFire).Attack;
                Vector3 origin = primary.LastAttackPosition;
                Vector3 expected = aim.AimPoint - origin;
                float angle = Vector3.Angle(primary.LastShotDirection, expected);
                report.maximumAttackAngle = Mathf.Max(report.maximumAttackAngle, angle);
                Check(angle < 0.1f, "Hitscan direction uses the same-frame aim point: " + angle);
                Check(pool.ActiveCount == 0, "Primary hitscan does not allocate a projectile.");
                if (phase != 22 && phase != 23)
                {
                    float muzzleDistance = Vector3.Distance(origin, aim.Muzzle.position);
                    report.maximumMuzzleOriginDistance = Mathf.Max(report.maximumMuzzleOriginDistance, muzzleDistance);
                    Check(muzzleDistance < 0.001f, "Hitscan starts at the same-frame animated muzzle.");
                }
                report.shots++;
                lastShotFrame = Time.frameCount;
                if (phase == 20)
                {
                    Check(!animationController.IsReloading, "Shot works after explicit reload cancellation.");
                }
                if (phase == 22)
                {
                    Check(Vector3.Distance(origin, primary.WorldAttackPosition) > 0.05f,
                        "Obstruction moves attack origin to the player side.");
                    Check(!obstruction.GetComponent<Collider>().bounds.Contains(origin),
                        "Obstructed hitscan starts outside the blocker.");
                    report.obstructedOrigin = true;
                }
                if (phase == 23)
                {
                    Check(aim.Muzzle.position.z < nearWallInnerZ && origin.z < nearWallInnerZ,
                        "Near-wall visual muzzle and hitscan origin remain on the player side.");
                    Check(Vector3.Distance(aim.Muzzle.position, aim.AimPoint) >= 0.07f,
                        "Near-wall barrel retracts from the aim point.");
                    report.nearWall = true;
                }
                if (phase == 24)
                {
                    Check(Mathf.Abs(Mathf.DeltaAngle(cameraController.Yaw, 125f)) < 0.01f,
                        "Camera flick reached the requested yaw in the firing frame.");
                    report.cameraFlick = true;
                }
            }
            catch (Exception exception) { Fail(exception); }
        }

        private void NextPhase()
        {
            phase++;
            phaseStarted = Time.time;
            shotRequested = jumpRequested = reloadRequested = captured = false;
            checkedMovingAim = checkedMovingFire = false;
            pauseFrames = 0;
            pool.ReturnAll();
        }

        private string StateName(int layer)
        {
            AnimatorStateInfo state = animator.IsInTransition(layer)
                ? animator.GetNextAnimatorStateInfo(layer) : animator.GetCurrentAnimatorStateInfo(layer);
            foreach (string name in new[] { "Locomotion", "Jump Up", "Jump Loop", "Jump Down", "Rifle Aim", "Firing Rifle", "Reloading", "Toss Grenade", "First Aid", "Overclock" })
                if (state.shortNameHash == Animator.StringToHash(name)) return name;
            return "Unknown";
        }

        private void Capture(string name)
        {
            Vector3 offset = phase == 32 ? new Vector3(-2.05f, .65f, 1.1f) :
                phase == 30 ? new Vector3(1.65f, 1.25f, 1.5f) :
                phase == 23 ? new Vector3(-3f, 1f, -4f) : new Vector3(3f, 1f, 4f);
            observer.transform.position = input.transform.position + input.transform.rotation * offset;
            observer.transform.LookAt(input.transform.position + Vector3.up * (phase == 32 ? .42f : phase == 30 ? .30f : .05f));
            Render(observer, "Logs/PlayerAnimationScreenshots/" + name + "-observer.png");
            Render(cameraController.GetComponent<Camera>(), "Logs/PlayerAnimationScreenshots/" + name + "-game.png");
        }

        private void Render(Camera camera, string path)
        {
            var texture = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                report.screenshots.Add(path);
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                texture.Release();
                Destroy(texture);
                Destroy(pixels);
            }
        }

        private void Complete()
        {
            Check(report.shots == 20, "Expected three movement shots and the existing aim and action shots.");
            Check(report.idleStockSeated && report.strafePoseChecks == 4 && report.strafeStockOcclusionChecks == 4,
                "Idle stock occlusion and both strafe directions with and without firing passed.");
            Check(report.backpedalPoseChecks == 2, "Backward movement with and without firing keeps the stock seated.");
            Check(report.backpedalCycleSamples == BackpedalCycleSampleCount,
                "The stock stays covered through a full non-firing backpedal cycle.");
            Check(report.forwardCycleSamples == ForwardCycleSampleCount,
                "The stock stays covered through a full non-firing forward locomotion cycle.");
            Check(report.jumpUp && report.jumpLoop && report.jumpDown && report.firing && report.reload &&
                report.reloadInterrupted && report.obstructedOrigin && report.pauseStable && report.nearWall && report.cameraFlick &&
                report.reloadPauseResumed,
                "All runtime scenarios passed.");
            Check(report.grenades == 1 && report.grenadeAnimation && report.grenadeMovement &&
                report.grenadePauseResumed && report.grenadeReturnedToAim, "Grenade visual-only connection passed.");
            Check(report.firstAidExecutions == 1 && report.firstAidCancelled && report.firstAidPauseResumed &&
                report.firstAidStowedDuringRecovery &&
                report.firstAidReturnedToAim, "First Aid visual connection passed.");
            Check(report.overclockExecutions == 1 && report.overclockCancelled && report.overclockReturnedToAim,
                "Overclock visual connection passed.");
            File.WriteAllText("Logs/PlayerAnimationValidationReport.json", JsonUtility.ToJson(report, true));
            finished = true;
            Debug.Log("PLAYER ANIMATION VALIDATION PASSED: " + JsonUtility.ToJson(report));
            PlayerAnimationValidation.Finish(0);
        }

        private void Fail(Exception exception)
        {
            if (finished) return;
            finished = true;
            Debug.LogException(exception);
            PlayerAnimationValidation.Finish(1);
        }

        private void SetInput(string name, object value) => typeof(PlayerInputReader).GetProperty(name).SetValue(input, value);
        private void OnDestroy()
        {
            if (alignmentAttackData != null) Destroy(alignmentAttackData);
        }
        private static void SetPrivate(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static ButtonInputState Pressed() => (ButtonInputState)typeof(ButtonInputState)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(bool), typeof(bool), typeof(bool) }, null).Invoke(new object[] { true, true, false });
        private static ButtonInputState Held() => (ButtonInputState)typeof(ButtonInputState)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(bool), typeof(bool), typeof(bool) }, null).Invoke(new object[] { false, true, false });
        private static void Check(bool condition, string message) => PlayerAnimationValidation.Check(condition, message);
    }

    [DefaultExecutionOrder(200)]
    public sealed class PlayerAnimationValidationObserver : MonoBehaviour
    {
        public PlayerAnimationValidationDriver Driver { get; set; }
        private void LateUpdate() => Driver?.ObserveLateFrame();
    }
}
