using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectU.Editor
{
    public static class StageDataDictionaryValidation
    {
        private const string FixturePath = "Assets/Editor/StageSpawnEntries.Temp.asset";

        [MenuItem("ProjectU/Validation/Validate Stage Spawn Entries")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit mode.");
            if (AssetDatabase.LoadMainAssetAtPath(FixturePath) != null) throw new InvalidOperationException("Validation fixture path is occupied.");
            int checks = 0;
            Action<bool, string> check = (success, label) =>
            {
                if (!success) throw new InvalidOperationException("STAGE ENTRIES CHECK FAILED: " + label);
                checks++; Debug.Log("STAGE ENTRIES CHECK PASSED: " + label);
            };
            StageData fixture = ScriptableObject.CreateInstance<StageData>();
            bool saved = false;
            try
            {
                check(!fixture.TryValidate(out _), "empty stage rejected");
                SetWaves(fixture, null);
                check(!fixture.TryValidate(out _), "null wave array rejected");
                SetWaves(fixture, new WaveData[] { null });
                check(!fixture.TryValidate(out _), "missing wave rejected");
                check(Group(3).TryValidate(out _, out int count) && count == 3, "single type and quantity");
                var mixed = new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.TempEnemy, 3), new EnemySpawnEntry(EnemyType.TempProjectileEnemy, 2));
                check(mixed.TryValidate(out _, out count) && count == 5, "mixed entry count");
                check(!new EnemySpawnGroup().TryValidate(out _, out _), "empty entries rejected");
                check(!new EnemySpawnGroup((EnemySpawnEntry[])null).TryValidate(out _, out _), "null entries rejected");
                check(!Group(0).TryValidate(out _, out _), "zero quantity rejected");
                check(!Group(-1).TryValidate(out _, out _), "negative quantity rejected");
                check(!new EnemySpawnGroup(new EnemySpawnEntry((EnemyType)999, 1)).TryValidate(out _, out _), "undefined enum rejected");
                check(!new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.TempEnemy, int.MaxValue),
                    new EnemySpawnEntry(EnemyType.TempProjectileEnemy, 1)).TryValidate(out _, out _), "group sum overflow rejected");
                check(Group(int.MaxValue).TryValidate(out _, out count) && count == int.MaxValue, "integer boundary represented exactly");

                var source = new[] { new EnemySpawnEntry(EnemyType.TempEnemy, 3) };
                var copied = new EnemySpawnGroup(source);
                source[0] = new EnemySpawnEntry(EnemyType.TempEnemy, 9);
                check(copied.Enemies[0].Count == 3, "group copies caller entries");
                check(new EnemySpawnGroup(new Dictionary<EnemyType, int> { { EnemyType.TempEnemy, 2 } }).TryValidate(out _, out count) && count == 2,
                    "ordinary read-only dictionary input supported");
                var duplicate = new EnemySpawnGroup(source[0], source[0]);
                check(!duplicate.TryValidate(out string reason, out _) && reason.Contains("Duplicate"), "duplicate type rejected");
                check(!new WaveData(0, duplicate).TryValidate(true, out _), "wave copy preserves duplicate rows");
                check(new WaveData(0, Group(1)).TryValidate(false, out _), "one group accepted");
                check(new WaveData(0, Group(1), Group(1), Group(1), Group(1)).TryValidate(false, out _), "four groups accepted");
                check(!new WaveData(0).TryValidate(false, out _), "empty wave rejected");
                check(!new WaveData(0, (EnemySpawnGroup[])null).TryValidate(false, out _), "null groups rejected");
                check(!new WaveData(0, new EnemySpawnGroup[] { null }).TryValidate(false, out _), "missing group rejected");
                check(!new WaveData(0, Group(1), Group(1), Group(1), Group(1), Group(1)).TryValidate(false, out _), "five groups rejected");
                check(!new WaveData(-1, Group(2)).TryValidate(false, out _), "negative transition threshold rejected");
                check(!new WaveData(2, Group(2)).TryValidate(false, out _), "threshold equal to wave count rejected");
                check(!new WaveData(3, Group(2)).TryValidate(false, out _), "threshold above wave count rejected");
                check(new WaveData(1, Group(2)).TryValidate(false, out _), "valid transition threshold accepted");
                check(new WaveData(999, Group(2)).TryValidate(true, out _), "final threshold ignored");
                check(!new WaveData(0, Group(int.MaxValue), Group(1)).TryValidate(true, out _), "wave sum overflow rejected");
                check(new WaveData(0, Group(1), Group(1)).TryValidate(false, out _), "same type in different groups allowed");
                var originalGroup = Group(3);
                var waveCopy = new WaveData(0, originalGroup);
                check(!ReferenceEquals(waveCopy.SpawnGroups[0].Enemies, originalGroup.Enemies) &&
                    waveCopy.SpawnGroups[0].Enemies[0].Count == 3, "wave copy is independent");

                SetWaves(fixture, new WaveData(1, mixed), new WaveData(0, Group(2)));
                check(fixture.TryValidate(out _), "complete stage validates");
                AssetDatabase.CreateAsset(fixture, FixturePath);
                saved = true;
                string guid = AssetDatabase.AssetPathToGUID(FixturePath);
                using (var serialized = new SerializedObject(fixture))
                {
                    const string groups = "waves.Array.data[0].spawnGroups";
                    const string enemies = groups + ".Array.data[0].enemies";
                    foreach (string parent in new[] { "waves", groups })
                    {
                        serialized.FindProperty(parent).arraySize++;
                        serialized.ApplyModifiedProperties();
                        serialized.Update();
                        SerializedProperty rows = serialized.FindProperty(enemies);
                        int index = rows.arraySize++;
                        SerializedProperty row = rows.GetArrayElementAtIndex(index);
                        row.FindPropertyRelative("enemyType").intValue = (int)EnemyType.TempEnemy;
                        row.FindPropertyRelative("count").intValue = 1;
                        serialized.ApplyModifiedProperties();
                        check(!fixture.TryValidate(out reason) && reason.Contains("Duplicate"), "Inspector duplicate detected after growing " + parent);
                        row.FindPropertyRelative("enemyType").intValue = (int)(parent == groups ? EnemyType.Gunner : EnemyType.Striker);
                        serialized.ApplyModifiedProperties();
                        check(fixture.TryValidate(out _) && fixture.Waves[0].SpawnGroups[0].Enemies.Count == index + 1,
                            "Inspector adds an enemy after growing " + parent);
                    }
                    SerializedProperty entries = serialized.FindProperty(enemies);
                    entries.DeleteArrayElementAtIndex(2);
                    entries.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 6;
                    serialized.ApplyModifiedProperties();
                    check(fixture.TryValidate(out _) && fixture.Waves[0].SpawnGroups[0].Enemies[0].Count == 6,
                        "Inspector removal and quantity change reach runtime");
                }
                AssetDatabase.SaveAssetIfDirty(fixture);
                Resources.UnloadAsset(fixture);
                fixture = AssetDatabase.LoadAssetAtPath<StageData>(FixturePath);
                check(fixture.TryValidate(out _) && fixture.Waves.Count == 3 && fixture.Waves[0].SpawnGroups.Count == 2 &&
                    fixture.Waves[0].SpawnGroups[0].Enemies.SequenceEqual(new[] { new EnemySpawnEntry(EnemyType.TempEnemy, 6),
                        new EnemySpawnEntry(EnemyType.TempProjectileEnemy, 2), new EnemySpawnEntry(EnemyType.Gunner, 1) }),
                    "nested entries survive native asset save and reload");
                check(AssetDatabase.AssetPathToGUID(FixturePath) == guid, "asset GUID preserved across reload");

                StageData migrated = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.StagePath);
                check(migrated != null && migrated.TryValidate(out _) && migrated.Waves.Count == 3, "migrated TempStage loads and validates");
                for (int index = 0; index < 3; index++)
                {
                    WaveData wave = migrated.Waves[index];
                    bool correct = wave.SpawnGroups.Count == index + 2 && wave.NextWaveRemainingEnemyThreshold == (index < 2 ? 1 : 0);
                    foreach (EnemySpawnGroup group in wave.SpawnGroups)
                        correct &= group.Enemies.Count == 2 &&
                            group.Enemies.Any(entry => entry.EnemyType == EnemyType.Striker && entry.Count == 1) &&
                            group.Enemies.Any(entry => entry.EnemyType == EnemyType.Gunner && entry.Count == 1);
                    check(correct, "migrated wave " + (index + 1) + " retains groups types counts and threshold");
                }
                Debug.Log("STAGE ENTRIES VALIDATION PASSED: " + checks + " checks.");
            }
            finally
            {
                if (saved) AssetDatabase.DeleteAsset(FixturePath);
                else if (fixture != null) UnityEngine.Object.DestroyImmediate(fixture);
            }
        }

        private static EnemySpawnGroup Group(int count) => new EnemySpawnGroup(new EnemySpawnEntry(EnemyType.TempEnemy, count));
        private static void SetWaves(StageData data, params WaveData[] waves)
            => typeof(StageData).GetField("waves", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(data, waves);

        public static void CompilePlayerScripts() => StageProgressionValidation.CompilePlayerScripts();
    }
}
