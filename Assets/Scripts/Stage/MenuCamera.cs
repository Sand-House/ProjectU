using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(Camera))]
    public sealed class MenuCamera : MonoBehaviour
    {
        [SerializeField] private Transform focus;
        [SerializeField, Range(0f, 90f)] private float arc = 14f;
        [SerializeField, Min(1f)] private float period = 48f;

        private Vector3 offset;
        private Quaternion orientation;
        private double startTime;

        private void Awake()
        {
            offset = transform.position - focus.position;
            orientation = transform.rotation;
            startTime = Time.unscaledTimeAsDouble;
        }

        private void LateUpdate()
        {
            float phase = (float)((Time.unscaledTimeAsDouble - startTime) / period) * 2f * Mathf.PI;
            Quaternion orbit = Quaternion.AngleAxis(arc * Mathf.Sin(phase), Vector3.up);
            transform.SetPositionAndRotation(focus.position + orbit * offset, orbit * orientation);
        }
    }
}
