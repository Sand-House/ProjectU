using UnityEngine;

namespace ProjectU
{
    public sealed class SoilderPulseRifleEffect : ParticleEffectBase
    {
        [SerializeField] private Transform muzzleFlash;
        [SerializeField] private TrailRenderer tracer;
        [SerializeField] private Light flash;
        [SerializeField, Min(0f)] private float flashIntensity = 0.85f;
        [SerializeField, Min(0.01f)] private float flashRange = 1.35f;

        private Transform muzzle;
        private Vector3 origin;
        private Quaternion rotation;
        private float distance;
        private float travel;
        private bool startTrail;

        protected override void InitializeVisual()
        {
            base.InitializeVisual();
            tracer.gameObject.layer = gameObject.layer;
        }

        internal override bool TryBegin(Component source)
        {
            if (!(source is HitscanAttack rifle) || rifle.LastShotDirection == Vector3.zero) return false;

            origin = rifle.LastAttackPosition;
            distance = Vector3.Distance(origin, rifle.LastShotEndPoint);
            rotation = Quaternion.LookRotation(rifle.LastShotDirection);
            travel = Mathf.Lerp(0.35f, 0.68f, Mathf.Clamp01(distance / 35f));
            // A retracted shot must never place the flash on the far side of cover.
            muzzle = rifle.Origin != null && (rifle.Origin.position - origin).sqrMagnitude < 0.000001f
                ? rifle.Origin : null;
            startTrail = true;
            return base.TryBegin(source);
        }

        protected override void UpdatePose(float progress)
        {
            Place(origin, 1f);
            transform.rotation = rotation;
            muzzleFlash.position = muzzle != null ? muzzle.position : origin;
            float ignition = 1f - Mathf.SmoothStep(0f, 1f, progress / 0.45f);
            flash.enabled = ignition > 0f;
            flash.range = flashRange;
            flash.intensity = ignition * flashIntensity;

            // The shot stays on its original ray while the muzzle follows the animated rifle.
            float initial = Mathf.Min(1.6f, distance * 0.22f);
            float head = Mathf.Lerp(initial, distance, progress / travel);
            tracer.transform.localPosition = Vector3.forward * head;
            if (startTrail)
            {
                tracer.Clear();
                if (progress < travel) tracer.AddPosition(origin);
                startTrail = false;
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            startTrail = true;
            tracer.Clear();
        }
    }
}
