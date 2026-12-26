using UnityEngine;

namespace ProjectU
{
    public abstract class EffectBase : MonoBehaviour
    {
        private const float MinCycleDuration = 0.01f;
        private const float MinParentScale = 0.001f;
        private const float InitialParticleStep = 0.0001f;

        [SerializeField, Min(MinCycleDuration), Tooltip("Game seconds per effect cycle and one-shot playback.")]
        private float cycleDuration = 1f;

        private ParticleSystem[] systems;
        private float simulatedTime = -1f;
        protected EffectActivator Activator { get; private set; }
        public float CycleDuration => float.IsFinite(cycleDuration) ? Mathf.Max(MinCycleDuration, cycleDuration) : 1f;

        internal void Bind(EffectActivator activator) => Activator = activator;
        internal virtual bool TryBegin(Component source)
        {
            simulatedTime = -1f;
            OnPlay();
            return true;
        }

        internal void Sample(double elapsed)
        {
            if (systems == null)
            {
                systems = GetComponentsInChildren<ParticleSystem>(true);
                foreach (ParticleSystem system in systems)
                    system.gameObject.layer = gameObject.layer;
                InitializeVisual();
            }
            float duration = CycleDuration;
            float time = (float)(elapsed % duration);
            UpdateVisual(time / duration);

            // Sample the activator's clock, including a resumed cycle and bursts at time zero.
            time = Mathf.Max(InitialParticleStep, time);
            if (time == simulatedTime) return;
            bool restart = simulatedTime < 0f || time < simulatedTime;
            float step = restart ? time : time - simulatedTime;
            foreach (ParticleSystem system in systems)
                system.Simulate(step, false, restart, false);
            simulatedTime = time;
        }

        protected virtual void InitializeVisual() { }
        protected virtual void OnPlay() { }
        protected abstract void UpdateVisual(float progress);

        protected virtual void OnDisable()
        {
            simulatedTime = -1f;
            if (systems == null) return;
            foreach (ParticleSystem system in systems)
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        protected void Place(Vector3 position, float scale)
        {
            transform.SetPositionAndRotation(position, Quaternion.identity);
            Vector3 parentScale = Activator.transform.lossyScale;
            transform.localScale = new Vector3(scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.x)),
                scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.y)), scale / Mathf.Max(MinParentScale, Mathf.Abs(parentScale.z)));
        }
    }
}
