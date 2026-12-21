using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class SoilderFootstepEvents : MonoBehaviour
    {
        private readonly List<AnimatorClipInfo> clips = new List<AnimatorClipInfo>();
        private Animator animator;
        private SoilderSfx sounds;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            sounds = GetComponentInParent<SoilderSfx>();
        }

        // Animation Events are delivered to the Animator's GameObject.
        public void OnFootstep(AnimationEvent animationEvent)
        {
            if (!isActiveAndEnabled || sounds == null || !animationEvent.isFiredByAnimator) return;

            int stateHash = animationEvent.animatorStateInfo.fullPathHash;
            if (animator.GetCurrentAnimatorStateInfo(0).fullPathHash == stateHash)
                animator.GetCurrentAnimatorClipInfo(0, clips);
            else if (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).fullPathHash == stateHash)
                animator.GetNextAnimatorClipInfo(0, clips);
            else return;

            // Multiple directional motions can send events from the same blend tree.
            // Only the strongest motion supplies the footfall, including equal-weight diagonals.
            AnimatorClipInfo dominant = default;
            foreach (AnimatorClipInfo clip in clips)
                if (clip.weight > dominant.weight) dominant = clip;

            if (dominant.clip == animationEvent.animatorClipInfo.clip) sounds.PlayFootstep();
        }
    }
}
