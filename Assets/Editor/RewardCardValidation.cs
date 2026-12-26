using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
            var precision = exclusive.Cards.Single(card => card.Id == "rare_primary_fire_critical_damage");
            RewardCardValidation.Check(movement is StatAugmentation && attack is StatAugmentation && primary is ActionDamageAugmentation,
                "saved catalogs resolve the migrated cards with their concrete types");
            RewardCardValidation.Check(movement.Title == "하체 프레임 강화", "saved movement card has the updated display title");
            RewardCardValidation.Check(movement.MaxAcquisitions == 0 && attack.MaxAcquisitions == 0 && primary.MaxAcquisitions == 1,
                "movement and attack power use stat requirements while impact rounds keep their one-purchase limit");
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

            // Keep the original UI regression deterministic while the production pool grows.
            var originalCommonCards = CreateCatalog(movement, attack);
            var originalSoilderCards = CreateCatalog(primary);
            playerSettings.FindProperty("commonCatalog").objectReferenceValue = originalCommonCards;
            playerSettings.FindProperty("characterCatalog").objectReferenceValue = originalSoilderCards;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            for (int i = 0; i < 3; i++) yield return null;
            RewardCardValidation.Check(!ui.IsRewardVisible && game.State == StageState.BeforeStage, "preparation hides all reward cards");
            string[] names = { "common", "rare", "epic", "unique" };
            long previousRequest = 0;
            for (int step = 0; step < selections.Length; step++)
            {
                RewardCardValidation.Check(game.TryStartStage(), "stage starts: " + step);
                if (selections[step] == null)
                {
                    player.TakeDamage(7, null);
                    PlayerActionValidationUtility.Set(combat, "currentAmmo", combat.MaxAmmo - 1);
                }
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
                    "cards are offered until their stat or acquisition limit");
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
            RewardCardValidation.Check(player.HP == stats.MaxHealth && combat.CurrentAmmo == combat.MaxAmmo,
                "the final stage also restores resources when no reward is eligible");
            RewardCardValidation.Check(augmentation.GetAcquisitionCount(movement.Id) == 3 &&
                augmentation.GetAcquisitionCount(attack.Id) == 5 && augmentation.GetAcquisitionCount(primary.Id) == 1 &&
                Mathf.Approximately(stats.MoveSpeed, 12f) && Mathf.Approximately(stats.AttackMultiplier, 1.5f),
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

            IEnumerator groupChecks = VerifyCriticalGroup(game, playerSettings, primary, precision);
            while (groupChecks.MoveNext()) yield return groupChecks.Current;

            playerSettings.Update();
            playerSettings.FindProperty("commonCatalog").objectReferenceValue = common;
            playerSettings.FindProperty("characterCatalog").objectReferenceValue = exclusive;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            Destroy(originalCommonCards);
            Destroy(originalSoilderCards);
            IEnumerator addedChecks = VerifyAddedCards(game, player, combat, augmentation, common, exclusive, primary, precision);
            while (addedChecks.MoveNext()) yield return addedChecks.Current;

            IEnumerator statChecks = VerifyStatRequirements(game, augmentation, playerSettings, common);
            while (statChecks.MoveNext()) yield return statChecks.Current;

            IEnumerator refillChecks = VerifyAugmentationRefill(game, player, stats, combat, playerSettings, common, exclusive);
            while (refillChecks.MoveNext()) yield return refillChecks.Current;
        }

        private static AugmentationCatalog CreateCatalog(params AugmentationBase[] definitions)
        {
            var catalog = ScriptableObject.CreateInstance<AugmentationCatalog>();
            var settings = new SerializedObject(catalog);
            var cards = settings.FindProperty("cards");
            cards.arraySize = definitions.Length;
            for (int i = 0; i < definitions.Length; i++)
                cards.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            settings.ApplyModifiedPropertiesWithoutUndo();
            return catalog;
        }

        private static IEnumerator VerifyAugmentationRefill(GameManager game, PlayerMortal player, PlayerStat stats, PlayerCombat combat,
            SerializedObject playerSettings, AugmentationCatalog common, AugmentationCatalog soilder)
        {
            var healthCard = common.Cards.Single(card => card.Id == "common_max_health");
            var magazineCard = soilder.Cards.Single(card => card.Id == "common_magazine_capacity");
            var catalog = CreateCatalog(healthCard, magazineCard);
            game.StopGame();
            playerSettings.Update();
            var commonProperty = playerSettings.FindProperty("commonCatalog");
            var characterProperty = playerSettings.FindProperty("characterCatalog");
            try
            {
                commonProperty.objectReferenceValue = catalog;
                characterProperty.objectReferenceValue = null;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();

                foreach (var (card, extraHealth, extraAmmo) in new[] { (healthCard, 25, 0), (magazineCard, 0, 5) })
                {
                    RewardCardValidation.Check(game.TryStartStage(), "resource reward fixture starts a stage");
                    int maxHealth = stats.MaxHealth, maxAmmo = combat.MaxAmmo;
                    player.TakeDamage(7, null);
                    int health = player.HP, ammo = maxAmmo - 1;
                    PlayerActionValidationUtility.Set(combat, "currentAmmo", ammo);
                    yield return ClearStage(game);
                    RewardCardValidation.Check(game.IsChoosingReward && player.HP == maxHealth && combat.CurrentAmmo == maxAmmo,
                        "the clear fills both resources before a reward is selected");

                    // Give both resources a deficit so a refill of the unrelated resource is detectable.
                    player.TryRestoreHealth(health);
                    PlayerActionValidationUtility.Set(combat, "currentAmmo", ammo);
                    int expectedHealth = extraHealth > 0 ? maxHealth + extraHealth : health;
                    int expectedAmmo = extraAmmo > 0 ? maxAmmo + extraAmmo : ammo;
                    RewardCardValidation.Check(game.TrySelectReward(game.PendingRewardId, card) && stats.MaxHealth == maxHealth + extraHealth &&
                        combat.MaxAmmo == maxAmmo + extraAmmo && player.HP == expectedHealth && combat.CurrentAmmo == expectedAmmo,
                        "selecting " + card.Id + " immediately fills only the increased resource");
                    for (int frame = 0; frame < 4; frame++) yield return null;
                    RewardCardValidation.Check(game.State == StageState.BeforeStage && player.HP == expectedHealth &&
                        combat.CurrentAmmo == expectedAmmo, "entering preparation preserves the resources set by " + card.Id);
                }
            }
            finally
            {
                game.StopGame();
                playerSettings.Update();
                commonProperty.objectReferenceValue = common;
                characterProperty.objectReferenceValue = soilder;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                Destroy(catalog);
            }
        }

        private static IEnumerator VerifyCriticalGroup(GameManager game, SerializedObject playerSettings,
            AugmentationBase primary, AugmentationBase alternate)
        {
            game.StopGame();
            playerSettings.Update();
            var commonCatalog = playerSettings.FindProperty("commonCatalog");
            var characterCatalog = playerSettings.FindProperty("characterCatalog");
            var originalCommon = commonCatalog.objectReferenceValue;
            var originalCharacter = characterCatalog.objectReferenceValue;
            var catalog = CreateCatalog(primary, alternate);
            try
            {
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
            }
        }

        private IEnumerator VerifyAddedCards(GameManager game, PlayerMortal player, PlayerCombat combat,
            PlayerAugmentation augmentation, AugmentationCatalog common, AugmentationCatalog soilder,
            AugmentationBase impact, AugmentationBase precision)
        {
            var reload = common.Cards.Single(card => card.Id == "common_reload_speed");
            var dash = common.Cards.Single(card => card.Id == "common_dash_distance");
            var health = common.Cards.Single(card => card.Id == "common_max_health");
            var speed = common.Cards.Single(card => card.Id == "rare_attack_speed");
            RewardCardValidation.Check(speed.Title == "합성 아드레날린", "attack speed card uses the Synthetic Adrenaline display title");
            var penetration = soilder.Cards.Single(card => card.Id == "rare_primary_fire_penetration");
            const int cardCount = 21;
            RewardCardValidation.Check(common.Cards.Count == 10 && soilder.Cards.Count == 11 &&
                common.Cards.Concat(soilder.Cards).All(card => card.name == card.Id),
                "saved scene catalogs contain twenty-one cards, with matching asset names and IDs");

            var stats = player.GetComponent<PlayerStat>();
            foreach (var (stat, maximum) in new (PlayerStatType, double)[]
            {
                (PlayerStatType.MoveSpeed, 12), (PlayerStatType.AttackMultiplier, 1.5),
                (PlayerStatType.MaxHealth, 300), (PlayerStatType.MaxStamina, 125), (PlayerStatType.AttackSpeed, 1.5),
                (PlayerStatType.MaxMagazine, 40), (PlayerStatType.ReloadSpeedMultiplier, 2), (PlayerStatType.DashDistance, 11)
            })
                RewardCardValidation.Check(stats.TryGetAugmentationMaximum(stat, out double cap) && cap == maximum,
                    "saved PlayerStat exposes the augmentation maximum for " + stat);
            foreach (var (stat, minimum) in new (PlayerStatType, double)[]
            {
                (PlayerStatType.MoveSpeed, 4), (PlayerStatType.MaxHealth, 50), (PlayerStatType.MaxMagazine, 20),
                (PlayerStatType.DashDistance, 3), (PlayerStatType.PrimaryFireSpreadOffset, -2)
            })
                RewardCardValidation.Check(stats.TryGetAugmentationMinimum(stat, out double floor) && floor == minimum,
                    "saved PlayerStat exposes the augmentation minimum for " + stat);
            RewardCardValidation.Check(game.TryStartStage(), "start a fresh run with the saved full catalogs");
            float originalReload = stats.ReloadSpeedMultiplier, originalDash = stats.DashDistance;
            float originalSpeed = stats.AttackSpeed, attackMultiplier = stats.AttackMultiplier;
            int originalMaxHealth = stats.MaxHealth;
            var tryApply = (Func<AugmentationBase, bool>)typeof(PlayerAugmentation)
                .GetMethod("TryApply", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<AugmentationBase, bool>), augmentation);
            var draw = (Func<RewardRarityChances, int, AugmentationBase[]>)typeof(PlayerAugmentation)
                .GetMethod("DrawRewards", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<RewardRarityChances, int, AugmentationBase[]>), augmentation);
            var chances = new RewardRarityChances();
            RewardCardValidation.Check(draw(chances, cardCount).Length == cardCount, "all twenty-one saved cards are initially eligible for Soilder");
            foreach (var (card, purchases) in new[] { (reload, 5), (dash, 4), (health, 8), (speed, 5) })
            {
                RewardCardValidation.Check(card.MaxAcquisitions == 0 && card.CanApply(player.gameObject), "saved stat card has no acquisition limit: " + card.Id);
                for (int i = 0; i < purchases; i++)
                    RewardCardValidation.Check(tryApply(card), "repeat acquisition succeeds within the stat cap: " + card.Id);
                RewardCardValidation.Check(!tryApply(card) && augmentation.GetAcquisitionCount(card.Id) == purchases &&
                    !draw(chances, cardCount).Contains(card), "a card exceeding its stat cap cannot apply or appear: " + card.Id);
            }
            RewardCardValidation.Check(stats.ReloadSpeedMultiplier == 2f &&
                stats.DashDistance == 11f && stats.AttackSpeed == 1.5f &&
                stats.MaxHealth == 300 && player.HP == stats.MaxHealth,
                "stat cards reach their exact caps and a max health increase heals immediately");
            var hydraulic = common.Cards.Single(card => card.Id == "rare_hydraulic_dash");
            RewardCardValidation.Check(!draw(chances, cardCount).Contains(hydraulic) && !tryApply(hydraulic) && stats.MoveSpeed == 6f,
                "kinetic booster and hydraulic dash share one cap and a blocked card preserves the other stat");

            const int penetrationPurchases = 4;
            RewardCardValidation.Check(penetration.MaxAcquisitions == 0, "saved penetration rounds have no acquisition limit");
            for (int i = 0; i < penetrationPurchases; i++)
                RewardCardValidation.Check(tryApply(penetration), "penetration rounds can be acquired again");
            RewardCardValidation.Check(augmentation.GetAcquisitionCount(penetration.Id) == penetrationPurchases &&
                draw(chances, cardCount).Contains(penetration), "penetration rounds remain eligible beyond the former limit");
            RewardCardValidation.Check(precision.MaxAcquisitions == 1 && tryApply(precision) && !tryApply(precision) &&
                augmentation.GetAcquisitionCount(precision.Id) == 1 && !draw(chances, cardCount).Contains(precision),
                "precision rounds keep their one-purchase limit");
            RewardCardValidation.Check(!tryApply(impact) && !draw(chances, cardCount).Contains(impact),
                "precision rounds exclude impact rounds for the run");

            var hitscan = (HitscanAttack)((PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire)).Attack;
            var data = (HitscanAttackData)hitscan.Data;
            int basePenetration = data.EnemyPenetrationCount;
            IEnumerator shots = VerifyPrimaryDamage(player, combat, attackMultiplier, -5f, 2.5f, basePenetration + penetrationPurchases + 1);
            while (shots.MoveNext()) yield return shots.Current;
            RewardCardValidation.Check(data.EnemyPenetrationCount == basePenetration &&
                Mathf.Approximately(combat.GetAction(PlayerActionSlot.PrimaryFire).SpeedMultiplier, 1.5f),
                "combat uses the boosted attack speed and the shared penetration stays unchanged");
            RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.Reload), "boosted reload can start after firing");
            yield return null;
            float reloadTime = stats.ReloadDuration / stats.ReloadSpeedMultiplier;
            RewardCardValidation.Check(combat.IsReloading && Mathf.Abs(combat.ReloadRemaining - reloadTime) <= 2f * Time.deltaTime,
                "reload work uses the boosted reload speed");
            player.TakeDamage(7, null);
            yield return ClearStage(game);
            RewardCardValidation.Check(player.HP == stats.MaxHealth && game.IsChoosingReward,
                "the stage clear recovers to the boosted maximum before reward selection");

            stats.PrimaryFireSpreadOffset = -2f;
            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && stats.MaxHealth == originalMaxHealth && player.HP == originalMaxHealth &&
                stats.ReloadSpeedMultiplier == originalReload && stats.AttackSpeed == originalSpeed && stats.DashDistance == originalDash &&
                stats.PrimaryFireSpreadOffset == 0f && draw(chances, cardCount).Length == cardCount,
                "the new run restores base stats, HP cap and all card eligibility");
            shots = VerifyPrimaryDamage(player, combat, attackMultiplier, 0f, data.CriticalMultiplier, basePenetration + 1);
            while (shots.MoveNext()) yield return shots.Current;

            IEnumerator newCards = VerifyNewCards(game, player, combat, common, soilder, tryApply, () => draw(chances, cardCount));
            while (newCards.MoveNext()) yield return newCards.Current;
            var debugInvincibility = typeof(PlayerMortal).GetProperty("DebugInvincibility", BindingFlags.Instance | BindingFlags.NonPublic);
            bool previousInvincibility = (bool)debugInvincibility.GetValue(player);
            debugInvincibility.SetValue(player, true);
            try
            {
                IEnumerator empChecks = VerifyEmpGrenade(game, combat, soilder, tryApply, () => draw(chances, cardCount));
                while (empChecks.MoveNext()) yield return empChecks.Current;
            }
            finally { debugInvincibility.SetValue(player, previousInvincibility); }
            VerifyAdditionalStatCards(player, combat, common, soilder, tryApply, () => draw(chances, cardCount));
            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && stats.MaxMagazine == 30 && stats.MaxStamina == 100f &&
                stats.MoveSpeed == 6f && stats.DashDistance == 5f && stats.ReloadSpeedMultiplier == 1f &&
                stats.MaxHealth == originalMaxHealth && draw(chances, cardCount).Length == cardCount,
                "new run resets the added stats and restores all saved cards to the pool");
        }

        private static void VerifyAdditionalStatCards(PlayerMortal player, PlayerCombat combat,
            AugmentationCatalog common, AugmentationCatalog soilder, Func<AugmentationBase, bool> tryApply,
            Func<AugmentationBase[]> draw)
        {
            var stats = player.GetComponent<PlayerStat>();
            var stamina = player.GetComponent<PlayerStamina>();
            var magazine = soilder.Cards.Single(card => card.Id == "common_magazine_capacity");
            var staminaCard = common.Cards.Single(card => card.Id == "common_max_stamina");
            var hydraulic = common.Cards.Single(card => card.Id == "rare_hydraulic_dash");
            var feed = soilder.Cards.Single(card => card.Id == "rare_quick_feed");
            var heavy = common.Cards.Single(card => card.Id == "rare_heavyweight_tuning");
            foreach (AugmentationBase card in new[] { magazine, staminaCard, hydraulic, feed, heavy })
                RewardCardValidation.Check(card is StatAugmentation && card.MaxAcquisitions == 0 && draw().Contains(card),
                    "new stat card is eligible and uses stat limits: " + card.Id);

            RewardCardValidation.Check(tryApply(magazine) && combat.MaxAmmo == 35 && combat.CurrentAmmo == 35 &&
                tryApply(magazine) && combat.MaxAmmo == 40 && combat.CurrentAmmo == 40 &&
                !draw().Contains(magazine) && !tryApply(magazine), "each magazine increase immediately fills the magazine up to its limit");
            float currentStamina = stamina.Current;
            RewardCardValidation.Check(tryApply(staminaCard) && stamina.Max == 125f && stamina.Current == currentStamina &&
                !draw().Contains(staminaCard) && !tryApply(staminaCard), "stamina capacity reaches 125 without an instant refill");
            RewardCardValidation.Check(tryApply(hydraulic) && stats.DashDistance == 8f && stats.MoveSpeed == 5f &&
                tryApply(hydraulic) && stats.DashDistance == 11f && stats.MoveSpeed == 4f &&
                !draw().Contains(hydraulic) && !tryApply(hydraulic), "hydraulic dash allows two acquisitions up to its stat boundaries");

            stats.MoveSpeed = 4.5f;
            stats.DashDistance = 5f;
            var offers = draw();
            RewardCardValidation.Check(!offers.Contains(hydraulic) && !offers.Contains(heavy) &&
                !tryApply(hydraulic) && !tryApply(heavy) && stats.MoveSpeed == 4.5f && stats.DashDistance == 5f,
                "hydraulic dash and heavyweight tuning share the movement speed minimum");

            stats.MaxMagazine = 30;
            PlayerActionValidationUtility.Set(combat, "currentAmmo", 30);
            RewardCardValidation.Check(tryApply(feed) && stats.MaxMagazine == 25 && combat.CurrentAmmo == 25 &&
                Mathf.Approximately(stats.ReloadSpeedMultiplier, 1.4f) && tryApply(feed) &&
                stats.MaxMagazine == 20 && Mathf.Approximately(stats.ReloadSpeedMultiplier, 1.8f) &&
                !draw().Contains(feed) && !tryApply(feed), "quick feed applies both changes up to the capacity and reload limits");
            stats.MaxMagazine = 30;
            RewardCardValidation.Check(combat.CurrentAmmo == 20, "restoring capacity does not recover rounds removed by quick feed");

            stats.MoveSpeed = 6f;
            stats.DashDistance = 5f;
            RewardCardValidation.Check(tryApply(heavy) && stats.MaxHealth == 150 && player.HP == 150 &&
                stats.MoveSpeed == 4f && stats.DashDistance == 3.5f && !draw().Contains(heavy) && !tryApply(heavy),
                "heavyweight tuning heals to its new maximum HP and stops at the mobility floor");
            foreach (var (health, move, dash) in new[] { (251, 6f, 5f), (100, 5.9f, 5f), (100, 6f, 4.4f) })
            {
                stats.MaxHealth = health;
                stats.MoveSpeed = move;
                stats.DashDistance = dash;
                RewardCardValidation.Check(!tryApply(heavy) && !draw().Contains(heavy) && stats.MaxHealth == health &&
                    stats.MoveSpeed == move && stats.DashDistance == dash, "each shared stat limit independently blocks heavyweight tuning");
            }
        }

        private static IEnumerator VerifyNewCards(GameManager game, PlayerMortal player, PlayerCombat combat,
            AugmentationCatalog common, AugmentationCatalog soilder, Func<AugmentationBase, bool> tryApply,
            Func<AugmentationBase[]> draw)
        {
            var lightweight = common.Cards.Single(card => card.Id == "rare_lightweight_tuning");
            var rifling = soilder.Cards.Single(card => card.Id == "rare_primary_fire_spread_offset");
            var wide = soilder.Cards.Single(card => card.Id == "epic_grenade_explosion_radius");
            var focused = soilder.Cards.Single(card => card.Id == "epic_grenade_focused_blast");
            var fuse = soilder.Cards.Single(card => card.Id == "epic_grenade_short_fuse");
            var stats = player.GetComponent<PlayerStat>();
            var skill = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.Skill1);
            var attack = (ProjectileAttack)skill.Attack;
            RewardCardValidation.Check(lightweight is StatAugmentation && rifling is StatAugmentation,
                "lightweight tuning and rifling use the saved stat card type");
            RewardCardValidation.Check(wide is SoilderGrenadeExplosionAugmentation && focused is SoilderGrenadeExplosionAugmentation &&
                wide.Rarity == RewardRarity.Epic && focused.Rarity == RewardRarity.Epic &&
                wide.ExclusiveGroup == "skill1_grenade_explosion" && focused.ExclusiveGroup == wide.ExclusiveGroup &&
                wide.MaxAcquisitions == 1 && focused.MaxAcquisitions == 1,
                "both saved Epic explosion cards use the same class, exclusive group and one-acquisition limit");

            foreach (var (maxHealth, moveSpeed, dashDistance) in new[] { (74, 10f, 9.5f), (75, 11f, 9.5f), (75, 10f, 10f) })
            {
                stats.MaxHealth = maxHealth;
                stats.MoveSpeed = moveSpeed;
                stats.DashDistance = dashDistance;
                RewardCardValidation.Check(!draw().Contains(lightweight) && !tryApply(lightweight) &&
                    stats.MaxHealth == maxHealth && stats.MoveSpeed == moveSpeed && stats.DashDistance == dashDistance,
                    "each shared stat limit independently prevents all three lightweight tuning changes");
            }
            stats.DashDistance = 9.5f;
            player.TryRestoreHealth(75);
            RewardCardValidation.Check(draw().Contains(lightweight) && tryApply(lightweight) &&
                stats.MaxHealth == 50 && player.HP == 50 && stats.MoveSpeed == 12f && stats.DashDistance == 11f,
                "lightweight tuning reaches all three boundaries and clamps current HP");

            RewardCardValidation.Check(tryApply(rifling) && stats.PrimaryFireSpreadOffset == -1f &&
                tryApply(rifling) && stats.PrimaryFireSpreadOffset == -2f &&
                !draw().Contains(rifling) && !tryApply(rifling),
                "rifling reduces the spread offset twice and stops at minus two degrees");

            var primary = (SoilderPrimaryFireAction)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var rifle = (HitscanAttack)primary.Attack;
            var rifleData = (HitscanAttackData)rifle.Data;
            yield return new WaitForSeconds(rifleData.SpreadResetDelay);
            for (int shot = 0; shot < rifleData.SpreadStartShot; shot++)
            {
                RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "the rifle accepts a shot with the rifling card");
                yield return new WaitForSeconds(primary.RecoveryTime / primary.SpeedMultiplier + 2f * Time.deltaTime);
            }
            RewardCardValidation.Check(Mathf.Approximately(rifle.LastSpreadAngle, 1f) && rifleData.SpreadAngle == 3f,
                "two rifling cards reduce actual rifle spread to one degree and preserve the asset's three degrees");

            skill.enabled = false;
            AugmentationBase[] offered = draw();
            RewardCardValidation.Check(new[] { wide, focused, fuse }.All(card => !offered.Contains(card) && !tryApply(card)),
                "all grenade cards require an enabled target action");
            skill.enabled = true;
            RewardCardValidation.Check(fuse is SoilderGrenadeFuseAugmentation && fuse.Rarity == RewardRarity.Epic,
                "the short fuse card uses its saved Epic type");

            var attackData = (ProjectileAttackData)attack.Data;
            float baseDamage = attackData.Damage, baseRadiusMultiplier = attackData.ExplosionRadiusMultiplier;
            foreach (var (selected, excluded, radius, multiplier) in new[] { (wide, focused, 6f, 0.75f), (focused, wide, 3f, 1.3f) })
            {
                offered = draw();
                RewardCardValidation.Check(offered.Contains(selected) && offered.Contains(excluded) && tryApply(selected),
                    "both explosion cards are initially offered and this variant can be acquired: " + selected.Id);
                offered = draw();
                RewardCardValidation.Check(!offered.Contains(selected) && !offered.Contains(excluded) &&
                    !tryApply(selected) && !tryApply(excluded), "the acquired variant excludes the other and cannot repeat: " + selected.Id);
                RewardCardValidation.Check(offered.Contains(fuse) && tryApply(fuse) && !tryApply(fuse) && !draw().Contains(fuse),
                    "short fuse can be picked once with this variant: " + selected.Id);
                yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
                float damage = baseDamage * stats.AttackMultiplier * multiplier;
                IEnumerator blast = VerifyGrenadeBlast(combat, attack, radius, damage);
                while (blast.MoveNext()) yield return blast.Current;
                RewardCardValidation.Check(attackData.Damage == baseDamage && attackData.ExplosionRadiusMultiplier == baseRadiusMultiplier,
                    "the blast uses the action modifiers and leaves shared attack data intact");

                game.StopGame();
                RewardCardValidation.Check(game.TryStartStage() && stats.PrimaryFireSpreadOffset == 0f,
                    "the next run starts with the base spread offset");
                offered = draw();
                RewardCardValidation.Check(new[] { wide, focused, fuse, lightweight, rifling }.All(offered.Contains),
                    "the next run restores both members of the explosion group and the other cards");
            }

            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.Skill1), "Skill1 launches after starting a new run");
            yield return null;
            var grenade = (ProjectileGrenade)attack.LastProjectile;
            RewardCardValidation.Check(grenade.IsActive && Mathf.Approximately(grenade.ExplosionRadius, 4f) &&
                Mathf.Approximately(grenade.EffectiveLifeTime, 2.5f) && grenade.AttackInfo.Damage.Damage == baseDamage,
                "a new run restores the base radius, fuse and damage on the next launch");
            grenade.Despawn();
        }

        private static IEnumerator VerifyEmpGrenade(GameManager game, PlayerCombat combat,
            AugmentationCatalog soilder, Func<AugmentationBase, bool> tryApply, Func<AugmentationBase[]> draw)
        {
            var emp = soilder.Cards.Single(card => card.Id == "epic_grenade_emp");
            var wide = soilder.Cards.Single(card => card.Id == "epic_grenade_explosion_radius");
            var focused = soilder.Cards.Single(card => card.Id == "epic_grenade_focused_blast");
            var fuse = soilder.Cards.Single(card => card.Id == "epic_grenade_short_fuse");
            var damageCard = soilder.Cards.Single(card => card.Id == "rare_grenade_damage");
            var skill = (SoilderSkill1Action)combat.GetAction(PlayerActionSlot.Skill1);
            var attack = (ProjectileAttack)skill.Attack;
            var tacticalData = attack.Data;
            var augmentation = combat.GetComponent<PlayerAugmentation>();
            var stats = combat.GetComponent<PlayerStat>();
            RewardCardValidation.Check(emp is SoilderEmpGrenadeAugmentation && emp.Rarity == RewardRarity.Epic &&
                emp.Character == AugmentationCharacter.Soilder && emp.MaxAcquisitions == 1 &&
                emp.ExclusiveGroup == "skill1_grenade_change", "EMP uses the saved card metadata");
            RewardCardValidation.Check(damageCard is ActionDamageAugmentation && damageCard.Rarity == RewardRarity.Rare &&
                damageCard.Character == AugmentationCharacter.Soilder && damageCard.MaxAcquisitions == 3 &&
                string.IsNullOrEmpty(damageCard.ExclusiveGroup), "grenade damage card uses the saved Rare metadata and three-purchase limit");
            skill.enabled = false;
            RewardCardValidation.Check(!draw().Contains(emp) && !tryApply(emp), "EMP requires an enabled grenade action");
            RewardCardValidation.Check(!draw().Contains(damageCard) && !tryApply(damageCard), "grenade damage requires an enabled attack action");
            skill.enabled = true;
            RewardCardValidation.Check(draw().Contains(emp) && tryApply(emp) && !tryApply(emp) && !draw().Contains(emp),
                "EMP is offered and can be acquired once per run");
            RewardCardValidation.Check(attack.Data.Damage == 30f && attack.Data.CrowdControl.Type == CrowdControlType.Stun &&
                attack.Data.CrowdControl.Duration == 1.5f && tacticalData.Damage == 60f && tacticalData.CrowdControl.Duration == 0f,
                "EMP switches attack data to lower damage and stun without editing the tactical asset");
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            IEnumerator blast = VerifyGrenadeBlast(combat, attack, 4f, 30, 2.5f, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;

            RewardCardValidation.Check(tryApply(wide) && tryApply(fuse), "explosion and fuse cards can follow EMP");
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 6f, 22.5f, 1.5f, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;
            for (int count = 1; count <= 3; count++)
                RewardCardValidation.Check(draw().Contains(damageCard) && tryApply(damageCard) &&
                    augmentation.GetAcquisitionCount(damageCard.Id) == count, "the grenade damage card is available after EMP: " + count);
            RewardCardValidation.Check(!draw().Contains(damageCard) && !tryApply(damageCard),
                "the grenade damage card cannot be acquired a fourth time");
            stats.AttackMultiplier = 1.5f;
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 6f, 78.75f, 1.5f, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;

            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && attack.Data == tacticalData && draw().Contains(emp) &&
                draw().Contains(damageCard) && augmentation.GetAcquisitionCount(damageCard.Id) == 0,
                "a new run restores tactical data and card eligibility");
            RewardCardValidation.Check(tryApply(focused) && tryApply(fuse) && tryApply(damageCard),
                "the damage card is compatible with tactical grenade core upgrades");
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 3f, 93, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;
            RewardCardValidation.Check(tryApply(emp), "previous explosion, fuse and damage cards remain compatible with EMP");
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 3f, 54, 1.5f, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;

            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && tryApply(focused) && tryApply(emp),
                "focused EMP can be acquired without a fixed damage card");
            stats.AttackMultiplier = 1.5f;
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 3f, 58.5f, 2.5f, 1.5f);
            while (blast.MoveNext()) yield return blast.Current;

            game.StopGame();
            RewardCardValidation.Check(game.TryStartStage() && attack.Data == tacticalData,
                "the next run restores the original attack again");
            yield return new WaitForSeconds(skill.CooldownRemaining + Time.deltaTime);
            blast = VerifyGrenadeBlast(combat, attack, 4f, 60, 2.5f);
            while (blast.MoveNext()) yield return blast.Current;
        }

        private static IEnumerator VerifyGrenadeBlast(PlayerCombat combat, ProjectileAttack attack, float radius, float damage,
            float fuse = 1.5f, float duration = 0f)
        {
            RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.Skill1), "the upgraded Skill1 launches a grenade");
            yield return null;
            var grenade = (ProjectileGrenade)attack.LastProjectile;
            RewardCardValidation.Check(grenade != null && grenade.IsActive && Mathf.Approximately(grenade.ExplosionRadius, radius) &&
                Mathf.Approximately(grenade.AttackInfo.Damage.Damage, damage) && Mathf.Approximately(grenade.EffectiveLifeTime, fuse) &&
                Mathf.Approximately(grenade.AttackInfo.Damage.CrowdControl.Duration, duration) &&
                (duration <= 0f || grenade.AttackInfo.Damage.CrowdControl.Type == CrowdControlType.Stun) &&
                grenade.MaxLifeTime == 2.5f && grenade.AttackInfo.Damage.UltimateChargeOnHit == attack.Data.UltimateChargeOnHit,
                $"the shot has radius {radius} m, damage {damage}, fuse {fuse}, stun {duration} and the saved hit charge");

            var body = grenade.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            Vector3 center = new Vector3(1000f, 1000f, 1000f);
            body.position = center;
            var targets = new Combatant[4];
            const int targetHealth = 200;
            try
            {
                for (int index = 0; index < targets.Length; index++)
                {
                    var target = new GameObject("Grenade Radius Validation Target");
                    target.transform.position = index < 2
                        ? center + Vector3.right * (radius - 1f + 2f * index)
                        : center + Vector3.forward * (index == 2 ? 1f : -1f);
                    target.AddComponent<BoxCollider>();
                    targets[index] = target.AddComponent<Combatant>();
                    targets[index].Mortal.TryRestoreHealth(targetHealth);
                }
                targets[0].gameObject.AddComponent<SphereCollider>();
                targets[2].Faction = Faction.Player;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(1f);
                RewardCardValidation.Check(targets.All(target => target.Mortal.HP == targetHealth && !target.IsStunned),
                    "the grenade has not exploded after one second");
                double deadline = Time.timeAsDouble + fuse;
                while (targets[0].Mortal.HP == targetHealth && Time.timeAsDouble < deadline) yield return null;
                int appliedDamage = (int)Math.Round(damage, MidpointRounding.AwayFromZero);
                RewardCardValidation.Check(targets[0].Mortal.HP == targetHealth - appliedDamage &&
                    targets[3].Mortal.HP == targetHealth - appliedDamage &&
                    targets[1].Mortal.HP == targetHealth && targets[2].Mortal.HP == targetHealth,
                    $"the {radius} meter blast deals exactly {appliedDamage} damage once to each hostile unit in range");
                RewardCardValidation.Check(targets[0].IsStunned == (duration > 0f) &&
                    targets[3].IsStunned == (duration > 0f) && !targets[1].IsStunned && !targets[2].IsStunned,
                    "only surviving hostile targets in range receive the configured stun");
                var blast = grenade.GetComponentInChildren<ParticleSystem>();
                string effectName = duration > 0f ? "EMP Magnetic Field" : "Explosion";
                RewardCardValidation.Check(blast != null && blast.name == effectName && blast.isPlaying &&
                    Mathf.Abs(blast.transform.lossyScale.x - radius) < 0.001f,
                    $"Skill1 plays the prefab's {effectName} at the {radius} meter damage radius");
                if (duration > 0f)
                {
                    double stunnedAt = Time.timeAsDouble;
                    yield return new WaitForSeconds(duration * 0.5f);
                    float previousScale = Time.timeScale;
                    Time.timeScale = 0f;
                    try
                    {
                        yield return new WaitForSecondsRealtime(0.2f);
                        RewardCardValidation.Check(targets[0].IsStunned && targets[3].IsStunned,
                            "EMP stun persists while game time is paused");
                    }
                    finally { Time.timeScale = previousScale; }
                    double end = stunnedAt + duration + 0.25f;
                    while (targets[0].IsStunned && Time.timeAsDouble < end) yield return null;
                    RewardCardValidation.Check(!targets[0].IsStunned && !targets[3].IsStunned &&
                        Math.Abs(Time.timeAsDouble - stunnedAt - duration) <= 2 * Time.deltaTime + 0.01f,
                        "EMP stun expires at the configured game-time duration");
                }
            }
            finally
            {
                foreach (Combatant target in targets)
                    if (target != null) Destroy(target.gameObject);
                grenade.Despawn();
            }
        }

        private static IEnumerator VerifyStatRequirements(GameManager game, PlayerAugmentation augmentation,
            SerializedObject playerSettings, AugmentationCatalog common)
        {
            var card = Instantiate(common.Cards.Single(definition => definition.Id == "common_dash_distance"));
            var cardSettings = new SerializedObject(card);
            cardSettings.FindProperty("maxAcquisitions").intValue = 3;
            var requirements = cardSettings.FindProperty("statRequirements");
            var rules = new[]
            {
                (nameof(PlayerStat.AttackMultiplier), "Current", "AtLeast", 1.3),
                (nameof(PlayerStat.DashDistance), "AfterApply", "AtMost", 8d),
                (nameof(PlayerStat.MaxMagazine), "AfterApply", "GreaterThan", 19d),
                (nameof(PlayerStat.MaxMagazine), "AfterApply", "LessThan", 21d),
                (nameof(PlayerStat.PrimaryFireSpreadOffset), "AfterApply", "AtLeast", -1.5d)
            };
            requirements.arraySize = rules.Length;
            for (int i = 0; i < rules.Length; i++)
            {
                var (stat, timing, comparison, threshold) = rules[i];
                var requirement = requirements.GetArrayElementAtIndex(i);
                SetEnum(requirement.FindPropertyRelative("stat"), stat);
                SetEnum(requirement.FindPropertyRelative("timing"), timing);
                SetEnum(requirement.FindPropertyRelative("comparison"), comparison);
                requirement.FindPropertyRelative("threshold").doubleValue = threshold;
            }
            var changes = cardSettings.FindProperty("changes");
            var extraChanges = new[]
            {
                (nameof(PlayerStat.MaxMagazine), -1000f),
                (nameof(PlayerStat.MaxMagazine), 18.5f),
                (nameof(PlayerStat.PrimaryFireSpreadOffset), -0.75f)
            };
            changes.arraySize = 1 + extraChanges.Length;
            for (int i = 1; i < changes.arraySize; i++)
            {
                var (stat, amount) = extraChanges[i - 1];
                var change = changes.GetArrayElementAtIndex(i);
                SetEnum(change.FindPropertyRelative("stat"), stat);
                change.FindPropertyRelative("amount").floatValue = amount;
            }
            cardSettings.ApplyModifiedPropertiesWithoutUndo();

            var stats = augmentation.GetComponent<PlayerStat>();
            var catalog = CreateCatalog(card);
            game.StopGame();
            playerSettings.Update();
            var commonProperty = playerSettings.FindProperty("commonCatalog");
            var characterProperty = playerSettings.FindProperty("characterCatalog");
            var originalCommon = commonProperty.objectReferenceValue;
            var originalCharacter = characterProperty.objectReferenceValue;
            try
            {
                commonProperty.objectReferenceValue = catalog;
                characterProperty.objectReferenceValue = null;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();

                RewardCardValidation.Check(game.TryStartStage(), "stat requirements validation starts a new run");
                yield return ClearStage(game);
                RewardCardValidation.Check(!game.IsChoosingReward && game.RewardChoices.Count == 0,
                    "a card below its current attack multiplier requirement is filtered out");

                stats.AttackMultiplier = 1.3f;
                int originalMagazine = stats.MaxMagazine;
                RewardCardValidation.Check(game.TryStartStage(), "the next stage starts after skipping the ineligible reward");
                yield return ClearStage(game);
                RewardCardValidation.Check(game.RewardChoices.Contains(card) && stats.DashDistance == 5f && stats.MaxMagazine == originalMagazine,
                    "the eligible offer previews repeated stat changes without mutating the player");

                long request = game.PendingRewardId;
                var statSettings = new SerializedObject(stats);
                var dashLimit = FindAugmentationLimit(statSettings, "augmentationMaximums", PlayerStatType.DashDistance);
                double savedDashLimit = dashLimit.doubleValue;
                dashLimit.doubleValue = 6.25;
                statSettings.ApplyModifiedPropertiesWithoutUndo();
                bool selected = game.TrySelectReward(request, card);
                dashLimit.doubleValue = savedDashLimit;
                statSettings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(!selected && stats.DashDistance == 5f && stats.MaxMagazine == originalMagazine &&
                    augmentation.GetAcquisitionCount(card.Id) == 0 && game.PendingRewardId == request,
                    "selection rechecks the current PlayerStat maximum independently of the card requirements");

                var magazineLimit = FindAugmentationLimit(statSettings, "augmentationMinimums", PlayerStatType.MaxMagazine);
                double savedMagazineLimit = magazineLimit.doubleValue;
                magazineLimit.doubleValue = 21d;
                statSettings.ApplyModifiedPropertiesWithoutUndo();
                selected = game.TrySelectReward(request, card);
                magazineLimit.doubleValue = savedMagazineLimit;
                statSettings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(!selected && stats.DashDistance == 5f && stats.MaxMagazine == originalMagazine &&
                    augmentation.GetAcquisitionCount(card.Id) == 0 && game.PendingRewardId == request,
                    "selection rechecks the current PlayerStat minimum independently of the card requirements");

                stats.DashDistance = 7f;
                RewardCardValidation.Check(!game.TrySelectReward(request, card) && stats.DashDistance == 7f &&
                    stats.MaxMagazine == originalMagazine && augmentation.GetAcquisitionCount(card.Id) == 0 && game.PendingRewardId == request,
                    "selection rechecks the projected cap before applying any changes or recording the card");
                stats.DashDistance = 5f;
                stats.AttackMultiplier = 1.2f;
                RewardCardValidation.Check(!game.TrySelectReward(request, card) && augmentation.GetAcquisitionCount(card.Id) == 0,
                    "selection also rechecks the current stat requirement");
                stats.AttackMultiplier = 1.3f;
                stats.PrimaryFireSpreadOffset = -1f;
                RewardCardValidation.Check(!game.TrySelectReward(request, card) && stats.PrimaryFireSpreadOffset == -1f &&
                    augmentation.GetAcquisitionCount(card.Id) == 0, "selection rechecks the card's stricter spread offset minimum");
                stats.PrimaryFireSpreadOffset = 0f;
                RewardCardValidation.Check(game.TrySelectReward(request, card) && stats.DashDistance == 6.5f && stats.MaxMagazine == 20 &&
                    stats.PrimaryFireSpreadOffset == -0.75f, "an eligible selection applies the previewed distance, magazine and negative offset");
                for (int frame = 0; frame < 4; frame++) yield return null;

                RewardCardValidation.Check(game.TryStartStage(), "the next stage starts after applying the stat card");
                yield return ClearStage(game);
                RewardCardValidation.Check(game.RewardChoices.Contains(card) && game.TrySelectReward(game.PendingRewardId, card) &&
                    stats.DashDistance == 8f && stats.MaxMagazine == 20 && stats.PrimaryFireSpreadOffset == -1.5f,
                    "inclusive after-apply conditions allow reaching the exact upper and lower limits");
                for (int frame = 0; frame < 4; frame++) yield return null;

                RewardCardValidation.Check(game.TryStartStage(), "the next stage starts at the projected stat cap");
                yield return ClearStage(game);
                RewardCardValidation.Check(!game.IsChoosingReward && game.RewardChoices.Count == 0 &&
                    augmentation.GetAcquisitionCount(card.Id) == 2 && card.MaxAcquisitions == 3,
                    "the stat cap filters the card even with an acquisition remaining");

                stats.DashDistance = 5f;
                stats.PrimaryFireSpreadOffset = -1f;
                RewardCardValidation.Check(game.TryStartStage(), "the next stage starts at the spread offset minimum");
                yield return ClearStage(game);
                RewardCardValidation.Check(!game.IsChoosingReward && game.RewardChoices.Count == 0,
                    "the negative offset minimum filters the card independently of the distance cap");
            }
            finally
            {
                game.StopGame();
                playerSettings.Update();
                commonProperty.objectReferenceValue = originalCommon;
                characterProperty.objectReferenceValue = originalCharacter;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                Destroy(catalog);
                Destroy(card);
            }
        }

        private static void SetEnum(SerializedProperty property, string value) =>
            property.enumValueIndex = Array.IndexOf(property.enumNames, value);

        private static SerializedProperty FindAugmentationLimit(SerializedObject stats, string field, PlayerStatType stat)
        {
            var limits = stats.FindProperty(field);
            return Enumerable.Range(0, limits.arraySize).Select(limits.GetArrayElementAtIndex)
                .Single(limit => limit.FindPropertyRelative("stat").intValue == (int)stat).FindPropertyRelative("value");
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
                SetEnum(first.FindPropertyRelative("stat"), nameof(PlayerStat.MoveSpeed));
                SetEnum(second.FindPropertyRelative("stat"), nameof(PlayerStat.MaxMagazine));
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

                var statSettings = new SerializedObject(stats);
                var limits = statSettings.FindProperty("augmentationMaximums");
                limits.arraySize = 1;
                var limit = limits.GetArrayElementAtIndex(0);
                SetEnum(limit.FindPropertyRelative("stat"), nameof(PlayerStat.MoveSpeed));
                limit.FindPropertyRelative("value").doubleValue = 9d;
                FindAugmentationLimit(statSettings, "augmentationMinimums", PlayerStatType.MoveSpeed).doubleValue = 8d;
                statSettings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(stats.TryGetAugmentationLimit(PlayerStatType.MoveSpeed, out double cap) && cap == 9d &&
                    stats.TryGetAugmentationMinimum(PlayerStatType.MoveSpeed, out double floor) && floor == 8d &&
                    !stats.TryGetAugmentationMaximum(PlayerStatType.MaxMagazine, out _), "custom bounds are readable and each side can be omitted");

                changes.arraySize = 3;
                changes.GetArrayElementAtIndex(0).FindPropertyRelative("amount").floatValue = 0.5f;
                var third = changes.GetArrayElementAtIndex(2);
                SetEnum(third.FindPropertyRelative("stat"), nameof(PlayerStat.MoveSpeed));
                third.FindPropertyRelative("amount").floatValue = 0.75f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(!card.CanApply(target), "the shared cap checks the final value of repeated changes");
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 8f && stats.MaxMagazine == magazine + 3,
                    "direct application cannot bypass the cap or partially change another stat");

                third.FindPropertyRelative("amount").floatValue = 0.5f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                card.Apply(target);
                RewardCardValidation.Check(stats.GetAugmentedValue(PlayerStatType.MoveSpeed) == 9d && stats.MaxMagazine == magazine + 6,
                    "the shared cap allows landing exactly on the configured value");

                stats.MoveSpeed = 11f;
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 11f && stats.MaxMagazine == magazine + 6,
                    "an explicit stat above the cap is preserved and cannot be increased by a card");
                third.FindPropertyRelative("amount").floatValue = -1f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 10.5f && stats.MaxMagazine == magazine + 9,
                    "a card can decrease a stat that is already above its augmentation cap");

                third.FindPropertyRelative("amount").floatValue = -3.25f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                RewardCardValidation.Check(!card.CanApply(target), "the shared minimum checks the final value of repeated changes");
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 10.5f && stats.MaxMagazine == magazine + 9,
                    "direct application below the minimum preserves all stats");

                third.FindPropertyRelative("amount").floatValue = -3f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 8f && stats.MaxMagazine == magazine + 12,
                    "a card may lower a stat exactly to its augmentation minimum");

                stats.MoveSpeed = 7f;
                third.FindPropertyRelative("amount").floatValue = -1f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 7f && stats.MaxMagazine == magazine + 12,
                    "an explicit stat below its minimum cannot be further decreased by a card");
                third.FindPropertyRelative("amount").floatValue = 0.25f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                card.Apply(target);
                RewardCardValidation.Check(stats.MoveSpeed == 7.75f && stats.MaxMagazine == magazine + 15,
                    "a card may increase a stat that is already below its augmentation minimum");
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

        private IEnumerator VerifyPrimaryDamage(PlayerMortal player, PlayerCombat combat, float attackMultiplier,
            float flatDamage = 5f, float criticalMultiplier = 1.5f, int hitCount = 1)
        {
            var primary = (SoilderPrimaryFireAction)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var attack = (HitscanAttack)primary.Attack;
            var data = attack.Data;
            float baseDamage = data.Damage, baseCritical = data.CriticalMultiplier;
            var view = combat.AimCamera.GetComponent<PlayerCamera>();
            var aim = player.GetComponent<PlayerAim>();
            var motor = player.GetComponent<PlayerMotor>();
            Vector3 previousPosition = player.transform.position;
            Vector3 previousCameraPosition = view.transform.position;
            Quaternion previousCameraRotation = view.transform.rotation;
            float previousSpread = attack.SpreadAngleMultiplier;
            view.enabled = false;
            aim.enabled = false;
            motor.enabled = false;
            attack.SpreadAngleMultiplier = 0f;
            player.transform.position = new Vector3(1000f, 1000f, 1000f);
            Vector3 muzzle = primary.Origin.position;
            view.transform.SetPositionAndRotation(muzzle - Vector3.forward * 5f, Quaternion.identity);
            const int targetHealth = 200;
            var targets = new Combatant[hitCount + 1];
            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    var target = new GameObject("Reward Damage Target");
                    target.transform.position = muzzle + Vector3.forward * (4f + 2f * i);
                    target.AddComponent<BoxCollider>();
                    targets[i] = target.AddComponent<Combatant>();
                    targets[i].Mortal.TryInitializeHealth(targetHealth);
                    target.AddComponent<Hitbox>();
                }
                Physics.SyncTransforms();
                float damage = baseDamage * attackMultiplier + flatDamage;
                foreach (bool critical in new[] { false, true })
                {
                    if (critical)
                        foreach (Combatant target in targets)
                        {
                            var settings = new SerializedObject(target.GetComponent<Hitbox>());
                            settings.FindProperty("isCritical").boolValue = true;
                            settings.ApplyModifiedPropertiesWithoutUndo();
                            target.Mortal.TryRestoreHealth(targetHealth);
                        }
                    RewardCardValidation.Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire),
                        "reward-modified shot is accepted: critical=" + critical);
                    yield return null;
                    int expected = (int)Math.Round(damage * (critical ? criticalMultiplier : 1f), MidpointRounding.AwayFromZero);
                    RewardCardValidation.Check(targets.Take(hitCount).All(target => target.Mortal.HP == targetHealth - expected) &&
                        targets[hitCount].Mortal.HP == targetHealth,
                        $"shot damages exactly {hitCount} targets for {expected} HP: critical={critical}");
                    yield return new WaitForSeconds(0.35f);
                }
                RewardCardValidation.Check(data.CriticalMultiplier == baseCritical && data.Damage == baseDamage,
                    "reward-modified shots preserve the shared damage and critical multiplier");
            }
            finally
            {
                foreach (Combatant target in targets)
                    if (target != null) Destroy(target.gameObject);
                attack.SpreadAngleMultiplier = previousSpread;
                player.transform.position = previousPosition;
                view.transform.SetPositionAndRotation(previousCameraPosition, previousCameraRotation);
                motor.enabled = true;
                aim.enabled = true;
                view.enabled = true;
            }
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
