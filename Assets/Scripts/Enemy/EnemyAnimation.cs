using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(120)]
    public sealed class EnemyAnimation : MonoBehaviour
    {
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int ChaseState = Animator.StringToHash("Base Layer.Chase");
        private static readonly int CombatState = Animator.StringToHash("Base Layer.Combat");
        private static readonly int AttackSpeed = Animator.StringToHash("AttackSpeed");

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
            SetAttackSubscriptions(true);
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
            }
        }

        private void SetAttackSubscriptions(bool subscribe)
        {
            foreach (EnemyActionBase action in combat.Actions)
            {
                if (action == null || !action.IsAttackAction) continue;
                if (subscribe)
                {
                    action.OnStarted += PlayAttack;
                    action.OnFailed += EndAttack;
                    action.OnCancelled += CancelAttack;
                }
                else
                {
                    action.OnStarted -= PlayAttack;
                    action.OnFailed -= EndAttack;
                    action.OnCancelled -= CancelAttack;
                }
            }
        }

        private void PlayAttack()
        {
            foreach (EnemyActionBase action in combat.Actions)
            {
                if (action == null || !action.IsAttackAction || action.Phase != ActionPhase.Windup) continue;
                animator.SetFloat(AttackSpeed, action.SpeedMultiplier);
                animator.Play(CombatState, 0, 0f);
                return;
            }
        }

        private void EndAttack()
        {
            if (brain.State == EnemyState.Combat) animator.Play(CombatState, 0, 1f);
            else PlayState(brain.State);
        }

        private void CancelAttack(ActionCancelReason reason) => EndAttack();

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
            if (brain != null)
            {
                brain.OnStateChanged -= PlayState;
                SetAttackSubscriptions(false);
            }
            ResetPose();
        }

        private void ResetPose()
        {
            if (playing && visual != null && attackClip != null) attackClip.SampleAnimation(visual, 0f);
            playing = false;
        }
    }
}
