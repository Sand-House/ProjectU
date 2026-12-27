using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class SlayerSwordGrip : MonoBehaviour
    {
        [SerializeField] private Transform supportGrip;
        private Animator animator;
        private EnemyAI brain;
        private Transform wrist;
        private Transform knuckle;
        private Transform fingertip;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            brain = GetComponentInParent<EnemyAI>();
            wrist = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            knuckle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            fingertip = animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || supportGrip == null || wrist == null || knuckle == null || fingertip == null) return;
            // The right hand drives the blade. Retarget only the supporting palm, preserving wrist roll.
            bool release = brain.State == EnemyState.Dead || brain.State == EnemyState.Stun;
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, release ? 0f : 1f);
            Vector3 palm = (knuckle.position + fingertip.position) * 0.5f;
            animator.SetIKPosition(AvatarIKGoal.LeftHand, supportGrip.position + (wrist.position - palm));
        }
    }
}
