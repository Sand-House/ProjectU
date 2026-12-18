using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(120)]
    public sealed class EnemyAnimation : MonoBehaviour
    {
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int ChaseState = Animator.StringToHash("Base Layer.Chase");
        private static readonly int CombatState = Animator.StringToHash("Base Layer.Combat");
        private static readonly int LandState = Animator.StringToHash("Base Layer.Land");
        private static readonly int StunState = Animator.StringToHash("Base Layer.Stun");
        private static readonly int AttackSpeed = Animator.StringToHash("AttackSpeed");
        private static readonly int MoveSpeedMultiplier = Animator.StringToHash("MoveSpeedMultiplier");

        [SerializeField] private GameObject visual;
        [SerializeField] private AnimationClip attackClip;
        [SerializeField] private Animator animator;
        [SerializeField] private ParticleSystem landEffect;

        private EnemyCombat combat;
        private EnemyAI brain;
        private Combatant owner;
        private bool playing;

        private void Awake()
        {
            combat = GetComponent<EnemyCombat>();
            brain = GetComponent<EnemyAI>();
            owner = GetComponent<Combatant>();
        }

        private void OnEnable()
        {
            if (brain == null) return;
            brain.OnStateChanged += PlayState;
            if (animator != null) SetAttackSubscriptions(true);
            PlayState(brain.State);
        }

        private void PlayState(EnemyState state)
        {
            if (state == EnemyState.Land && landEffect != null) landEffect.Play();
            if (animator == null) { ResetPose(); return; }
            switch (state)
            {
                case EnemyState.Idle:
                    animator.Play(IdleState, 0, 0f);
                    break;
                case EnemyState.Chase:
                    animator.Play(ChaseState, 0, 0f);
                    break;
                case EnemyState.Land:
                    animator.Play(animator.HasState(0, LandState) ? LandState : IdleState, 0, 0f);
                    break;
                case EnemyState.Stun:
                    animator.Play(animator.HasState(0, StunState) ? StunState : IdleState, 0, 0f);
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
                animator.SetFloat(AttackSpeed, action.TimingSpeedMultiplier);
                animator.Play(CombatState, 0, 0f);
                return;
            }
        }

        private void EndAttack()
        {
            if (brain.State == EnemyState.Combat) animator.Play(CombatState, 0, 1f);
            else PlayState(brain.State);
        }

        private void CancelAttack(ActionCancelReason reason)
        {
            if (reason != ActionCancelReason.Stunned) EndAttack();
        }

        private void Update()
        {
            if (animator == null) return;
            if (owner != null)
                animator.SetFloat(MoveSpeedMultiplier, owner.CrowdControl.MoveSpeedMultiplier);
            foreach (EnemyActionBase action in combat.Actions)
                if (action != null && action.IsAttackAction && action.IsActive)
                {
                    animator.SetFloat(AttackSpeed, action.TimingSpeedMultiplier);
                    break;
                }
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
            if (brain != null)
            {
                brain.OnStateChanged -= PlayState;
                if (animator != null) SetAttackSubscriptions(false);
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
