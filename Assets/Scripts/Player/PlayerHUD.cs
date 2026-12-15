using UnityEngine;
using UnityEngine.UI;

namespace ProjectU
{
    [DefaultExecutionOrder(400), DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerStat), typeof(PlayerCombat))]
    public sealed class PlayerHUD : MonoBehaviour
    {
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
        [SerializeField] private string deathText = "플레이어 사망";
        [SerializeField] private string choosingRewardText = "보상을 선택하여 계속하세요";
        [SerializeField] private string spawnFailedText = "적 생성 실패 · 설정 확인 후 재시도";
        [SerializeField] private string beforeStageText = "중앙 장치로 이동하세요";
        [SerializeField] private string afterStageText = "[G] 보상 선택";
        [SerializeField] private string combatText = "적을 처치하여 다음 웨이브로 진행하세요";

        private const string MissingSceneUIMessage = "PlayerHUD requires its scene Canvas and UI references.";

        private Mortal health;
        private Combatant owner;
        private PlayerStat stat;
        private PlayerCombat combat;
        private PlayerUltimateGauge ultimateGauge;
        private PlayerInteraction interaction;
        private bool viewReady;
        private int displayedHealth = -1;
        private int displayedMaxHealth = -1;
        private int displayedAmmo = -1;
        private int displayedMaxAmmo = -1;
        private string displayedAmmoFormat;
        private int displayedUltimatePercent = -1;
        private bool displayedUltimateReady;
        private Rect displayedSafeArea;
        private Vector2Int displayedScreenSize;
        private Image[] hitMarkerArms;
        private bool displayedCriticalHit;
        private double hitMarkerUntil;
        private double criticalHitMarkerUntil;

        public Canvas Canvas => canvas;

        private void Awake()
        {
            health = GetComponent<Mortal>();
            owner = GetComponent<Combatant>();
            stat = GetComponent<PlayerStat>();
            combat = GetComponent<PlayerCombat>();
            ultimateGauge = GetComponent<PlayerUltimateGauge>();
            interaction = GetComponent<PlayerInteraction>();
            viewReady = canvas != null && safeArea != null && healthWidget != null && ammoWidget != null &&
                crosshair != null && healthNumber != null && ammoNumber != null && prompt != null && healthFill != null;
            if (!viewReady)
            {
                Debug.LogError(MissingSceneUIMessage, this);
                enabled = false;
                return;
            }
            if (hitMarker != null) hitMarkerArms = hitMarker.GetComponentsInChildren<Image>(true);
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
                    Color color = ratio <= 0.3f ? lowHealthColor : healthColor;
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
                }
            }
            RefreshUltimate();
            bool showCrosshair = hasHealth && !health.isDead && combat != null && combat.isActiveAndEnabled && !hasInteractionPrompt &&
                (game == null || (game.isActiveAndEnabled && game.IsGameplayEnabled));
            crosshair.SetActive(showCrosshair);
            if (showCrosshair) RefreshHitMarker();
            else ClearHitMarker();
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
            float ratio = (float)current / maximum;
            RectTransform fill = ultimateFill.rectTransform;
            if (fill.anchorMax.x != ratio) fill.anchorMax = new Vector2(ratio, 1f);
            int percent = (int)(100L * current / maximum);
            bool ready = ultimateGauge.CanUse;
            if (percent == displayedUltimatePercent && ready == displayedUltimateReady) return;

            displayedUltimatePercent = percent;
            displayedUltimateReady = ready;
            ultimateNumber.text = ready ? $"[Q] {percent}%" : $"{percent}%";
            ultimateNumber.color = ultimateFill.color = ready ? new Color(1f, 0.81f, 0.37f) : healthColor;
        }

        private void RefreshPrompt(bool hasInteractionPrompt)
        {
            bool show = game != null && game.isActiveAndEnabled;
            if (show && hasInteractionPrompt && game.State == StageState.BeforeStage && !game.IsSpawnFailed &&
                (game.Result == GameResult.None || game.Result == GameResult.Stopped)) show = false;
            prompt.transform.parent.gameObject.SetActive(show);
            if (!show) return;
            string message = game.Result == GameResult.Won ? victoryText :
                game.Result == GameResult.Lost ? deathText :
                game.IsChoosingReward ? choosingRewardText :
                game.IsSpawnFailed ? spawnFailedText :
                game.State == StageState.BeforeStage ? beforeStageText :
                game.State == StageState.AfterStage ? afterStageText : combatText;
            if (prompt.text != message) prompt.text = message;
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
            RefreshPresentation();
            canvas.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (owner != null) owner.OnHitConfirmed -= HandleHitConfirmed;
            ClearHitMarker();
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
    }
}
