using UnityEngine;

namespace ProjectU
{
    public abstract class ParticleEffectBase : EffectBase
    {
        private ParticleSystem[] systems;
        private float simulatedTime = -1f;

        protected override void InitializeVisual()
        {
            systems = GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem system in systems)
                system.gameObject.layer = gameObject.layer;
        }

        internal override bool TryBegin(Component source)
        {
            simulatedTime = -1f;
            return base.TryBegin(source);
        }

        protected sealed override void UpdateVisual(float progress)
        {
            UpdatePose(progress);

            // The activator owns game time. Simulate pauses Unity's automatic clock and
            // lets a hidden effect resume at its current phase. A small step emits time-zero bursts.
            float time = Mathf.Max(0.0001f, progress * CycleDuration);
            if (time == simulatedTime) return;
            bool restart = simulatedTime < 0f || time < simulatedTime;
            foreach (ParticleSystem system in systems)
                system.Simulate(restart ? time : time - simulatedTime, false, restart, false);
            simulatedTime = time;
        }

        protected abstract void UpdatePose(float progress);

        protected virtual void OnDisable()
        {
            simulatedTime = -1f;
            if (systems == null) return;
            foreach (ParticleSystem system in systems)
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
