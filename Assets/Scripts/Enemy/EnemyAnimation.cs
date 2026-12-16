using UnityEngine;

namespace ProjectU
{
    // The strike is authored at the midpoint. Gameplay owns both halves of the clip.
    [DefaultExecutionOrder(120)]
    public sealed class EnemyAnimation : MonoBehaviour
    {
        [SerializeField] private GameObject visual;
        [SerializeField] private AnimationClip attackClip;
        private EnemyCombat combat;
        private bool playing;

        private void Awake() => combat = GetComponent<EnemyCombat>();

        private void LateUpdate()
        {
            if (visual == null || attackClip == null) return;
            for (int index = 0; index < combat.Actions.Count; index++)
            {
                EnemyActionBase action = combat.Actions[index];
                if (!action.IsActive) continue;
                float progress = action.Phase == ActionPhase.Windup
                    ? action.WindupProgress * 0.5f
                    : 0.5f + action.RecoveryProgress * 0.5f;
                attackClip.SampleAnimation(visual, progress * attackClip.length);
                playing = true;
                return;
            }
            ResetPose();
        }

        private void OnDisable() => ResetPose();

        private void ResetPose()
        {
            if (playing && visual != null && attackClip != null) attackClip.SampleAnimation(visual, 0f);
            playing = false;
        }
    }
}
