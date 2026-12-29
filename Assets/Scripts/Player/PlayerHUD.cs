using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectU
{
    [DefaultExecutionOrder(400), DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerStat), typeof(PlayerCombat))]
    public sealed class PlayerHUD : MonoBehaviour
    {
        private const float LowHealthThreshold = 0.3f;
        private const float CooldownIconAlpha = 0.25f;
        private static readonly Color UltimateReadyColor = new Color(1f, 0.81f, 0.37f);

        [SerializeField] private GameManager game;
        [Header("Scene UI")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private RectTransform safeArea;
        [SerializeField] private GameObject healthWidget;
        [SerializeField] private GameObject ammoWidget;
        [SerializeField] private GameObject crosshair;
        [SerializeField] private RectTransform hitMarker;
        [SerializeField] private Text healthNumber;
        [SerializeField] private Text ammoNumber;
        [SerializeField] private Text prompt;
        [SerializeField] private Image healthFill;
        [SerializeField] private Text ultimateNumber;
        [SerializeField] private Image ultimateFill;
        [SerializeField] private GameObject ultimateIconWidget;
        [SerializeField] private Vector2 chargedUltimateNumberPosition = new Vector2(0f, -20f);
        [SerializeField] private ActionView[] actionViews = Array.Empty<ActionView>();
        [Header("Stamina")]
        [SerializeField] private Camera staminaCamera;
        [SerializeField] private RectTransform staminaWidget;
        [SerializeField] private Image staminaFill;
        [SerializeField, Min(0f)] private float staminaDisplaySeconds = 3f;
        [SerializeField] private float staminaAnchorHeight = 0.26f;
        [SerializeField, Min(0f)] private float staminaRightOffset = 0.5f;
        [Header("Health State Colors")]
        [SerializeField] private Color healthColor = new Color(0.94f, 0.97f, 1f);
        [SerializeField] private Color lowHealthColor = new Color(1f, 0.28f, 0.24f);

        [Header("Hit Marker")]
        [SerializeField] private Color hitMarkerColor = Color.white;
        [SerializeField] private Color criticalHitMarkerColor = new Color(1f, 0.22f, 0.22f);
        [SerializeField, Min(1f)] private float criticalHitMarkerScale = 1.25f;
        [SerializeField, Min(0.01f)] private float hitMarkerDuration = 0.16f;

        [Header("HUD Text")]
        [Tooltip("{0}: current magazine ammo, {1}: maximum magazine ammo. Supports rich text.")]
        [SerializeField] private string ammoFormat = "{0}<size=28><color=#CBD4DF> / {1}</color></size>";
        [Header("Prompt Text")]
        [SerializeField] private string victoryText = "모든 스테이지 클리어";
        [SerializeField] private string beforeStageText = "중앙 장치로 이동하세요";

        private const string MissingSceneUIMessage = "PlayerHUD requires its scene Canvas and UI references.";

        private Mortal health;
        private Combatant owner;
        private PlayerStat stat;
        private PlayerCombat combat;
        private PlayerUltimateGauge ultimateGauge;
        private PlayerStamina stamina;
        private PlayerInteraction interaction;
        private bool viewReady;
        private int displayedHealth = -1;
        private int displayedMaxHealth = -1;
        private int displayedAmmo = -1;
        private int displayedMaxAmmo = -1;
        private string displayedAmmoFormat;
        private int displayedUltimatePercent = -1;
        private bool displayedUltimateReady;
        private Vector2 ultimateNumberPosition;
        private Rect displayedSafeArea;
        private Vector2Int displayedScreenSize;
        private Image[] hitMarkerArms;
        private bool displayedCriticalHit;
        private double hitMarkerUntil;
        private double criticalHitMarkerUntil;
        private double staminaVisibleUntil;

        public Canvas Canvas => canvas;

        private void Awake()
        {
            health = GetComponent<Mortal>();
            owner = GetComponent<Combatant>();
            stat = GetComponent<PlayerStat>();
            combat = GetComponent<PlayerCombat>();
            ultimateGauge = GetComponent<PlayerUltimateGauge>();
            stamina = GetComponent<PlayerStamina>();
            interaction = GetComponent<PlayerInteraction>();
            viewReady = canvas != null && safeArea != null && healthWidget != null && ammoWidget != null &&
                crosshair != null && healthNumber != null && ammoNumber != null && prompt != null && healthFill != null;
            foreach (ActionView view in actionViews) viewReady &= view != null && view.IsAssigned;
            if (!viewReady)
            {
                Debug.LogError(MissingSceneUIMessage, this);
                enabled = false;
                return;
            }
            if (hitMarker != null) hitMarkerArms = hitMarker.GetComponentsInChildren<Image>(true);
            if (ultimateNumber != null) ultimateNumberPosition = ultimateNumber.rectTransform.anchoredPosition;
            PlayerInputReader reader = GetComponent<PlayerInputReader>();
            foreach (ActionView view in actionViews) view.SetKeyLabel(reader);
            RefreshPresentation();
            canvas.gameObject.SetActive(isActiveAndEnabled);
        }

        private void LateUpdate() => RefreshPresentation();

        private void RefreshPresentation()
        {
            RefreshSafeArea();
            bool hasInteractionPrompt = interaction != null && interaction.CurrentButton != null;
            RefreshPrompt(hasInteractionPrompt);
            bool hasHealth = health != null && stat != null;
            healthWidget.SetActive(hasHealth);
            ammoWidget.SetActive(combat != null);
            if (hasHealth)
            {
                int current = Mathf.Max(0, health.HP);
                int maximum = Mathf.Max(1, stat.MaxHealth);
                if (current != displayedHealth || maximum != displayedMaxHealth)
                {
                    displayedHealth = current;
                    displayedMaxHealth = maximum;
                    healthNumber.text = current.ToString();
                    float ratio = Mathf.Clamp01((float)current / maximum);
                    healthFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
                    Color color = ratio <= LowHealthThreshold ? lowHealthColor : healthColor;
                    healthNumber.color = healthFill.color = color;
                }
            }
            if (combat != null)
            {
                int current = combat.CurrentAmmo;
                int maximum = combat.MaxAmmo;
                if (current != displayedAmmo || maximum != displayedMaxAmmo || ammoFormat != displayedAmmoFormat)
                {
                    displayedAmmo = current;
                    displayedMaxAmmo = maximum;
                    displayedAmmoFormat = ammoFormat;
                    // Reserve ammo is unlimited; the denominator is the magazine capacity.
                    ammoNumber.text = string.Format(ammoFormat, current, maximum);
                    if (ammoWidget.transform is RectTransform ammoRect)
                        ammoRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Ceil(ammoNumber.preferredWidth));
                }
            }
            RefreshUltimate();
            RefreshStamina();
            foreach (ActionView view in actionViews) view.Refresh(combat);
            bool showCrosshair = GameSettings.Current.Crosshair && hasHealth && !health.isDead &&
                combat != null && combat.isActiveAndEnabled && !hasInteractionPrompt &&
                (game == null || (game.isActiveAndEnabled && game.IsGameplayEnabled));
            crosshair.SetActive(showCrosshair);
            if (showCrosshair) RefreshHitMarker();
            else ClearHitMarker();
        }

        private void HandleStaminaConsumed()
        {
            staminaVisibleUntil = Time.timeAsDouble + staminaDisplaySeconds;
        }

        private void HandleGameplayEnabledChanged(bool gameplayEnabled)
        {
            if (!gameplayEnabled) staminaVisibleUntil = 0d;
        }

        private void RefreshStamina()
        {
            if (staminaWidget == null || staminaFill == null || staminaCamera == null) return;

            if (stamina == null || !stamina.isActiveAndEnabled || health == null || health.isDead ||
                (game != null && (!game.isActiveAndEnabled || !game.IsGameplayEnabled)))
                staminaVisibleUntil = 0d;

            bool visible = false;
            if (Time.timeAsDouble < staminaVisibleUntil && staminaCamera.isActiveAndEnabled)
            {
                Vector3 anchor = transform.position + Vector3.up * staminaAnchorHeight +
                    staminaCamera.transform.right * staminaRightOffset;
                Vector3 screenPoint = staminaCamera.WorldToScreenPoint(anchor);
                if (screenPoint.z > staminaCamera.nearClipPlane &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,
                        screenPoint, null, out Vector2 canvasPoint))
                {
                    staminaWidget.localPosition = canvasPoint;
                    float maximum = stamina.Max;
                    staminaFill.fillAmount = maximum > 0f ? stamina.Current / maximum : 0f;
                    visible = true;
                }
            }
            staminaWidget.gameObject.SetActive(visible);
        }

        private void HandleHitConfirmed(bool critical)
        {
            hitMarkerUntil = Time.unscaledTimeAsDouble + hitMarkerDuration;
            if (critical) criticalHitMarkerUntil = hitMarkerUntil;
        }

        private void RefreshHitMarker()
        {
            if (hitMarker == null) return;
            double now = Time.unscaledTimeAsDouble;
            bool visible = now < hitMarkerUntil;
            bool critical = now < criticalHitMarkerUntil;
            if (visible && (!hitMarker.gameObject.activeSelf || critical != displayedCriticalHit))
            {
                displayedCriticalHit = critical;
                hitMarker.localScale = Vector3.one * (critical ? criticalHitMarkerScale : 1f);
                Color color = critical ? criticalHitMarkerColor : hitMarkerColor;
                foreach (Image arm in hitMarkerArms) arm.color = color;
            }
            hitMarker.gameObject.SetActive(visible);
        }

        private void ClearHitMarker()
        {
            hitMarkerUntil = criticalHitMarkerUntil = 0d;
            if (hitMarker != null) hitMarker.gameObject.SetActive(false);
        }

        private void RefreshUltimate()
        {
            if (ultimateGauge == null || ultimateNumber == null || ultimateFill == null) return;

            int current = ultimateGauge.Current;
            int maximum = ultimateGauge.Max;
            ultimateFill.fillAmount = (float)current / maximum;
            int percent = (int)(100L * current / maximum);
            bool full = ultimateGauge.IsFull;
            bool ready = ultimateGauge.CanUse;
            if (ultimateIconWidget != null)
            {
                ultimateIconWidget.SetActive(full);
                ultimateNumber.rectTransform.anchoredPosition = full ? chargedUltimateNumberPosition : ultimateNumberPosition;
            }
            if (percent == displayedUltimatePercent && ready == displayedUltimateReady) return;

            displayedUltimatePercent = percent;
            displayedUltimateReady = ready;
            ultimateNumber.text = ready && ultimateIconWidget == null ? $"[Q] {percent}%" : $"{percent}%";
            ultimateNumber.color = ultimateFill.color = ready ? UltimateReadyColor : healthColor;
        }

        private void RefreshPrompt(bool hasInteractionPrompt)
        {
            bool show = game != null && game.isActiveAndEnabled && game.State == StageState.BeforeStage &&
                (game.Result == GameResult.Won || (!hasInteractionPrompt && !game.IsSpawnFailed &&
                    (game.Result == GameResult.None || game.Result == GameResult.Stopped)));
            prompt.transform.parent.gameObject.SetActive(show);
            if (!show) return;
            string message = game.Result == GameResult.Won ? victoryText : beforeStageText;
            if (prompt.text != message) prompt.text = message;
        }

        [Serializable]
        private sealed class ActionView
        {
            [SerializeField] private PlayerActionSlot slot;
            [SerializeField] private Image icon;
            [SerializeField] private Text keyLabel;
            [SerializeField] private GameObject cooldownOverlay;
            [SerializeField] private Text cooldownNumber;

            public bool IsAssigned => icon != null && keyLabel != null && cooldownOverlay != null && cooldownNumber != null;

            public void SetKeyLabel(PlayerInputReader reader)
            {
                keyLabel.text = reader != null ? reader.GetActionKeyLabel(slot) : string.Empty;
            }

            public void Refresh(PlayerCombat combat)
            {
                PlayerActionBase action = combat != null ? combat.GetAction(slot) : null;
                icon.gameObject.SetActive(action != null && action.ActionIcon != null);
                icon.sprite = action != null ? action.ActionIcon : null;
                keyLabel.gameObject.SetActive(action != null);
                float remaining = action != null ? action.CooldownRemaining : 0f;
                bool coolingDown = remaining > 0f;
                Color iconColor = icon.color;
                iconColor.a = coolingDown ? CooldownIconAlpha : 1f;
                icon.color = iconColor;
                cooldownOverlay.SetActive(coolingDown);
                if (!coolingDown) return;
                string value = remaining >= 1f ? Mathf.Ceil(remaining).ToString("0") :
                    (Mathf.Ceil(remaining * 10f) / 10f).ToString("0.0");
                if (cooldownNumber.text != value) cooldownNumber.text = value;
            }
        }

        private void RefreshSafeArea()
        {
            Rect area = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size.x <= 0 || size.y <= 0 || (area == displayedSafeArea && size == displayedScreenSize)) return;
            displayedSafeArea = area;
            displayedScreenSize = size;
            safeArea.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safeArea.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }

        private void OnEnable()
        {
            if (!viewReady) return;
            if (owner != null && hitMarker != null) owner.OnHitConfirmed += HandleHitConfirmed;
            if (stamina != null) stamina.OnConsumed += HandleStaminaConsumed;
            if (game != null) game.OnGameplayEnabledChanged += HandleGameplayEnabledChanged;
            RefreshPresentation();
            canvas.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (owner != null) owner.OnHitConfirmed -= HandleHitConfirmed;
            if (stamina != null) stamina.OnConsumed -= HandleStaminaConsumed;
            if (game != null) game.OnGameplayEnabledChanged -= HandleGameplayEnabledChanged;
            staminaVisibleUntil = 0d;
            if (staminaWidget != null) staminaWidget.gameObject.SetActive(false);
            ClearHitMarker();
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
    }
}
