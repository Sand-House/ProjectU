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
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerHUDValidation
    {
        private const string Running = "ProjectU.PlayerHUDValidation";

        static PlayerHUDValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player HUD Validation").AddComponent<PlayerHUDValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player HUD")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            ValidateSavedHierarchy();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        private static void ValidateSavedHierarchy()
        {
            var hud = UnityEngine.Object.FindFirstObjectByType<PlayerHUD>();
            var flow = UnityEngine.Object.FindFirstObjectByType<StageFlowUI>();
            if (hud == null || flow == null || hud.Canvas == null || flow.Canvas == null ||
                hud.Canvas.transform.parent != null || flow.Canvas.transform.parent != null)
                throw new InvalidOperationException("Both UI Canvases must exist as saved scene roots before Play.");
            foreach (var owner in new MonoBehaviour[] { hud, flow })
            {
                var property = new SerializedObject(owner).GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null)
                        throw new InvalidOperationException(owner.name + " has an unassigned UI reference: " + property.name);
            }
            foreach (var canvas in new[] { hud.Canvas, flow.Canvas })
                if (canvas.GetComponentsInChildren<Text>(true).Any(label => label.font == null || !EditorUtility.IsPersistent(label.font)))
                    throw new InvalidOperationException("Every saved Text requires a persistent font asset.");
            var events = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None);
            if (events.Length != 1) throw new InvalidOperationException("Scene must save exactly one UI EventSystem.");
            var module = events[0].GetComponent<InputSystemUIInputModule>();
            if (module == null || !EditorUtility.IsPersistent(module.actionsAsset) ||
                module.leftClick?.action == null || module.submit?.action == null ||
                module.leftClick.action.actionMap.asset != module.actionsAsset || module.submit.action.actionMap.asset != module.actionsAsset)
                throw new InvalidOperationException("UI input actions must survive scene reload.");
            foreach (var button in flow.Canvas.GetComponentsInChildren<Button>(true))
                if (button.onClick.GetPersistentEventCount() != 1 || button.onClick.GetPersistentTarget(0) != flow)
                    throw new InvalidOperationException("Button is missing its Inspector On Click binding: " + button.name);
            Debug.Log("SAVED UI HIERARCHY VALIDATION PASSED: scene roots, references, fonts, input actions and three Inspector button bindings.");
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

    public sealed class PlayerHUDValidationDriver : MonoBehaviour
    {
        private const string Folder = "Logs/CanvasHierarchy_20261108";
        private const float ExpectedActionBarGap = 45f;
        private int checks;

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator tests = Validate();
            double deadline = EditorApplication.timeSinceStartup + 90d;
            while (true)
            {
                bool more; object current = null;
                try
                {
                    if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("HUD validation timed out.");
                    more = tests.MoveNext();
                    if (more) current = tests.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    PlayerHUDValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("PLAYER HUD VALIDATION PASSED: " + checks + " checks.");
            PlayerHUDValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            PlayerHUD hud = FindFirstObjectByType<PlayerHUD>();
            StageFlowUI flow = FindFirstObjectByType<StageFlowUI>();
            GameManager game = FindFirstObjectByType<GameManager>();
            Check(hud != null && flow != null && game != null, "saved scene connects HUD and stage UI");
            Mortal health = hud.GetComponent<Mortal>();
            PlayerStat stat = hud.GetComponent<PlayerStat>();
            PlayerCombat combat = hud.GetComponent<PlayerCombat>();
            hud.GetComponent<PlayerController>().enabled = false;
            for (int i = 0; i < 4; i++) yield return null;
            Check(FindObjectsByType<Canvas>(FindObjectsSortMode.None).Length == 2 &&
                FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length == 1,
                "Play uses exactly the two saved Canvases and one EventSystem");
            Text hp = hud.Canvas.GetComponentsInChildren<Text>(true).Single(label => label.name == "Current Health");
            Text ammo = hud.Canvas.GetComponentsInChildren<Text>(true).Single(label => label.name == "Magazine Ammo");
            Text prompt = hud.Canvas.GetComponentsInChildren<Text>(true).Single(label => label.name == "Prompt");
            Text stageNumber = flow.Canvas.GetComponentsInChildren<Text>(true).Single(label => label.name == "Stage Number");
            Check(flow.Canvas.transform.Find("Interaction Prompt") == null, "only PlayerHUD owns the interaction prompt");
            Check(stageNumber.text == $"STAGE 1 / {game.Stages.Count}" && flow.Canvas.transform.Find("Stage Status") == null,
                "normal stage display contains only the stage number and count");
            Check(prompt.text == "중앙 장치로 이동하세요" && prompt.isActiveAndEnabled &&
                ((RectTransform)prompt.transform.parent).anchorMin == new Vector2(0.5f, 1f),
                "HUD directs the player to the central device at the top center");
            var ultimateFill = hud.Canvas.GetComponentsInChildren<Image>(true).Single(image => image.name == "Ultimate Fill");
            Check(ultimateFill.sprite != null && ultimateFill.type == Image.Type.Filled &&
                ultimateFill.fillMethod == Image.FillMethod.Radial360 && ultimateFill.fillAmount == 0f,
                "ultimate starts with an empty radial sprite fill");
            var ammoRect = (RectTransform)ammo.transform.parent;
            Transform actionBar = ammoRect.Find("Action Bar");
            var actionBarRect = (RectTransform)actionBar;
            Check(actionBarRect.anchorMin.x == 0f && actionBarRect.anchorMax.x == 0f && actionBarRect.pivot.x == 1f &&
                Mathf.Approximately(actionBarRect.anchoredPosition.x, -ExpectedActionBarGap), "saved action bar anchors to the left of ammo with a 45 pixel gap");
            Transform ultimateTrack = hud.Canvas.transform.Find("Safe Area/Ultimate Track");
            Transform ultimateIcon = ultimateTrack.Find("Ultimate");
            Text ultimateNumber = ultimateTrack.Find("Ultimate Percentage").GetComponent<Text>();
            var input = hud.GetComponent<PlayerInputReader>();
            Check(actionBar.childCount == combat.ActionBindings.Count - 1 && !ultimateIcon.gameObject.activeSelf &&
                ultimateNumber.rectTransform.anchoredPosition == Vector2.zero,
                "six regular actions and a hidden ultimate icon are saved separately");
            foreach (PlayerActionBinding binding in combat.ActionBindings)
            {
                Transform slot = binding.Slot == PlayerActionSlot.Ultimate ? ultimateIcon : actionBar.Find(binding.Slot.ToString());
                Check(binding.Action.ActionIcon != null && slot.Find("Tile/Icon").GetComponent<Image>().sprite == binding.Action.ActionIcon &&
                    slot.Find("Key").GetComponent<Text>().text == input.GetActionKeyLabel(binding.Slot) &&
                    !slot.Find("Tile/Cooldown Overlay").gameObject.activeSelf,
                    "slot uses the action icon, input key and initially hidden cooldown: " + binding.Slot);
            }
            var lmb = (RectTransform)actionBar.Find("PrimaryFire");
            var rmb = (RectTransform)actionBar.Find("SecondaryFire");
            var dash = (RectTransform)actionBar.Find("Dash");
            var skill1 = (RectTransform)actionBar.Find("Skill1");
            var skill2 = (RectTransform)actionBar.Find("Skill2");
            var reload = (RectTransform)actionBar.Find("Reload");
            Check(lmb.anchoredPosition.y == rmb.anchoredPosition.y && rmb.anchoredPosition.y == reload.anchoredPosition.y &&
                lmb.anchoredPosition.y > dash.anchoredPosition.y &&
                lmb.anchoredPosition.x < rmb.anchoredPosition.x && rmb.anchoredPosition.x < reload.anchoredPosition.x &&
                dash.anchoredPosition.y == skill1.anchoredPosition.y && skill1.anchoredPosition.y == skill2.anchoredPosition.y &&
                lmb.anchoredPosition.x == dash.anchoredPosition.x && rmb.anchoredPosition.x == skill1.anchoredPosition.x &&
                reload.anchoredPosition.x == skill2.anchoredPosition.x,
                "LMB, RMB and R are aligned above Shift, E and F");
            flow.enabled = false;
            yield return null; yield return null;
            Check(prompt.isActiveAndEnabled, "prompt stays visible independently of StageFlowUI");
            flow.enabled = true;
            Image fill = hud.Canvas.GetComponentsInChildren<Image>(true).Single(image => image.name == "Health Fill");
            RectTransform crosshair = (RectTransform)hud.Canvas.transform.Find("Crosshair");
            RectTransform hitMarker = (RectTransform)crosshair.Find("Hit Marker");
            Check(hitMarker != null && !hitMarker.gameObject.activeSelf && hitMarker.anchoredPosition == Vector2.zero,
                "saved hit marker starts hidden at the crosshair center");
            Check(hp.text == health.HP.ToString() && Mathf.Approximately(fill.rectTransform.anchorMax.x, 1f), "initial health is full");
            Check(ammo.text.StartsWith(combat.CurrentAmmo + "<") && ammo.text.Contains(" / " + combat.MaxAmmo), "initial magazine uses actual capacity");
            Check(Mathf.Approximately(ammoRect.rect.width, Mathf.Ceil(ammo.preferredWidth)),
                "ammo widget is fitted to the displayed magazine text");
            Check(hud.Canvas.sortingOrder < flow.Canvas.sortingOrder && hud.Canvas.GetComponent<GraphicRaycaster>() == null &&
                hud.Canvas.GetComponentsInChildren<Graphic>(true).All(graphic => !graphic.raycastTarget), "HUD cannot intercept reward or restart clicks");
            Canvas.ForceUpdateCanvases();
            Vector2 center = RectTransformUtility.WorldToScreenPoint(null, crosshair.position);
            Check(Vector2.Distance(center, new Vector2(Screen.width, Screen.height) * 0.5f) < 1f, "crosshair matches the camera's screen center");
            Capture(hud, flow, "FullHealth", 1280, 720);

            health.IsInvincible = false;
            health.TakeDamage(health.HP - 25, null);
            yield return null; yield return null;
            Check(hp.text == "25" && Mathf.Approximately(fill.rectTransform.anchorMax.x, 25f / stat.MaxHealth), "damage updates number and bar");
            Check(fill.color.r > fill.color.g * 2f && hp.color == fill.color, "critical health has a visible red warning");
            Capture(hud, flow, "LowHealth", 1280, 720);
            stat.MaxHealth = 200;
            yield return null; yield return null;
            Check(hp.text == "25" && Mathf.Approximately(fill.rectTransform.anchorMax.x, 0.125f), "maximum health changes rescale without healing");
            health.TryRestoreHealth(stat.MaxHealth);
            yield return null; yield return null;
            Check(hp.text == "200" && Mathf.Approximately(fill.rectTransform.anchorMax.x, 1f), "explicit recovery refreshes HUD");

            int beforeShot = combat.CurrentAmmo;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "real primary shot is accepted");
            yield return null;
            Check(!hitMarker.gameObject.activeSelf, "a shot without enemy damage leaves the marker hidden");
            for (int i = 0; i < 24; i++) yield return null;
            Check(combat.CurrentAmmo == beforeShot - 1 && ammo.text.StartsWith(combat.CurrentAmmo + "<"), "successful shot updates magazine display");
            stat.ReloadSpeedMultiplier = 10f;
            Check(combat.TryReload(), "real reload is accepted");
            for (int i = 0; i < 30; i++) yield return null;
            Check(!combat.IsReloading && combat.CurrentAmmo == combat.MaxAmmo && ammo.text.StartsWith(combat.MaxAmmo + "<"), "reload completion refreshes magazine");
            stat.MaxMagazine = 45;
            yield return null; yield return null;
            Check(ammo.text.Contains(" / 45") && combat.CurrentAmmo == beforeShot, "capacity changes update total without refilling");
            float twoDigitWidth = ammoRect.rect.width;
            float twoDigitActionBarX = actionBar.position.x;
            stat.MaxMagazine = 145;
            yield return null; yield return null;
            Check(ammo.text.Contains(" / 145") && ammoRect.rect.width > twoDigitWidth && actionBar.position.x < twoDigitActionBarX,
                "the action bar moves left with a wider magazine number");
            stat.MaxMagazine = 45;
            yield return null; yield return null;
            Check(Mathf.Approximately(ammoRect.rect.width, twoDigitWidth) && Mathf.Approximately(actionBar.position.x, twoDigitActionBarX),
                "the action bar returns to the magazine text when its width decreases");
            hud.enabled = false;
            Check(!hud.Canvas.gameObject.activeSelf, "disabling HUD hides its canvas");
            health.TakeDamage(20, null);
            hud.enabled = true;
            Check(hud.Canvas.gameObject.activeSelf && hp.text == health.HP.ToString(), "reactivation synchronizes current values");

            Capture(hud, flow, "Wide", 1920, 1080);
            Capture(hud, flow, "Standard", 1024, 768);
            using (var markerChecks = ValidateHitMarker(hud, flow, combat, hitMarker).GetEnumerator())
                while (markerChecks.MoveNext()) yield return markerChecks.Current;
            Check(game.TryStartStage(), "stage starts for reward integration");
            yield return null; yield return null;
            Check(!prompt.isActiveAndEnabled && stageNumber.text == $"STAGE 1 / {game.Stages.Count}", "combat hides approach instructions and keeps the stage-only label");
            var skill = combat.GetAction(PlayerActionSlot.Skill1);
            Transform cooldownOverlay = actionBar.Find("Skill1/Tile/Cooldown Overlay");
            Text cooldownNumber = cooldownOverlay.Find("Cooldown").GetComponent<Text>();
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
            for (int frame = 0; frame < 60 && !skill.CanStart; frame++) yield return null;
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "real grenade action starts for cooldown display");
            yield return null; yield return null;
            Check(skill.CooldownRemaining > 0f && cooldownOverlay.gameObject.activeSelf && cooldownNumber.text == "6",
                "successful grenade action shows remaining cooldown over the icon");
            Time.timeScale = 0f;
            float pausedRemaining = skill.CooldownRemaining;
            yield return null; yield return null;
            Check(skill.CooldownRemaining == pausedRemaining && cooldownNumber.text == "6", "cooldown display freezes with game time");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1.1f);
            Check(cooldownNumber.text == "5", "cooldown counts down using the action's remaining time");
            Capture(hud, flow, "CombatCooldown", 1280, 720);
            var gauge = hud.GetComponent<PlayerUltimateGauge>();
            typeof(PlayerUltimateGauge).GetMethod("DebugFill", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(gauge, null);
            yield return null; yield return null;
            Check(gauge.IsFull && ultimateFill.fillAmount == 1f && ultimateIcon.gameObject.activeInHierarchy &&
                ultimateNumber.text == "100%" && ultimateNumber.rectTransform.anchoredPosition.y < 0f,
                "full charge displays the ultimate icon and moves the percentage beneath it");
            Capture(hud, flow, "UltimateFull", 1280, 720);
            Check(combat.TryStartAction(PlayerActionSlot.Ultimate), "full gauge accepts the ultimate action");
            for (int frame = 0; frame < 90 && gauge.IsFull; frame++) yield return null;
            yield return null; yield return null;
            Check(!ultimateIcon.gameObject.activeSelf && ultimateNumber.text == "0%" &&
                ultimateNumber.rectTransform.anchoredPosition == Vector2.zero,
                "successful ultimate use hides its icon and restores the percentage to the center");
            for (int frame = 0; frame < 12 && game.State == StageState.OnStage; frame++)
            {
                foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.GetComponent<Mortal>().Dead();
                yield return null;
            }
            yield return null; yield return null;
            Check(game.IsChoosingReward && flow.IsRewardVisible && !crosshair.gameObject.activeSelf, "reward modal hides crosshair");
            Check(!prompt.isActiveAndEnabled && !cooldownOverlay.gameObject.activeSelf,
                "reward state hides approach instructions and stage clear resets action cooldown display");
            Check(hp.text == stat.MaxHealth.ToString(), "stage clear recovery is reflected");
            Capture(hud, flow, "Reward", 1280, 720);
            flow.RewardButton.onClick.Invoke();
            for (int i = 0; i < 4; i++) yield return null;
            Check(!flow.IsRewardVisible && crosshair.gameObject.activeSelf, "reward selection restores crosshair");
            Check(prompt.isActiveAndEnabled && prompt.text == "중앙 장치로 이동하세요" && stageNumber.text == $"STAGE 2 / {game.Stages.Count}",
                "HUD restores central device directions and advances the stage-only label after reward selection");
            health.Dead();
            yield return null; yield return null;
            Check(hp.text == "0" && Mathf.Approximately(fill.rectTransform.anchorMax.x, 0f) &&
                flow.IsDeathVisible && !crosshair.gameObject.activeSelf, "death shows empty health and hides crosshair");
            Check(!prompt.isActiveAndEnabled, "death modal hides the approach instruction");
            Capture(hud, flow, "Death", 1280, 720);
        }

        private IEnumerable<object> ValidateHitMarker(PlayerHUD hud, StageFlowUI flow,
            PlayerCombat combat, RectTransform marker)
        {
            var primary = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var attack = (HitscanAttack)primary.Attack;
            var view = combat.AimCamera.GetComponent<PlayerCamera>();
            var aim = hud.GetComponent<PlayerAim>();
            var motor = hud.GetComponent<PlayerMotor>();
            Vector3 playerPosition = hud.transform.position;
            Vector3 cameraPosition = view.transform.position;
            Quaternion cameraRotation = view.transform.rotation;
            float spread = attack.SpreadAngleMultiplier;
            var fixture = new GameObject("HUD Hit Marker Target");
            try
            {
                view.enabled = aim.enabled = motor.enabled = false;
                attack.SpreadAngleMultiplier = 0f;
                hud.transform.position = new Vector3(1000f, 1000f, 1000f);
                Vector3 muzzle = primary.Origin.position;
                view.transform.SetPositionAndRotation(muzzle - Vector3.forward * 5f, Quaternion.identity);
                fixture.transform.position = muzzle + Vector3.forward * 4f;
                fixture.AddComponent<BoxCollider>();
                Combatant enemy = fixture.AddComponent<Combatant>();
                Hitbox hitbox = fixture.AddComponent<Hitbox>();
                enemy.Mortal.TryInitializeHealth(200);
                Physics.SyncTransforms();

                Image[] arms = marker.GetComponentsInChildren<Image>(true);
                var shot = new DamageContext(hud.GetComponent<Combatant>(), attack.Data);
                int bodyDamage = DamageResolver.CalculateDamage(shot, false);
                int criticalDamage = DamageResolver.CalculateDamage(shot, true);
                Check(arms.Length == 4, "the marker has four diagonal arms");
                Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "normal hit test fires the Soldier rifle");
                yield return null;
                Check(bodyDamage > 0 && enemy.Mortal.HP == 200 - bodyDamage && marker.gameObject.activeInHierarchy &&
                    marker.localScale == Vector3.one && arms.All(arm => arm.color == Color.white), "body shot shows a white marker");
                Capture(hud, flow, "NormalHit", 1280, 720);

                yield return new WaitForSecondsRealtime(0.25f);
                Check(!marker.gameObject.activeSelf, "the marker disappears after the hit feedback duration");
                yield return new WaitForSeconds(0.35f);

                var serializedHitbox = new SerializedObject(hitbox);
                serializedHitbox.FindProperty("isCritical").boolValue = true;
                serializedHitbox.ApplyModifiedPropertiesWithoutUndo();
                Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "critical hit test fires the Soldier rifle");
                yield return null;
                Check(criticalDamage > bodyDamage && enemy.Mortal.HP == 200 - bodyDamage - criticalDamage && marker.gameObject.activeInHierarchy &&
                    Mathf.Approximately(marker.localScale.x, 1.25f) && arms.All(arm => arm.color == new Color(1f, 0.22f, 0.22f)),
                    "weak-point shot shows a bigger red marker");
                DamageResolver.Apply(new DamageContext(hud.GetComponent<Combatant>(), attack.Data), enemy);
                yield return null;
                Check(marker.localScale.x > 1f && arms.All(arm => arm.color.g < 0.3f),
                    "a normal hit does not replace the active critical cue");
                Capture(hud, flow, "CriticalHit", 1280, 720);

                hud.enabled = false;
                hud.enabled = true;
                Check(!marker.gameObject.activeSelf, "disabling HUD clears the marker");
                enemy.Mortal.IsInvincible = true;
                Check(DamageResolver.Apply(new DamageContext(hud.GetComponent<Combatant>(), attack.Data), enemy, true) == 0,
                    "invincible enemy takes zero damage");
                yield return null;
                Check(!marker.gameObject.activeSelf, "blocked damage leaves the marker hidden");
            }
            finally
            {
                Destroy(fixture);
                attack.SpreadAngleMultiplier = spread;
                hud.transform.position = playerPosition;
                view.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                view.enabled = aim.enabled = motor.enabled = true;
            }
        }

        private void Capture(PlayerHUD hud, StageFlowUI flow, string name, int width, int height)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Directory.CreateDirectory(Folder);
            Camera camera = FindFirstObjectByType<PlayerCamera>().GetComponent<Camera>();
            Canvas[] canvases = { hud.Canvas, flow.Canvas };
            var modes = canvases.Select(canvas => canvas.renderMode).ToArray();
            var scales = canvases.Select(canvas => canvas.scaleFactor).ToArray();
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                for (int i = 0; i < canvases.Length; i++)
                {
                    Canvas canvas = canvases[i];
                    canvas.GetComponent<CanvasScaler>().enabled = false;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = camera.nearClipPlane + 0.1f;
                    canvas.scaleFactor = Mathf.Sqrt(width / 1280f * height / 720f);
                }
                Canvas.ForceUpdateCanvases();
                Rect healthBounds = ScreenBounds(hud.Canvas.transform.Find("Safe Area/Health Widget"), camera);
                Rect ammoBounds = ScreenBounds(hud.Canvas.transform.Find("Safe Area/Ammo Widget"), camera);
                Rect promptBounds = ScreenBounds(hud.Canvas.transform.Find("Safe Area/Interaction Prompt"), camera);
                Rect ultimateBounds = ScreenBounds(hud.Canvas.transform.Find("Safe Area/Ultimate Track"), camera);
                Rect actionBounds = ScreenBounds(hud.Canvas.transform.Find("Safe Area/Ammo Widget/Action Bar"), camera);
                Check(!healthBounds.Overlaps(promptBounds) && !ammoBounds.Overlaps(promptBounds), name + " prompt does not cover health or ammo");
                Check(healthBounds.xMin >= 0f && healthBounds.yMin >= 0f && ammoBounds.xMax <= width && ammoBounds.yMin >= 0f,
                    name + " corner widgets remain on screen");
                Check(healthBounds.xMax <= ultimateBounds.xMin && ultimateBounds.xMax <= actionBounds.xMin &&
                    actionBounds.xMax <= ammoBounds.xMin, name + " ultimate, actions and ammo are laid out left to right without overlap");
                Check(Mathf.Abs(ultimateBounds.center.x - width * 0.5f) < 1f,
                    name + " ultimate gauge stays horizontally centered");
                Check(Mathf.Abs(ammoBounds.xMin - actionBounds.xMax - ExpectedActionBarGap * hud.Canvas.scaleFactor) < 1f,
                    name + " action bar remains immediately left of the fitted ammo text");
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Folder + "/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                for (int i = 0; i < canvases.Length; i++)
                {
                    canvases[i].renderMode = modes[i];
                    canvases[i].worldCamera = null;
                    canvases[i].scaleFactor = scales[i];
                    canvases[i].GetComponent<CanvasScaler>().enabled = true;
                }
                target.Release();
                Destroy(target); Destroy(pixels);
            }
        }

        private static Rect ScreenBounds(Transform node, Camera camera)
        {
            var corners = new Vector3[4];
            ((RectTransform)node).GetWorldCorners(corners);
            Vector2 minimum = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 maximum = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("HUD check failed: " + message);
            checks++;
            Debug.Log("HUD PASS " + checks + ": " + message);
        }
    }
}
