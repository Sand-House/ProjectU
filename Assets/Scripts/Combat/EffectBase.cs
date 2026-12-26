using UnityEngine;

namespace ProjectU
{
    public abstract class EffectBase : MonoBehaviour
    {
        private const float MinCycleDuration = 0.01f;
        private const float MinParentScale = 0.001f;

        [SerializeField, Min(MinCycleDuration), Tooltip("Game seconds per effect cycle and one-shot playback.")]
        private float cycleDuration = 1f;

        private bool initialized;
        protected EffectActivator Activator { get; private set; }
        public float CycleDuration => float.IsFinite(cycleDuration) ? Mathf.Max(MinCycleDuration, cycleDuration) : 1f;

        internal void Bind(EffectActivator activator) => Activator = activator;
        internal virtual bool TryBegin(Component source)
        {
            OnPlay();
            return true;
        }

        internal void Sample(double elapsed)
        {
            if (!initialized)
            {
                InitializeVisual();
                initialized = true;
            }
            float duration = CycleDuration;
            float progress = (float)(elapsed % duration) / duration;
            UpdateVisual(progress);
        }

        protected virtual void InitializeVisual() { }
        protected virtual void OnPlay() { }
        protected abstract void UpdateVisual(float progress);

        protected void Place(Vector3 position, float scale)
        {
            transform.SetPositionAndRotation(position, Quaternion.identity);
            Vector3 parentScale = Activator.transform.lossyScale;
            transform.localScale = new Vector3(scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.x)),
                scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.y)), scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.z)));
        }
    }
}
