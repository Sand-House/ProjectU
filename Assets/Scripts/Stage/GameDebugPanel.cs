#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectU
{
    [DefaultExecutionOrder(-250), DisallowMultipleComponent]
    internal sealed class GameDebugPanel : MonoBehaviour
    {
        private static readonly Color ControlTextColor = new Color32(18, 29, 42, 255);
        private GameManager game;
        private PlayerMortal player;
        private PlayerAugmentation augmentation;
        private GameObject canvas;
        private GameObject previousSelection;
        private Font font;
        private Button stageButton;
        private Text stageLabel;
        private Toggle invincibility;
        private Dropdown cardDropdown;
        private Button applyButton;
        private Text feedback;
        private AugmentationBase[] cards = Array.Empty<AugmentationBase>();

        internal void Initialize(GameManager manager, PlayerMortal target)
        {
            game = manager;
            player = target;
            augmentation = player != null ? player.GetComponent<PlayerAugmentation>() : null;
        }

        private void Update()
        {
            if (Keyboard.current?.f8Key.wasPressedThisFrame == true)
            {
                if (canvas != null && canvas.activeSelf) Close();
                else Open();
            }
            if (canvas == null || !canvas.activeSelf) return;

            GameObject selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && !selected.transform.IsChildOf(canvas.transform)) previousSelection = selected;
            RefreshControls();
        }

        private void Open()
        {
            if (canvas == null) BuildCanvas();
            previousSelection = EventSystem.current?.currentSelectedGameObject;
            string previousCardId = cards.Length > 0 ? cards[cardDropdown.value].Id : null;
            cards = augmentation != null
                ? augmentation.GetDebugCards().OrderBy(card => card.Id, StringComparer.Ordinal).ToArray()
                : Array.Empty<AugmentationBase>();
            cardDropdown.ClearOptions();
            var options = new List<string>(cards.Length);
            foreach (AugmentationBase card in cards) options.Add(card.Id);
            if (options.Count == 0) options.Add("등록된 강화 카드 없음");
            cardDropdown.AddOptions(options);
            int index = Array.FindIndex(cards, card => card.Id == previousCardId);
            cardDropdown.SetValueWithoutNotify(Mathf.Max(index, 0));
            feedback.text = string.Empty;
            RefreshControls();
            canvas.SetActive(true);
        }

        private void Close()
        {
            if (canvas == null || !canvas.activeSelf) return;
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(canvas.transform))
                events.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
                    ? previousSelection : null);
            canvas.SetActive(false);
            previousSelection = null;
        }

        private void RefreshControls()
        {
            stageButton.interactable = game.CanDebugAdvanceStage;
            stageLabel.text = game.State == StageState.BeforeStage ? "다음 스테이지 시작" : "현재 스테이지 클리어";
            invincibility.interactable = player != null && player.isActiveAndEnabled && player.IsAlive;
            invincibility.SetIsOnWithoutNotify(player != null && player.DebugInvincibility);
            cardDropdown.interactable = invincibility.interactable && cards.Length > 0;
            applyButton.interactable = cardDropdown.interactable;
        }

        private void AdvanceStage()
        {
            bool starting = game.State == StageState.BeforeStage;
            feedback.text = game.TryDebugAdvanceStage()
                ? (starting ? "스테이지를 시작했습니다." : "스테이지를 클리어했습니다.")
                : "스테이지를 진행할 수 없습니다.";
        }

        private void SetInvincibility(bool enabled)
        {
            if (player != null && player.IsAlive) player.DebugInvincibility = enabled;
        }

        private void ApplyCard()
        {
            if (augmentation == null || player == null || !player.IsAlive || cards.Length == 0) return;
            feedback.text = augmentation.TryApply(cards[cardDropdown.value])
                ? "강화 카드를 적용했습니다."
                : "현재 획득 조건으로는 적용할 수 없습니다.";
        }

        private void BuildCanvas()
        {
            font = AssetDatabase.LoadAssetAtPath<Font>("Assets/UI/Fonts/UI Korean.fontsettings");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvas = new GameObject("Game Debug Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.SetActive(false);
            SceneManager.MoveGameObjectToScene(canvas, gameObject.scene);
            canvas.AddComponent<UICursorRequest>();
            Canvas overlay = canvas.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 200;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var panel = new GameObject("Debug Panel", typeof(RectTransform), typeof(Image));
            Place(panel, canvas.transform, Vector2.right, new Vector2(-20, 20), new Vector2(364, 212));
            panel.GetComponent<Image>().color = new Color32(23, 31, 45, 248);
            AddLabel(panel.transform, "디버그 패널 (F8)", 16, -12, 332, 26, 20).fontStyle = FontStyle.Bold;

            var sprites = new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
                dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
                mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd")
            };
            Vector2 topLeft = Vector2.up;
            GameObject stage = DefaultControls.CreateButton(sprites);
            stage.name = "Advance Stage";
            Place(stage, panel.transform, topLeft, new Vector2(16, -48), new Vector2(332, 32));
            stageButton = stage.GetComponent<Button>();
            stageLabel = stage.GetComponentInChildren<Text>();
            stageLabel.font = font;
            stageLabel.fontSize = 16;
            stageLabel.color = ControlTextColor;
            stageButton.onClick.AddListener(AdvanceStage);

            GameObject godMode = DefaultControls.CreateToggle(sprites);
            godMode.name = "Invincibility";
            Place(godMode, panel.transform, topLeft, new Vector2(16, -95), new Vector2(190, 20));
            invincibility = godMode.GetComponent<Toggle>();
            Text toggleLabel = godMode.GetComponentInChildren<Text>();
            toggleLabel.text = "무적";
            toggleLabel.font = font;
            toggleLabel.fontSize = 16;
            toggleLabel.color = Color.white;
            toggleLabel.alignment = TextAnchor.MiddleLeft;
            toggleLabel.verticalOverflow = VerticalWrapMode.Overflow;
            invincibility.onValueChanged.AddListener(SetInvincibility);

            AddLabel(panel.transform, "강화 카드 ID", 16, -124, 332, 20, 14);
            GameObject choices = DefaultControls.CreateDropdown(sprites);
            choices.name = "Augmentation IDs";
            Place(choices, panel.transform, topLeft, new Vector2(16, -147), new Vector2(262, 32));
            cardDropdown = choices.GetComponent<Dropdown>();
            cardDropdown.captionText.font = cardDropdown.itemText.font = font;
            cardDropdown.captionText.fontSize = cardDropdown.itemText.fontSize = 14;
            cardDropdown.captionText.color = cardDropdown.itemText.color = ControlTextColor;

            GameObject apply = DefaultControls.CreateButton(sprites);
            apply.name = "Apply Augmentation";
            Place(apply, panel.transform, topLeft, new Vector2(286, -147), new Vector2(62, 32));
            applyButton = apply.GetComponent<Button>();
            Text applyLabel = apply.GetComponentInChildren<Text>();
            applyLabel.font = font;
            applyLabel.fontSize = 16;
            applyLabel.color = ControlTextColor;
            applyLabel.text = "적용";
            applyButton.onClick.AddListener(ApplyCard);
            feedback = AddLabel(panel.transform, string.Empty, 16, -184, 332, 20, 14);
            feedback.color = new Color32(187, 214, 245, 255);
        }

        private Text AddLabel(Transform parent, string value, float x, float y, float width, float height, int size)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            Place(label, parent, Vector2.up, new Vector2(x, y), new Vector2(width, height));
            Text text = label.GetComponent<Text>();
            text.text = value;
            text.font = font;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
            return text;
        }

        private static void Place(GameObject item, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)item.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas);
        }
    }
}
#endif
