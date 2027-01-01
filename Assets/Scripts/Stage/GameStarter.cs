using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(-60), DisallowMultipleComponent, RequireComponent(typeof(ButtonTrigger))]
    public sealed class GameStarter : MonoBehaviour
    {
        [SerializeField] private GameManager game;
        [SerializeField] private Transform deviceBody;
        [SerializeField] private Collider bodyCollider;
        [SerializeField, Min(0f)] private float retractDistance = 1.4f;
        [SerializeField, Min(0.01f)] private float travelDuration = 1.5f;

        private ButtonTrigger button;
        private Vector3 raisedPosition;
        private float extension = 1f;

        private bool ShouldRaise => game != null && game.State == StageState.BeforeStage && !game.IsPreparingBossIntro &&
            (game.Result == GameResult.None || game.Result == GameResult.Stopped);
        private bool IsRaised => ShouldRaise && extension == 1f;
        private bool CanStart => IsRaised && game.isActiveAndEnabled && game.IsGameplayEnabled &&
            !game.IsRestarting && !game.IsSpawnFailed;

        private void Awake()
        {
            button = GetComponent<ButtonTrigger>();
            if (deviceBody != null) raisedPosition = deviceBody.localPosition;
        }

        private void OnEnable()
        {
            if (game != null) game.OnStageStateChanged += HandleStageStateChanged;
            RefreshAvailability();
        }

        private void Update()
        {
            if (deviceBody != null)
            {
                float nextExtension = Mathf.MoveTowards(extension, ShouldRaise ? 1f : 0f, Time.deltaTime / travelDuration);
                if (nextExtension != extension)
                {
                    extension = nextExtension;
                    float depth = Mathf.SmoothStep(retractDistance, 0f, extension);
                    // The FBX parent rotates and scales the mesh axes. Travel is vertical in world meters.
                    deviceBody.localPosition = raisedPosition + deviceBody.parent.InverseTransformVector(Vector3.down * depth);
                }
            }

            // Refresh before player input, including when a spawn fails without changing the phase.
            RefreshAvailability();
        }

        private void OnDisable()
        {
            if (game != null) game.OnStageStateChanged -= HandleStageStateChanged;
            RefreshAvailability();
        }

        private void HandleStageStateChanged(StageState state) => RefreshAvailability();

        public void StartGame()
        {
            if (!isActiveAndEnabled || !CanStart) return;
            game.TryStartStage();
            RefreshAvailability();
        }

        private void RefreshAvailability()
        {
            bool canInteract = isActiveAndEnabled && CanStart;
            button.Interactable = canInteract;
            if (button.TriggerRange != null) button.TriggerRange.enabled = canInteract;
            if (bodyCollider != null) bodyCollider.enabled = isActiveAndEnabled && IsRaised;
        }
    }
}
