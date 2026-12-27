using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class StageIntro
    {
        [SerializeField] private PlayerCamera playerCamera;
        [SerializeField] private Canvas[] overlays = Array.Empty<Canvas>();
        [SerializeField, Min(0.1f)] private float duration = 3f;
        [SerializeField] private Vector3 start = new Vector3(-16f, 12f, -16f);
        [SerializeField] private Vector3 control = new Vector3(4f, 7f, -14f);
        [SerializeField] private Vector3 focus = Vector3.up;

        private float elapsed;
        public bool IsPlaying { get; private set; }

        internal void Begin()
        {
            elapsed = 0f;
            IsPlaying = true;
            foreach (Canvas overlay in overlays)
                if (overlay != null) overlay.enabled = false;
        }

        // PlayerCamera has already resolved this frame's shoulder pose in LateUpdate.
        internal bool Advance()
        {
            if (playerCamera == null || elapsed >= duration) return true;
            Transform view = playerCamera.transform;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            Vector3 position = Vector3.Lerp(Vector3.Lerp(start, control, t),
                Vector3.Lerp(control, view.position, t), t);
            Quaternion look = Quaternion.LookRotation(focus - position);
            view.SetPositionAndRotation(position, Quaternion.Slerp(look, view.rotation, t));
            elapsed += Time.deltaTime;
            return false;
        }

        internal void End()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            foreach (Canvas overlay in overlays)
                if (overlay != null) overlay.enabled = true;
        }
    }
}
