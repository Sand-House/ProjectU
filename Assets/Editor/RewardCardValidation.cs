using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class RewardCardValidation
    {
        private const string Running = "ProjectU.RewardCardValidation";
        internal static int Checks;

        static RewardCardValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Reward Card Validation").AddComponent<RewardCardValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Reward Cards")]
        public static void Run()
        {
            Checks = 0;
            ValidateChances();
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            StageFlowUI ui = UnityEngine.Object.FindFirstObjectByType<StageFlowUI>();
            Check(ui != null && ui.RewardCards.Count == 3 && ui.RewardCards.All(card => card.IsAssigned), "three saved card views are assigned");
            var settings = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<GameManager>());
            for (int index = 0; index < 3; index++)
            {
                Button button = ui.RewardCards[index].Button;
                Check(button.onClick.GetPersistentEventCount() == 1 && button.onClick.GetPersistentTarget(0) == ui &&
                    button.onClick.GetPersistentMethodName(0) == "SelectReward", "card has one saved selection binding: " + index);
                string path = "m_OnClick.m_PersistentCalls.m_Calls.Array.data[0].m_Arguments.m_IntArgument";
                Check(new SerializedObject(button).FindProperty(path).intValue == index, "saved card index is correct: " + index);
            }
            Check(settings.FindProperty("rarityChances.common").intValue == 50 &&
                settings.FindProperty("rarityChances.rare").intValue == 30 &&
                settings.FindProperty("rarityChances.epic").intValue == 15 &&
                settings.FindProperty("rarityChances.unique").intValue == 5, "scene saves 50/30/15/5 defaults");
            Check(ui.Canvas.GetComponentsInChildren<Text>(true).All(text => text.font != null && EditorUtility.IsPersistent(text.font)), "all card fonts persist in the scene");
            SessionState.SetInt(Running + ".Checks", Checks);
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        private static RewardRarityChances Chances(string json)
        {
            var chances = new RewardRarityChances();
            JsonUtility.FromJsonOverwrite(json, chances);
            chances.Validate();
            return chances;
        }

        private static void ValidateChances()
        {
            UnityEngine.Random.State previous = UnityEngine.Random.state;
            try
            {
                var defaults = new RewardRarityChances();
                Check(defaults.Total == 100, "default budget is 100 percent");
                var normalized = Chances("{\"common\":25,\"rare\":15,\"epic\":8,\"unique\":2}");
                Check(normalized.Total == 50, "valid totals below 100 stay unchanged");
                foreach (RewardRarityChances chances in new[] { defaults, normalized })
                {
                    UnityEngine.Random.InitState(87621);
                    const int samples = 100000;
                    int[] counts = new int[4];
                    for (int i = 0; i < samples; i++) counts[(int)chances.Roll()]++;
                    int[] weights = { chances.Common, chances.Rare, chances.Epic, chances.Unique };
                    for (int i = 0; i < 4; i++)
                        Check(Mathf.Abs(counts[i] / (float)samples - weights[i] / (float)chances.Total) < 0.006f,
                            "normalized distribution matches input: total=" + chances.Total + ", rarity=" + i + ", count=" + counts[i]);
                }
                string[] names = { "common", "rare", "epic", "unique" };
                for (int index = 0; index < 4; index++)
                {
                    var one = Chances("{" + string.Join(",", names.Select((name, i) => "\"" + name + "\":" + (i == index ? "1" : "0"))) + "}");
                    bool onlyExpected = true;
                    for (int roll = 0; roll < 100; roll++) onlyExpected &= (int)one.Roll() == index;
                    Check(onlyExpected, "zero weight rarities cannot appear: " + names[index]);
                }
                var zero = Chances("{\"common\":0,\"rare\":0,\"epic\":0,\"unique\":0}");
                Check(zero.Common == 50 && zero.Rare == 30 && zero.Epic == 15 && zero.Unique == 5, "all zero restores default probabilities");
                var invalid = Chances("{\"common\":-5,\"rare\":2147483647,\"epic\":50,\"unique\":50}");
                Check(invalid.Total <= 100 && invalid.Common == 0 && invalid.Rare == 100 && invalid.Epic == 0 && invalid.Unique == 0,
                    "malformed serialized probabilities cannot exceed the budget or overflow");
            }
            finally { UnityEngine.Random.state = previous; }
        }

        internal static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("REWARD CHECK FAILED: " + message);
            Checks++;
            Debug.Log("REWARD CHECK PASSED: " + message);
        }

        internal static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }

        internal static void RestoreChecks() => Checks = SessionState.GetInt(Running + ".Checks", 0);
    }

    public sealed class RewardCardValidationDriver : MonoBehaviour
    {
        private StageFlowUI ui;

        private IEnumerator Start()
        {
            RewardCardValidation.RestoreChecks();
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator tests = Validate();
            double deadline = EditorApplication.timeSinceStartup + 90d;
            while (true)
            {
                bool more; object current = null;
                try
                {
                    if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Reward validation timed out.");
                    more = tests.MoveNext();
                    if (more) current = tests.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    RewardCardValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("REWARD CARD VALIDATION PASSED: " + RewardCardValidation.Checks + " checks.");
            RewardCardValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            var game = FindFirstObjectByType<GameManager>();
            ui = FindFirstObjectByType<StageFlowUI>();
            var player = FindFirstObjectByType<PlayerMortal>();
            var stats = player.GetComponent<PlayerStat>();
            var combat = player.GetComponent<PlayerCombat>();
            var augmentation = player.GetComponent<PlayerAugmentation>();
            ValidateMultiStatCard();
            var playerSettings = new SerializedObject(augmentation);
            var character = playerSettings.FindProperty("character");
            var common = (AugmentationCatalog)playerSettings.FindProperty("commonCatalog").objectReferenceValue;
            var exclusive = (AugmentationCatalog)playerSettings.FindProperty("characterCatalog").objectReferenceValue;
            var movement = common.Cards.Single(card => card.Id == "common_move_speed");
            var attack = common.Cards.Single(card => card.Id == "rare_attack_power");
            var primary = exclusive.Cards.Single(card => card.Id == "rare_primary_fire_damage");
            RewardCardValidation.Check(movement is StatAugmentation && attack is StatAugmentation && primary is ActionDamageAugmentation,
                "saved catalogs resolve the migrated cards with their concrete types");
            RewardCardValidation.Check(movement.MaxAcquisitions == 3 && attack.MaxAcquisitions == 5 && primary.MaxAcquisitions == 1,
                "saved cards have acquisition limits of three, five, and one");
            RewardCardValidation.Check(primary.ExclusiveGroup == "primary_fire_critical" &&
                primary.Description == "기본 발사 피해 + 5, 치명타 피해 - 50%",
                "saved impact rounds have their critical group and description");
            float originalSpeed = stats.MoveSpeed;
            float originalAttack = stats.AttackMultiplier;
            var settings = new SerializedObject(game);
            var stages = settings.FindProperty("stages");
            StageData stage = game.Stages[0];
            AugmentationBase[] selections = { primary, movement, movement, movement, attack, attack, attack, attack, attack, null };
            stages.arraySize = selections.Length;
            for (int i = 0; i < stages.arraySize; i++) stages.GetArrayElementAtIndex(i).objectReferenceValue = stage;
            settings.ApplyModifiedPropertiesWithoutUndo();
            for (int i = 0; i < 3; i++) yield return null;
            RewardCardValidation.Check(!ui.IsRewardVisible && game.State == StageState.BeforeStage, "preparation hides all reward cards");
            string[] names = { "common", "rare", "epic", "unique" };
            long previousRequest = 0;
            for (int step = 0; step < selections.Length; step++)
            {
                RewardCardValidation.Check(game.TryStartStage(), "stage starts: " + step);
                yield return ClearStage(game);
                if (selections[step] == null) break;
                RewardCardValidation.Check(ui.IsRewardVisible && game.IsChoosingReward && !game.IsGameplayEnabled && Time.timeScale == 1f,
                    "clear opens a reward and gates gameplay without stopping time: " + step);
                var visible = ui.RewardCards.Where(card => card.Button.isActiveAndEnabled).ToArray();
                int expectedCount = step == 0 ? 3 : step < 4 ? 2 : 1;
                RewardCardValidation.Check(visible.Length == expectedCount && visible.All(card => card.Button.interactable) &&
                    game.RewardChoices.SequenceEqual(visible.Select(card => card.Definition)) &&
                    game.RewardChoices.Select(card => card.Id).Distinct().Count() == expectedCount, "UI shows the distinct offered cards only");
                RewardCardValidation.Check(game.RewardChoices.Contains(primary) == (step == 0) &&
                    game.RewardChoices.Contains(movement) == (step < 4) && game.RewardChoices.Contains(attack),
                    "each card is offered until its acquisition limit");
                foreach (RewardCardView card in visible)
                {
                    Text[] labels = card.Button.GetComponentsInChildren<Text>();
                    RewardCardValidation.Check(labels.Single(text => text.name == "Rarity").text == card.Rarity.ToString(), "card label matches its rarity");
                    RewardCardValidation.Check(labels.Single(text => text.name == "Title").text == card.Definition.Title &&
                        labels.Single(text => text.name == "Description").text == card.Definition.Description,
                        "card shows its title and effect in separate labels");
                    Color expected = new SerializedObject(ui).FindProperty(names[(int)card.Rarity] + "CardColor").colorValue;
                    RewardCardValidation.Check(card.Button.GetComponent<Image>().color == expected, "card color matches its rarity");
                }
                var offer = game.RewardChoices;
                UnityEngine.Random.State randomState = UnityEngine.Random.state;
                yield return null;
                RewardCardValidation.Check(ReferenceEquals(offer, game.RewardChoices) && randomState.Equals(UnityEngine.Random.state), "presentation refresh keeps the current request");
                if (step == 0)
                {
                    Capture("Choices-3", 1280, 720);
                    Capture("Choices-3-4x3", 1024, 768);
                }
                else if (step == 3) Capture("Choices-2", 1024, 768);
                long id = game.PendingRewardId;
                AugmentationBase selected = selections[step];
                int count = augmentation.GetAcquisitionCount(selected.Id);
                int health = player.HP, ammo = combat.CurrentAmmo;
                RewardCardValidation.Check(!game.TrySelectReward(previousRequest, selected), "stale request is rejected");
                if (step == 0)
                {
                    character.intValue = (int)AugmentationCharacter.Any;
                    playerSettings.ApplyModifiedPropertiesWithoutUndo();
                    RewardCardValidation.Check(!game.TrySelectReward(id, primary) && game.PendingRewardId == id &&
                        augmentation.GetAcquisitionCount(primary.Id) == 0, "selection revalidates class and leaves a failed request open");
                    character.intValue = (int)AugmentationCharacter.Soilder;
                    playerSettings.ApplyModifiedPropertiesWithoutUndo();
                }
                else if (step >= 4)
                    RewardCardValidation.Check(!game.TrySelectReward(id, movement), "selecting an unoffered card is rejected");
                ui.SelectReward(-1); ui.SelectReward(3);
                RewardCardValidation.Check(visible.All(card => card.Button.interactable), "invalid card indices cannot submit a choice");
                int index = Array.FindIndex(visible, card => card.Definition == selected);
                RewardCardValidation.Check(index >= 0, "scheduled test choice is offered");
                Click(index);
                RewardCardValidation.Check(augmentation.GetAcquisitionCount(selected.Id) == count + 1 &&
                    ui.RewardCards.All(card => !card.Button.interactable) && !game.TrySelectReward(id, selected), "one click applies exactly one card");
                RewardCardValidation.Check(player.HP == health && combat.CurrentAmmo == ammo, "selection preserves current health and ammo");
                for (int frame = 0; frame < 4; frame++) yield return null;
                RewardCardValidation.Check(game.State == StageState.BeforeStage && !ui.IsRewardVisible && game.IsGameplayEnabled,
                    "selected card returns to preparation and restores input: " + step);
                previousRequest = id;
            }
            RewardCardValidation.Check(game.Result == GameResult.Won && game.RewardChoices.Count == 0 && !game.IsChoosingReward && !ui.IsRewardVisible,
                "exhausting all three cards skips the final reward modal and completes the run");
            RewardCardValidation.Check(augmentation.GetAcquisitionCount(movement.Id) == 3 &&
                augmentation.GetAcquisitionCount(attack.Id) == 5 && augmentation.GetAcquisitionCount(primary.Id) == 1 &&
                Mathf.Approximately(stats.MoveSpeed, originalSpeed + 6f) && Mathf.Approximately(stats.AttackMultiplier, originalAttack + 0.5f),
                "capped purchases have the expected counts and cumulative stats");
            IEnumerator damageChecks = VerifyPrimaryDamage(player, combat, stats.AttackMultiplier);
            while (damageChecks.MoveNext()) yield return damageChecks.Current;

            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && stats.MoveSpeed == originalSpeed &&
                stats.AttackMultiplier == originalAttack && augmentation.GetAcquisitionCount(primary.Id) == 0,
                "new run starts with the character settings and no acquired cards");
            character.intValue = (int)AugmentationCharacter.Any;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            yield return ClearStage(game);
            RewardCardValidation.Check(game.RewardChoices.Count == 2 && !game.RewardChoices.Contains(primary),
                "another character cannot see a class-exclusive card even with its catalog connected");

            IEnumerator groupChecks = VerifyCriticalGroup(game, playerSettings, primary);
            while (groupChecks.MoveNext()) yield return groupChecks.Current;
        }

        private static IEnumerator VerifyCriticalGroup(GameManager game, SerializedObject playerSettings, AugmentationBase primary)
        {
            game.StopGame();
            playerSettings.Update();
            var commonCatalog = playerSettings.FindProperty("commonCatalog");
            var characterCatalog = playerSettings.FindProperty("characterCatalog");
            var originalCommon = commonCatalog.objectReferenceValue;
            var originalCharacter = characterCatalog.objectReferenceValue;
            var alternate = Instantiate(primary);
            var catalog = ScriptableObject.CreateInstance<AugmentationCatalog>();
            try
            {
                var alternateSettings = new SerializedObject(alternate);
                alternateSettings.FindProperty("id").stringValue = "validation_critical_alternate";
                alternateSettings.ApplyModifiedPropertiesWithoutUndo();
                var catalogSettings = new SerializedObject(catalog);
                var cards = catalogSettings.FindProperty("cards");
                cards.arraySize = 2;
                cards.GetArrayElementAtIndex(0).objectReferenceValue = primary;
                cards.GetArrayElementAtIndex(1).objectReferenceValue = alternate;
                catalogSettings.ApplyModifiedPropertiesWithoutUndo();
                commonCatalog.objectReferenceValue = null;
                characterCatalog.objectReferenceValue = catalog;
                playerSettings.FindProperty("character").intValue = (int)AugmentationCharacter.Soilder;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();

                RewardCardValidation.Check(game.TryStartStage(), "critical group validation starts a new run");
                yield return ClearStage(game);
                RewardCardValidation.Check(game.RewardChoices.Contains(primary) && game.RewardChoices.Contains(alternate),
                    "both cards in the critical group are offered before a purchase");
                RewardCardValidation.Check(game.TrySelectReward(game.PendingRewardId, primary), "impact rounds can be selected");
                for (int frame = 0; frame < 4; frame++) yield return null;
                RewardCardValidation.Check(game.TryStartStage(), "the next stage starts after impact rounds are selected");
                yield return ClearStage(game);
                RewardCardValidation.Check(game.State == StageState.BeforeStage && !game.IsChoosingReward && game.RewardChoices.Count == 0,
                    "the other card in the critical group is excluded for the rest of the run");
            }
            finally
            {
                game.StopGame();
                playerSettings.Update();
                commonCatalog.objectReferenceValue = originalCommon;
                characterCatalog.objectReferenceValue = originalCharacter;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                Destroy(catalog);
                Destroy(alternate);
            }
        }

        private static void ValidateMultiStatCard()
        {
            var target = new GameObject("Multi-stat card validation");
            var card = ScriptableObject.CreateInstance<StatAugmentation>();
            try
            {
                var stats = target.AddComponent<PlayerStat>();
                float speed = stats.MoveSpeed;
                int magazine = stats.MaxMagazine;
                var settings = new SerializedObject(card);
                var changes = settings.FindProperty("changes");
                changes.arraySize = 2;
                var first = changes.GetArrayElementAtIndex(0);
                var second = changes.GetArrayElementAtIndex(1);
                var firstStat = first.FindPropertyRelative("stat");
                var secondStat = second.FindPropertyRelative("stat");
                firstStat.enumValueIndex = Array.IndexOf(firstStat.enumNames, nameof(PlayerStat.MoveSpeed));
                secondStat.enumValueIndex = Array.IndexOf(secondStat.enumNames, nameof(PlayerStat.MaxMagazine));
                first.FindPropertyRelative("amount").floatValue = 2f;
                second.FindPropertyRelative("amount").floatValue = 0f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(!card.CanApply(target) && stats.MoveSpeed == speed && stats.MaxMagazine == magazine,
                    "one invalid entry makes the whole card ineligible without changing stats");

                second.FindPropertyRelative("amount").floatValue = 2.5f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(card.CanApply(target) && stats.MoveSpeed == speed && stats.MaxMagazine == magazine,
                    "multi-stat eligibility is read-only");
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == speed + 2f && stats.MaxMagazine == magazine + 3,
                    "one card applies both entries and rounds integer stats");
            }
            finally
            {
                Destroy(card);
                Destroy(target);
            }
        }

        private static IEnumerator ClearStage(GameManager game)
        {
            for (int frame = 0; frame < 25 && game.State == StageState.OnStage; frame++)
            {
                foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.GetComponent<Mortal>().Dead();
                yield return null;
            }
            yield return null;
            yield return null;
        }

        private IEnumerator VerifyPrimaryDamage(PlayerMortal player, PlayerCombat combat, float attackMultiplier)
        {
            var primary = (SoilderPrimaryFireAction)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var data = primary.Attack.Data;
            var view = combat.AimCamera.GetComponent<PlayerCamera>();
            var aim = player.GetComponent<PlayerAim>();
            Vector3 previousPosition = player.transform.position;
            view.enabled = false;
            aim.enabled = false;
            player.transform.position = new Vector3(1000f, 1000f, 1000f);
            Vector3 muzzle = primary.Origin.position;
            view.transform.SetPositionAndRotation(muzzle - Vector3.forward * 5f, Quaternion.identity);
            var target = new GameObject("Reward Damage Target");
            target.transform.position = muzzle + Vector3.forward * 4f;
            target.AddComponent<BoxCollider>().size = Vector3.one;
            var enemy = target.AddComponent<Combatant>();
            enemy.Mortal.TryInitializeHealth(200);
            var hitbox = target.AddComponent<Hitbox>();
            Physics.SyncTransforms();
            float damage = data.Damage * attackMultiplier + 5f;
            RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "normal shot is accepted");
            yield return null;
            RewardCardValidation.Check(enemy.Mortal.HP == 200 - (int)Math.Round(damage, MidpointRounding.AwayFromZero),
                "a real normal hit adds fixed damage after scaling");
            yield return new WaitForSeconds(0.35f);
            var hitboxSettings = new SerializedObject(hitbox);
            hitboxSettings.FindProperty("isCritical").boolValue = true;
            hitboxSettings.ApplyModifiedPropertiesWithoutUndo();
            enemy.Mortal.TryRestoreHealth(200);
            RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "critical shot is accepted");
            yield return null;
            RewardCardValidation.Check(enemy.Mortal.HP == 200 - (int)Math.Round(damage * 1.5f, MidpointRounding.AwayFromZero) &&
                data.CriticalMultiplier == 2f && data.Damage == 30f, "a real critical hit uses 1.5 and leaves the shared attack asset intact");
            Destroy(target);
            player.transform.position = previousPosition;
            aim.enabled = true;
            view.enabled = true;
        }

        private void Click(int index)
        {
            Canvas.ForceUpdateCanvases();
            var button = ui.RewardCards[index].Button;
            var rect = (RectTransform)button.transform;
            var click = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(click, hits);
            RewardCardValidation.Check(hits.Count > 0 && hits[0].gameObject == button.gameObject, "card is the top raycast target at its center: " + index);
            click.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, click, ExecuteEvents.pointerClickHandler);
        }

        private void Capture(string name, int width, int height)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            const string folder = "Logs/Augmentation_20261128/Screenshots";
            Directory.CreateDirectory(folder);
            Camera camera = FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            Canvas canvas = ui.Canvas;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                scaler.enabled = false;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + 0.1f;
                canvas.scaleFactor = Mathf.Sqrt(width / 1280f * height / 720f);
                Canvas.ForceUpdateCanvases();
                Text title = (Text)new SerializedObject(ui).FindProperty("rewardTitle").objectReferenceValue;
                Rect titleBounds = ScreenBounds(title.rectTransform, camera);
                var cardBounds = new List<Rect>();
                foreach (RewardCardView card in ui.RewardCards)
                {
                    if (!card.Button.isActiveAndEnabled) continue;
                    Text[] labels = card.Button.GetComponentsInChildren<Text>();
                    Text rarity = labels.Single(text => text.name == "Rarity");
                    Text cardTitle = labels.Single(text => text.name == "Title");
                    Text description = labels.Single(text => text.name == "Description");
                    Rect bounds = ScreenBounds((RectTransform)card.Button.transform, camera);
                    Rect rarityBounds = ScreenBounds(rarity.rectTransform, camera);
                    Rect cardTitleBounds = ScreenBounds(cardTitle.rectTransform, camera);
                    Rect descriptionBounds = ScreenBounds(description.rectTransform, camera);
                    RewardCardValidation.Check(rarity.fontSize < cardTitle.fontSize && rarityBounds.xMin > bounds.center.x &&
                        rarityBounds.xMax <= bounds.xMax && rarityBounds.yMin >= cardTitleBounds.yMax - 0.5f &&
                        rarityBounds.yMax <= bounds.yMax, "rarity sits above the title in the upper-right corner");
                    RewardCardValidation.Check(Mathf.Abs(cardTitleBounds.center.x - bounds.center.x) < 0.5f &&
                        descriptionBounds.yMax < cardTitleBounds.yMin, "title is centered above the description");
                    RewardCardValidation.Check(labels.All(label => label.preferredHeight <= label.rectTransform.rect.height + 0.5f),
                        $"card text fits at {name}: {card.Definition.Id}");
                    RewardCardValidation.Check(bounds.xMin >= 0f && bounds.yMin >= 0f && bounds.xMax <= width && bounds.yMax <= height, "render keeps card on screen: " + name);
                    RewardCardValidation.Check(!bounds.Overlaps(titleBounds) && cardBounds.All(other => !other.Overlaps(bounds)), "cards do not cover the title or each other: " + name);
                    cardBounds.Add(bounds);
                }
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(folder + "/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                scaler.enabled = true;
                target.Release(); Destroy(target); Destroy(pixels);
            }
        }

        private static Rect ScreenBounds(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
