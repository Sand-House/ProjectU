using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class BossIntro
    {
        [SerializeField] private PlayerCamera playerCamera;
        [SerializeField] private Transform playerStart;
        [SerializeField] private Canvas[] overlays = Array.Empty<Canvas>();
        [SerializeField] private Vector3 shotOffset = new Vector3(5f, 3.8f, 9f);
        [SerializeField, Min(0.1f)] private float returnDuration = 0.85f;

        private EnemyAI boss;
        private Transform focus;
        private Vector3 shotPosition;
        private float holdDuration;
        private double startedAt;
        private bool[] overlayStates;

        public bool IsPlaying { get; private set; }
        internal Transform PlayerStart => playerStart;
        internal bool IsConfigured => playerCamera != null && playerCamera.isActiveAndEnabled && playerStart != null &&
            AttackDataBase.IsFinite(shotOffset) && shotOffset.sqrMagnitude > 0.01f &&
            returnDuration > 0f && !float.IsInfinity(returnDuration);

        internal void Begin(EnemyAI subject, float landDuration)
        {
            boss = subject;
            Animator animator = boss.GetComponentInChildren<Animator>();
            focus = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
            shotPosition = boss.transform.position + boss.transform.rotation * shotOffset;
            holdDuration = landDuration;
            startedAt = Time.timeAsDouble;
            IsPlaying = true;
            overlayStates = new bool[overlays.Length];
            for (int index = 0; index < overlays.Length; index++)
            {
                Canvas overlay = overlays[index];
                if (overlay == null) continue;
                overlayStates[index] = overlay.enabled;
                overlay.enabled = false;
            }
            playerCamera.FacePoint(boss.transform.position + Vector3.up * 1.35f);
            ApplyShot(0f);
        }

        // GameManager runs after PlayerCamera has resolved its gameplay follow pose.
        internal bool Advance()
        {
            if (boss == null || !boss.isActiveAndEnabled || boss.State == EnemyState.Dead || !IsConfigured) return true;
            float blend = Mathf.SmoothStep(0f, 1f, (float)(Time.timeAsDouble - startedAt - holdDuration) / returnDuration);
            if (blend >= 1f) return true;
            ApplyShot(blend);
            return false;
        }

        private void ApplyShot(float blend)
        {
            Transform view = playerCamera.transform;
            Vector3 focusPoint = focus != null ? focus.position : boss.transform.position + Vector3.up * 1.35f;
            Quaternion shotRotation = Quaternion.LookRotation(focusPoint - shotPosition);
            view.SetPositionAndRotation(Vector3.Lerp(shotPosition, view.position, blend),
                Quaternion.Slerp(shotRotation, view.rotation, blend));
        }

        internal void End()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            if (playerCamera != null && playerCamera.isActiveAndEnabled) playerCamera.ApplyFollowPose();
            for (int index = 0; index < overlays.Length; index++)
                if (overlays[index] != null) overlays[index].enabled = overlayStates[index];
            overlayStates = null;
            boss = null;
            focus = null;
        }
    }
}
