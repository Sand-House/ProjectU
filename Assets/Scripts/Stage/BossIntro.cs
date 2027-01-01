using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class BossIntro
    {
        private const float EntranceFrameRate = 60f;
        private const float EntranceFieldOfView = 36f;
        private const float OutroFieldOfView = 38f;

        [SerializeField] private PlayerCamera playerCamera;
        [SerializeField] private Transform playerStart;
        [SerializeField] private Canvas[] overlays = Array.Empty<Canvas>();
        [SerializeField] private Vector3 shotOffset = new Vector3(5f, 3.8f, 9f);
        [SerializeField, Min(0.1f)] private float returnDuration = 0.85f;
        [SerializeField, Tooltip("Boss that uses the Mid Boss Entrance preview's camera path.")]
        private EnemyUnitData vanguardUnit;

        private EnemyAI boss;
        private Camera viewCamera;
        private Transform focus;
        private Transform hips;
        private Transform head;
        private Vector3 shotPosition;
        private Quaternion outroFacing;
        private Vector3 outroFocus;
        private float outroDuration;
        private float gameplayFieldOfView;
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
            if (animator != null && animator.isHuman)
            {
                focus = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (vanguardUnit != null && boss.GetComponent<UnitDataContainer>().UnitData == vanguardUnit)
                {
                    hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    head = animator.GetBoneTransform(HumanBodyBones.Head);
                    // The boss spawns in LateUpdate. Evaluate Land before drawing the opening cut.
                    if (hips != null && head != null) animator.Update(0f);
                }
            }
            shotPosition = boss.transform.position + boss.transform.rotation * shotOffset;
            holdDuration = landDuration;
            CaptureView();
            playerCamera.FacePoint(boss.transform.position + Vector3.up * 1.35f);
            ApplyShot(0f, 0f);
        }

        internal void BeginOutro(EnemyAI subject, float duration)
        {
            if (subject == null || playerCamera == null || !playerCamera.isActiveAndEnabled) return;
            Transform root = subject.transform;
            outroFacing = root.rotation;
            Animator animator = subject.GetComponentInChildren<Animator>(true);
            focus = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            outroFocus = focus != null ? focus.position : root.position + Vector3.up * 1.2f;
            outroDuration = duration;
            CaptureView();
            AdvanceOutro();
        }

        private void CaptureView()
        {
            viewCamera = playerCamera.GetComponent<Camera>();
            gameplayFieldOfView = viewCamera.fieldOfView;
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
        }

        internal void AdvanceOutro()
        {
            if (!IsPlaying || playerCamera == null || !playerCamera.isActiveAndEnabled) return;
            float elapsed = (float)(Time.timeAsDouble - startedAt);
            float handoff = Mathf.Min(returnDuration, outroDuration * 0.25f);
            float shotDuration = outroDuration - handoff;
            float travel = Ease(elapsed, 0f, shotDuration);
            float blend = Ease(elapsed, shotDuration, outroDuration);

            if (focus != null && focus.gameObject.activeInHierarchy)
                outroFocus = Vector3.Lerp(outroFocus, focus.position, 1f - Mathf.Exp(-9f * Time.deltaTime));
            Vector3 target = outroFocus + Vector3.up * 0.18f;
            Vector3 offset = outroFacing * (Quaternion.Euler(0f, Mathf.Lerp(36f, 68f, travel), 0f)
                * Vector3.forward * Mathf.Lerp(5.2f, 6.6f, travel)) + Vector3.up * Mathf.Lerp(1.6f, 2.5f, travel);
            Vector3 position = playerCamera.ResolvePosition(target, offset);
            Quaternion rotation = Quaternion.LookRotation(-offset);
            Transform view = playerCamera.transform;
            view.SetPositionAndRotation(Vector3.Lerp(position, view.position, blend),
                Quaternion.Slerp(rotation, view.rotation, blend));
            viewCamera.fieldOfView = Mathf.Lerp(OutroFieldOfView, gameplayFieldOfView, blend);
        }

        // GameManager runs after PlayerCamera has resolved its gameplay follow pose.
        internal bool Advance()
        {
            if (boss == null || !boss.isActiveAndEnabled || boss.State == EnemyState.Dead || !IsConfigured) return true;
            float elapsed = (float)(Time.timeAsDouble - startedAt);
            float blend = Mathf.SmoothStep(0f, 1f, (elapsed - holdDuration) / returnDuration);
            if (blend >= 1f) return true;
            ApplyShot(Mathf.Min(elapsed, holdDuration), blend);
            return false;
        }

        private void ApplyShot(float elapsed, float blend)
        {
            Transform view = playerCamera.transform;
            float fieldOfView = gameplayFieldOfView;
            Pose shot;
            if (hips != null && head != null)
            {
                shot = EvaluateEntranceShot(elapsed * EntranceFrameRate, out fieldOfView);
            }
            else
            {
                Vector3 focusPoint = focus != null ? focus.position : boss.transform.position + Vector3.up * 1.35f;
                shot = new Pose(shotPosition, Quaternion.LookRotation(focusPoint - shotPosition));
            }

            view.SetPositionAndRotation(Vector3.Lerp(shot.position, view.position, blend),
                Quaternion.Slerp(shot.rotation, view.rotation, blend));
            viewCamera.fieldOfView = Mathf.Lerp(fieldOfView, gameplayFieldOfView, blend);
        }

        // Camera coordinates from Modeling/Mid Boss Entrance.mp4, relative to the spawned boss.
        private Pose EvaluateEntranceShot(float frame, out float fieldOfView)
        {
            Transform root = boss.transform;
            Vector3 hip = hips.position;
            Vector3 up = root.up;
            Vector3 forward = root.forward;
            fieldOfView = EntranceFieldOfView;

            Pose FrameSubject(Vector3 target, float yaw, float pitch, float distance, float roll)
            {
                Vector3 offset = root.rotation * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * distance);
                Quaternion rotation = Quaternion.LookRotation(-offset, up) * Quaternion.Euler(0f, 0f, roll);
                return new Pose(target + offset, rotation);
            }

            if (frame < 76f)
            {
                float t = frame / 76f;
                Vector3 target = hip - up * 0.13f + (-root.right * 1.95f + forward * 1.1f) * (1f - t);
                return FrameSubject(target, 18f + 14f * t, -23f + 17f * t, 10.4f - 5.18f * t, -7f + 6f * t);
            }

            // The extended aim hold delays the pullback by 15 frames.
            float movement = frame - 15f * Ease(frame, 250f, 297f);
            float Move(float start, float end) => Ease(movement, start, end);
            if (frame < 143f)
            {
                float t = Move(83f, 143f);
                Vector3 target = hip + up * (-0.52f + 0.57f * t) + forward * 0.32f;
                return FrameSubject(target, 66f - 47f * t, 4f - 10f * t, 8.52f - 3.18f * t, 7f * (1f - t));
            }

            float track = Move(229f, 280f);
            float pullback = Move(282f, 324f);
            float zoom = Move(210f, 228f);
            float look = Move(143f, 163f);
            float lift = Move(157f, 199f);
            Vector3 wide = hip + up * 0.044f + forward * 0.31f;
            Vector3 eyes = Vector3.Lerp(head.position + up * 0.045f, wide, lift);
            Vector3 aim = head.position + root.right * 0.092f - up * 0.06f + forward * 0.84f;
            Vector3 focusPoint = Vector3.Lerp(Vector3.Lerp(eyes, aim, zoom), hip - up * 0.25f + forward * 0.31f, pullback);
            focusPoint -= forward * (0.155f * (Move(208f, 227f) - Move(227f, 250f)));

            fieldOfView -= 8f * (zoom - pullback) + 6f * (Move(218f, 228f) - Move(279f, 297f));
            return FrameSubject(focusPoint, 12f - 9f * look - 24f * lift + 11f * zoom + 5f * track + 18f * pullback,
                4f - 9f * look - 2f * lift + 5f * zoom + 8f * pullback,
                2.38f - 0.18f * look + 3.66f * lift - 3.42f * zoom - 0.12f * track + 3.74f * pullback, 0f);
        }

        private static float Ease(float frame, float start, float end)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, frame));

        internal void End()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            if (viewCamera != null) viewCamera.fieldOfView = gameplayFieldOfView;
            if (playerCamera != null && playerCamera.isActiveAndEnabled) playerCamera.ApplyFollowPose();
            for (int index = 0; index < overlays.Length; index++)
                if (overlays[index] != null) overlays[index].enabled = overlayStates[index];
            overlayStates = null;
            boss = null;
            viewCamera = null;
            focus = hips = head = null;
        }
    }
}
