using UnityEngine;
using UnityEngine.UI;

namespace ProjectU
{
    // Attach to a dedicated Text directly under a screen-space Canvas; never creates runtime UI.
    [DefaultExecutionOrder(410), DisallowMultipleComponent, RequireComponent(typeof(Text))]
    public sealed class InteractionPrompt : MonoBehaviour
    {
        private const string DefaultProgressFormat = "[G] {0} · {1:0}%";

        [SerializeField] private PlayerInteraction player;
        [SerializeField, Tooltip("{0}: button prompt text.")]
        private string pressFormat = "[G] {0}";
        [SerializeField, Tooltip("{0}: button prompt text.")]
        private string holdFormat = "[G] 길게 누르기 · {0}";
        [SerializeField, Tooltip("{0}: button prompt text, {1}: completed percentage from 0 to 100.")]
        private string progressFormat = DefaultProgressFormat;
        private Text label;
        private string displayedFormat;
        private string displayedPrompt;
        private float displayedProgress;

        private void Awake()
        {
            label = GetComponent<Text>();
            label.raycastTarget = false;
            label.enabled = false;
        }

        private void LateUpdate()
        {
            ButtonTrigger button = player != null ? player.CurrentButton : null;
            label.enabled = button != null;
            if (button == null) return;

            string format = pressFormat;
            float progress = -1f;
            if (button.InputMode != ButtonTriggerInputMode.Press)
            {
                format = holdFormat;
                float holdProgress = player.HoldProgress;
                if (player.IsHolding || holdProgress >= 1f)
                {
                    format = progressFormat;
                    progress = holdProgress * 100f;
                }
            }
            string prompt = button.PromptText;
            // Custom formats may display fractional percentages.
            float progressKey = progress >= 0f && format == DefaultProgressFormat
                ? Mathf.Floor(progress + 0.5f) : progress;
            if (format == displayedFormat && prompt == displayedPrompt && progressKey == displayedProgress) return;

            displayedFormat = format;
            displayedPrompt = prompt;
            displayedProgress = progressKey;
            label.text = progress >= 0f ? string.Format(format, prompt, progress) : string.Format(format, prompt);
        }

        private void OnDisable() { if (label != null) label.enabled = false; }

        private void Reset()
        {
            Text text = GetComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            RectTransform rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(600f, 80f);
        }
    }
}
