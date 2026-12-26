using System.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerAttackValidation
    {
        private const string Running = "ProjectU.PlayerAttackValidation";

        static PlayerAttackValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Attack Validation Driver").AddComponent<PlayerAttackValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Attacks")]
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

    // Feed the saved scene's Reader snapshots after Reader.Update, as in animation validation.
    [DefaultExecutionOrder(-150)]
    public sealed class PlayerAttackValidationDriver : MonoBehaviour
    {
        private PlayerInputReader input;
        private PlayerCombat launcher;
        private PlayerAim aim;
        private HitscanAttack primaryAttack;
        private ProjectileAttack secondaryAttack;
        private ProjectileAttack grenadeAttack;
        private PlayerInputReader alternativeInput;
        private int alternativePressMask;
        private int alternativeHeldMask;
        private SoilderAnimation animationController;
        private PlayerStat stat;
        private ProjectilePool pool;
        private GameObject root;
        private int pressMask;
        private int heldMask;
        private int primaryShots;
        private int secondaryShots;
        private int grenades;
        private int weaponShots;
        private readonly List<string> checks = new List<string>();

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f;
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
                    PlayerAttackValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("PLAYER ATTACK VALIDATION PASSED: " + checks.Count + " checks; " + string.Join(", ", checks));
            if (root != null) Destroy(root);
            PlayerAttackValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            input = UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>();
            launcher = input.GetComponent<PlayerCombat>();
            Check(launcher.GetComponent<PlayerADS>() != null && launcher.GetBinding(PlayerActionSlot.SecondaryFire).Attack == null,
                "saved secondary slot is ADS without an attack executor");
            PlayerActionValidationUtility.UseSecondaryAttackFixture(launcher);
            aim = input.GetComponent<PlayerAim>();
            primaryAttack = launcher.GetBinding(PlayerActionSlot.PrimaryFire).Attack as HitscanAttack;
            secondaryAttack = launcher.GetBinding(PlayerActionSlot.SecondaryFire).Attack as ProjectileAttack;
            grenadeAttack = launcher.GetBinding(PlayerActionSlot.Skill1).Attack as ProjectileAttack;
            animationController = input.GetComponent<SoilderAnimation>();
            stat = input.GetComponent<PlayerStat>();
            pool = UnityEngine.Object.FindFirstObjectByType<ProjectilePool>();
            Check(launcher.enabled && input.GetComponent<Combatant>().Faction == Faction.Player && input.GetComponent<Mortal>().HP == 100,
                "saved player combat identity and HP");
            Check(input.GetComponent<Mortal>().HP == stat.MaxHealth, "saved player starts at PlayerStat MaxHealth");
            ValidateHealthInitialization();
            Check(primaryAttack != null && secondaryAttack != null && grenadeAttack != null &&
                secondaryAttack != grenadeAttack && input.GetComponents<AttackBase>().Length == 3,
                "three preserved attack components for generic attack fixtures");
            Check(launcher.ActionBindings.Where(item => item.Attack != null).ToList().Count == 3 &&
                PlayerActionValidationUtility.For(primaryAttack).RepeatWhileHeld &&
                PlayerActionValidationUtility.For(secondaryAttack).RepeatWhileHeld &&
                !PlayerActionValidationUtility.For(grenadeAttack).RepeatWhileHeld &&
                launcher.GetBinding(PlayerActionSlot.Skill2).Attack == null && launcher.GetBinding(PlayerActionSlot.Ultimate).Attack == null,
                "attack fixtures retain repeat policies and demo skills have no attack executors");
            var rifleAsset = AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/SoldierRifleAttack.asset");
            var grenadeAsset = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/SoldierGrenadeAttack.asset");
            Check(primaryAttack.Data == rifleAsset && grenadeAttack.Data == grenadeAsset,
                "saved Soilder PrimaryFire and Skill1 bind the dedicated rifle and grenade assets");
            const int rifleDamage = 20, grenadeDamage = 60;
            Check(rifleAsset.Damage == rifleDamage && rifleAsset.CanCritical && rifleAsset.CriticalMultiplier == 2f &&
                grenadeAsset.Damage == grenadeDamage && !grenadeAsset.CanCritical &&
                secondaryAttack.Data.name == "TempSecondaryFire" && secondaryAttack.Data.Damage == 50f,
                "saved attacks use the dedicated damage and critical settings");
            var bulletData = (ProjectileAttackData)secondaryAttack.Data;
            var grenadeData = (ProjectileAttackData)grenadeAttack.Data;
            Check(bulletData.ProjectilePrefab is ProjectileBullet && grenadeData.ProjectilePrefab is ProjectileGrenade &&
                bulletData.LaunchAngle == 0f && grenadeData.LaunchAngle == 12f &&
                secondaryAttack.Pool == pool && grenadeAttack.Pool == pool,
                "original bullet and grenade prefabs, angles and pool references");
            var actions = (InputActionMap)typeof(PlayerInputReader).GetField("actions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(input);
            Check(actions.FindAction("PrimaryFire").bindings[0].path == "<Mouse>/leftButton" &&
                actions.FindAction("SecondaryFire").bindings[0].path == "<Mouse>/rightButton" &&
                actions.FindAction("Skill1").bindings[0].path == "<Keyboard>/e", "physical button bindings");

            // Input arbitration now belongs to PlayerController; keep it active for this probe.
            var playerCommands = new SerializedObject(input.GetComponent<PlayerController>());
            playerCommands.FindProperty("maxInputBufferTime").floatValue = 0f;
            playerCommands.ApplyModifiedPropertiesWithoutUndo();
            input.GetComponent<PlayerMotor>().enabled = false;
            // Keep this input/damage probe still; animated muzzle tracking is validated separately.
            input.GetComponent<PlayerAim>().enabled = false;
            UnityEngine.Object.FindFirstObjectByType<PlayerCamera>().enabled = false;
            input.transform.SetPositionAndRotation(new Vector3(1000f, 1000f, 1000f), Quaternion.identity);
            Camera camera = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            Vector3 muzzle = aim.Muzzle.position;
            Check(aim.Muzzle.name == "Muzzle" && aim.Muzzle.parent == aim.LeftGrip.parent,
                "saved muzzle marker is attached to the rifle");
            camera.transform.SetPositionAndRotation(muzzle - Vector3.forward * 5f, Quaternion.identity);
            root = new GameObject("Player Attack Validation Targets");
            Combatant enemy = Target("Enemy", muzzle + Vector3.forward * 4f, Faction.Enemy);
            Combatant friendly = Target("Friendly", muzzle + Vector3.forward * 2f, Faction.Player);
            Physics.SyncTransforms();

            launcher.AttackExecuted += slot =>
            {
                if (slot == PlayerActionSlot.PrimaryFire) { primaryShots++; weaponShots++; }
                if (slot == PlayerActionSlot.SecondaryFire) { secondaryShots++; weaponShots++; }
                if (slot != PlayerActionSlot.Skill1) return;
                grenades++;
                // Keep this isolated damage probe in place; normal prefab ballistics are tested separately.
                Rigidbody body = grenadeAttack.LastProjectile.GetComponent<Rigidbody>();
                body.linearVelocity = Vector3.zero;
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeAll;
            };

            pressMask = 1;
            yield return new WaitForSeconds(0.035f);
            Check(primaryShots == 1 && secondaryShots == 0 && grenades == 0 && weaponShots == 1,
                "left click executes only primary and gun animation event");
            Check(enemy.Mortal.HP == 200 - rifleDamage && friendly.Mortal.HP == 200, "primary applies exactly 20 hostile hitscan damage");
            Check(pool.ActiveCount == 0, "primary creates no physical bullet");
            Check(Vector3.Distance(primaryAttack.LastAttackPosition, muzzle) < 0.001f,
                "primary receives actual muzzle position from launcher");

            var pulse = input.GetComponentInChildren<SoilderPulseRifleEffect>();
            Check(pulse != null && pulse.GetComponentsInChildren<ParticleSystem>().Any(system => system.particleCount > 0) &&
                pulse.GetComponentInChildren<Light>().enabled && input.transform.Find("Hitscan Debug Line") == null,
                "saved rifle emits lit particles without the yellow debug line");
            var trail = pulse.GetComponentInChildren<TrailRenderer>();
            Check(trail != null && trail.positionCount >= 2 && trail.GetComponentInChildren<ParticleSystem>().particleCount > 0,
                "the visible pulse head draws a trail");
            Vector3 head = trail.transform.position;
            Vector3 end = primaryAttack.LastShotEndPoint;
            Check(Vector3.Distance(pulse.transform.position, muzzle) < 0.001f &&
                Vector3.Dot(head - muzzle, end - head) > 0f &&
                Vector3.Cross(head - muzzle, primaryAttack.LastShotDirection).magnitude < 0.001f,
                "pulse travels along the actual muzzle-to-hit ray");
            Time.timeScale = 0f;
            // Let EffectActivator finish this frame's LateUpdate before comparing paused samples.
            yield return null;
            Vector3 pausedHead = trail.transform.position;
            yield return null;
            Check(pulse.isActiveAndEnabled && Vector3.Distance(pausedHead, trail.transform.position) < 0.001f,
                "pausing freezes pulse travel");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.05f);
            Check(pulse.isActiveAndEnabled && Vector3.Distance(end, trail.transform.position) < 0.001f,
                "pulse stops on the hit surface");
            yield return new WaitForSeconds(0.21f);
            Check(!pulse.gameObject.activeSelf && trail.positionCount == 0 &&
                pulse.GetComponentsInChildren<ParticleSystem>(true).All(system => system.particleCount == 0),
                "shot expiry clears the trail and all particles");
            Check(primaryShots == 1, "released primary does not repeat after a short tap");

            pressMask = 8;
            yield return new WaitForSeconds(0.08f);
            Check(animationController.IsReloading, "partial magazine reload can start");
            pressMask = 2;
            yield return new WaitForSeconds(0.1f);
            Check(secondaryShots == 0 && animationController.IsReloading, "secondary is blocked during reload");
            Check(!pulse.gameObject.activeSelf, "reload does not emit a rifle pulse");
            launcher.CancelReload();
            pressMask = 2;
            yield return new WaitForSeconds(0.2f + 4f / bulletData.Speed);
            Check(primaryShots == 1 && secondaryShots == 1 && grenades == 0 && weaponShots == 2,
                "right click launches only secondary bullet and gun animation event");
            Check(enemy.Mortal.HP == 200 - rifleDamage - 50 && friendly.Mortal.HP == 200,
                "secondary applies exactly 50 damage and passes friendly");
            Check(!animationController.IsReloading, "secondary works after reload cancellation");
            Check(!secondaryAttack.LastProjectile.IsActive, "secondary bullet returns after enemy impact");
            Check(Vector3.Distance(secondaryAttack.LastAttackPosition, muzzle) < 0.001f,
                "secondary receives actual muzzle position from launcher");

            Combatant blastTarget = Target("Blast Target", muzzle + Vector3.right, Faction.Enemy);
            int blastNotifications = 0;
            blastTarget.Mortal.OnDamaged += (amount, attacker) =>
            {
                Check(amount == grenadeDamage && attacker == input.gameObject, "explosion damage and attacker attribution");
                blastNotifications++;
            };
            Physics.SyncTransforms();
            heldMask = 4;
            pressMask = 4;
            yield return new WaitForSeconds(0.08f);
            Check(grenades == 1 && primaryShots == 1 && secondaryShots == 1 && weaponShots == 2,
                "E launches only grenade without gun animation event");
            Check(!pulse.gameObject.activeSelf, "grenade uses the same muzzle without a rifle pulse");
            yield return new WaitForSeconds(0.12f);
            Check(blastTarget.Mortal.HP == 200 && grenadeAttack.LastProjectile.IsActive,
                "grenade does not damage before fuse expires");
            Check(Vector3.Distance(grenadeAttack.LastAttackPosition, muzzle) < 0.001f,
                "grenade receives caller-supplied muzzle position");
            yield return new WaitForSeconds(2.6f);
            Check(blastTarget.Mortal.HP == 200 - grenadeDamage && blastNotifications == 1 && friendly.Mortal.HP == 200,
                "grenade explodes for exactly 60 damage once and excludes allies");
            Check(!grenadeAttack.LastProjectile.IsActive && pool.ActiveCount == 0, "grenade effect completes and returns");
            Check(grenades == 1, "holding E does not repeat grenade throws");
            heldMask = 0;

            Time.timeScale = 0f;
            pressMask = 7;
            yield return new WaitForSecondsRealtime(0.1f);
            Check(primaryShots == 1 && secondaryShots == 1 && grenades == 1, "pause suppresses all three input attacks");
            Time.timeScale = 1f;

            // A fresh target verifies that the upgraded PlayerStat multiplier reaches the attack.
            enemy.gameObject.SetActive(false);
            Combatant scaledTarget = Target("Scaled Damage", muzzle + Vector3.forward * 4f, Faction.Enemy);
            float savedAttackMultiplier = stat.AttackMultiplier;
            stat.AttackMultiplier = 2f;
            Physics.SyncTransforms();
            pressMask = 1;
            yield return new WaitForSeconds(0.1f);
            Check(scaledTarget.Mortal.HP == 200 - 2 * rifleDamage && primaryShots == 2, "player stat multiplier applies to connected attack");
            Check(pulse.isActiveAndEnabled && pulse.GetComponentInChildren<TrailRenderer>() == trail,
                "subsequent shots reuse the pulse instance and trail");
            stat.AttackMultiplier = savedAttackMultiplier;

            // Runtime-only data copies exercise held fire with nonzero timings; never save them.
            scaledTarget.Mortal.IsInvincible = true;
            AttackDataBase primaryData = primaryAttack.Data;
            AttackDataBase secondaryData = secondaryAttack.Data;
            AttackDataBase timedPrimary = TimedData(primaryData, 0.12f);
            AttackDataBase timedSecondary = TimedData(secondaryData, 0.16f);
            SetData(primaryAttack, timedPrimary);
            SetData(secondaryAttack, timedSecondary);
            var primaryTimes = new List<double>();
            var secondaryTimes = new List<double>();
            Action recordPrimary = () => primaryTimes.Add(Time.timeAsDouble);
            Action recordSecondary = () => secondaryTimes.Add(Time.timeAsDouble);
            primaryAttack.OnExecuted += recordPrimary;
            secondaryAttack.OnExecuted += recordSecondary;
            while (primaryAttack.Owner.IsPerformingAttack) yield return null;
            pressMask = 8;
            yield return new WaitForSeconds(0.08f);
            Check(animationController.IsReloading, "reload starts before held-only fire");
            // No Pressed snapshot: each weapon must continue from Held alone.
            heldMask = 3;
            int reloadPrimary = primaryShots;
            int reloadSecondary = secondaryShots;
            yield return new WaitForSeconds(0.15f);
            Check(primaryShots == reloadPrimary && secondaryShots == reloadSecondary && launcher.IsReloading,
                "held fire cannot interrupt reload or execute either weapon");
            launcher.CancelReload();
            yield return new WaitForSeconds(0.65f);
            Check(primaryTimes.Count >= 3 && secondaryTimes.Count >= 2,
                "held-only primary and secondary both repeat without new presses");
            Check(!animationController.IsReloading, "both weapons fire after reload cancellation");
            Check(RespectsTiming(primaryTimes, timedPrimary) && RespectsTiming(secondaryTimes, timedSecondary),
                "held shots respect windup recovery and cooldown");
            // Leave a full input frame inside recovery; a cooldown-only gap legitimately permits reload.
            PlayerActionBase secondaryAction = PlayerActionValidationUtility.For(secondaryAttack);
            while (secondaryAction.Phase != ActionPhase.Recovery || secondaryAction.RecoveryRemaining < 0.03f) yield return null;
            pressMask = 8;
            yield return new WaitForSeconds(0.02f);
            Check(!animationController.IsReloading, "active secondary fire prevents manual reload");

            Time.timeScale = 0f;
            int pausedPrimary = primaryShots;
            int pausedSecondary = secondaryShots;
            yield return new WaitForSecondsRealtime(0.12f);
            Check(primaryShots == pausedPrimary && secondaryShots == pausedSecondary, "pause stops held fire");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.25f);
            Check(primaryShots > pausedPrimary && secondaryShots > pausedSecondary, "held fire resumes after pause");

            heldMask = 0;
            // A windup accepted before release may finish, then no new shots may start.
            yield return new WaitForSeconds(0.08f);
            int releasedPrimary = primaryShots;
            int releasedSecondary = secondaryShots;
            yield return new WaitForSeconds(0.25f);
            Check(primaryShots == releasedPrimary && secondaryShots == releasedSecondary,
                "release stops both repeat requests after pending windup completes");
            primaryAttack.OnExecuted -= recordPrimary;
            secondaryAttack.OnExecuted -= recordSecondary;
            SetData(primaryAttack, primaryData);
            SetData(secondaryAttack, secondaryData);
            Destroy(timedPrimary);
            Destroy(timedSecondary);

            input.GetComponent<Mortal>().Dead();
            heldMask = 7;
            pressMask = 7;
            // Already launched bullets still travel after the owner dies.
            yield return new WaitForSeconds(0.1f + 4f / bulletData.Speed);
            Check(primaryShots == releasedPrimary && secondaryShots == releasedSecondary && grenades == 1 && pool.ActiveCount == 0,
                "dead player cannot execute pressed or held attacks");
            heldMask = 0;

            // A second actor only requires the shared PlayerStat, with no Soldier visuals or motor.
            var actor = new GameObject("Alternative Character");
            actor.SetActive(false);
            actor.transform.SetParent(root.transform);
            actor.transform.position = input.transform.position + Vector3.right * 30f;
            actor.AddComponent<Combatant>().Faction = Faction.Player;
            alternativeInput = actor.AddComponent<PlayerInputReader>();
            var melee = actor.AddComponent<MeleeAttack>();
            var ranged = actor.AddComponent<HitscanAttack>();
            var projectile = actor.AddComponent<ProjectileAttack>();
            var alternativeLauncher = actor.AddComponent<PlayerCombat>();
            var alternativeController = actor.AddComponent<PlayerController>();
            var alternativeCommands = new SerializedObject(alternativeController);
            alternativeCommands.FindProperty("playerCamera").objectReferenceValue = camera.GetComponent<PlayerCamera>();
            alternativeCommands.FindProperty("maxInputBufferTime").floatValue = 0f;
            alternativeCommands.ApplyModifiedPropertiesWithoutUndo();
            actor.GetComponent<PlayerMotor>().enabled = false;
            var meleeData = ScriptableObject.CreateInstance<MeleeAttackData>();
            SetData(melee, meleeData);
            var rangedData = (HitscanAttackData)TimedData(primaryData, 0.1f);
            SetData(ranged, rangedData);
            AttackDataBase projectileData = Instantiate(secondaryData);
            SetRepeat(projectileData, false);
            SetData(projectile, projectileData);
            var serializedProjectile = new SerializedObject(projectile);
            serializedProjectile.FindProperty("pool").objectReferenceValue = pool;
            serializedProjectile.ApplyModifiedPropertiesWithoutUndo();
            Transform meleeOrigin = Marker(actor.transform, "Melee Origin", new Vector3(0.35f, 0f, 0.1f));
            Transform handOrigin = Marker(actor.transform, "Hand Origin", new Vector3(-0.35f, 0.5f, 0.2f));
            Transform shoulderOrigin = Marker(actor.transform, "Shoulder Origin", new Vector3(0.6f, 0.8f, 0.1f));
            var configuration = new SerializedObject(alternativeLauncher);
            configuration.FindProperty("aimCamera").objectReferenceValue = camera;
            SerializedProperty bindings = configuration.FindProperty("actionBindings");
            bindings.arraySize = 3;
            SetBinding(bindings.GetArrayElementAtIndex(0), PlayerActionSlot.PrimaryFire, melee, meleeOrigin);
            SetBinding(bindings.GetArrayElementAtIndex(1), PlayerActionSlot.Skill2, ranged, handOrigin);
            SetBinding(bindings.GetArrayElementAtIndex(2), PlayerActionSlot.Ultimate, projectile, shoulderOrigin);
            configuration.ApplyModifiedPropertiesWithoutUndo();
            var executedSlots = new List<PlayerActionSlot>();
            alternativeLauncher.AttackExecuted += slot => executedSlots.Add(slot);
            actor.SetActive(true);
            camera.transform.SetPositionAndRotation(actor.transform.position + new Vector3(0f, 0.8f, -5f), Quaternion.identity);
            Combatant meleeTarget = Target("Alternative Melee Target", actor.transform.position + new Vector3(0.35f, 1f, 1.2f), Faction.Enemy);
            Combatant rangedTarget = Target("Alternative Ranged Target", actor.transform.position + new Vector3(0f, 0.8f, 8f), Faction.Enemy);
            rangedTarget.Mortal.IsInvincible = true;
            Physics.SyncTransforms();
            Check(alternativeLauncher.enabled && actor.GetComponent<Animator>() == null && actor.GetComponent<PlayerStat>() != null,
                "same launcher works without Soldier components or mandatory attack slots");

            alternativePressMask = alternativeHeldMask = 1;
            yield return new WaitForSeconds(0.4f);
            Check(executedSlots.Count == 1 && executedSlots[0] == PlayerActionSlot.PrimaryFire && meleeTarget.Mortal.HP == 180,
                "primary accepts MeleeAttack and press-only configuration prevents held repeats");
            Check(Vector3.Distance(melee.LastAttackPosition, meleeOrigin.position) < 0.001f,
                "melee receives its independently configured origin");
            // Keep this nearby melee target out of the later shoulder projectile's path.
            meleeTarget.gameObject.SetActive(false);
            Physics.SyncTransforms();
            alternativeHeldMask = 16;
            yield return new WaitForSeconds(0.4f);
            Check(executedSlots.Count >= 3 && executedSlots.FindAll(slot => slot == PlayerActionSlot.Skill2).Count >= 2,
                "Skill2 reads F and can repeat from Held alone");
            Check(Vector3.Distance(ranged.LastAttackPosition, handOrigin.position) < 0.001f && PlayerActionValidationUtility.For(ranged).DamageMultiplier == 1f,
                "Skill2 uses its hand origin and default PlayerStat multiplier");

            // Only the runtime data copy changes; bindings and saved assets stay untouched.
            SetRepeat(rangedData, false);
            yield return new WaitForSeconds(0.1f);
            int nonRepeatingShots = executedSlots.FindAll(slot => slot == PlayerActionSlot.Skill2).Count;
            yield return new WaitForSeconds(0.25f);
            Check(executedSlots.FindAll(slot => slot == PlayerActionSlot.Skill2).Count == nonRepeatingShots,
                "changing action repeat policy stops held requests after pending windup completes");
            alternativePressMask = 16;
            yield return new WaitForSeconds(0.15f);
            Check(executedSlots.FindAll(slot => slot == PlayerActionSlot.Skill2).Count == nonRepeatingShots + 1,
                "press still executes once with the same binding and nonrepeating AttackData");
            Check(!PlayerActionValidationUtility.Repeat(meleeData) && PlayerActionValidationUtility.Repeat(primaryData) && PlayerActionValidationUtility.Repeat(secondaryData),
                "new attack data defaults to press-only and runtime copies preserve original asset policies");

            alternativeHeldMask = 0;
            yield return new WaitForSeconds(0.1f);
            alternativePressMask = alternativeHeldMask = 32;
            yield return new WaitForSeconds(0.2f);
            Check(executedSlots.FindAll(slot => slot == PlayerActionSlot.Ultimate).Count == 1 && projectile.LastProjectile != null &&
                Vector3.Distance(projectile.LastAttackPosition, shoulderOrigin.position) < 0.001f,
                "Ultimate reads Q, executes once while held and uses a separate origin");
            alternativeHeldMask = 0;

            // Re-enabling must replace subscriptions, not accumulate execution notifications.
            while (projectile.Owner.IsPerformingAttack) yield return null;
            alternativeLauncher.enabled = false;
            alternativeLauncher.enabled = true;
            meleeTarget.gameObject.SetActive(true);
            Physics.SyncTransforms();
            int beforeReenableShot = executedSlots.Count;
            alternativePressMask = 1;
            yield return new WaitForSeconds(0.15f);
            Check(executedSlots.Count == beforeReenableShot + 1 && meleeTarget.Mortal.HP == 160,
                "reenabling subscribes once and retains configured attacks");
            Check(PlayerActionValidationUtility.For(ranged).TryStart(handOrigin, alternativeLauncher.GetAimPoint()) && PlayerActionValidationUtility.For(ranged).Phase == ActionPhase.Windup,
                "bound attack accepts a pending windup before disable");
            alternativeLauncher.enabled = false;
            int beforeCancellation = executedSlots.Count;
            yield return new WaitForSeconds(0.1f);
            Check(executedSlots.Count == beforeCancellation && PlayerActionValidationUtility.For(ranged).Phase != ActionPhase.Windup,
                "disabling cancels pending bound attacks and removes event handlers");
            alternativeInput = null;
            actor.SetActive(false);
            pool.ReturnAll();
            Destroy(meleeData);
            Destroy(rangedData);
            Destroy(projectileData);
        }

        private void Update()
        {
            if (input == null) return;
            SetInput("IsGameplayInputEnabled", input.isActiveAndEnabled && Time.timeScale > 0f);
            SetInput("Move", Vector2.zero);
            SetInput("Look", Vector2.zero);
            SetInput("Jump", default(ButtonInputState));
            SetInput("Reload", State((pressMask & 8) != 0, false));
            SetInput("PrimaryFire", State((pressMask & 1) != 0, (heldMask & 1) != 0));
            SetInput("SecondaryFire", State((pressMask & 2) != 0, (heldMask & 2) != 0));
            SetInput("Skill1", State((pressMask & 4) != 0, (heldMask & 4) != 0));
            pressMask = 0;
            if (alternativeInput != null)
            {
                typeof(PlayerInputReader).GetProperty("IsGameplayInputEnabled").SetValue(alternativeInput,
                    alternativeInput.isActiveAndEnabled && Time.timeScale > 0f);
                SetAlternativeInput("PrimaryFire", 1);
                SetAlternativeInput("SecondaryFire", 2);
                SetAlternativeInput("Skill1", 4);
                SetAlternativeInput("Skill2", 16);
                SetAlternativeInput("Ultimate", 32);
                alternativePressMask = 0;
            }
        }

        private void SetAlternativeInput(string name, int mask) => typeof(PlayerInputReader).GetProperty(name).SetValue(alternativeInput,
            State((alternativePressMask & mask) != 0, (alternativeHeldMask & mask) != 0));

        private static Transform Marker(Transform parent, string name, Vector3 localPosition)
        {
            var marker = new GameObject(name).transform;
            marker.SetParent(parent, false);
            marker.localPosition = localPosition;
            return marker;
        }

        private static void SetBinding(SerializedProperty binding, PlayerActionSlot slot, AttackBase attack, Transform origin)
        {
            binding.FindPropertyRelative("slot").intValue = (int)slot;
            binding.FindPropertyRelative("action").objectReferenceValue = PlayerActionValidationUtility.Attach(attack, slot, origin);
        }

        private static void SetRepeat(AttackDataBase data, bool repeat)
        {
            var serialized = new SerializedObject(data);
            PlayerActionValidationUtility.Set(serialized.targetObject, "repeatWhileHeld", repeat);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private Combatant Target(string name, Vector3 position, Faction faction)
        {
            var target = new GameObject(name);
            target.transform.SetParent(root.transform);
            target.transform.position = position;
            target.AddComponent<BoxCollider>().size = Vector3.one * 0.6f;
            Combatant combatant = target.AddComponent<Combatant>();
            combatant.Faction = faction;
            var serialized = new SerializedObject(combatant.Mortal);
            serialized.FindProperty("hp").intValue = 200;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return combatant;
        }

        private void ValidateHealthInitialization()
        {
            var unit = new GameObject("Player Health Initialization Validation");
            unit.SetActive(false);
            try
            {
                PlayerStat healthStat = unit.AddComponent<PlayerStat>();
                Mortal health = unit.GetComponent<Mortal>();
                Check(health != null, "PlayerStat requires Mortal");
                PlayerActionValidationUtility.Set(healthStat, "maxHealth", 250);
                PlayerActionValidationUtility.Set(health, "hp", 17);
                health.IsInvincible = true;
                int damaged = 0, dead = 0;
                health.OnDamaged += (amount, source) => damaged++;
                health.OnDead += source => dead++;
                unit.SetActive(true);
                Check(health.HP == 250 && health.IsInvincible && damaged == 0 && dead == 0,
                    "PlayerStat overrides starting HP without damage events or changing invincibility");
                health.IsInvincible = false;
                health.TakeDamage(40, null);
                Check(health.HP == 210 && healthStat.MaxHealth == 250 && damaged == 1,
                    "player damage changes current HP without changing MaxHealth");
                unit.SetActive(false); unit.SetActive(true);
                Check(health.HP == 210 && damaged == 1 && dead == 0, "player object reactivation does not heal");
                healthStat.enabled = false; healthStat.enabled = true;
                Check(health.HP == 210, "PlayerStat reactivation does not heal");
                PlayerActionValidationUtility.Set(healthStat, "maxHealth", 500);
                Check(healthStat.MaxHealth == 250, "serialized settings changes after Awake preserve the current maximum");
                healthStat.MaxHealth = 500;
                Check(healthStat.MaxHealth == 500 && health.HP == 210,
                    "runtime MaxHealth upgrades do not implicitly refill current HP");
                health.Dead();
                unit.SetActive(false); unit.SetActive(true);
                Check(health.HP == 0 && health.isDead && dead == 1, "player reactivation does not revive or repeat death");
            }
            finally { Destroy(unit); }
        }

        private void SetInput(string name, object value) => typeof(PlayerInputReader).GetProperty(name).SetValue(input, value);
        // Pressed-only snapshots also cover taps released within a single input frame.
        private static ButtonInputState State(bool pressed, bool held) => (ButtonInputState)typeof(ButtonInputState)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(bool), typeof(bool), typeof(bool) }, null).Invoke(new object[] { pressed, held, false });

        private static AttackDataBase TimedData(AttackDataBase source, float cooldown)
        {
            AttackDataBase data = Instantiate(source);
            PlayerActionValidationUtility.CopyTiming(source, data);
            var serialized = new SerializedObject(data);
            PlayerActionValidationUtility.Set(serialized.targetObject, "windupTime", 0.03f);
            PlayerActionValidationUtility.Set(serialized.targetObject, "recoveryTime", 0.05f);
            PlayerActionValidationUtility.Set(serialized.targetObject, "cooldown", cooldown);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return data;
        }

        private static void SetData(AttackBase attack, AttackDataBase data)
        {
            var serialized = new SerializedObject(attack);
            PlayerActionValidationUtility.Set(serialized.targetObject, "data", data);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool RespectsTiming(List<double> times, AttackDataBase data)
        {
            double interval = Math.Max(PlayerActionValidationUtility.TimingFloat(data, "recoveryTime"), PlayerActionValidationUtility.TimingFloat(data, "cooldown")) + PlayerActionValidationUtility.TimingFloat(data, "windupTime");
            for (int i = 1; i < times.Count; i++)
                if (times[i] - times[i - 1] < interval - 0.0001d) return false;
            return true;
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Player attack validation failed: " + message);
            checks.Add(message);
        }
    }
}
