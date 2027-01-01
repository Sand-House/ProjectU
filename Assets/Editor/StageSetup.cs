using System;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectU.Editor
{
    public static class StageSetup
    {
        private const float ArenaSize = 50f;
        private const float ArenaHalfExtent = ArenaSize * 0.5f;
        private const float PlaneMeshSize = 10f;
        private const float WallHeight = 4f;
        private const float WallThickness = 1f;
        private const float SpawnerOffset = 16f;
        private const string ArenaCenterSpawnerName = "EnemySpawner Arena Center";

        public const string StagePath = "Assets/Data/Stages/TempStage.asset";
        public const string UpgradeStagePath = "Assets/Data/Stages/TempStage2.asset";
        internal const string VanguardTestStagePath = "Assets/Data/Stages/VanguardTestStage.asset";
        internal static readonly string[] DefaultStagePaths =
        {
            StagePath, UpgradeStagePath,
            "Assets/Data/Stages/TempStage3.asset",
            "Assets/Data/Stages/TempStage4.asset",
            "Assets/Data/Stages/TempStage5.asset",
            "Assets/Data/Stages/TempStage6.asset",
            "Assets/Data/Stages/TempStage7.asset",
            "Assets/Data/Stages/TempStage8.asset",
            VanguardTestStagePath
        };
        internal const string StrikerPrefabPath = "Assets/Prefabs/Enemies/Striker.prefab";
        internal const string GunnerPrefabPath = "Assets/Prefabs/Enemies/Gunner.prefab";
        internal const string StrikerUpgradePrefabPath = "Assets/Prefabs/Enemies/Striker Upgrade.prefab";
        internal const string GunnerUpgradePrefabPath = "Assets/Prefabs/Enemies/Gunner Upgrade.prefab";
        internal const string SlayerPrefabPath = "Assets/Prefabs/Enemies/Slayer.prefab";
        internal const string VanguardPrefabPath = "Assets/Prefabs/Enemies/Vanguard.prefab";
        private static readonly (EnemyType Type, string PrefabPath)[] stageEnemies =
        {
            (EnemyType.Striker, StrikerPrefabPath),
            (EnemyType.Gunner, GunnerPrefabPath),
            (EnemyType.StrikerUpgrade, StrikerUpgradePrefabPath),
            (EnemyType.GunnerUpgrade, GunnerUpgradePrefabPath),
            (EnemyType.Slayer, SlayerPrefabPath),
            (EnemyType.Vanguard, VanguardPrefabPath)
        };

        [MenuItem("ProjectU/Setup/Prepare Stage Arena")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit mode.");
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameObject floor = GameObject.Find("Arena Floor (40 x 40)") ?? GameObject.Find("Arena Floor (50 x 50)");
            if (floor == null) throw new InvalidOperationException("Arena floor is missing.");
            floor.name = "Arena Floor (50 x 50)";
            floor.transform.localScale = new Vector3(ArenaSize / PlaneMeshSize, 1f, ArenaSize / PlaneMeshSize);
            SetWall("North Wall", new Vector3(0f, WallHeight * 0.5f, ArenaHalfExtent), new Vector3(ArenaSize + WallThickness, WallHeight, WallThickness));
            SetWall("South Wall", new Vector3(0f, WallHeight * 0.5f, -ArenaHalfExtent), new Vector3(ArenaSize + WallThickness, WallHeight, WallThickness));
            SetWall("East Wall", new Vector3(ArenaHalfExtent, WallHeight * 0.5f, 0f), new Vector3(WallThickness, WallHeight, ArenaSize - WallThickness));
            SetWall("West Wall", new Vector3(-ArenaHalfExtent, WallHeight * 0.5f, 0f), new Vector3(WallThickness, WallHeight, ArenaSize - WallThickness));

            foreach (EnemyAI enemy in UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(enemy.gameObject);
            GameObject oldGroup = GameObject.Find("Temp Enemies");
            if (oldGroup != null) UnityEngine.Object.DestroyImmediate(oldGroup);

            GameObject group = GameObject.Find("Enemy Spawners");
            if (group == null) group = new GameObject("Enemy Spawners");
            string[] names = { "EnemySpawner NW", "EnemySpawner NE", "EnemySpawner SW", "EnemySpawner SE" };
            Vector3[] positions = { new Vector3(-SpawnerOffset, 0f, SpawnerOffset), new Vector3(SpawnerOffset, 0f, SpawnerOffset),
                new Vector3(-SpawnerOffset, 0f, -SpawnerOffset), new Vector3(SpawnerOffset, 0f, -SpawnerOffset) };
            for (int index = 0; index < positions.Length; index++)
            {
                Transform child = group.transform.Find(names[index]);
                GameObject point = child != null ? child.gameObject : new GameObject(names[index]);
                point.transform.SetParent(group.transform);
                point.transform.position = positions[index];
                point.transform.rotation = Quaternion.LookRotation(-positions[index]);
                point.transform.localScale = Vector3.one;
                EnemySpawner spawner = point.GetComponent<EnemySpawner>();
                if (spawner == null) spawner = point.AddComponent<EnemySpawner>();
            }

            NavMeshSurface surface = GameObject.Find("Enemy Navigation").GetComponent<NavMeshSurface>();
            surface.BuildNavMesh();
            if (surface.navMeshData == null) throw new InvalidOperationException("NavMesh bake failed.");
            NavMeshData existing = AssetDatabase.LoadAssetAtPath<NavMeshData>(TempEnemySetup.NavPath);
            if (existing == null) AssetDatabase.CreateAsset(surface.navMeshData, TempEnemySetup.NavPath);
            else
            {
                surface.RemoveData();
                EditorUtility.CopySerialized(surface.navMeshData, existing);
                UnityEngine.Object.DestroyImmediate(surface.navMeshData);
                surface.navMeshData = existing;
                surface.AddData();
                EditorUtility.SetDirty(existing);
            }
            EditorUtility.SetDirty(surface);
            ConfigureStageSystem();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("STAGE SETUP PASSED: 50x50 arena, rebuilt NavMesh, zero enemies, four random spawners and one arena center spawner.");
        }

        [MenuItem("ProjectU/Setup/Connect Stage System")]
        public static void ConnectStageSystem()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit mode.");
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            ConfigureStageSystem();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("STAGE SYSTEM SETUP PASSED: shared spawner, stage runner, game manager and player reset configured.");
        }

        private static void ConfigureStageSystem()
        {
            GameObject spawnerGroup = GameObject.Find("Enemy Spawners");
            if (spawnerGroup == null) throw new InvalidOperationException("The Enemy Spawners group is missing.");
            Transform centerPoint = spawnerGroup.transform.Find(ArenaCenterSpawnerName);
            EnemySpawner centerSpawner = centerPoint != null ? centerPoint.GetComponent<EnemySpawner>() : null;
            EnemySpawner[] spawners = UnityEngine.Object.FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)
                .Where(spawner => spawner != centerSpawner).OrderBy(spawner => spawner.name).ToArray();
            if (spawners.Length != 4) throw new InvalidOperationException("Expected four random stage spawners.");
            if (centerPoint == null)
            {
                centerPoint = new GameObject(ArenaCenterSpawnerName).transform;
                centerPoint.SetParent(spawnerGroup.transform, worldPositionStays: false);
                centerPoint.SetPositionAndRotation(new Vector3(0f, 0f, 4.5f), Quaternion.Euler(0f, 180f, 0f));
            }
            if (centerSpawner == null)
            {
                centerSpawner = centerPoint.gameObject.AddComponent<EnemySpawner>();
                using var centerSettings = new SerializedObject(centerSpawner);
                centerSettings.FindProperty("halfExtent").floatValue = 2f;
                centerSettings.ApplyModifiedPropertiesWithoutUndo();
            }
            GameObject root = GameObject.Find("Enemy Spawn Manager");
            if (root == null) root = new GameObject("Enemy Spawn Manager");
            EnemySpawnManager manager = root.GetComponent<EnemySpawnManager>();
            if (manager == null) manager = root.AddComponent<EnemySpawnManager>();
            var settings = new SerializedObject(manager);
            SerializedProperty entries = settings.FindProperty("entries");
            foreach ((EnemyType type, string prefabPath) in stageEnemies)
            {
                if (manager.Entries.Any(entry => entry != null && entry.Type == type)) continue;
                EnemyAI prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)?.GetComponent<EnemyAI>();
                if (prefab == null) throw new InvalidOperationException($"Missing enemy prefab for {type} at {prefabPath}.");
                int index = entries.arraySize;
                entries.arraySize++;
                SerializedProperty registration = entries.GetArrayElementAtIndex(index);
                registration.FindPropertyRelative("type").intValue = (int)type;
                registration.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            }
            SerializedProperty points = settings.FindProperty("spawners");
            var existingPoints = new System.Collections.Generic.HashSet<EnemySpawner>();
            for (int index = 0; index < points.arraySize; index++)
                existingPoints.Add(points.GetArrayElementAtIndex(index).objectReferenceValue as EnemySpawner);
            if (points.arraySize != spawners.Length || existingPoints.Count != spawners.Length || !spawners.All(existingPoints.Contains))
            {
                points.arraySize = spawners.Length;
                for (int index = 0; index < spawners.Length; index++) points.GetArrayElementAtIndex(index).objectReferenceValue = spawners[index];
            }
            if (settings.FindProperty("projectilePool").objectReferenceValue == null)
                settings.FindProperty("projectilePool").objectReferenceValue = UnityEngine.Object.FindFirstObjectByType<ProjectilePool>();
            settings.FindProperty("player").objectReferenceValue = GameObject.FindGameObjectWithTag("Player").GetComponent<Combatant>();
            settings.FindProperty("arenaCenterSpawner").objectReferenceValue = centerSpawner;
            settings.ApplyModifiedPropertiesWithoutUndo();
            ConfigureGameFlow(manager);
        }

        private static void ConfigureGameFlow(EnemySpawnManager manager)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            PlayerMortal health = player.GetComponent<PlayerMortal>();
            if (health == null)
                throw new InvalidOperationException("Connect Stage System requires PlayerMortal on the player instead of the base Mortal component.");
            GameObject root = GameObject.Find("Game Manager");
            if (root == null) root = new GameObject("Game Manager");
            StageRunner runner = root.GetComponent<StageRunner>();
            if (runner == null) runner = root.AddComponent<StageRunner>();
            var runnerSettings = new SerializedObject(runner);
            runnerSettings.FindProperty("spawnManager").objectReferenceValue = manager;
            runnerSettings.ApplyModifiedPropertiesWithoutUndo();
            GameManager game = root.GetComponent<GameManager>();
            if (game == null) game = root.AddComponent<GameManager>();
            var gameSettings = new SerializedObject(game);
            gameSettings.FindProperty("stageRunner").objectReferenceValue = runner;
            gameSettings.FindProperty("player").objectReferenceValue = health;
            SerializedProperty stages = gameSettings.FindProperty("stages");
            if (stages.arraySize == 0) stages.arraySize = DefaultStagePaths.Length;
            for (int index = 0; index < stages.arraySize && index < DefaultStagePaths.Length; index++)
            {
                SerializedProperty stage = stages.GetArrayElementAtIndex(index);
                if (stage.objectReferenceValue != null) continue;
                var data = AssetDatabase.LoadAssetAtPath<StageData>(DefaultStagePaths[index]);
                if (data == null) throw new InvalidOperationException($"Missing stage asset: {DefaultStagePaths[index]}");
                stage.objectReferenceValue = data;
            }
            ProjectilePool[] pools = UnityEngine.Object.FindObjectsByType<ProjectilePool>(FindObjectsSortMode.None);
            SerializedProperty poolSettings = gameSettings.FindProperty("projectilePools");
            poolSettings.arraySize = pools.Length;
            for (int index = 0; index < pools.Length; index++) poolSettings.GetArrayElementAtIndex(index).objectReferenceValue = pools[index];
            gameSettings.ApplyModifiedPropertiesWithoutUndo();
            StageFlowUI ui = root.GetComponent<StageFlowUI>();
            if (ui == null) ui = root.AddComponent<StageFlowUI>();
            var uiSettings = new SerializedObject(ui);
            uiSettings.FindProperty("game").objectReferenceValue = game;
            uiSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetWall(string name, Vector3 position, Vector3 scale)
        {
            Transform wall = GameObject.Find(name).transform;
            wall.position = position;
            wall.localScale = scale;
        }
    }
}
