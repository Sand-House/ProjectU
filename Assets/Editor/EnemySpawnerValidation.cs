using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class EnemySpawnerValidation
    {
        private const string Running = "ProjectU.EnemySpawnerValidation";
        static EnemySpawnerValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Enemy Spawner Validation").AddComponent<EnemySpawnerValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Enemy Spawners")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        internal static void Finish(int result)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }
    }

    public sealed class EnemySpawnerValidationDriver : MonoBehaviour
    {
        private readonly List<GameObject> fixtures = new List<GameObject>();
        private int checks;

        private IEnumerator Start()
        {
            IEnumerator test = Validate();
            while (true)
            {
                bool more;
                object value = null;
                try { more = test.MoveNext(); if (more) value = test.Current; }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    Cleanup(); EnemySpawnerValidation.Finish(1); yield break;
                }
                if (!more) break;
                yield return value;
            }
            Debug.Log("ENEMY SPAWNER VALIDATION PASSED: " + checks + " checks.");
            Cleanup(); EnemySpawnerValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            EnemySpawnManager savedManager = FindFirstObjectByType<EnemySpawnManager>();
            EnemySpawner center = savedManager.ArenaCenterSpawner;
            EnemySpawner[] spawners = savedManager.Spawners.ToArray();
            Check(spawners.Length == 4 && center != null && !spawners.Contains(center) &&
                FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None).Length == 5,
                "four saved random spawners and a separate arena center spawner");
            Check(spawners.All(s => Mathf.Abs(s.transform.position.x) == 16f && Mathf.Abs(s.transform.position.z) == 16f && s.transform.position.y == 0f) &&
                spawners.Select(s => s.transform.position).Distinct().Count() == 4, "square placement at plus/minus 16");
            Check(GameObject.Find("Arena Floor (50 x 50)").transform.localScale == new Vector3(5f, 1f, 5f), "50 metre floor");
            Check(GameObject.Find("North Wall").transform.position.z == 25f && GameObject.Find("South Wall").transform.position.z == -25f &&
                GameObject.Find("East Wall").transform.position.x == 25f && GameObject.Find("West Wall").transform.position.x == -25f, "expanded boundary walls");
            foreach (Vector3 point in new[] { new Vector3(23f, 0f, 0f), new Vector3(-23f, 0f, 0f), new Vector3(0f, 0f, 23f), new Vector3(0f, 0f, -23f) })
                Check(NavMesh.SamplePosition(point, out NavMeshHit hit, 0.2f, NavMesh.AllAreas), "new outer floor has baked NavMesh " + point);
            Check(GameObject.Find("Temp Enemies") == null && FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length == 0, "no saved demo enemies");
            for (int frame = 0; frame < 10; frame++) yield return null;
            Check(FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length == 0, "no automatic spawning after startup");
            Time.timeScale = 0f; // Explicit requests may prepare a stage while gameplay is paused.
            EnemyAI prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TempEnemySetup.PrefabPath).GetComponent<EnemyAI>();
            EnemyAI strikerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.StrikerPrefabPath).GetComponent<EnemyAI>();
            EnemyAI gunnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.GunnerPrefabPath).GetComponent<EnemyAI>();
            EnemyAI strikerUpgrade = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.StrikerUpgradePrefabPath).GetComponent<EnemyAI>();
            EnemyAI gunnerUpgrade = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.GunnerUpgradePrefabPath).GetComponent<EnemyAI>();
            Check(new SerializedObject(strikerPrefab.GetComponent<EnemyCombat>()).FindProperty("actions") == null,
                "enemy combat action order is runtime data only");
            foreach (EnemyAI enemyPrefab in new[] { strikerPrefab, gunnerPrefab, strikerUpgrade, gunnerUpgrade })
            {
                var inspector = new SerializedObject(enemyPrefab.GetComponent<EnemyActionContainer>());
                Check(inspector.FindProperty("actions")?.arraySize == 2 && inspector.FindProperty("actionBindings") == null,
                    enemyPrefab.name + " exposes two enemy actions and no player bindings");
            }
            GameObject unconfigured = new GameObject("Enemy Combat Without Unit Data");
            fixtures.Add(unconfigured);
            unconfigured.SetActive(false);
            EnemyCombat unconfiguredCombat = unconfigured.AddComponent<EnemyCombat>();
            PlayerActionValidationUtility.AddAction<EnemyMeleeAttack>(unconfigured, new MeleeAttack());
            PlayerActionValidationUtility.AddAction<EnemyProjectileAttack>(unconfigured, new ProjectileAttack());
            Check(unconfigured.GetComponent<UnitDataContainer>() != null, "enemy combat requires a unit data container");
            unconfigured.SetActive(true);
            Check(!unconfiguredCombat.enabled && unconfiguredCombat.Actions.Count == 0, "missing unit data prevents combat initialization");
            unconfigured.SetActive(false);
            var slayer = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.SlayerPrefabPath).GetComponent<EnemyAI>();
            var vanguard = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.VanguardPrefabPath).GetComponent<EnemyAI>();
            Check(savedManager != null && savedManager.Entries.Count == 6 && savedManager.Spawners.Count == 4 &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.Slayer && entry.Prefab == slayer) &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.Vanguard && entry.Prefab == vanguard) &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.Striker && entry.Prefab == strikerPrefab) &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.Gunner && entry.Prefab == gunnerPrefab) &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.StrikerUpgrade && entry.Prefab == strikerUpgrade) &&
                savedManager.Entries.Any(entry => entry.Type == EnemyType.GunnerUpgrade && entry.Prefab == gunnerUpgrade),
                "one saved manager registers both standard and upgraded enemy prefabs and four spawners");
            CheckUpgradePrefab(strikerPrefab, strikerUpgrade, "Striker");
            CheckUpgradePrefab(gunnerPrefab, gunnerUpgrade, "Gunner");
            Combatant player = GameObject.FindGameObjectWithTag("Player").GetComponent<Combatant>();
            Check(!player.GetComponentsInChildren<Hitbox>(true).Any(hitbox => hitbox.IsCritical) &&
                Hitbox.TryResolve(player.GetComponent<Collider>(), out Combatant playerTarget, out bool playerCritical) &&
                playerTarget == player && !playerCritical, "saved player body resolves to a normal hit and has no weak point");
            WaveData mixedWave = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.StagePath).Waves[0];
            EnemySpawnManager mixedManager = NewManager(spawners, strikerPrefab, gunnerPrefab, EnemyType.Striker, EnemyType.Gunner);
            Check(!mixedManager.TrySpawnWave(mixedWave, out _) && EnemyCount() == 0 &&
                mixedManager.LastError.Contains("projectile pool"), "missing pool rejects the whole wave");
            var emptyPool = mixedManager.gameObject.AddComponent<ProjectilePool>();
            var configuration = new SerializedObject(mixedManager);
            configuration.FindProperty("projectilePool").objectReferenceValue = emptyPool;
            configuration.ApplyModifiedPropertiesWithoutUndo();
            Check(mixedManager.TrySpawnWave(mixedWave, out EnemyAI[] mixedEnemies) && mixedEnemies.Length == 4 && emptyPool.TotalCount > 0 &&
                mixedEnemies.Count(enemy => ((ProjectileAttack)enemy.GetComponent<EnemyActionContainer>().GetAction<EnemyProjectileAttack>().Attack).Pool == emptyPool) == 2,
                "mixed wave registers the projectile in an empty pool and binds both shooters");
            Check(mixedEnemies.All(UsesUnitActions), "spawned combat actions are derived from the unit data attack assets in order");
            foreach (EnemyAI enemy in mixedEnemies)
            {
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            CheckMultipleAttacks(spawners, gunnerPrefab, emptyPool);
            CheckComboAttacks(spawners);

            foreach (EnemySpawner spawner in spawners)
            {
                Check(NewManager(new[] { spawner }, prefab).TrySpawn(EnemyType.TempEnemy, 5, out EnemyAI[] spawned) && spawned.Length == 5, "five units from " + spawner.name);
                Track(spawned);
                Check(spawned.All(e => e.Motor.IsGrounded && e.GetComponent<Mortal>().HP == 100 && e.IsInitialized), "spawned HP and navigation initialized");
                Check(spawned.All(e => new SerializedObject(e.Sensor).FindProperty("player").objectReferenceValue == GameObject.FindGameObjectWithTag("Player").GetComponent<Combatant>()), "player reference passed to sensors");
            }
            Check(NoOverlaps(), "four batches have no collider penetration");
            EnemySpawnManager first = NewManager(new[] { spawners[0] }, prefab);
            Check(first.TrySpawn(EnemyType.TempEnemy, 4, out EnemyAI[] repeated), "second batch in same frame"); Track(repeated);
            Check(NoOverlaps(), "repeat batch avoids existing units");
            EnemySpawnManager shared = NewSpawner(first.transform.position, prefab);
            Check(shared.TrySpawn(EnemyType.TempEnemy, 3, out EnemyAI[] sharedUnits), "another spawner can share the area"); Track(sharedUnits);
            Check(NoOverlaps(), "overlapping spawner areas avoid each other in same frame");

            int before = EnemyCount();
            Check(!first.TrySpawn(EnemyType.TempProjectileEnemy, 1, out EnemyAI[] missing) && missing.Length == 0 && EnemyCount() == before &&
                first.LastError.Contains("No prefab is registered"), "unregistered type is atomic failure");
            Check(!first.TrySpawn((EnemyType)999, 1, out _), "undefined enum rejected");
            Check(!first.TrySpawn(EnemyType.TempEnemy, 0, out _) && !first.TrySpawn(EnemyType.TempEnemy, -1, out _), "invalid counts rejected");
            Check(!first.TrySpawn(EnemyType.TempEnemy, int.MaxValue, out _), "oversized batch rejected without overflow");
            Check(!first.TrySpawn(null, out _) && !first.TrySpawn(new Dictionary<EnemyType, int>(), out _), "null and empty batches rejected");
            Check(!first.TrySpawn(new Dictionary<EnemyType, int> { { EnemyType.TempEnemy, 1 }, { EnemyType.TempProjectileEnemy, 1 } }, out _) && EnemyCount() == before,
                "mixed valid and invalid requests create nothing");
            first.enabled = false;
            Check(!first.TrySpawn(EnemyType.TempEnemy, 1, out _), "disabled component rejects spawning");
            first.enabled = true;
            first.gameObject.SetActive(false);
            Check(!first.TrySpawn(EnemyType.TempEnemy, 1, out _), "inactive object rejects spawning");
            first.gameObject.SetActive(true);
            Check(EnemyCount() == before, "reactivation does not spawn anything");

            EnemySpawnManager absentNav = NewSpawner(new Vector3(1000f, 0f, 1000f), prefab);
            Check(!absentNav.TrySpawn(EnemyType.TempEnemy, 1, out _) && EnemyCount() == before, "missing NavMesh fails without objects");
            EnemySpawnManager blocked = NewSpawner(new Vector3(10f, 0f, 0f), prefab);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube); fixtures.Add(wall);
            wall.transform.position = blocked.transform.position + Vector3.up * 1.5f;
            wall.transform.localScale = new Vector3(10f, 3f, 10f);
            Check(!blocked.TrySpawn(EnemyType.TempEnemy, 1, out _) && EnemyCount() == before, "fully blocked area fails atomically");
            wall.SetActive(false);
            Check(blocked.TrySpawn(EnemyType.TempEnemy, 2, out EnemyAI[] afterClear), "space can be reused after obstruction clears"); Track(afterClear);

            EnemySpawnManager tiny = NewSpawner(new Vector3(-8f, 0f, 0f), prefab);
            SetFloat(tiny, "halfExtent", 0.6f);
            before = EnemyCount();
            Check(!tiny.TrySpawn(EnemyType.TempEnemy, 2, out EnemyAI[] noRoom) && noRoom.Length == 0 && EnemyCount() == before, "insufficient room rolls back whole plan");
            Check(tiny.TrySpawn(EnemyType.TempEnemy, 1, out EnemyAI[] one), "one unit fits tiny area"); Track(one);
            Check(!tiny.TrySpawn(EnemyType.TempEnemy, 1, out _), "existing unit blocks tiny area");

            EnemySpawnManager playerArea = NewSpawner(Vector3.ProjectOnPlane(player.transform.position, Vector3.up), prefab);
            SetFloat(playerArea, "halfExtent", 0.6f);
            Check(!playerArea.TrySpawn(EnemyType.TempEnemy, 1, out _), "Ignore Raycast player collider blocks spawn");
            EnemySpawnManager boundary = NewSpawner(new Vector3(24.5f, 0f, 10f), prefab);
            Check(boundary.TrySpawn(EnemyType.TempEnemy, 3, out EnemyAI[] edge), "partial edge area finds interior space"); Track(edge);
            Check(edge.All(e => e.transform.position.x + e.GetComponent<CapsuleCollider>().radius < 24.5f), "edge spawns stay inside wall");

            // Different live templates are test-only; they never modify the saved TempEnemy prefab.
            EnemyAI large = Instantiate(prefab, new Vector3(-12f, 0f, -2f), Quaternion.identity); fixtures.Add(large.gameObject);
            large.name = "Large test template";
            large.GetComponent<CapsuleCollider>().radius = 1f;
            large.GetComponent<NavMeshAgent>().radius = 1f;
            EnemySpawnManager mixed = NewSpawner(new Vector3(0f, 0f, -12f), prefab, large);
            var reversed = new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.TempProjectileEnemy, 2), new EnemySpawnEntry(EnemyType.TempEnemy, 3));
            Check(mixed.TrySpawnWave(new WaveData(0, reversed), out EnemyAI[] mixture) && mixture.Length == 5,
                "two types and quantities in one batch"); Track(mixture);
            Check(mixture.Take(3).All(e => e.GetComponent<CapsuleCollider>().radius == 0.45f) && mixture.Skip(3).All(e => e.GetComponent<CapsuleCollider>().radius == 1f),
                "enum order is stable regardless of entry order and prefab sizes are preserved");
            Check(NoOverlaps(), "different sizes avoid units player and walls");
            before = EnemyCount();
            var conflict = new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.TempEnemy, 1), new EnemySpawnEntry(EnemyType.TempEnemy, 2));
            Check(!mixed.TrySpawnWave(new WaveData(0, conflict), out EnemyAI[] duplicates) && duplicates.Length == 0,
                "duplicate types within one group are rejected");
            Check(EnemyCount() == before && NoOverlaps(), "duplicate type rejection creates nothing");
            var settings = new SerializedObject(mixed);
            settings.FindProperty("entries").GetArrayElementAtIndex(1).FindPropertyRelative("type").intValue = (int)EnemyType.TempEnemy;
            settings.ApplyModifiedPropertiesWithoutUndo();
            before = EnemyCount();
            Check(!mixed.TrySpawn(EnemyType.TempEnemy, 1, out _) && EnemyCount() == before, "ambiguous duplicate registration rejected");

            Cleanup();
            yield return null;
            yield return null;
            StageData savedData = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.StagePath);
            Check(savedData != null && savedData.TryValidate(out _) && savedData.Waves.Count == 3, "saved authoring-only stage data validates");
            Check(savedManager.CanSpawnStage(savedData, out _), "shared catalog resolves all saved stage waves");
            StageData upgradeData = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.UpgradeStagePath);
            Check(upgradeData != null && upgradeData.TryValidate(out _) && savedManager.CanSpawnStage(upgradeData, out _),
                "shared catalog resolves all upgraded stage waves");
            Check(EnemyCount() == 0, "data and manager do not execute a stage automatically");
            var unitData = savedManager.Entries.ToDictionary(entry => entry.Type,
                entry => entry.Prefab.GetComponent<UnitDataContainer>().UnitData);
            foreach (StageData stage in FindFirstObjectByType<GameManager>().Stages)
            {
                Check(savedManager.CanSpawnStage(stage, out string error), $"{stage.name} can spawn all waves. {error}");
                for (int index = 0; index < stage.Waves.Count; index++)
                {
                    WaveData wave = stage.Waves[index];
                    var expected = wave.SpawnGroups.SelectMany(group => group.Enemies.OrderBy(entry => entry.EnemyType))
                        .SelectMany(entry => Enumerable.Repeat(unitData[entry.EnemyType], entry.Count)).ToArray();
                    Check(savedManager.TrySpawnWave(wave, out EnemyAI[] batch) && batch.All(UsesUnitActions) &&
                        batch.Select(enemy => enemy.GetComponent<UnitDataContainer>().UnitData).SequenceEqual(expected),
                        $"{stage.name} wave {index + 1} spawns {expected.Length} units in group and type order. {savedManager.LastError}");
                    foreach (EnemyAI enemy in batch)
                    {
                        enemy.gameObject.SetActive(false);
                        Destroy(enemy.gameObject);
                    }
                }
            }

            var permutations = new HashSet<string>();
            UnityEngine.Random.State previousRandom = UnityEngine.Random.state;
            try
            {
                for (int seed = 0; seed < 8; seed++)
                {
                    UnityEngine.Random.InitState(seed);
                    var wave = new WaveData(0, Enumerable.Range(1, 4).Select(count => Group(count, EnemyType.Striker)).ToArray());
                    int frame = Time.frameCount;
                    Check(savedManager.TrySpawnWave(wave, out EnemyAI[] batch) && batch.Length == 10, "four groups spawn as one wave " + seed);
                    Track(batch);
                    Check(Time.frameCount == frame && savedManager.LastUsedSpawners.Distinct().Count() == 4, "same frame and distinct group assignments " + seed);
                    int cursor = 0;
                    bool orderMatches = true;
                    for (int group = 0; group < 4; group++)
                    {
                        EnemySpawner point = savedManager.LastUsedSpawners[group];
                        for (int count = 0; count <= group; count++)
                        {
                            Vector3 delta = batch[cursor++].transform.position - point.transform.position;
                            orderMatches &= Mathf.Abs(delta.x) <= point.HalfExtent && Mathf.Abs(delta.z) <= point.HalfExtent;
                        }
                    }
                    Check(orderMatches && NoOverlaps(), "results preserve group order and actual geometry " + seed);
                    permutations.Add(string.Join(",", savedManager.LastUsedSpawners.Select(s => s.name)));
                    foreach (EnemyAI enemy in batch) { enemy.gameObject.SetActive(false); Destroy(enemy.gameObject); }
                }
            }
            finally { UnityEngine.Random.state = previousRandom; }
            Check(permutations.Count > 1, "fresh shuffles produce different direction assignments");
            yield return null;

            StageData vanguardStage = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.VanguardTestStagePath);
            EnemySpawnGroup centerGroup = vanguardStage.Waves[0].SpawnGroups[0];
            var mixedLocations = new WaveData(0, Group(1, EnemyType.Striker), centerGroup);
            Check(!new WaveData(0, centerGroup, centerGroup).TryValidate(true, out _),
                "two groups cannot request the same arena center");
            center.enabled = false;
            Check(savedManager.CanSpawnStage(savedData, out _) && !savedManager.CanSpawnStage(vanguardStage, out _),
                "only the stage with a center group requires the center spawner");
            Check(!savedManager.TrySpawnWave(mixedLocations, out _) && EnemyCount() == 0,
                "a disabled center spawner does not fall back to a random point");
            center.enabled = true;
            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fixtures.Add(blocker);
            blocker.transform.position = center.transform.position + Vector3.up;
            blocker.transform.localScale = Vector3.one * (2f * center.HalfExtent);
            Check(!savedManager.TrySpawnWave(mixedLocations, out _) && EnemyCount() == 0,
                "an occupied center area rolls back the complete mixed wave");
            blocker.SetActive(false);
            Check(savedManager.TrySpawnWave(mixedLocations, out EnemyAI[] mixedBatch) && mixedBatch.Length == 2 &&
                spawners.Contains(savedManager.LastUsedSpawners[0]) && savedManager.LastUsedSpawners[1] == center &&
                (mixedBatch[1].transform.position - center.transform.position).sqrMagnitude < 0.25f,
                "a mixed wave assigns the regular group to a corner and the boss to the center");
            Track(mixedBatch);
            foreach (EnemyAI enemy in mixedBatch) { enemy.gameObject.SetActive(false); Destroy(enemy.gameObject); }

            // Independent groups may reuse a type, but cannot reserve the same physical position.
            EnemySpawnManager overlapA = NewSpawner(new Vector3(-10f, 0f, 0f), prefab);
            EnemySpawnManager overlapB = NewSpawner(new Vector3(-10f, 0f, 0f), prefab);
            SetFloat(overlapA, "halfExtent", 0.6f); SetFloat(overlapB, "halfExtent", 0.6f);
            EnemySpawnManager overlap = NewManager(new[] { overlapA.Spawners[0], overlapB.Spawners[0] }, prefab);
            before = EnemyCount();
            Check(!overlap.TrySpawnWave(new WaveData(0, Group(1), Group(1)), out EnemyAI[] failed) && failed.Length == 0 && EnemyCount() == before,
                "cross-group reservations reject overlap without partial spawning");
            overlapB.Spawners[0].transform.position = new Vector3(-13f, 0f, 0f);
            Check(overlap.TrySpawnWave(new WaveData(0, Group(1), Group(1)), out EnemyAI[] separated) && separated.Length == 2,
                "same type in different groups is supported"); Track(separated);
            Check(NoOverlaps(), "separated groups have no actual penetration");
            foreach (EnemyAI enemy in separated) { enemy.gameObject.SetActive(false); Destroy(enemy.gameObject); }

            // One small and one large area: a greedy assignment must be reconsidered for the larger group.
            EnemySpawnManager small = NewSpawner(new Vector3(0f, 0f, 10f), prefab);
            EnemySpawnManager roomy = NewSpawner(new Vector3(10f, 0f, 10f), prefab);
            SetFloat(small, "halfExtent", 0.6f);
            EnemySpawnManager flexible = NewManager(new[] { small.Spawners[0], roomy.Spawners[0] }, prefab);
            Check(flexible.TrySpawnWave(new WaveData(0, Group(1), Group(4)), out EnemyAI[] reassigned) && reassigned.Length == 5 &&
                flexible.LastUsedSpawners[0] == small.Spawners[0] && flexible.LastUsedSpawners[1] == roomy.Spawners[0],
                "assignment finds a feasible pairing for different group capacities"); Track(reassigned);
            roomy.Spawners[0].enabled = false;
            before = EnemyCount();
            Check(!flexible.TrySpawnWave(new WaveData(0, Group(1), Group(1)), out _) && EnemyCount() == before,
                "too few active spawners rejects the entire wave");
            Check(!savedManager.TrySpawnWave(new WaveData(0, Group(1), Group(1), Group(1), Group(1), Group(1)), out _), "more than four groups rejected");
            Check(!savedManager.TrySpawnWave(null, out _), "missing wave rejected");
            Check(!savedManager.TrySpawnWave(new WaveData(0), out _), "empty wave rejected");
            Check(!new WaveData(2, Group(2)).TryValidate(false, out _), "nonfinal threshold cannot skip a wave immediately");
            Check(new WaveData(999, Group(2)).TryValidate(true, out _), "final wave threshold is unused authoring data");
        }

        private void CheckComboAttacks(EnemySpawner[] spawners)
        {
            var root = new GameObject("Combo Attack Spawn Fixtures");
            fixtures.Add(root);
            root.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.SlayerPrefabPath);
            var template = Instantiate(prefab, root.transform).GetComponent<EnemyAI>();
            var manager = NewManager(spawners, template);
            var container = template.GetComponent<EnemyActionContainer>();
            using var inspector = new SerializedObject(container);
            SerializedProperty action = inspector.FindProperty("actions").GetArrayElementAtIndex(1);
            var combo = (EnemyComboMeleeAttack)action.managedReferenceValue;
            SerializedProperty attacks = action.FindPropertyRelative("attacks");
            Check(attacks.arraySize == 3 && Enumerable.Range(0, 3).All(i =>
                attacks.GetArrayElementAtIndex(i).managedReferenceValue == combo.GetAttack(i)),
                "Slayer serializes three attack references on the combo action");

            int before = EnemyCount();
            void Reject(string label)
            {
                Check(!manager.TrySpawn(EnemyType.TempEnemy, 1, out _) && EnemyCount() == before &&
                    manager.LastError.Contains("attack settings"), label);
            }

            var strikes = combo.Attacks.ToArray();
            PlayerActionValidationUtility.Set(combo, "attacks", new[] { strikes[0], strikes[1], strikes[1] });
            Reject("reusing a combo executor is rejected before spawning");
            PlayerActionValidationUtility.Set(combo, "attacks", new[] { strikes[0], strikes[1] });
            Reject("extra timing for a missing strike is rejected");
            PlayerActionValidationUtility.Set(combo, "attacks", strikes);
            PlayerActionValidationUtility.Set(strikes[2], "data", null);
            Reject("missing final attack data is rejected");
        }

        private void CheckMultipleAttacks(EnemySpawner[] spawners, EnemyAI gunner, ProjectilePool pool)
        {
            var root = new GameObject("Multiple Attack Spawn Fixtures");
            fixtures.Add(root);
            root.SetActive(false);
            var template = Instantiate(gunner, root.transform);
            var unit = Instantiate(template.GetComponent<UnitDataContainer>().UnitData);
            try
            {
                PlayerActionValidationUtility.Set(template.GetComponent<UnitDataContainer>(), "unitData", unit);
                var settings = unit.Attacks[0];
                PlayerActionValidationUtility.Set(unit, "attacks", new[] { settings, settings });
                var manager = NewManager(spawners, template);
                PlayerActionValidationUtility.Set(manager, "projectilePool", pool);
                int before = EnemyCount();
                Check(!manager.TrySpawn(EnemyType.TempEnemy, 1, out _) && EnemyCount() == before &&
                    manager.LastError.Contains("attack settings"), "missing second action rejects spawn before creating an enemy");
                var dual = Instantiate(template, root.transform);
                var actions = new EnemyActionBase[2];
                for (int index = 0; index < actions.Length; index++)
                {
                    var attack = new ProjectileAttack();
                    PlayerActionValidationUtility.Set(attack, "origin", dual.transform);
                    actions[index] = new EnemyProjectileAttack();
                    PlayerActionValidationUtility.Set(actions[index], "attack", attack);
                }
                PlayerActionValidationUtility.Set(dual.GetComponent<EnemyActionContainer>(), "actions", actions);
                manager = NewManager(spawners, dual);
                PlayerActionValidationUtility.Set(manager, "projectilePool", pool);
                Check(manager.TrySpawn(EnemyType.TempEnemy, 1, out EnemyAI[] batch) && batch.Length == 1,
                    "two projectile settings spawn with distinct serialized actions");
                Track(batch);
                Check(batch[0].Combat.Actions.Count == 2 && batch[0].Combat.Actions.Distinct().Count() == 2 &&
                    batch[0].Combat.Actions.All(action => action.Attack is ProjectileAttack shot &&
                        shot.Pool == pool && shot.Data == settings.Data), "all projectile actions use the scene pool");
                batch[0].gameObject.SetActive(false);
            }
            finally { Destroy(unit); }
        }

        private static bool UsesUnitActions(EnemyAI enemy)
        {
            EnemyUnitData unit = enemy.GetComponent<UnitDataContainer>().UnitData;
            if (enemy.Combat.Actions.Count != unit.Attacks.Count) return false;
            for (int i = 0; i < unit.Attacks.Count; i++)
            {
                EnemyActionBase action = enemy.Combat.Actions[i];
                if (unit.Attacks[i].UseComboAttacks)
                {
                    if (!(action is EnemyComboMeleeAttack combo) || combo.HitCount < 2 ||
                        combo.Attacks.Any(hit => hit.OwningAction != combo || hit.Data == null)) return false;
                }
                else if (unit.Attacks[i].UsePatternAttacks)
                {
                    if (!(action is EnemyPatternActionBase pattern) || pattern.AttackCount == 0) return false;
                    for (int index = 0; index < pattern.AttackCount; index++)
                    {
                        AttackBase attack = pattern.GetAttack(index);
                        if (attack == null || attack.OwningAction != pattern || attack.Data == null) return false;
                    }
                }
                else if (action.Attack.Data != unit.Attacks[i].Data) return false;
            }
            return true;
        }

        private static EnemySpawnGroup Group(int count, EnemyType type = EnemyType.TempEnemy)
            => new EnemySpawnGroup(new EnemySpawnEntry(type, count));

        private void CheckUpgradePrefab(EnemyAI standard, EnemyAI upgrade, string unit)
        {
            Check(PrefabUtility.GetPrefabAssetType(upgrade.gameObject) == PrefabAssetType.Variant &&
                PrefabUtility.GetCorrespondingObjectFromSource(upgrade.gameObject) == standard.gameObject,
                unit + " upgrade inherits the standard prefab");
            Material original = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Characters/{unit}/{unit} Tripo.mat");
            Material recolor = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Characters/{unit}/{unit} Upgrade.mat");
            Texture2D color = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Characters/{unit}/{unit} Upgrade Base Color.jpg");
            Check(original != null && recolor != null && color != null && recolor.GetTexture("_BaseMap") == color &&
                original.GetTexture("_BaseMap") != color && recolor.GetTexture("_MainTex") == color &&
                original.GetTexture("_NormalMap") != null && original.GetTexture("_NormalMap") == recolor.GetTexture("_NormalMap") &&
                original.GetTexture("_Set_HighColorMask") != null && original.GetTexture("_Set_HighColorMask") == recolor.GetTexture("_Set_HighColorMask"),
                unit + " upgrade uses its own color with the standard body's toon normal and highlight maps");
            Check(standard.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(renderer => renderer.sharedMesh)
                .SequenceEqual(upgrade.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(renderer => renderer.sharedMesh)) &&
                standard.GetComponentsInChildren<Renderer>(true).SelectMany(renderer => renderer.sharedMaterials)
                .Select(material => material == original ? recolor : material)
                .SequenceEqual(upgrade.GetComponentsInChildren<Renderer>(true).SelectMany(renderer => renderer.sharedMaterials)),
                unit + " upgrade shares meshes and replaces only its body material");
            Animator baseAnimator = standard.GetComponentInChildren<Animator>(true);
            Animator upgradeAnimator = upgrade.GetComponentInChildren<Animator>(true);
            Check(baseAnimator.avatar == upgradeAnimator.avatar && baseAnimator.runtimeAnimatorController == upgradeAnimator.runtimeAnimatorController &&
                standard.GetComponentsInChildren<Hitbox>(true).Length == upgrade.GetComponentsInChildren<Hitbox>(true).Length,
                unit + " upgrade shares rig, animation and hitboxes");
            EnemyUnitData standardData = AssetDatabase.LoadAssetAtPath<EnemyUnitData>($"Assets/Data/Enemies/{unit}.asset");
            EnemyUnitData upgradeData = AssetDatabase.LoadAssetAtPath<EnemyUnitData>($"Assets/Data/Enemies/{unit} Upgrade.asset");
            Check(standardData != null && upgradeData != null && standardData != upgradeData &&
                standard.GetComponent<UnitDataContainer>().UnitData == standardData &&
                upgrade.GetComponent<UnitDataContainer>().UnitData == upgradeData,
                unit + " upgrade uses an independently editable unit data asset");
            Check(standardData.Attacks.Single().Data == upgradeData.Attacks.Single().Data &&
                standardData.AttackMultiplier == 1f && upgradeData.AttackMultiplier == 2f,
                unit + " upgrade doubles damage while sharing the standard attack asset");
        }

        private EnemySpawnManager NewSpawner(Vector3 position, EnemyAI prefab, EnemyAI second = null)
        {
            GameObject root = new GameObject("Test Spawner"); fixtures.Add(root); root.transform.position = position;
            EnemySpawner spawner = root.AddComponent<EnemySpawner>();
            return NewManager(new[] { spawner }, prefab, second);
        }

        private EnemySpawnManager NewManager(EnemySpawner[] spawners, EnemyAI prefab, EnemyAI second = null,
            EnemyType firstType = EnemyType.TempEnemy, EnemyType secondType = EnemyType.TempProjectileEnemy)
        {
            GameObject root = new GameObject("Test Spawn Manager"); fixtures.Add(root); root.transform.position = spawners[0].transform.position;
            EnemySpawnManager manager = root.AddComponent<EnemySpawnManager>();
            var settings = new SerializedObject(manager);
            SerializedProperty points = settings.FindProperty("spawners"); points.arraySize = spawners.Length;
            for (int index = 0; index < spawners.Length; index++) points.GetArrayElementAtIndex(index).objectReferenceValue = spawners[index];
            settings.FindProperty("player").objectReferenceValue = GameObject.FindGameObjectWithTag("Player").GetComponent<Combatant>();
            SerializedProperty entries = settings.FindProperty("entries"); entries.arraySize = second == null ? 1 : 2;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("type").intValue = (int)firstType;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("prefab").objectReferenceValue = prefab;
            if (second != null)
            {
                entries.GetArrayElementAtIndex(1).FindPropertyRelative("type").intValue = (int)secondType;
                entries.GetArrayElementAtIndex(1).FindPropertyRelative("prefab").objectReferenceValue = second;
            }
            settings.ApplyModifiedPropertiesWithoutUndo(); return manager;
        }

        private bool NoOverlaps()
        {
            Physics.SyncTransforms();
            Collider[] solids = FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c.enabled && !c.isTrigger).ToArray();
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
            {
                CapsuleCollider capsule = enemy.GetComponent<CapsuleCollider>();
                foreach (Collider other in solids)
                {
                    if (other == capsule) continue;
                    if (Physics.ComputePenetration(capsule, capsule.transform.position, capsule.transform.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out float depth) && depth > 0.025f) return false;
                }
            }
            return true;
        }

        private static void SetFloat(EnemySpawnManager manager, string field, float value)
        {
            var settings = new SerializedObject(manager.Spawners[0]); settings.FindProperty(field).floatValue = value; settings.ApplyModifiedPropertiesWithoutUndo();
        }
        private static int EnemyCount() => FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length;
        private void Track(EnemyAI[] enemies) { foreach (EnemyAI enemy in enemies) fixtures.Add(enemy.gameObject); }
        private void Check(bool pass, string label)
        {
            if (!pass) throw new InvalidOperationException("SPAWNER CHECK FAILED: " + label);
            checks++; Debug.Log("SPAWNER CHECK PASSED: " + label);
        }
        private void Cleanup() { foreach (GameObject fixture in fixtures) if (fixture != null) Destroy(fixture); }
    }
}
