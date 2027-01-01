using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class EnemyValidation
    {
        private const string Running = "ProjectU.EnemyValidation";
        static EnemyValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Enemy Validation").AddComponent<EnemyValidationDriver>();
            };
        }
        [MenuItem("ProjectU/Validation/Validate Enemies")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            EnemyAI[] saved = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            EnemySpawnManager manager = UnityEngine.Object.FindFirstObjectByType<EnemySpawnManager>();
            if (saved.Length != 0 || manager == null || manager.Spawners.Count != 4 || manager.ArenaCenterSpawner == null)
                throw new InvalidOperationException("The saved stage must contain four random spawners, a center spawner and no enemies.");
            EnemyUnitData meleeUnit = AssetDatabase.LoadAssetAtPath<EnemyUnitData>("Assets/Data/Enemies/TempMeleeEnemy.asset");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TempEnemySetup.PrefabPath);
            if (meleeUnit == null || prefab == null || prefab.GetComponent<UnitDataContainer>().UnitData != meleeUnit)
                throw new InvalidOperationException("TempEnemy must reference its unit data.");
            Debug.Log("ENEMY EDIT VALIDATION PASSED: empty stage, configured spawners and prefab unit data.");
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }
        internal static void Finish(int result)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f; Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }
    }

    public sealed class EnemySustainProbe : EnemyActionBase
    {
        public int Ticks { get; private set; }
        public bool Cleaned { get; private set; }
        protected override ActionResult ExecuteCore(in ActionContext request) => ActionResult.Running;
        protected override void TickActive(float deltaTime) => Ticks++;
        protected override void Cleanup(ActionCancelReason reason) => Cleaned = true;
        public void Complete() => FinishActive();
    }

    [DefaultExecutionOrder(-175)]
    public sealed class EnemyValidationDriver : MonoBehaviour
    {
        private readonly List<string> checks = new List<string>();
        private double started;
        private GameObject arena;
        private readonly List<GameObject> fixtures = new List<GameObject>();
        private readonly List<ScriptableObject> dataCopies = new List<ScriptableObject>();

        private IEnumerator Start()
        {
            started = EditorApplication.timeSinceStartup;
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator test = Validate();
            while (true)
            {
                bool more; object value = null;
                try { more = test.MoveNext(); if (more) value = test.Current; }
                catch (Exception exception)
                {
                    Debug.LogException(exception); Cleanup(); EnemyValidation.Finish(1); yield break;
                }
                if (!more) break;
                yield return value;
            }
            Debug.Log("ENEMY VALIDATION PASSED: " + checks.Count + " checks; " + string.Join(", ", checks));
            Cleanup(); EnemyValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            Check(FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length == 0, "stage starts without enemies");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TempEnemySetup.PrefabPath);
            Check(prefab != null && prefab.activeSelf, "active TempEnemy prefab exists");
            // Combat regression fixtures are created only by this validation, never saved to the stage.
            Vector3[] demoPositions = { new Vector3(-8f, 0f, 8f), new Vector3(0f, 0f, 11f), new Vector3(8f, 0f, 8f),
                new Vector3(-12f, 0f, -8f), new Vector3(12f, 0f, -8f) };
            EnemyAI[] demo = new EnemyAI[demoPositions.Length];
            for (int index = 0; index < demo.Length; index++)
            {
                GameObject fixture = Instantiate(prefab, demoPositions[index], Quaternion.LookRotation(-demoPositions[index]));
                fixtures.Add(fixture);
                demo[index] = fixture.GetComponent<EnemyAI>();
            }
            Check(FindFirstObjectByType<NavMeshSurface>().navMeshData != null, "saved NavMesh is connected");
            Check(typeof(PlayerActionBase).BaseType == typeof(ActionBase) && typeof(EnemyActionBase).BaseType == typeof(ActionBase), "both actor action families share ActionBase");
            foreach (Type state in new[] { typeof(EnemyIdleState), typeof(EnemyChaseState), typeof(EnemyCombatState), typeof(EnemyDeadState),
                typeof(EnemyLandState), typeof(EnemyStunState) })
                Check(state.BaseType == typeof(EnemyStateBase), state.Name + " derives from EnemyStateBase");
            foreach (EnemyAI enemy in demo)
            {
                Check(enemy.GetComponent<CapsuleCollider>() != null && enemy.GetComponentInChildren<MeshRenderer>() != null,
                    enemy.name + " has capsule collision and mesh");
                Check(enemy.GetComponent<Mortal>().HP == 100 && enemy.GetComponent<Combatant>().Faction == Faction.Enemy, enemy.name + " health and faction");
                EnemyUnitData demoData = enemy.GetComponent<UnitDataContainer>().UnitData;
                Check(enemy.IsInitialized && demoData.MaxHealth == 100 && Mathf.Approximately(demoData.MoveSpeed, 3.5f) &&
                    Mathf.Approximately(enemy.GetComponent<NavMeshAgent>().speed, demoData.MoveSpeed), enemy.name + " initialized data and navigation speed");
                Combatant owner = enemy.GetComponent<Combatant>();
                EnemyActionContainer actions = enemy.GetComponent<EnemyActionContainer>();
                Check(actions != null && owner.ActionContainer == actions && actions.Owner == owner &&
                    !typeof(MonoBehaviour).IsAssignableFrom(typeof(EnemyActionBase)) &&
                    enemy.Combat.Actions.All(item => item.Container == actions && item.Owner == owner),
                    enemy.name + " owns serialized attack instances inside its action container");
                EnemyAttackAction meleeAction = actions.GetAction<EnemyMeleeAttack>();
                Check(meleeAction.Attack is MeleeAttack && meleeAction.RequiresGrounded && !meleeAction.CanMove,
                    enemy.name + " saved melee action configuration");
                Check(enemy.State == EnemyState.Land && !enemy.CanAct &&
                    enemy.GetComponent<Combatant>().CrowdControl != null, enemy.name + " enters Land with a CC component");
            }
            PlayerInputReader input = FindFirstObjectByType<PlayerInputReader>();
            input.enabled = false; input.GetComponent<PlayerController>().enabled = false;
            input.GetComponent<PlayerMotor>().enabled = false;
            Mortal playerHealth = input.GetComponent<Mortal>();
            Set(playerHealth, "hp", 1000);
            int sceneHits = 0;
            playerHealth.OnDamaged += (amount, attacker) => { if (attacker != null && attacker.GetComponent<EnemyAI>() != null) sceneHits++; };
            yield return null;
            Check(demo.All(enemy => enemy.Motor.IsGrounded), "all combat fixtures are on NavMesh");
            Check(demo.All(enemy => enemy.State == EnemyState.Land && enemy.Motor.Agent.isStopped), "landing fixtures stop on NavMesh");
            Vector3[] initial = demo.Select(enemy => enemy.transform.position).ToArray();
            for (int frame = 0; frame < 420 && sceneHits == 0; frame++) yield return null;
            Check(sceneHits > 0 && playerHealth.HP < 1000, "scene combat fixtures sense chase and damage actual player");
            Check(demo.Where((enemy, index) => Vector3.Distance(enemy.transform.position, initial[index]) > 1f).Any(), "combat fixtures actually navigate");
            EnemyValidationIsolation.DisableDemoEnemies();

            IEnumerator comboTests = ValidateMeleeSequence();
            while (comboTests.MoveNext()) yield return comboTests.Current;

            var manager = FindFirstObjectByType<EnemySpawnManager>();
            var stage = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.StagePath);
            Check(manager.TrySpawnWave(stage.Waves[0], out EnemyAI[] wave), "saved mixed wave spawns");
            fixtures.AddRange(wave.Select(enemy => enemy.gameObject));
            Check(wave.Length == 4 && wave.Count(enemy => enemy.Combat.Actions.Single() is EnemyMeleeAttack) == 2 &&
                wave.Count(enemy => enemy.Combat.Actions.Single() is EnemyProjectileAttack) == 2,
                "two melee and two projectile enemies select only the configured action");
            Check(wave.All(enemy => enemy.Combat.Actions.Single() is EnemyAttackAction attack && attack.AttackMultiplier == 1f &&
                attack.Attack.Data.Damage == (attack is EnemyMeleeAttack ? 15f : 10f)),
                "standard units use the base damage of their melee and projectile assets");
            var strikerData = AssetDatabase.LoadAssetAtPath<EnemyUnitData>("Assets/Data/Enemies/Striker.asset");
            EnemyAI[] strikers = wave.Where(enemy => enemy.GetComponent<UnitDataContainer>().UnitData == strikerData).ToArray();
            Check(strikerData != null && strikers.Length == 2 &&
                strikers.All(striker => striker.GetComponent<Mortal>().HP == strikerData.MaxHealth &&
                    Mathf.Approximately(striker.Motor.Agent.speed, strikerData.MoveSpeed) &&
                    ((EnemyAttackAction)striker.Combat.Actions.Single()).AttackMultiplier == strikerData.AttackMultiplier &&
                    Mathf.Approximately(striker.Combat.Actions.Single().SpeedMultiplier, strikerData.AttackSpeed)),
                "the saved wave spawns two Strikers with their own unit data stats");
            EnemyAI shooterAI = wave.First(enemy => enemy.Combat.Actions[0] is EnemyProjectileAttack);
            foreach (EnemyAI enemy in wave)
            {
                Check(enemy.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>() != null && enemy.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>() != null,
                    "both attack components are inherited");
                if (enemy != shooterAI) enemy.gameObject.SetActive(false);
            }
            var rangedActionComponent = shooterAI.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>();
            var launcher = (ProjectileAttack)rangedActionComponent.Attack;
            var gunnerData = AssetDatabase.LoadAssetAtPath<EnemyUnitData>("Assets/Data/Enemies/Gunner.asset");
            Animator gunnerAnimator = shooterAI.GetComponentInChildren<Animator>();
            Transform cannonArm = gunnerAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Check(gunnerAnimator.isHuman && launcher.Origin.IsChildOf(cannonArm) &&
                shooterAI.GetComponent<UnitDataContainer>().UnitData == gunnerData,
                "the saved wave spawns a Humanoid Gunner with its left forearm muzzle");
            Check(!shooterAI.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>().Enabled && rangedActionComponent.Enabled && rangedActionComponent.Attack == launcher &&
                shooterAI.Sensor.ViewDistance == gunnerData.ViewDistance && shooterAI.Sensor.ViewAngle == gunnerData.ViewAngle &&
                shooterAI.GetComponent<Mortal>().HP == gunnerData.MaxHealth && Mathf.Approximately(shooterAI.Motor.Agent.speed, gunnerData.MoveSpeed) &&
                launcher.Pool == FindFirstObjectByType<ProjectilePool>(), "variant data and scene pool applied at spawn");
            Check(shooterAI.Motor.Agent.Warp(Vector3.ProjectOnPlane(input.transform.position, Vector3.up) + Vector3.left * 7f), "ranged test position");
            shooterAI.transform.rotation = Quaternion.LookRotation(Vector3.right);
            Physics.SyncTransforms();
            int hpBeforeShot = playerHealth.HP;
            bool releasePose = false;
            launcher.OnExecuted += () => releasePose = gunnerAnimator.GetCurrentAnimatorStateInfo(0).IsName("Combat") &&
                Vector3.Dot(launcher.Origin.forward, shooterAI.transform.forward) > .94f &&
                Vector3.Distance(launcher.LastAttackPosition, launcher.Origin.position) < .01f;
            Check(rangedActionComponent.AttackAlertLeadTime < 0f, "The saved ranged action defaults to the full warning window.");
            PlayerActionValidationUtility.Set(rangedActionComponent, "overrideAttackAlertLeadTime", true);
            PlayerActionValidationUtility.Set(rangedActionComponent, "attackAlertLeadTime", 0.2f);
            bool hiddenDuringWindup = false;
            bool visibleBeforeRelease = false;
            for (int frame = 0; frame < 90 && launcher.LastProjectile == null; frame++)
            {
                if (rangedActionComponent.Phase == ActionPhase.Windup)
                {
                    Transform alert = shooterAI.transform.Find("Attack Alert");
                    bool visible = alert != null && alert.gameObject.activeSelf;
                    hiddenDuringWindup |= !visible;
                    visibleBeforeRelease |= visible;
                }
                yield return null;
            }
            Check(hiddenDuringWindup && visibleBeforeRelease, "Gunner uses a delayed projectile warning before muzzle release.");
            ProjectileBase bullet = launcher.LastProjectile;
            Check(bullet != null && bullet.IsActive && bullet.Owner == shooterAI.gameObject &&
                Mathf.Approximately(bullet.EffectiveLifeTime, 3f) && Mathf.Approximately(bullet.GetComponent<Rigidbody>().linearVelocity.magnitude, 8f) &&
                playerHealth.HP == hpBeforeShot && rangedActionComponent.CooldownRemaining > 0f, "configured projectile launches before impact");
            Check(releasePose, "Gunner aims the cannon and fires from its animated muzzle");
            int impactCount = 0;
            Vector3 hitPoint = Vector3.zero;
            Vector3 hitNormal = Vector3.zero;
            void RecordImpact(ProjectileBase shot, Vector3 point, Vector3 normal)
            {
                if (shot.IsActive && shot.Owner == shooterAI.gameObject) impactCount++;
                hitPoint = point;
                hitNormal = normal;
            }
            bullet.OnImpacted += RecordImpact;
            for (int frame = 0; frame < 90 && bullet.IsActive; frame++) yield return null;
            bullet.OnImpacted -= RecordImpact;
            Check(!bullet.IsActive && playerHealth.HP == hpBeforeShot - 10, "pooled shot damages the scene player once");
            Check(impactCount == 1 && Mathf.Approximately(hitNormal.sqrMagnitude, 1f),
                "the Gunner shot reports one surface impact before pool return");
            var impact = launcher.Pool.GetComponentsInChildren<ParticleSystem>().FirstOrDefault(system =>
                system.transform.parent == launcher.Pool.transform && Vector3.Distance(system.transform.position, hitPoint) < .001f);
            Check(impact != null && impact.isPlaying && Vector3.Dot(impact.transform.forward, hitNormal) > .999f,
                "the energy burst remains at the hit point facing out of the surface");
            Check(gunnerAnimator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && launcher.Origin.forward.y < -.45f,
                "Gunner recovery restores the lowered guard pose");
            shooterAI.GetComponent<Mortal>().Dead();
            Transform gunnerHips = gunnerAnimator.GetBoneTransform(HumanBodyBones.Hips);
            float settledHipHeight = float.NegativeInfinity;
            float maximumSettledHipHeight = float.NegativeInfinity;
            for (int frame = 0; frame < 240 && shooterAI.gameObject.activeSelf; frame++)
            {
                yield return null;
                if (!shooterAI.gameObject.activeSelf) break;
                AnimatorStateInfo death = gunnerAnimator.GetCurrentAnimatorStateInfo(0);
                if (!death.IsName("Dead") || death.normalizedTime < 0.55f) continue;
                float height = gunnerHips.position.y - shooterAI.transform.position.y;
                maximumSettledHipHeight = Mathf.Max(maximumSettledHipHeight, height);
                if (death.normalizedTime >= 1f) settledHipHeight = height;
            }
            Check(maximumSettledHipHeight < 0.30f && settledHipHeight > 0f && settledHipHeight < 0.25f,
                "Gunner remains close to the floor after falling onto its back");
            Check(!shooterAI.gameObject.activeSelf, "Gunner completes its death fade");
            Check(!impact.gameObject.activeSelf, "the Gunner impact finishes independently and is available for reuse");
            IEnumerator upgradeTests = ValidateUpgradeDamage(manager, input.GetComponent<Combatant>());
            while (upgradeTests.MoveNext()) yield return upgradeTests.Current;
            IEnumerator projectileSpeedTests = ValidateProjectileAttackSpeed(input.GetComponent<Combatant>(), launcher.Pool);
            while (projectileSpeedTests.MoveNext()) yield return projectileSpeedTests.Current;
            IEnumerator landingTests = ValidateHeroLanding(input.GetComponent<Combatant>(), launcher.Pool);
            while (landingTests.MoveNext()) yield return landingTests.Current;
            IEnumerator strikerTests = ValidateStriker(strikers[0], input.GetComponent<Combatant>());
            while (strikerTests.MoveNext()) yield return strikerTests.Current;
            IEnumerator strikerSpeedTests = ValidateStrikerAttackSpeed(input.GetComponent<Combatant>());
            while (strikerSpeedTests.MoveNext()) yield return strikerSpeedTests.Current;

            var hybridFixture = new GameObject("Hybrid Enemy Fixture");
            fixtures.Add(hybridFixture);
            hybridFixture.SetActive(false);
            GameObject hybrid = Instantiate(prefab, shooterAI.transform.position, shooterAI.transform.rotation, hybridFixture.transform);
            EnemyAI hybridBrain = hybrid.GetComponent<EnemyAI>();
            UnitDataContainer hybridContainer = hybrid.GetComponent<UnitDataContainer>();
            EnemyUnitData hybridData = Instantiate(hybridContainer.UnitData);
            dataCopies.Add(hybridData);
            EnemyUnitData.AttackSettings rangedSettings = shooterAI.GetComponent<UnitDataContainer>().UnitData.Attacks[0];
            EnemyUnitData.AttackSettings meleeSettings = hybridData.Attacks[0];
            Set(hybridData, "attacks", new[] { rangedSettings, meleeSettings });
            Set(hybridContainer, "unitData", hybridData);
            hybridFixture.SetActive(true);
            var hybridRanged = hybrid.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>();
            var hybridMelee = hybrid.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>();
            Check(hybrid.GetComponent<EnemyCombat>().Actions.SequenceEqual(new EnemyActionBase[] { hybridRanged, hybridMelee }) &&
                hybridRanged.Enabled && hybridRanged.Attack.Data == rangedSettings.Data && hybridRanged.WindupTime == rangedSettings.WindupTime &&
                hybridMelee.Enabled && hybridMelee.Attack.Data == meleeSettings.Data && hybridMelee.WindupTime == meleeSettings.WindupTime,
                "both attacks initialize independently and combat preserves the asset order before the first frame");

            hybridFixture.SetActive(false);
            hybrid.SetActive(false);
            hybrid = Instantiate(prefab, shooterAI.transform.position, shooterAI.transform.rotation, hybridFixture.transform);
            EnemyUnitData meleeFirstData = Instantiate(hybridData);
            dataCopies.Add(meleeFirstData);
            Set(meleeFirstData, "attacks", new[] { meleeSettings, rangedSettings });
            Set(hybrid.GetComponent<UnitDataContainer>(), "unitData", meleeFirstData);
            hybridFixture.SetActive(true);
            hybridBrain = hybrid.GetComponent<EnemyAI>();
            hybridRanged = hybrid.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>();
            hybridMelee = hybrid.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>();
            Check(hybridBrain.Combat.Actions.SequenceEqual(new EnemyActionBase[] { hybridMelee, hybridRanged }),
                "reversed unit data order configures melee as the higher priority action");
            var playerTarget = input.GetComponent<Combatant>();
            var hybridLauncher = (ProjectileAttack)hybridRanged.Attack;
            hybridLauncher.Pool = launcher.Pool;
            Check(hybridBrain.Motor.Agent.Warp(Vector3.ProjectOnPlane(input.transform.position, Vector3.up) + Vector3.left * 7f),
                "hybrid enemy starts on NavMesh at ranged distance");
            hybrid.transform.rotation = Quaternion.LookRotation(Vector3.right);
            hybridBrain.Sensor.enabled = false;
            while (hybridBrain.State == EnemyState.Land) yield return null;
            Physics.SyncTransforms();
            Set(hybridLauncher, "data", null);
            Check(!hybridRanged.TryStartFor(playerTarget), "unit action rejects a missing attack asset");
            Set(hybridLauncher, "data", rangedSettings.Data);
            Check(!hybridMelee.IsInPosition(playerTarget) && hybridRanged.IsInPosition(playerTarget) &&
                !hybridMelee.TryStartFor(playerTarget),
                "direct requests still reject out-of-range melee");
            Check(hybridBrain.AcquireTarget(playerTarget), "hybrid acquires the player for its chase tick");
            new EnemyChaseState(hybridBrain).Tick();
            Check(hybridBrain.State == EnemyState.Combat && hybridRanged.Phase == ActionPhase.Windup && !hybridMelee.IsActive,
                "chase uses the position result for the ranged action only when higher-priority melee is out of range");
            hybridFixture.SetActive(false);

            arena = new GameObject("Isolated Enemy Arena");
            arena.transform.position = new Vector3(100f, 0f, 100f);
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(24f, 0.2f, 24f));
            GameObject wall = Box("Blocking Wall", new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 0.6f));
            NavMeshSurface surface = arena.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            Combatant target = Target(new Vector3(100f, 1f, 106f));
            EnemyUnitData arenaData = Instantiate(prefab.GetComponent<UnitDataContainer>().UnitData);
            dataCopies.Add(arenaData);
            Set(arenaData, "viewDistance", 20f);
            var arenaUnits = new GameObject("Isolated Enemy Fixtures");
            fixtures.Add(arenaUnits);
            arenaUnits.SetActive(false);
            GameObject unit = Instantiate(prefab, new Vector3(100f, 0f, 94f), Quaternion.identity, arenaUnits.transform);
            fixtures.Add(unit);
            Set(unit.GetComponent<UnitDataContainer>(), "unitData", arenaData);
            arenaUnits.SetActive(true);
            EnemyAI brain = unit.GetComponent<EnemyAI>();
            EnemyAttackAction action = unit.GetComponent<Combatant>().ActionContainer.GetAction<EnemyAttackAction>();
            EnemySensor sensor = brain.Sensor;
            sensor.SetPlayer(target);
            Physics.SyncTransforms();
            Check(brain.State == EnemyState.Land && !brain.CanAct, "new unit starts in Land");
            Time.timeScale = 0f;
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(brain.State == EnemyState.Land, "pause freezes landing time");
            Time.timeScale = 1f;
            while (brain.State == EnemyState.Land) yield return null;
            Check(brain.State == EnemyState.Idle && !sensor.CanSee(target), "wall occludes initial sight");
            CrowdControl cc = unit.GetComponent<Combatant>().CrowdControl;
            CrowdControl.Effect slow = cc.ApplySlow(0.5f, 0.5f);
            yield return null;
            Check(Mathf.Approximately(brain.Motor.Agent.speed, arenaData.MoveSpeed * 0.5f) &&
                Mathf.Approximately(action.SpeedMultiplier, arenaData.AttackSpeed * 0.5f), "enemy slow scales navigation and attack");
            Check(cc.Remove(slow), "zone-owned slow is removable");
            cc.ApplyStun(0.08f);
            Check(brain.State == EnemyState.Stun && !brain.CanAct && brain.Motor.Agent.isStopped,
                "stun interrupts idle without requiring a target");
            yield return new WaitForSeconds(0.12f);
            Check(brain.State == EnemyState.Idle && Mathf.Approximately(brain.Motor.Agent.speed, arenaData.MoveSpeed),
                "stun expires to Idle and slow removal restores navigation speed");
            target.transform.position = new Vector3(100f, 1f, 97f); Physics.SyncTransforms();
            Check(sensor.CanSee(target), "front player is visible");
            target.transform.position = new Vector3(100f, 1f, 91f); Physics.SyncTransforms();
            Check(!sensor.CanSee(target), "rear player is outside field of view");
            target.transform.position = new Vector3(100f, 1f, 120f); Physics.SyncTransforms();
            Check(!sensor.CanSee(target), "player outside view distance is rejected");
            target.Faction = Faction.Enemy;
            Check(!sensor.CanSee(target), "friendly unit is not a player target");
            target.Faction = Faction.Player;
            target.transform.position = new Vector3(100f, 1f, 106f); Physics.SyncTransforms();
            unit.GetComponent<Mortal>().TakeDamage(1, target.gameObject);
            Check(brain.State == EnemyState.Chase && brain.Target == target, "damage acquires an occluded attacker");
            float lateral = 0f;
            for (int frame = 0; frame < 540 && target.Mortal.HP == 1000; frame++)
            {
                lateral = Mathf.Max(lateral, Mathf.Abs(unit.transform.position.x - 100f));
                yield return null;
            }
            Check(lateral > 2f, "NavMesh follows a route around the wall");
            Check(target.Mortal.HP < 1000 && brain.State == EnemyState.Combat, "enemy reaches and attacks target after routing");
            brain.Combat.CancelAll(ActionCancelReason.Explicit);
            Set(arenaData.Attacks[0], "cooldown", 0f);
            // New unit has clean timers for deterministic timing checks.
            Destroy(unit); yield return null;
            target.transform.position = new Vector3(106f, 1f, 97.5f);
            arenaUnits.SetActive(false);
            unit = Instantiate(prefab, new Vector3(106f, 0f, 96f), Quaternion.identity, arenaUnits.transform);
            Set(unit.GetComponent<UnitDataContainer>(), "unitData", arenaData);
            arenaUnits.SetActive(true);
            fixtures.Add(unit); brain = unit.GetComponent<EnemyAI>(); action = unit.GetComponent<Combatant>().ActionContainer.GetAction<EnemyAttackAction>();
            brain.Sensor.SetPlayer(target);
            Physics.SyncTransforms();
            for (int frame = 0; frame < 90 && action.Phase != ActionPhase.Windup; frame++) yield return null;
            Check(action.Phase == ActionPhase.Windup, "combat starts with windup");
            cc = unit.GetComponent<Combatant>().CrowdControl;
            int beforeStun = target.Mortal.HP;
            var stunCancellations = new List<ActionCancelReason>();
            action.OnCancelled += stunCancellations.Add;
            CrowdControl.Effect shortStun = cc.ApplyStun(0.1f);
            cc.ApplyStun(0.2f);
            Check(brain.State == EnemyState.Stun && !action.IsActive && !action.TryStartFor(target) &&
                brain.Motor.Agent.isStopped, "stun immediately cancels committed enemy windup and blocks direct requests");
            Check(cc.Remove(shortStun) && cc.IsStunned, "removing one stun preserves another stun");
            yield return new WaitForSeconds(0.12f);
            Check(brain.State == EnemyState.Stun && target.Mortal.HP == beforeStun, "remaining stun prevents attack damage");
            Check(stunCancellations.SequenceEqual(new[] { ActionCancelReason.Stunned }),
                "overlapping stun cancels the running action exactly once");
            action.OnCancelled -= stunCancellations.Add;
            for (int frame = 0; frame < 90 && action.Phase != ActionPhase.Windup; frame++) yield return null;
            Check(action.Phase == ActionPhase.Windup && brain.Target == target && target.Mortal.HP == beforeStun,
                "stun expiry resumes target pursuit and a fresh attack");
            int beforeStrike = target.Mortal.HP;
            Vector3 frozen = unit.transform.position;
            Time.timeScale = 0f;
            for (int frame = 0; frame < 35; frame++) yield return null;
            Check(action.Phase == ActionPhase.Windup && target.Mortal.HP == beforeStrike && Vector3.Distance(frozen, unit.transform.position) < 0.001f,
                "pause freezes navigation windup and damage");
            Time.timeScale = 1f;
            for (int frame = 0; frame < 60 && target.Mortal.HP == beforeStrike; frame++) yield return null;
            Check(target.Mortal.HP == beforeStrike - 15, "melee deals exactly 15 once");
            Check(action.Phase == ActionPhase.Recovery && brain.GetComponent<Combatant>().IsMovementLocked, "recovery uses common movement lock");
            for (int frame = 0; frame < 20; frame++) yield return null;
            Check(target.Mortal.HP == beforeStrike - 15, "recovery cannot repeat damage");
            target.transform.position = new Vector3(110f, 1f, 97.5f); Physics.SyncTransforms();
            for (int frame = 0; frame < 60 && brain.State != EnemyState.Chase; frame++) yield return null;
            Check(brain.State == EnemyState.Chase, "leaving reach returns to Chase after recovery");
            target.gameObject.SetActive(false);
            yield return null; yield return null;
            Check(brain.State == EnemyState.Idle && brain.Target == null && !brain.Combat.IsBusy, "invalid target clears action and returns Idle");
            target.gameObject.SetActive(true);
            // A lethal rear hit must go directly to Dead and dispose the capsule once.
            var transitions = new List<EnemyState>();
            brain.OnStateChanged += state => transitions.Add(state);
            Mortal enemyHealth = unit.GetComponent<Mortal>();
            int deaths = 0; enemyHealth.OnDead += attacker => deaths++;
            enemyHealth.TakeDamage(999, target.gameObject);
            Check(brain.State == EnemyState.Dead && transitions.SequenceEqual(new[] { EnemyState.Dead }) && deaths == 1,
                "lethal hit enters Dead directly and raises one death");
            Check(!unit.GetComponent<CapsuleCollider>().enabled && !brain.Combat.IsBusy, "Dead clears collision and action");
            for (int frame = 0; frame < 90 && unit.activeSelf; frame++) yield return null;
            Check(unit != null && !unit.activeSelf && brain.State == EnemyState.Dead, "OnDead fades and deactivates the enemy without destroying it");

            // Prove wall checks apply equally to player adapters and to both melee shapes.
            GameObject caster = new GameObject("Common Melee Caster"); fixtures.Add(caster);
            caster.transform.position = new Vector3(1000f, 1000f, 1000f);
            MeleeAttack melee = PlayerActionValidationUtility.CreateAttack<MeleeAttack>(caster);
            MeleeAttackData data = Instantiate(AssetDatabase.LoadAssetAtPath<MeleeAttackData>("Assets/Data/Attacks/StrikerMeleeAttack.asset"));
            dataCopies.Add(data); Set(melee, "data", data); Set(melee, "origin", caster.transform);
            PlayerAttackActionBase playerAction = PlayerActionValidationUtility.For(melee);
            Combatant victim = Target(caster.transform.position + new Vector3(0f, 1f, 1.6f));
            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube); fixtures.Add(blocker);
            blocker.transform.position = caster.transform.position + new Vector3(0f, 1f, 0.8f);
            blocker.transform.localScale = new Vector3(2f, 2f, 0.1f); Physics.SyncTransforms();
            Check(playerAction.TryStart(caster.transform, caster.transform.position + Vector3.forward), "player adapter accepts MeleeAttack");
            yield return null; yield return null;
            Check(victim.Mortal.HP == 1000, "sector melee cannot damage through world wall");
            Set(data, "shape", MeleeShape.Circle);
            Check(playerAction.TryStart(caster.transform, caster.transform.position + Vector3.forward), "circle melee request accepted");
            yield return null; yield return null;
            Check(victim.Mortal.HP == 1000, "circle melee also cannot damage through wall");
            blocker.GetComponent<Collider>().isTrigger = true; Physics.SyncTransforms();
            Check(playerAction.TryStart(caster.transform, caster.transform.position + Vector3.forward), "trigger-only obstruction request accepted");
            yield return null; yield return null;
            Check(victim.Mortal.HP == 985, "triggers do not occlude melee");
            playerAction.Enabled = false;
            var enemyMelee = new MeleeAttack();
            Set(enemyMelee, "data", data);
            EnemyAttackAction generic = PlayerActionValidationUtility.AddAction<EnemyAttackAction>(caster, enemyMelee);
            Set(generic, "windupTime", 0.15f); Set(generic, "recoveryTime", 0.1f);
            Check(generic.TryStartFor(victim), "enemy action executes its own MeleeAttack with shared data");
            victim.transform.position += Vector3.right * 8f; Physics.SyncTransforms();
            yield return new WaitForSeconds(0.2f);
            Check(victim.Mortal.HP == 985 && generic.Phase == ActionPhase.Recovery, "dodging committed windup misses and still recovers");
            yield return new WaitForSeconds(0.15f);
            victim.transform.position = caster.transform.position + new Vector3(0f, 1f, 1.6f); Physics.SyncTransforms();
            Check(generic.TryStartFor(victim), "second windup starts");
            int victimHP = victim.Mortal.HP;
            caster.GetComponent<Mortal>().TakeDamage(999, victim.gameObject);
            yield return new WaitForSeconds(0.3f);
            Check(victim.Mortal.HP == victimHP && !generic.IsActive, "death cancels pending strike before damage");

            GameObject ranged = new GameObject("Generic Enemy Ranged"); fixtures.Add(ranged);
            ranged.transform.position = caster.transform.position + Vector3.right * 20f;
            var hitscan = new HitscanAttack();
            Set(hitscan, "data", AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/TempPrimaryFire.asset"));
            Set(hitscan, "origin", ranged.transform);
            EnemyAttackAction rangedAction = PlayerActionValidationUtility.AddAction<EnemyAttackAction>(ranged, hitscan);
            Combatant rangedTarget = Target(ranged.transform.position + Vector3.forward * 3f);
            Physics.SyncTransforms();
            Check(rangedAction.TryStartFor(rangedTarget), "generic enemy action accepts hitscan");
            yield return null; yield return null;
            Check(rangedTarget.Mortal.HP == 970, "enemy hitscan applies configured damage");
            var projectile = new ProjectileAttack();
            Set(projectile, "data", AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/TempSecondaryFire.asset"));
            Set(projectile, "origin", ranged.transform);
            Set(projectile, "pool", FindFirstObjectByType<ProjectilePool>());
            rangedAction.Enabled = false;
            rangedAction = PlayerActionValidationUtility.AddAction<EnemyAttackAction>(ranged, projectile);
            Check(rangedAction.TryStartFor(rangedTarget), "generic enemy action accepts projectile attack");
            for (int frame = 0; frame < 90 && rangedTarget.Mortal.HP == 970; frame++) yield return null;
            Check(rangedTarget.Mortal.HP == 920, "enemy projectile carries faction and deals 50 damage");
            rangedAction.Enabled = false;
            EnemySustainProbe sustain = PlayerActionValidationUtility.AddAction<EnemySustainProbe>(ranged);
            Set(sustain, "canMove", false); Set(sustain, "recoveryTime", 0.1f);
            Check(sustain.TryStartFor(rangedTarget), "attack-free enemy action starts");
            yield return null; yield return null; yield return null;
            Check(sustain.Phase == ActionPhase.Active && sustain.Ticks > 0 && ranged.GetComponent<Combatant>().IsMovementLocked,
                "attack-free Active action ticks and participates in common locks");
            sustain.Complete();
            Check(sustain.Phase == ActionPhase.Recovery, "Active completion begins recovery");
            yield return new WaitForSeconds(0.15f);
            Check(sustain.Phase == ActionPhase.Ready && !ranged.GetComponent<Combatant>().IsMovementLocked, "recovery releases common lock");
            Check(sustain.TryStartFor(rangedTarget), "attack-free action restarts");
            yield return null; yield return null;
            sustain.Enabled = false;
            Check(sustain.Cleaned && !ranged.GetComponent<Combatant>().IsMovementLocked, "disable cleans active action and releases locks");

            // A real player attack must feed the enemy's damage/death events, including with disabled AI.
            GameObject victimUnit = Instantiate(prefab, new Vector3(106f, 0f, 96f), Quaternion.identity);
            fixtures.Add(victimUnit);
            EnemyAI victimBrain = victimUnit.GetComponent<EnemyAI>();
            GameObject shooter = new GameObject("Player Shooting TempEnemy"); fixtures.Add(shooter);
            shooter.transform.position = new Vector3(106f, 1f, 91f);
            HitscanAttack playerShot = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(shooter);
            shooter.GetComponent<Combatant>().Faction = Faction.Player;
            Set(playerShot, "data", AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/TempPrimaryFire.asset"));
            Set(playerShot, "origin", shooter.transform);
            PlayerAttackActionBase shotAction = PlayerActionValidationUtility.For(playerShot);
            Physics.SyncTransforms();
            Check(shotAction.TryStart(shooter.transform, victimUnit.transform.position + Vector3.up), "player fires at TempEnemy capsule");
            yield return null; yield return null;
            Check(victimUnit.GetComponent<Mortal>().HP == 70 && victimBrain.Target == shooter.GetComponent<Combatant>(),
                "actual rear shot removes 30 HP and acquires its player attacker");
            victimBrain.enabled = false;
            for (int shot = 0; shot < 3; shot++)
            {
                Check(shotAction.TryStart(shooter.transform, victimUnit.transform.position + Vector3.up), "follow-up shot " + shot + " accepted");
                yield return null; yield return null;
            }
            for (int frame = 0; frame < 90 && victimUnit.activeSelf; frame++) yield return null;
            Check(victimUnit != null && !victimUnit.activeSelf && victimBrain.State == EnemyState.Dead,
                "player attacks deactivate TempEnemy even when its AI is disabled");

            victimUnit.SetActive(true);
            Check(!victimUnit.activeSelf, "a dead enemy cannot reactivate through its animation component while AI is disabled");

            GameObject interruptedUnit = Instantiate(prefab, new Vector3(106f, 0f, 96f), Quaternion.identity);
            fixtures.Add(interruptedUnit);
            interruptedUnit.GetComponent<Mortal>().Dead();
            Check(interruptedUnit.activeSelf && interruptedUnit.GetComponent<EnemyAI>().State == EnemyState.Dead,
                "a capsule enemy stays active during its fade");
            interruptedUnit.GetComponent<EnemyAnimation>().enabled = false;
            Check(!interruptedUnit.activeSelf, "disabling the death presentation completes the Dead state instead of leaving an active corpse");

            GameObject noPresentationUnit = Instantiate(prefab, new Vector3(106f, 0f, 96f), Quaternion.identity);
            fixtures.Add(noPresentationUnit);
            noPresentationUnit.GetComponent<EnemyAnimation>().enabled = false;
            noPresentationUnit.GetComponent<Mortal>().Dead();
            Check(!noPresentationUnit.activeSelf && noPresentationUnit.GetComponent<EnemyAI>().State == EnemyState.Dead,
                "the Dead state deactivates immediately if no death presentation can run");

            IEnumerator statTests = ValidateStats(prefab);
            while (statTests.MoveNext()) yield return statTests.Current;
        }

        private IEnumerator ValidateUpgradeDamage(EnemySpawnManager manager, Combatant player)
        {
            foreach (var (type, distance, damage) in new[]
            {
                (EnemyType.StrikerUpgrade, 1.5f, 30),
                (EnemyType.GunnerUpgrade, 7f, 20)
            })
            {
                Check(manager.TrySpawn(type, 1, out EnemyAI[] units), $"{type} spawns for damage validation");
                EnemyAI unit = units.Single();
                fixtures.Add(unit.gameObject);
                unit.Sensor.enabled = false;
                Vector3 position = Vector3.ProjectOnPlane(player.transform.position, Vector3.up) + Vector3.left * distance;
                Check(unit.Motor.Agent.Warp(position), $"{type} reaches its attack position");
                unit.transform.rotation = Quaternion.LookRotation(Vector3.right);
                for (int frame = 0; frame < 120 && unit.State == EnemyState.Land; frame++) yield return null;
                Physics.SyncTransforms();
                int before = player.Mortal.HP;
                Check(unit.Combat.TryStartAvailable(player), $"{type} starts its saved attack");
                for (int frame = 0; frame < 150 && player.Mortal.HP == before; frame++) yield return null;
                Check(player.Mortal.HP == before - damage, $"{type} deals {damage} damage to the scene player");
                unit.gameObject.SetActive(false);
            }
        }

        private IEnumerator ValidateMeleeSequence()
        {
            var root = new GameObject("Multiple Melee Actions");
            fixtures.Add(root);
            root.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.StrikerPrefabPath);
            var actor = Instantiate(prefab, new Vector3(12f, 0f, 12f), Quaternion.identity, root.transform);
            var container = actor.GetComponent<EnemyActionContainer>();
            var data = Instantiate(actor.GetComponent<UnitDataContainer>().UnitData);
            dataCopies.Add(data);
            Set(actor.GetComponent<UnitDataContainer>(), "unitData", data);
            Set(data, "landDuration", 0f);
            Set(actor.GetComponent<EnemyAnimation>(), "locomotionBlendDuration", 0f);
            actor.GetComponent<EnemySensor>().enabled = false;

            EnemyUnitData.AttackSettings Settings(float windup, float cooldown)
            {
                var settings = new EnemyUnitData.AttackSettings();
                Set(settings, "data", data.Attacks[0].Data);
                Set(settings, "windupTime", windup);
                Set(settings, "recoveryTime", 0.08f);
                Set(settings, "cooldown", cooldown);
                return settings;
            }
            var chargedSettings = Settings(0.15f, 12f);
            var longReach = Instantiate((MeleeAttackData)chargedSettings.Data);
            dataCopies.Add(longReach);
            Set(longReach, "range", 4f);
            Set(chargedSettings, "data", longReach);
            var comboSettings = Settings(0f, 5f);
            Set(comboSettings, "data", null);
            Set(comboSettings, "useComboAttacks", true);
            Set(data, "attacks", new[] { chargedSettings, comboSettings, Settings(0f, 0f) });
            var charge = new EnemyMeleeAttack();
            var combo = new EnemyComboMeleeAttack();
            var basic = new EnemyMeleeAttack();
            var actions = new EnemyActionBase[] { charge, combo, basic };
            MeleeAttack Strike(Transform origin, float? damage = null)
            {
                var executor = new MeleeAttack();
                Set(executor, "origin", origin);
                if (damage.HasValue)
                {
                    var asset = Instantiate((MeleeAttackData)data.Attacks[2].Data);
                    dataCopies.Add(asset);
                    Set(asset, "damage", damage.Value);
                    Set(executor, "data", asset);
                }
                return executor;
            }
            Transform secondOrigin = new GameObject("Second hit origin").transform;
            secondOrigin.SetParent(actor.transform, false);
            secondOrigin.localPosition = Vector3.forward * 0.25f;
            Set(charge, "attack", Strike(actor.transform));
            Set(basic, "attack", Strike(actor.transform));
            Set(combo, "attacks", new[] { Strike(actor.transform, 15f), Strike(secondOrigin, 10f), Strike(actor.transform, 20f) });
            Set(combo, "hitInterval", 0.1f);
            Set(combo, "animationState", "Base Layer.Chase");
            Set(container, "actions", actions);
            root.SetActive(true);
            var brain = actor.GetComponent<EnemyAI>();
            var combat = actor.GetComponent<EnemyCombat>();
            var animator = actor.GetComponentInChildren<Animator>();
            Check(brain.enabled && combat.Actions.SequenceEqual(actions) && charge.Cooldown == 12f &&
                combo.Cooldown == 5f && basic.Cooldown == 0f, "three melee settings bind to independent actions without a ranged slot");
            Combatant target = Target(actor.transform.position + Vector3.up + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            yield return null;
            Check(combat.TryStartAvailable(target) && charge.Phase == ActionPhase.Windup && charge.CooldownRemaining == 0f,
                "charged attack has priority and windup does not spend cooldown");
            for (int frame = 0; frame < 30 && combat.IsBusy; frame++) yield return null;
            Check(target.Mortal.HP == 985 && charge.CooldownRemaining > 11f && combo.CooldownRemaining == 0f,
                "charged hit spends only its own cooldown");
            target.transform.position += Vector3.forward * 2f;
            Physics.SyncTransforms();
            Check(charge.IsInPosition(target) && !combat.IsInPosition(target),
                "a cooling long-range strike does not prevent chasing for a ready short-range strike");
            target.transform.position -= Vector3.forward * 2f;
            Physics.SyncTransforms();

            int hits = 0, executions = 0;
            var hitHealth = new List<int>();
            foreach (MeleeAttack strike in combo.Attacks)
                strike.OnExecuted += () =>
                {
                    hits++;
                    hitHealth.Add(target.Mortal.HP);
                };
            combo.OnExecuted += () => executions++;
            Check(combat.TryStartAvailable(target) && combo.Phase == ActionPhase.Windup, "combo follows cooling charged attack");
            yield return null;
            Check(hits == 1 && combo.Phase == ActionPhase.Active && !combat.TryStartAvailable(target) &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("Chase"), "combo holds the lock and plays its own Animator state");
            Time.timeScale = 0f;
            float paused = combo.CooldownRemaining;
            for (int frame = 0; frame < 10; frame++) yield return null;
            Check(hits == 1 && combo.CooldownRemaining == paused, "pause freezes combo strikes and cooldown");
            Time.timeScale = 1f;
            var cc = actor.GetComponent<CrowdControl>();
            var slow = cc.ApplySlow(1f, 0.5f);
            for (int frame = 0; frame < 9; frame++) yield return null;
            Check(hits == 1, "slow delays follow-up strikes");
            cc.Remove(slow);
            for (int frame = 0; frame < 24 && combo.Phase == ActionPhase.Active; frame++) yield return null;
            Check(combo.Attacks[1].WorldAttackPosition == secondOrigin.position &&
                combo.Attacks[0].WorldAttackPosition != combo.Attacks[1].WorldAttackPosition, "each strike reads its own origin");
            Check(hitHealth.SequenceEqual(new[] { 970, 960, 940 }), "each executor applies its own 15, 10 or 20 damage");
            Check(hits == 3 && executions == 1 && target.Mortal.HP == 940 && combo.Phase == ActionPhase.Recovery &&
                combo.CooldownRemaining < 4.85f && combo.CooldownRemaining > 4.6f,
                "three real hits share one execution and cooldown, with recovery after the last hit");
            for (int frame = 0; frame < 15 && combat.IsBusy; frame++) yield return null;
            Check(combat.TryStartAvailable(target) && basic.Phase == ActionPhase.Windup, "basic attack fills both cooldowns");
            yield return null;
            Check(basic.CooldownRemaining == 0f && target.Mortal.HP == 925 && combat.IsBusy,
                "zero cooldown retains basic recovery");
            for (int frame = 0; frame < 15 && combat.IsBusy; frame++) yield return null;
            for (int frame = 0; frame < 320 && combo.CooldownRemaining > 0f; frame++) yield return null;
            Check(combo.CooldownRemaining == 0f && charge.CooldownRemaining > 5f,
                "five-second cooldown expires independently of twelve-second cooldown");
            Check(combat.TryStartAvailable(target) && combo.Phase == ActionPhase.Windup, "ready combo regains priority");
            yield return null;
            target.transform.position += Vector3.forward * 5f;
            Physics.SyncTransforms();
            for (int frame = 0; frame < 8; frame++) yield return null;
            Check(hits == 5 && target.Mortal.HP == 910, "dodging the second strike avoids its damage");
            cc.ApplyStun(0.1f);
            for (int frame = 0; frame < 15; frame++) yield return null;
            Check(hits == 5 && !combo.IsActive && combo.CooldownRemaining > 0f, "stun cancels remaining strikes without refunding cooldown");
            combo.ResetForStage();
            target.transform.position -= Vector3.forward * 5f;
            Physics.SyncTransforms();
            Check(combo.TryStartFor(target), "combo can restart after reset");
            yield return null;
            target.Faction = Faction.Enemy;
            for (int frame = 0; frame < 15; frame++) yield return null;
            Check(hits == 6 && !combo.IsActive, "target loss suppresses both follow-up strikes");
            root.SetActive(false);
            target.gameObject.SetActive(false);
        }

        private IEnumerator ValidateHeroLanding(Combatant player, ProjectilePool pool)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.StrikerPrefabPath);
            Vector3 position = Vector3.ProjectOnPlane(player.transform.position, Vector3.up) + Vector3.left * 8f;
            NavMeshAgent prefabAgent = prefab.GetComponent<NavMeshAgent>();
            var filter = new NavMeshQueryFilter { agentTypeID = prefabAgent.agentTypeID, areaMask = prefabAgent.areaMask };
            Check(NavMesh.SamplePosition(position, out NavMeshHit spawn, .5f, filter),
                "Striker landing fixture uses a grounded NavMesh spawn position");
            GameObject striker = Instantiate(prefab, spawn.position, Quaternion.LookRotation(Vector3.right));
            fixtures.Add(striker);
            EnemyAI brain = striker.GetComponent<EnemyAI>();
            brain.Sensor.enabled = false;
            Animator animator = striker.GetComponentInChildren<Animator>();
            AnimationClip landing = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Animations/hero_landing.anim");
            float duration = striker.GetComponent<UnitDataContainer>().UnitData.LandDuration;
            Check(landing != null && landing.humanMotion && !landing.isLooping &&
                Mathf.Approximately(duration, landing.length) && animator.runtimeAnimatorController.animationClips.Contains(landing),
                "Striker Land uses the reusable non-looping Humanoid clip at its authored duration");
            Check(brain.State == EnemyState.Land && !brain.CanAct && !brain.Combat.Actions[0].TryStartFor(player),
                "landing Striker rejects attacks immediately after spawn");
            double startedAt = Time.timeAsDouble;
            float initialRootY = striker.transform.position.y;
            float initialVisualY = animator.transform.position.y;
            yield return null;
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Land") &&
                animator.GetCurrentAnimatorClipInfo(0).Any(info => info.clip == landing), "Striker actually plays hero_landing on spawn");
            Vector3 spawnPosition = striker.transform.position;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            float launchHeight = hips.position.y - spawnPosition.y;
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Collider body = spine.Find("Body Hitbox").GetComponent<Collider>();
            CapsuleCollider physical = striker.GetComponent<CapsuleCollider>();
            Combatant target = striker.GetComponent<Combatant>();
            Check(body.isTrigger && physical.enabled && !physical.isTrigger &&
                striker.transform.Find("Body Hitbox") == null && target.RequireHitbox &&
                Hitbox.TryResolve(body, out Combatant bodyTarget, out bool critical) && bodyTarget == target && !critical &&
                !Hitbox.TryResolve(physical, out _, out _),
                "Striker's spine hitbox resolves damage while the root capsule is physical only");
            Check(new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg,
                    HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }
                .All(bone => animator.GetBoneTransform(bone).GetComponentsInChildren<Hitbox>()
                    .Any(hitbox => hitbox.transform.parent == animator.GetBoneTransform(bone) && !hitbox.IsCritical &&
                        hitbox.GetComponent<Collider>().isTrigger)),
                "Striker's leg and foot hitboxes follow their own bones");
            Physics.SyncTransforms();
            float airborneBodyY = body.bounds.center.y;
            var shooter = new GameObject("Landing Hitbox Probe");
            fixtures.Add(shooter);
            var rifle = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(shooter);
            Combatant source = shooter.GetComponent<Combatant>();
            source.Faction = Faction.Player;
            var rifleData = AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/SoldierRifleAttack.asset");
            Set(rifle, "data", rifleData);
            Set(rifle, "origin", shooter.transform);
            PlayerAttackActionBase shot = PlayerActionValidationUtility.For(rifle);
            Vector3 emptyPoint = spawnPosition + Vector3.up * .20f;
            Vector3 forward = striker.transform.forward;
            shooter.transform.position = emptyPoint + forward * 4f;
            int initialHP = target.Mortal.HP;
            var context = new DamageContext(source, rifleData);
            Check(DamageResolver.ApplyArea(context, new Collider[] { physical }) == 0 &&
                !WorldObstruction.IsBlocked(emptyPoint + forward, emptyPoint - forward, ~0),
                "the airborne Striker's root capsule neither receives area damage nor obstructs sight");
            Check(shot.TryStart(shooter.transform, emptyPoint), "rifle shot through the empty landing position is requested");
            var projectileData = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/TempEnemyProjectileAttack.asset");
            ProjectileBase bullet = pool.Spawn(projectileData.ProjectilePrefab, shooter, emptyPoint + forward, -forward,
                new ProjectileLaunchData(new DamageContext(source, projectileData), false, 100f, projectileData.Lifetime, .25f));
            yield return null;
            yield return null;
            Check(target.Mortal.HP == initialHP && Vector3.Dot(rifle.LastShotEndPoint - emptyPoint, forward) < -.35f,
                "rifle shot passes the airborne Striker's physical capsule without dealing damage");
            Check(bullet.IsActive && Vector3.Dot(bullet.transform.position - emptyPoint, forward) < -.35f &&
                target.Mortal.HP == initialHP, "bullet passes the airborne Striker's physical capsule without dealing damage");
            bullet.Despawn();
            Time.timeScale = 0f;
            yield return null;
            float pausedProgress = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Vector3 pausedHips = hips.position;
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(brain.State == EnemyState.Land && Vector3.Distance(hips.position, pausedHips) < .005f &&
                Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - pausedProgress) < .001f,
                "pausing preserves Striker landing time and pose");
            Time.timeScale = 1f;
            bool stopped = true, crouched = false, recovered = false, shotAtBody = false;
            float maxRootYDrift = Mathf.Abs(spawnPosition.y - initialRootY);
            float maxVisualYDrift = Mathf.Abs(animator.transform.position.y - initialVisualY);
            float firstFootContact = float.PositiveInfinity;
            float crouchTime = 0f;
            Transform[] continuityBones = { hips, head, hand, rightHand, leftFoot, rightFoot };
            Vector3[] lastLandingPose = null;
            var blade = animator.GetBoneTransform(HumanBodyBones.RightLowerArm).Find("Plasma Saber Mount").GetComponentInChildren<MeshRenderer>();
            for (int frame = 0; frame < 120 && brain.State == EnemyState.Land; frame++)
            {
                stopped &= brain.Motor.Agent.isStopped && Vector3.Distance(spawnPosition, striker.transform.position) < .025f;
                maxRootYDrift = Mathf.Max(maxRootYDrift, Mathf.Abs(striker.transform.position.y - initialRootY));
                maxVisualYDrift = Mathf.Max(maxVisualYDrift, Mathf.Abs(animator.transform.position.y - initialVisualY));
                float progress = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                float clipTime = progress * duration;
                if (rightFoot.position.y - spawnPosition.y < .30f)
                    firstFootContact = Mathf.Min(firstFootContact, clipTime);
                if (clipTime >= .24f && clipTime <= .47f &&
                        hips.position.y - spawnPosition.y < .80f && hand.position.y - spawnPosition.y < .35f &&
                        knee.position.y - spawnPosition.y < .35f && blade.bounds.min.y - spawnPosition.y > .15f &&
                        head.position.y - hips.position.y > .30f &&
                        Vector3.Dot(rightFoot.position - leftFoot.position, striker.transform.forward) > .65f &&
                        rightHand.position.y - rightArm.position.y > .15f &&
                        Vector3.Dot(rightHand.position - rightArm.position, striker.transform.forward) < -.15f)
                {
                    crouched = true;
                    crouchTime += Time.deltaTime;
                    if (!shotAtBody && clipTime >= .30f)
                    {
                        Physics.SyncTransforms();
                        Check(airborneBodyY - body.bounds.center.y > .7f,
                            "Striker body trigger follows the falling spine while the physical capsule stays grounded");
                        shooter.transform.position = body.bounds.center + forward * 4f;
                        shotAtBody = shot.TryStart(shooter.transform, body.bounds.center);
                        Check(shotAtBody, "rifle shot at the crouched animated body hitbox is requested");
                    }
                }
                if (crouched && progress >= .8f)
                    recovered |= hips.position.y - spawnPosition.y > .95f &&
                        Vector3.Dot(leftFoot.position - rightFoot.position, striker.transform.forward) > .65f;
                if (progress >= .95f)
                    lastLandingPose = continuityBones.Select(bone => bone.position).ToArray();
                yield return null;
            }
            Check(launchHeight > 1.6f && crouched && stopped,
                "Striker lands with its right foot forward, left hand and knee low, raised saber arm and stationary NavMesh root");
            Check(shotAtBody && target.Mortal.HP == initialHP - rifleData.Damage,
                "rifle hits the body trigger in its crouched position for normal damage");
            Check(firstFootContact <= .18f && crouchTime >= .18f,
                "Striker descends quickly and holds the braced landing pose before rising");
            Debug.Log($"STRIKER LAND TIMING: right foot contact={firstFootContact:F3}s, braced={crouchTime:F3}s, " +
                $"unit Y drift={maxRootYDrift:F6}, Animator Y drift={maxVisualYDrift:F6}, spawn Y={initialRootY:F6}");
            Check(!animator.applyRootMotion && maxRootYDrift < .001f && maxVisualYDrift < .001f,
                "Striker's unit and Animator root stay at their spawn height throughout Land");
            Check(recovered, "Striker shifts its weight and restores the left-foot-forward standing stance during Land");
            double elapsed = Time.timeAsDouble - startedAt;
            Check(brain.State == EnemyState.Idle && elapsed >= duration - .001d && elapsed <= duration + 2d * Time.deltaTime + .001d,
                "Striker landing finishes at the authored animation duration");
            yield return null;
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && brain.CanAct && hips.position.y - spawnPosition.y > .95f,
                "Striker recovers its standing Idle pose after landing");
            Check(lastLandingPose != null && continuityBones.Select((bone, index) =>
                    Vector3.Distance(bone.position, lastLandingPose[index])).Max() < .16f,
                "Striker's head, hips, hands and feet remain continuous when Land switches to Idle");
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            shooter.SetActive(false);
            striker.SetActive(false);

            foreach (string modelPath in new[] { "Assets/Characters/Soldier/Models/X Bot.fbx", "Assets/Characters/Soldier/Models/Soldier Tripo.fbx" })
            {
                var model = Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath), new Vector3(100f, 0f, 100f), Quaternion.identity);
                fixtures.Add(model);
                var humanoid = model.GetComponentInChildren<Animator>();
                Check(humanoid != null && humanoid.isHuman && humanoid.avatar.isValid, model.name + " has a valid Humanoid Avatar");
                humanoid.runtimeAnimatorController = controller;
                humanoid.applyRootMotion = false;
                humanoid.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                humanoid.Rebind();
                Transform modelHips = humanoid.GetBoneTransform(HumanBodyBones.Hips);
                Transform modelHand = humanoid.GetBoneTransform(HumanBodyBones.LeftHand);
                humanoid.Play("Base Layer.Land", 0, 0f);
                humanoid.Update(0f);
                float fallingHip = modelHips.position.y - humanoid.transform.position.y;
                humanoid.Play("Base Layer.Land", 0, .4f / duration);
                humanoid.Update(0f);
                float landingHip = modelHips.position.y - humanoid.transform.position.y;
                float landingHand = modelHand.position.y - humanoid.transform.position.y;
                Vector3 footSeparation = humanoid.GetBoneTransform(HumanBodyBones.RightFoot).position -
                    humanoid.GetBoneTransform(HumanBodyBones.LeftFoot).position;
                float raisedHand = humanoid.GetBoneTransform(HumanBodyBones.RightHand).position.y -
                    humanoid.GetBoneTransform(HumanBodyBones.RightUpperArm).position.y;
                humanoid.Play("Base Layer.Land", 0, 1f);
                humanoid.Update(0f);
                float standingHip = modelHips.position.y - humanoid.transform.position.y;
                Check(humanoid.GetCurrentAnimatorClipInfo(0).Any(info => info.clip == landing) && fallingHip > 1.2f * standingHip &&
                    landingHip < .75f * standingHip && landingHand < .5f * standingHip &&
                    Vector3.Dot(footSeparation, humanoid.transform.forward) > .25f * standingHip && raisedHand > .08f * standingHip,
                    model.name + " retargets the same landing clip into a falling, braced and standing pose");

                AnimationClip stun = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Animations/stun.anim");
                Transform modelHead = humanoid.GetBoneTransform(HumanBodyBones.Head);
                Transform[] feet = { humanoid.GetBoneTransform(HumanBodyBones.LeftFoot), humanoid.GetBoneTransform(HumanBodyBones.RightFoot) };
                Transform[] hands = { modelHand, humanoid.GetBoneTransform(HumanBodyBones.RightHand) };
                Transform[] elbows = { humanoid.GetBoneTransform(HumanBodyBones.LeftLowerArm), humanoid.GetBoneTransform(HumanBodyBones.RightLowerArm) };
                humanoid.Play("Base Layer.Stun", 0, .25f);
                humanoid.Update(0f);
                Vector3[] planted = feet.Select(foot => foot.position).ToArray();
                Quaternion firstHeadRotation = modelHead.rotation;
                bool armsHang = hands.Select((hand, index) => elbows[index].position.y - hand.position.y > .08f * standingHip).All(hangs => hangs);
                humanoid.Play("Base Layer.Stun", 0, .75f);
                humanoid.Update(0f);
                Check(humanoid.GetCurrentAnimatorClipInfo(0).Any(info => info.clip == stun) && armsHang &&
                    hands.Select((hand, index) => elbows[index].position.y - hand.position.y > .08f * standingHip).All(hangs => hangs) &&
                    Quaternion.Angle(firstHeadRotation, modelHead.rotation) > 25f &&
                    feet.Select((foot, index) => Vector3.Distance(foot.position, planted[index])).Max() < .12f * standingHip,
                    model.name + " retargets the same stun clip with limp arms, swaying head and planted feet");
                humanoid.Play("Base Layer.Dead", 0, 0f);
                humanoid.Update(0f);
                Vector3 initialHead = modelHead.position;
                humanoid.Play("Base Layer.Dead", 0, 1f);
                humanoid.Update(0f);
                Check(humanoid.GetCurrentAnimatorClipInfo(0).Any(info => info.clip.humanMotion && info.clip.name == "Sword And Shield Death") &&
                    initialHead.y - modelHead.position.y > .3f,
                    model.name + " retargets the common humanoid death animation");
                model.SetActive(false);
            }
        }

        private IEnumerator ValidateStriker(EnemyAI striker, Combatant player)
        {
            striker.gameObject.SetActive(true);
            Renderer[] visible = striker.GetComponentsInChildren<Renderer>().Where(renderer => renderer.enabled).ToArray();
            Animator animator = striker.GetComponentInChildren<Animator>();
            SkinnedMeshRenderer skin = visible.OfType<SkinnedMeshRenderer>().SingleOrDefault();
            Check(visible.Length == 2 && skin != null &&
                AssetDatabase.GetAssetPath(skin.sharedMesh) == "Assets/Characters/Striker/Striker Tripo.fbx" &&
                skin.sharedMaterial.name == "Striker Tripo" && animator != null && animator.isHuman && !animator.applyRootMotion &&
                striker.GetComponent<EnemyAnimation>().enabled,
                "Striker displays the rigged model with its own animator, material and agent-driven movement");
            Transform forearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform mount = forearm.Find("Plasma Saber Mount");
            MeshRenderer blade = mount == null ? null : mount.GetComponentInChildren<MeshRenderer>();
            Check(blade != null && blade.enabled && blade.gameObject.activeInHierarchy &&
                AssetDatabase.GetAssetPath(blade.GetComponent<MeshFilter>().sharedMesh) == "Assets/Characters/Striker/Plasma Saber Blade.fbx" &&
                blade.sharedMaterial.name == "Plasma Saber Blade" && mount.GetComponentsInChildren<Collider>(true).Length == 0,
                "Striker bears the plasma saber mesh and material on its right forearm without additional colliders");
            Material saberMaterial = blade.sharedMaterial;
            Check(saberMaterial.IsKeywordEnabled("_EMISSION") && saberMaterial.GetTexture("_EmissionMap") != null &&
                saberMaterial.GetColor("_EmissionColor").maxColorComponent > 1f,
                "Striker uses an HDR emissive plasma saber material");
            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            AnimationClip slash = clips.Single(clip => clip.name == "striker_slash");
            AnimationClip landing = clips.Single(clip => clip.name == "hero_landing");
            AnimationClip stun = clips.Single(clip => clip.name == "stun");
            AnimationClip death = clips.Single(clip => clip.name == "Sword And Shield Death");
            Check(clips.Length == 6 && clips.Any(clip => clip.name == "striker_idle") &&
                clips.Any(clip => clip.name == "striker_run") && clips.All(clip => clip.humanMotion && clip.isLooping == (clip != slash && clip != landing && clip != death)),
                "Striker uses looping Idle, Chase and Stun and non-looping Slash, Land and Dead Humanoid clips");

            Vector3 start = Vector3.ProjectOnPlane(player.transform.position, Vector3.up) + Vector3.left * 5f;
            Check(striker.Motor.Agent.Warp(start), "spawned Striker can reach a test position on the saved NavMesh");
            striker.transform.rotation = Quaternion.LookRotation(Vector3.left);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            Vector3 handBeforeIdle = striker.transform.InverseTransformPoint(hand.position);
            for (int frame = 0; frame < 12; frame++) yield return null;
            Check(striker.State == EnemyState.Idle && animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") &&
                Vector3.Distance(handBeforeIdle, striker.transform.InverseTransformPoint(hand.position)) > 0.05f,
                "Striker moves its rig in Idle while the player is outside its view");

            IEnumerator stunTests = ValidateStrikerStun(striker, animator, stun);
            while (stunTests.MoveNext()) yield return stunTests.Current;

            EnemyActionBase attack = striker.Combat.Actions.Single();
            const float strikeFrame = 18f;
            Check(Mathf.Approximately(attack.WindupTime, strikeFrame / slash.frameRate) &&
                Mathf.Approximately(attack.WindupTime + attack.RecoveryTime, slash.length),
                "Striker windup ends on the authored strike frame and recovery fills the rest of Slash");
            var executionTimes = new List<double>();
            var executionPoses = new List<float>();
            var executionReach = new List<float>();
            double startedAt = 0d;
            int starts = 0;
            attack.OnStarted += () => { startedAt = Time.timeAsDouble; starts++; };
            attack.OnExecuted += () =>
            {
                executionTimes.Add(Time.timeAsDouble - startedAt);
                executionPoses.Add(animator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                executionReach.Add(striker.transform.InverseTransformPoint(hand.position).z);
            };

            striker.transform.rotation = Quaternion.LookRotation(Vector3.right);
            Physics.SyncTransforms();
            int playerHp = player.Mortal.HP;
            bool playedChase = false;
            bool repeatedSlash = false;
            bool waitedInCombat = false;
            for (int frame = 0; frame < 360 && executionTimes.Count < 2; frame++)
            {
                yield return null;
                AnimatorStateInfo pose = animator.GetCurrentAnimatorStateInfo(0);
                playedChase |= striker.State == EnemyState.Chase && pose.IsName("Chase") &&
                    Vector3.Distance(start, striker.transform.position) > 0.5f;
                waitedInCombat |= striker.State == EnemyState.Combat && pose.IsName("Combat") &&
                    starts == 1 && !attack.IsActive && pose.normalizedTime >= 1f;
                repeatedSlash |= striker.State == EnemyState.Combat && pose.IsName("Combat") && starts == 2 &&
                    attack.Phase == ActionPhase.Windup && pose.normalizedTime < 0.05f;
            }
            Check(playedChase, "Striker detects and runs toward the scene player on the saved NavMesh");
            Check(waitedInCombat && repeatedSlash, "Striker finishes Slash and restarts it for a second attack in Combat");
            float poseTolerance = (1f / slash.frameRate + Time.deltaTime) / slash.length;
            Check(executionTimes.Count == 2 && executionTimes.All(time => Math.Abs(time - attack.WindupTime) <= Time.deltaTime + 0.0001f) &&
                executionPoses.All(pose => Mathf.Abs(pose - attack.WindupTime / slash.length) <= poseTolerance) &&
                executionReach.All(reach => reach > 1.35f) && player.Mortal.HP == playerHp - 30,
                "both Slash strikes hit the actual player for 15 at the configured strike pose");
            player.Faction = Faction.Enemy;
            yield return null; yield return null;
            player.Faction = Faction.Player;
            Check(striker.State == EnemyState.Idle && animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !attack.IsActive,
                "losing the target clears the attack and restores Striker Idle animation");
            striker.enabled = false;
            yield return null;

            Transform head = striker.GetComponentsInChildren<Hitbox>().Single(hitbox => hitbox.IsCritical).transform;
            Check(head.parent == animator.GetBoneTransform(HumanBodyBones.Head) &&
                new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm }
                    .All(bone => animator.GetBoneTransform(bone).GetComponentsInChildren<Hitbox>().Any(hitbox =>
                        hitbox.transform.parent == animator.GetBoneTransform(bone) && !hitbox.IsCritical)),
                "Striker head and arm hitboxes follow the animated bones");
            var shooter = new GameObject("Striker Rifle Probe");
            fixtures.Add(shooter);
            HitscanAttack rifle = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(shooter);
            rifle.Owner.Faction = Faction.Player;
            // This death sequence requires exactly one body shot and two double-damage headshots.
            var lethalProbe = Instantiate(AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/SoldierRifleAttack.asset"));
            dataCopies.Add(lethalProbe);
            Set(lethalProbe, "damage", 20f);
            Set(rifle, "data", lethalProbe);
            Set(rifle, "origin", shooter.transform);
            PlayerAttackActionBase shot = PlayerActionValidationUtility.For(rifle);
            shooter.transform.position = striker.transform.position + striker.transform.forward * 4f + Vector3.up * 1.5f;
            Physics.SyncTransforms();
            Mortal health = striker.GetComponent<Mortal>();
            Check(shot.TryStart(shooter.transform, striker.transform.position + Vector3.up * 1.5f), "rifle chest shot requested");
            yield return null; yield return null;
            Check(health.HP == 80, "Striker chest takes normal rifle damage");
            Check(shot.TryStart(shooter.transform, head.position), "rifle head shot requested from player height");
            yield return null; yield return null;
            Check(health.HP == 40, "Striker head takes double rifle damage before the body collider");
            Material bodyMaterial = skin.sharedMaterial;
            double diedAt = -1d;
            health.OnDead += _ => diedAt = Time.timeAsDouble;
            Check(shot.TryStart(shooter.transform, head.position), "lethal rifle head shot requested through the actual attack action");
            for (int frame = 0; frame < 5 && !health.isDead; frame++) yield return null;
            Check(health.isDead && diedAt >= 0d && striker.State == EnemyState.Dead && striker.gameObject.activeSelf && !striker.CanAct &&
                !striker.Motor.Agent.enabled && striker.GetComponentsInChildren<Collider>(true).All(collider => !collider.enabled),
                "lethal rifle damage immediately disables combat and navigation");
            for (int frame = 0; frame < 5 && !animator.GetCurrentAnimatorStateInfo(0).IsName("Dead"); frame++) yield return null;
            Check(animator.GetCurrentAnimatorClipInfo(0).Any(info => info.clip == death) && skin.sharedMaterial == bodyMaterial &&
                blade.sharedMaterial == saberMaterial,
                "a lethal LateUpdate rifle hit enters the common death motion before starting any fade");
            Time.timeScale = 0f;
            yield return null;
            float paused = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - paused) < .001f && skin.sharedMaterial == bodyMaterial,
                "pause freezes the death motion before the fade");
            Time.timeScale = 1f;
            for (int frame = 0; frame < 180 && skin.sharedMaterial == bodyMaterial; frame++) yield return null;
            Check(striker.gameObject.activeSelf && animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1f &&
                skin.sharedMaterial != bodyMaterial && blade.sharedMaterial != saberMaterial,
                "death motion finishes before body and saber begin fading with instance materials");
            double deathDuration = Time.timeAsDouble - diedAt;
            Check(deathDuration >= death.length - Time.deltaTime && deathDuration <= death.length + 4d * Time.deltaTime,
                "death motion plays for its full authored duration in game time before fading");
            Debug.Log($"STRIKER DEATH: fade begins after {deathDuration:F4}s; clip duration={death.length:F4}s, normalized time={animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F4}");
            for (int frame = 0; frame < 20; frame++) yield return null;
            Material bodyFade = skin.sharedMaterial;
            float opacity = 1f + bodyFade.GetFloat("_Tweak_transparency");
            Check(opacity > 0f && opacity < 1f && Mathf.Abs(blade.sharedMaterial.GetColor("_BaseColor").a - opacity) < .001f &&
                bodyMaterial.GetColor("_BaseColor").a == 1f && saberMaterial.GetColor("_BaseColor").a == 1f &&
                bodyMaterial.GetFloat("_Tweak_transparency") == 0f && bodyFade.IsKeywordEnabled("_IS_CLIPPING_TRANSMODE") &&
                bodyFade.GetFloat("_ZWriteMode") == 0f && !bodyFade.GetShaderPassEnabled("SRPDefaultUnlit") &&
                bodyFade.renderQueue == (int)UnityEngine.Rendering.RenderQueue.Transparent &&
                blade.sharedMaterial.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"),
                "body and glowing blade fade gradually without changing shared materials");
            Time.timeScale = 0f;
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(Mathf.Abs(1f + bodyFade.GetFloat("_Tweak_transparency") - opacity) < .001f, "pause freezes death fade");
            Time.timeScale = 1f;
            for (int frame = 0; frame < 90 && striker.gameObject.activeSelf; frame++) yield return null;
            Check(striker != null && !striker.gameObject.activeSelf && !animator.isActiveAndEnabled &&
                !attack.IsAvailable && !striker.Motor.isActiveAndEnabled && health.TakeDamage(100, shooter) == 0,
                "finished death retains a fully inactive enemy with no further combat callbacks");
        }

        private IEnumerator ValidateStrikerStun(EnemyAI striker, Animator animator, AnimationClip stun)
        {
            CrowdControl cc = striker.GetComponent<CrowdControl>();
            Vector3 start = striker.transform.position;
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform[] feet = { animator.GetBoneTransform(HumanBodyBones.LeftFoot), animator.GetBoneTransform(HumanBodyBones.RightFoot) };
            Transform[] hands = { animator.GetBoneTransform(HumanBodyBones.LeftHand), animator.GetBoneTransform(HumanBodyBones.RightHand) };
            Transform[] elbows = { animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), animator.GetBoneTransform(HumanBodyBones.RightLowerArm) };
            cc.ApplyStun(stun.length + .25f);
            yield return null;
            Check(striker.State == EnemyState.Stun && !striker.CanAct && animator.GetCurrentAnimatorStateInfo(0).IsName("Stun") &&
                animator.GetCurrentAnimatorClipInfo(0).Any(info => info.clip == stun),
                "applying Stun to a spawned Striker plays the reusable stun clip and blocks actions");
            Time.timeScale = 0f;
            yield return null;
            float pausedProgress = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            Quaternion pausedHead = head.rotation;
            for (int frame = 0; frame < 5; frame++) yield return null;
            Check(striker.State == EnemyState.Stun && Quaternion.Angle(pausedHead, head.rotation) < .1f &&
                Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - pausedProgress) < .001f,
                "pausing preserves Striker stun pose and animation time");
            Time.timeScale = 1f;
            Vector3[] planted = feet.Select(foot => foot.position).ToArray();
            Quaternion firstHead = head.rotation;
            bool stopped = true, armsHang = true, looped = false;
            float maxHeadAngle = 0f, maxFootDrift = 0f;
            for (int frame = 0; frame < 150 && striker.State == EnemyState.Stun; frame++)
            {
                stopped &= striker.Motor.Agent.isStopped && Vector3.Distance(start, striker.transform.position) < .025f && !striker.CanAct;
                armsHang &= hands.Select((hand, index) => elbows[index].position.y - hand.position.y > .15f).All(hangs => hangs);
                maxHeadAngle = Mathf.Max(maxHeadAngle, Quaternion.Angle(firstHead, head.rotation));
                maxFootDrift = Mathf.Max(maxFootDrift, feet.Select((foot, index) => Vector3.Distance(foot.position, planted[index])).Max());
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                looped |= state.IsName("Stun") && state.normalizedTime > 1.05f;
                yield return null;
            }
            Check(stopped && armsHang && maxHeadAngle > 25f && maxFootDrift < .035f && looped,
                "Striker sways its head with arms hanging and feet planted across repeated stun playback");
            Debug.Log($"STRIKER STUN: head rotation excursion={maxHeadAngle:F2} degrees, foot drift={maxFootDrift:F4} meters");
            yield return null;
            Check(!cc.IsStunned && striker.State == EnemyState.Idle && striker.CanAct && animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"),
                "Striker returns to Idle and can act when stun expires");
        }

        private IEnumerator ValidateProjectileAttackSpeed(Combatant player, ProjectilePool pool)
        {
            const float attackSpeed = 1.5f;
            var group = new GameObject("Projectile Attack Speed Fixture");
            fixtures.Add(group);
            group.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TempEnemySetup.ProjectilePrefabPath);
            Vector3 position = Vector3.ProjectOnPlane(player.transform.position, Vector3.up) + Vector3.left * 7f;
            GameObject shooter = Instantiate(prefab, position, Quaternion.LookRotation(Vector3.right), group.transform);
            UnitDataContainer container = shooter.GetComponent<UnitDataContainer>();
            EnemyUnitData data = Instantiate(container.UnitData);
            dataCopies.Add(data);
            Set(container, "unitData", data);
            group.SetActive(true);
            Set(data, "attackSpeed", attackSpeed);
            shooter.GetComponent<EnemySensor>().SetPlayer(player);
            EnemyProjectileAttack action = shooter.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>();
            ProjectileAttack launcher = (ProjectileAttack)action.Attack;
            launcher.Pool = pool;
            Transform visual = shooter.transform.Find("Capsule Visual");
            Physics.SyncTransforms();

            double startedAt = -1d;
            double executedAt = -1d;
            double completedAt = -1d;
            float cooldownAtRelease = 0f;
            action.OnStarted += () => startedAt = Time.timeAsDouble;
            action.OnExecuted += () =>
            {
                executedAt = Time.timeAsDouble;
                cooldownAtRelease = action.CooldownRemaining;
            };
            action.OnCompleted += () => completedAt = Time.timeAsDouble;

            int playerHp = player.Mortal.HP;
            bool sampledRelease = false;
            bool releasePose = false;
            for (int frame = 0; frame < 120 && completedAt < 0d; frame++)
            {
                yield return null;
                if (executedAt < 0d || sampledRelease) continue;
                sampledRelease = true;
                releasePose = action.Phase == ActionPhase.Recovery && visual.localPosition.z < -0.1f &&
                    Mathf.Approximately(visual.localPosition.y, 1f);
            }
            float tolerance = Time.deltaTime + 0.0001f;
            Check(completedAt >= 0d && Math.Abs(executedAt - startedAt - action.WindupTime / attackSpeed) <= tolerance &&
                Math.Abs(completedAt - executedAt - action.RecoveryTime / attackSpeed) <= tolerance &&
                Mathf.Abs(cooldownAtRelease - action.Cooldown / attackSpeed) <= tolerance,
                "projectile attack scales windup, recovery and cooldown at 1.5x");
            Check(releasePose && Vector3.Distance(visual.localPosition, Vector3.up) < 0.001f,
                "projectile animation reaches release and returns to rest at the scaled timings");
            ProjectileBase bullet = launcher.LastProjectile;
            Check(bullet != null, "scaled projectile attack launches a projectile");
            for (int frame = 0; frame < 90 && bullet.IsActive; frame++) yield return null;
            Check(!bullet.IsActive && player.Mortal.HP == playerHp - 10, "scaled projectile attack deals one hit");
            group.SetActive(false);
        }

        private IEnumerator ValidateStrikerAttackSpeed(Combatant player)
        {
            const float attackSpeed = 1.5f;
            var group = new GameObject("Striker Attack Speed Fixture");
            fixtures.Add(group);
            group.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.StrikerPrefabPath);
            Vector3 position = Vector3.ProjectOnPlane(player.transform.position, Vector3.up) + Vector3.left * 1.7f;
            GameObject striker = Instantiate(prefab, position, Quaternion.LookRotation(Vector3.right), group.transform);
            UnitDataContainer container = striker.GetComponent<UnitDataContainer>();
            EnemyUnitData data = Instantiate(container.UnitData);
            dataCopies.Add(data);
            Set(container, "unitData", data);
            group.SetActive(true);
            Set(data, "attackSpeed", attackSpeed);
            Physics.SyncTransforms();

            EnemyActionBase attack = striker.GetComponent<EnemyCombat>().Actions.Single();
            Animator animator = striker.GetComponentInChildren<Animator>();
            AnimationClip slash = animator.runtimeAnimatorController.animationClips.Single(clip => clip.name == "striker_slash");
            double startedAt = -1d;
            double executedAt = -1d;
            double completedAt = -1d;
            float strikePose = 0f;
            float playbackRate = 0f;
            attack.OnStarted += () => startedAt = Time.timeAsDouble;
            attack.OnExecuted += () =>
            {
                executedAt = Time.timeAsDouble;
                AnimatorStateInfo pose = animator.GetCurrentAnimatorStateInfo(0);
                strikePose = pose.normalizedTime;
                playbackRate = pose.speed * pose.speedMultiplier;
            };
            attack.OnCompleted += () => completedAt = Time.timeAsDouble;

            int playerHp = player.Mortal.HP;
            for (int frame = 0; frame < 180 && completedAt < 0d; frame++) yield return null;
            float tolerance = Time.deltaTime + 0.0001f;
            float poseTolerance = (1f / slash.frameRate + Time.deltaTime) / slash.length;
            Check(completedAt >= 0d && Mathf.Approximately(playbackRate, attackSpeed) && Mathf.Approximately(animator.speed, 1f) &&
                Math.Abs(executedAt - startedAt - attack.WindupTime / attackSpeed) <= tolerance &&
                Math.Abs(completedAt - executedAt - attack.RecoveryTime / attackSpeed) <= tolerance &&
                Mathf.Abs(strikePose - attack.WindupTime / slash.length) <= poseTolerance && player.Mortal.HP == playerHp - 15,
                "Striker scales Slash playback, windup and recovery together at 1.5x while dealing one hit");
            group.SetActive(false);
        }

        private IEnumerator ValidateStats(GameObject prefab)
        {
            EnemyUnitData saved = prefab.GetComponent<UnitDataContainer>().UnitData;
            Check(saved.MaxHealth == 100 && Mathf.Approximately(saved.MoveSpeed, 3.5f) &&
                saved.AttackMultiplier == 1f && saved.Attacks[0].Data.Damage == 15f && saved.AttackSpeed == 1f,
                "saved unit stats preserve demo balance");
            EnemyUnitData data = Instantiate(saved);
            dataCopies.Add(data);
            Set(data, "maxHealth", -10); Set(data, "moveSpeed", -1f);
            Set(data, "attackMultiplier", float.NaN); Set(data, "attackSpeed", float.PositiveInfinity);
            Check(data.MaxHealth == 1 && data.MoveSpeed == 0f && data.AttackMultiplier == 0f && data.AttackSpeed == 0.01f,
                "stat data clamps negative and nonfinite values");
            Set(data, "moveSpeed", float.NaN); Set(data, "attackMultiplier", float.PositiveInfinity); Set(data, "attackSpeed", 0f);
            Check(data.MoveSpeed == 0f && data.AttackMultiplier == 0f && data.AttackSpeed == 0.01f,
                "stat data rejects nonfinite speed and zero attack speed");
            Set(data, "maxHealth", 240); Set(data, "moveSpeed", 2f);
            Set(data, "attackMultiplier", 2f); Set(data, "attackSpeed", 2f);

            var group = new GameObject("Stat Initialization Fixtures"); fixtures.Add(group); group.SetActive(false);
            GameObject first = Instantiate(prefab, new Vector3(106f, 0f, 94f), Quaternion.identity, group.transform);
            GameObject second = Instantiate(prefab, new Vector3(110f, 0f, 94f), Quaternion.identity, group.transform);
            foreach (GameObject unit in new[] { first, second })
            {
                Set(unit.GetComponent<UnitDataContainer>(), "unitData", data);
                unit.GetComponent<EnemySensor>().enabled = false;
                // Conflicting component values prove the asset is authoritative on activation.
                Set(unit.GetComponent<Mortal>(), "hp", 17);
                unit.GetComponent<NavMeshAgent>().speed = 9f;
            }
            group.SetActive(true);
            Mortal health = first.GetComponent<Mortal>();
            EnemyAI brain = first.GetComponent<EnemyAI>();
            EnemyAttackAction action = first.GetComponent<Combatant>().ActionContainer.GetAction<EnemyAttackAction>();
            NavMeshAgent agent = first.GetComponent<NavMeshAgent>();
            Check(brain.IsInitialized && brain.enabled && first.GetComponent<UnitDataContainer>().UnitData == data && health.HP == 240,
                "custom health data overrides Mortal before AI activation");
            Check(agent.speed == 2f && action.SpeedMultiplier == 2f && action.AttackMultiplier == 2f,
                "custom data configures movement and attack multipliers before first request");
            health.TakeDamage(30, null);
            Check(health.HP == 210 && second.GetComponent<Mortal>().HP == 240 && data.MaxHealth == 240,
                "shared data keeps current HP independent per enemy");
            group.SetActive(false); group.SetActive(true);
            brain.enabled = false; brain.enabled = true;
            Check(health.HP == 210 && brain.IsInitialized && second.GetComponent<Mortal>().HP == 240,
                "object and AI reactivation do not refill health");
            Set(data, "maxHealth", 480); Set(data, "moveSpeed", 1.5f);
            Set(data, "viewDistance", 17f); Set(data, "viewAngle", 90f);
            Set(data, "attackMultiplier", 3f); Set(data, "attackSpeed", 3f);
            Set(data.Attacks[0], "windupTime", 0.6f); Set(data.Attacks[0], "recoveryTime", 0.9f);
            Set(data.Attacks[0], "cooldown", 1.5f);
            Check(health.HP == 210 && second.GetComponent<Mortal>().HP == 240 &&
                action.AttackMultiplier == 3f && action.SpeedMultiplier == 3f &&
                action.WindupTime == 0.6f && action.RecoveryTime == 0.9f && action.Cooldown == 1.5f &&
                brain.Sensor.ViewDistance == 17f && brain.Sensor.ViewAngle == 90f,
                "live units read updated attack, timing and sight data without resetting current HP");
            yield return null;
            Check(agent.speed == 2f && agent.acceleration == 16f && agent.angularSpeed == 540f &&
                agent.stoppingDistance == 1.6f && second.GetComponent<NavMeshAgent>().speed == 2f,
                "existing navigation agents keep their initialized speed and shared prefab settings");
            var laterGroup = new GameObject("Later Stat Fixture"); fixtures.Add(laterGroup); laterGroup.SetActive(false);
            GameObject later = Instantiate(prefab, new Vector3(110f, 0f, 98f), Quaternion.identity, laterGroup.transform);
            Set(later.GetComponent<UnitDataContainer>(), "unitData", data);
            later.GetComponent<EnemySensor>().enabled = false;
            laterGroup.SetActive(true);
            EnemyAttackAction laterAction = later.GetComponent<Combatant>().ActionContainer.GetAction<EnemyAttackAction>();
            NavMeshAgent laterAgent = later.GetComponent<NavMeshAgent>();
            Check(later.GetComponent<Mortal>().HP == 480 && laterAgent.speed == 1.5f && laterAgent.acceleration == 16f &&
                laterAgent.angularSpeed == 540f && laterAgent.stoppingDistance == 1.6f &&
                laterAction.AttackMultiplier == 3f && laterAction.SpeedMultiplier == 3f, "later spawns use the changed data");
            EnemyAI laterBrain = later.GetComponent<EnemyAI>();
            Check(laterBrain.State == EnemyState.Land, "new instance lands after the shared data changes");
            later.GetComponent<CrowdControl>().ApplyStun(0.05f);
            Check(laterBrain.State == EnemyState.Stun && !laterBrain.CanAct, "stun can interrupt a landing immediately");
            yield return new WaitForSeconds(0.1f);
            Check(laterBrain.State == EnemyState.Idle && laterBrain.CanAct, "interrupted landing does not replay after stun");

            yield return null;
            Vector3 start = first.transform.position;
            brain.Motor.Chase(start + Vector3.forward * 5f);
            float maximumVelocity = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                yield return null;
                maximumVelocity = Mathf.Max(maximumVelocity, agent.velocity.magnitude);
            }
            Check(Vector3.Distance(start, first.transform.position) > 0.5f && maximumVelocity > 1f && maximumVelocity <= 2.05f,
                "NavMesh actually moves within the data speed limit");
            brain.Motor.Stop();
            first.transform.rotation = Quaternion.identity;
            Combatant target = Target(first.transform.position + new Vector3(0f, 1f, 1.5f));
            Physics.SyncTransforms();
            int before = target.Mortal.HP;
            double acceptedAt = Time.timeAsDouble;
            Check(action.TryStartFor(target), "custom stat attack starts");
            while (Time.timeAsDouble - acceptedAt < 0.15d) yield return null;
            Check(target.Mortal.HP == before && action.Phase == ActionPhase.Windup, "scaled windup still delays damage");
            for (int frame = 0; frame < 60 && target.Mortal.HP == before; frame++) yield return null;
            double elapsed = Time.timeAsDouble - acceptedAt;
            const int scaledHit = 15 * 3;
            Check(target.Mortal.HP == before - scaledHit, "updated multiplier scales the attack asset's damage once");
            Check(elapsed >= 0.19d && elapsed < 0.3d, "updated windup and attack speed yield 0.2 seconds");
            Check(action.Phase == ActionPhase.Recovery && action.RecoveryRemaining > 0.23f && action.RecoveryRemaining <= 0.301f,
                "updated recovery and attack speed yield 0.3 seconds");
            Check(action.CooldownRemaining > 0.42f && action.CooldownRemaining <= 0.501f,
                "updated cooldown and attack speed yield 0.5 seconds");
            yield return new WaitForSeconds(0.65f);
            Check(target.Mortal.HP == before - scaledHit && action.Phase == ActionPhase.Ready,
                "scaled recovery completes without duplicate damage");
            CrowdControl crowdControl = first.GetComponent<CrowdControl>();
            double slowedAt = Time.timeAsDouble;
            Check(action.TryStartFor(target), "another attack starts before timed slow");
            crowdControl.ApplySlow(1f, 0.5f, 0.1f);
            for (int frame = 0; frame < 60 && target.Mortal.HP == before - scaledHit; frame++) yield return null;
            double slowedElapsed = Time.timeAsDouble - slowedAt;
            Check(target.Mortal.HP == before - 2 * scaledHit && slowedElapsed >= 0.23d && slowedElapsed < 0.31d &&
                Mathf.Approximately(action.TimingSpeedMultiplier, 3f), "timed slow expires during windup and preserves accumulated attack work");
            float remainingRecovery = action.RecoveryRemaining, remainingCooldown = action.CooldownRemaining;
            CrowdControl.Effect recoverySlow = crowdControl.ApplySlow(1f, 0.5f);
            Check(Mathf.Approximately(action.RecoveryRemaining, remainingRecovery * 2f) &&
                Mathf.Approximately(action.CooldownRemaining, remainingCooldown * 2f), "slow scales remaining recovery and earned cooldown");
            crowdControl.Remove(recoverySlow);
            Check(Mathf.Approximately(action.RecoveryRemaining, remainingRecovery) &&
                Mathf.Approximately(action.CooldownRemaining, remainingCooldown), "removing slow restores remaining recovery and cooldown");
            crowdControl.ApplyStun(0.3f);
            Check(brain.State == EnemyState.Stun && action.Phase == ActionPhase.Ready && action.CooldownRemaining > 0f,
                "stun interrupts recovery without resetting earned cooldown");
            int deaths = 0; health.OnDead += source => deaths++;
            health.TakeDamage(999, null);
            Check(health.HP == 0 && health.isDead && deaths == 1 && brain.State == EnemyState.Dead && !crowdControl.IsStunned,
                "data initialized health retains death state and event behavior");
            for (int frame = 0; frame < 90 && first.activeSelf; frame++) yield return null;
            Check(first != null && !first.activeSelf && second.GetComponent<Mortal>().HP == 240, "one shared-data enemy dies without changing another");
            Check(saved.MaxHealth == 100 && saved.MoveSpeed == 3.5f && saved.AttackMultiplier == 1f && saved.AttackSpeed == 1f,
                "stat tests never mutate the stats in the saved unit asset");
        }

        private GameObject Box(string name, Vector3 position, Vector3 scale)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = name; item.transform.SetParent(arena.transform, false);
            item.transform.localPosition = position; item.transform.localScale = scale; return item;
        }
        private Combatant Target(Vector3 position)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Capsule); fixtures.Add(item);
            item.name = "Validation Player"; item.transform.position = position; item.layer = 2;
            Combatant combatant = item.AddComponent<Combatant>(); combatant.Faction = Faction.Player;
            Set(combatant.Mortal, "hp", 1000); return combatant;
        }
        private static void Set(object target, string name, object value) => PlayerActionValidationUtility.Set(target, name, value);
        private void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            checks.Add(label);
        }
        private void Update()
        {
            if (EditorApplication.timeSinceStartup - started > 120d)
            { Debug.LogError("Enemy validation timed out."); Cleanup(); EnemyValidation.Finish(1); }
        }
        private void Cleanup()
        {
            foreach (GameObject item in fixtures) if (item != null) Destroy(item);
            if (arena != null)
            {
                NavMeshSurface surface = arena.GetComponent<NavMeshSurface>();
                if (surface != null) { surface.RemoveData(); if (surface.navMeshData != null) Destroy(surface.navMeshData); }
                Destroy(arena);
            }
            foreach (ScriptableObject data in dataCopies) if (data != null) Destroy(data);
        }
    }
}
