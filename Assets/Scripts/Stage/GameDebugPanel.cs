#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectU
{
    [DefaultExecutionOrder(-250), DisallowMultipleComponent]
    internal sealed class GameDebugPanel : MonoBehaviour
    {
        private const int CanvasSortingOrder = 200;
        private const int ControlFontSize = 16;
        private const int LargeLabelFontSize = 20;
        private const int CompactLabelFontSize = 14;
        private static readonly Vector2 ReferenceResolution = new Vector2(1280, 720);
        private static readonly Color StatusBackgroundColor = new Color(0.035f, 0.065f, 0.1f, 0.92f);
        private static readonly Color PanelBackgroundColor = new Color32(23, 31, 45, 248);
        private static readonly Color FeedbackTextColor = new Color32(187, 214, 245, 255);

        private static readonly Color ControlTextColor = new Color32(18, 29, 42, 255);
        private GameManager game;
        private PlayerMortal player;
        private PlayerAugmentation augmentation;
        private PlayerUltimateGauge ultimateGauge;
        private GameObject canvas;
        private GameObject previousSelection;
        private Font font;
        private Text stageStatus;
        private Button stageButton;
        private Text stageLabel;
        private Toggle invincibility;
        private Button fillUltimateButton;
        private Dropdown cardDropdown;
        private Button applyButton;
        private Text feedback;
        private AugmentationBase[] cards = Array.Empty<AugmentationBase>();

        private bool HasActivePlayer => player != null && player.isActiveAndEnabled && player.IsAlive;
        private bool CanFillUltimate => HasActivePlayer && ultimateGauge != null && ultimateGauge.isActiveAndEnabled;
        internal bool IsOpen => canvas != null && canvas.activeSelf;

        internal void Initialize(GameManager manager, PlayerMortal target)
        {
            game = manager;
            player = target;
            augmentation = player != null ? player.GetComponent<PlayerAugmentation>() : null;
            ultimateGauge = player != null ? player.GetComponent<PlayerUltimateGauge>() : null;
        }

        private void Update()
        {
            if (game != null && game.IsIntroducing) return;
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
            StageState state = game.State;
            StageRunner runner = game.StageRunner;
            string phaseLabel = state == StageState.BeforeStage ? "준비" :
                state == StageState.OnStage ? "전투" : "클리어";
            string detail = game.Result == GameResult.Lost ? "전투 종료" :
                state == StageState.OnStage && runner != null
                    ? $"WAVE {runner.CurrentWaveIndex + 1}   ·   남은 적 {runner.RemainingEnemyCount}"
                    : game.IsChoosingReward ? "보상 선택 중 · 캐릭터 입력 잠금" : "이동 · 점프 · 전투 조작 가능";
            string status = $"STAGE {game.CurrentStageIndex + 1}  /  {game.Stages.Count}   ·   {phaseLabel}\n{detail}";
            if (stageStatus.text != status) stageStatus.text = status;
            stageButton.interactable = game.CanDebugAdvanceStage;
            stageLabel.text = game.State == StageState.BeforeStage ? "다음 스테이지 시작" : "현재 스테이지 클리어";
            invincibility.interactable = HasActivePlayer;
            invincibility.SetIsOnWithoutNotify(player != null && player.DebugInvincibility);
            fillUltimateButton.interactable = CanFillUltimate;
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

        private void FillUltimate()
        {
            if (!CanFillUltimate) return;
            ultimateGauge.DebugFill();
            feedback.text = "궁극기 게이지를 100% 채웠습니다.";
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
            overlay.sortingOrder = CanvasSortingOrder;
            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var statusPanel = new GameObject("Stage Status", typeof(RectTransform), typeof(Image));
            Place(statusPanel, canvas.transform, Vector2.up, new Vector2(28, -28), new Vector2(350, 98));
            Image statusBackground = statusPanel.GetComponent<Image>();
            statusBackground.color = StatusBackgroundColor;
            statusBackground.raycastTarget = false;
            stageStatus = AddLabel(statusPanel.transform, string.Empty, 18, -12, 314, 74, LargeLabelFontSize);
            stageStatus.name = "Status";

            var panel = new GameObject("Debug Panel", typeof(RectTransform), typeof(Image));
            Place(panel, canvas.transform, Vector2.right, new Vector2(-20, 20), new Vector2(364, 212));
            panel.GetComponent<Image>().color = PanelBackgroundColor;
            AddLabel(panel.transform, "디버그 패널 (F8)", 16, -12, 332, 26, LargeLabelFontSize).fontStyle = FontStyle.Bold;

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
            stageButton = AddButton("Advance Stage", new Vector2(16, -48), new Vector2(332, 32),
                AdvanceStage, out stageLabel);

            GameObject godMode = DefaultControls.CreateToggle(sprites);
            godMode.name = "Invincibility";
            Place(godMode, panel.transform, topLeft, new Vector2(16, -95), new Vector2(132, 20));
            invincibility = godMode.GetComponent<Toggle>();
            Text toggleLabel = godMode.GetComponentInChildren<Text>();
            toggleLabel.text = "무적";
            toggleLabel.font = font;
            toggleLabel.fontSize = ControlFontSize;
            toggleLabel.color = Color.white;
            toggleLabel.alignment = TextAnchor.MiddleLeft;
            toggleLabel.verticalOverflow = VerticalWrapMode.Overflow;
            invincibility.onValueChanged.AddListener(SetInvincibility);

            fillUltimateButton = AddButton("Fill Ultimate Gauge", new Vector2(156, -89), new Vector2(192, 32),
                FillUltimate, out Text fillUltimateLabel);
            fillUltimateLabel.text = "궁극기 게이지 100%";

            AddLabel(panel.transform, "강화 카드 ID", 16, -124, 332, 20, CompactLabelFontSize);
            GameObject choices = DefaultControls.CreateDropdown(sprites);
            choices.name = "Augmentation IDs";
            Place(choices, panel.transform, topLeft, new Vector2(16, -147), new Vector2(262, 32));
            cardDropdown = choices.GetComponent<Dropdown>();
            cardDropdown.captionText.font = cardDropdown.itemText.font = font;
            cardDropdown.captionText.fontSize = cardDropdown.itemText.fontSize = CompactLabelFontSize;
            cardDropdown.captionText.color = cardDropdown.itemText.color = ControlTextColor;

            applyButton = AddButton("Apply Augmentation", new Vector2(286, -147), new Vector2(62, 32),
                ApplyCard, out Text applyLabel);
            applyLabel.text = "적용";
            feedback = AddLabel(panel.transform, string.Empty, 16, -184, 332, 20, CompactLabelFontSize);
            feedback.color = FeedbackTextColor;

            Button AddButton(string name, Vector2 position, Vector2 size, UnityAction onClick, out Text label)
            {
                GameObject control = DefaultControls.CreateButton(sprites);
                control.name = name;
                Place(control, panel.transform, topLeft, position, size);
                var button = control.GetComponent<Button>();
                label = control.GetComponentInChildren<Text>();
                label.font = font;
                label.fontSize = ControlFontSize;
                label.color = ControlTextColor;
                button.onClick.AddListener(onClick);
                return button;
            }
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
