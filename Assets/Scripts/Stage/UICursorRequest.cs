using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    // Attach to any UI that needs a pointer for as long as it is active.
    [DisallowMultipleComponent]
    public sealed class UICursorRequest : MonoBehaviour
    {
        private static readonly HashSet<UICursorRequest> requests = new HashSet<UICursorRequest>();
        private static bool gameplayCapture;

        internal static bool IsRequested => requests.Count > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            requests.Clear();
            gameplayCapture = false;
        }

        internal static void SetGameplayCapture(bool capture)
        {
            gameplayCapture = capture;
            Apply();
        }

        private void OnEnable()
        {
            requests.Add(this);
            Apply();
        }

        private void OnDisable()
        {
            requests.Remove(this);
            Apply();
        }

        private static void Apply()
        {
            bool captured = gameplayCapture && !IsRequested;
            CursorLockMode lockMode = captured ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != lockMode) Cursor.lockState = lockMode;
            if (Cursor.visible == captured) Cursor.visible = !captured;
        }
    }
}
