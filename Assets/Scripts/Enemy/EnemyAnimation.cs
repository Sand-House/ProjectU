using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(120)]
    public sealed class EnemyAnimation : MonoBehaviour
    {
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int ChaseState = Animator.StringToHash("Base Layer.Chase");
        private static readonly int CombatState = Animator.StringToHash("Base Layer.Combat");
        private static readonly int CombatTime = Animator.StringToHash("CombatTime");

        [SerializeField] private GameObject visual;
        [SerializeField] private AnimationClip attackClip;
        [SerializeField] private Animator animator;

        private EnemyCombat combat;
        private EnemyAI brain;
        private bool playing;

        private void Awake()
        {
            combat = GetComponent<EnemyCombat>();
            if (animator != null) brain = GetComponent<EnemyAI>();
        }

        private void OnEnable()
        {
            if (brain == null) return;
            brain.OnStateChanged += PlayState;
            PlayState(brain.State);
        }

        private void PlayState(EnemyState state)
        {
            switch (state)
            {
                case EnemyState.Idle:
                    animator.Play(IdleState, 0, 0f);
                    break;
                case EnemyState.Chase:
                    animator.Play(ChaseState, 0, 0f);
                    break;
                case EnemyState.Combat:
                    animator.Play(CombatState, 0, 0f);
                    break;
            }
        }

        private void Update()
        {
            if (brain == null || brain.State != EnemyState.Combat || attackClip == null) return;

            float normalizedTime = 1f;
            for (int index = 0; index < combat.Actions.Count; index++)
            {
                EnemyActionBase action = combat.Actions[index];
                if (!action.IsAttackAction || !action.IsActive) continue;

                // The configured windup ends at the strike frame. Phase progress also tracks attack speed.
                float time = action.Phase == ActionPhase.Windup
                    ? action.WindupTime * action.WindupProgress
                    : action.WindupTime + action.RecoveryTime * action.RecoveryProgress;
                normalizedTime = Mathf.Clamp01(time / attackClip.length);
                break;
            }
            animator.SetFloat(CombatTime, normalizedTime);
        }

        private void LateUpdate()
        {
            if (animator != null || visual == null || attackClip == null) return;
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

        private void OnDisable()
        {
            if (brain != null) brain.OnStateChanged -= PlayState;
            ResetPose();
        }

        private void ResetPose()
        {
            if (playing && visual != null && attackClip != null) attackClip.SampleAnimation(visual, 0f);
            playing = false;
        }
    }
}
