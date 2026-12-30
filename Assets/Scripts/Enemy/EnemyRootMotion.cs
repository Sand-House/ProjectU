using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class EnemyRootMotion : MonoBehaviour
    {
        private Animator animator;
        private EnemyCombat combat;
        private EnemyMotor motor;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            combat = GetComponentInParent<EnemyCombat>();
            motor = GetComponentInParent<EnemyMotor>();
        }

        private void OnAnimatorMove()
        {
            if (combat == null || motor == null || !combat.isActiveAndEnabled) return;
            AnimatorStateInfo state = animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            foreach (EnemyActionBase action in combat.Actions)
            {
                if (!(action is EnemyAttackAction attack) || !attack.UseRootMotion || !attack.IsActive ||
                    !attack.IsAvailable || !state.IsName(attack.AnimationState)) continue;
                motor.ApplyAttackMotion(animator.deltaPosition, out _);
                return;
            }
        }
    }
}
