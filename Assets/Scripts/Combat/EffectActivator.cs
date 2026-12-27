using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(200), DisallowMultipleComponent]
    public sealed class EffectActivator : MonoBehaviour
    {
        [SerializeField] private EffectCatalog catalog;
        [SerializeField, Tooltip("Optional head anchor for units without a Humanoid avatar.")]
        private Transform headAnchor;

        private readonly Dictionary<EffectType, Playback> effects = new Dictionary<EffectType, Playback>();
        private Collider body;

        public void PlayEffect(EffectType effectType, float playTime = 0f)
            => PlayEffect(effectType, playTime, null);

        internal void PlayEffect(EffectType effectType, float playTime, object source)
        {
            if (!float.IsFinite(playTime) || playTime < 0f || !gameObject.activeInHierarchy) return;
            if (TryGetPlayback(effectType, out Playback playback))
                RequestPlayback(playback, playTime, false, source);
        }

        public void PlayEffectAtOnce(EffectType effectType) => PlayEffectAtOnce(effectType, null);

        public void PlayEffectAtOnce(EffectType effectType, Component source) => PlayEffectAtOnce(effectType, (object)source);

        internal void PlayEffectAtOnce(EffectType effectType, object source)
        {
            if (!gameObject.activeInHierarchy) return;
            if (TryGetPlayback(effectType, out Playback playback))
                RequestPlayback(playback, playback.Instance.CycleDuration, true, source);
        }

        public void Stop(EffectType effectType)
        {
            if (effects.TryGetValue(effectType, out Playback playback)) StopPlayback(playback);
        }

        public void StopAll()
        {
            foreach (Playback playback in effects.Values) StopPlayback(playback);
        }

        private bool TryGetPlayback(EffectType effectType, out Playback playback)
        {
            if (effects.TryGetValue(effectType, out playback) && playback.Instance != null) return true;

            if (catalog == null) catalog = Resources.Load<EffectCatalog>("EffectCatalog");
            if (catalog == null || !catalog.TryGetPrefab(effectType, out EffectBase prefab))
            {
                Debug.LogWarning($"No assigned effect prefab for {effectType}.", this);
                return false;
            }

            EffectBase instance = Instantiate(prefab, transform);
            instance.name = prefab.name;
            instance.gameObject.layer = gameObject.layer;
            instance.gameObject.hideFlags = HideFlags.DontSave;
            instance.gameObject.SetActive(false);
            instance.Bind(this);
            playback = new Playback(instance);
            effects[effectType] = playback;
            return true;
        }

        private void RequestPlayback(Playback playback, float playTime, bool restart, object source = null)
        {
            double now = Time.timeAsDouble;
            if (restart || !playback.Requested || now >= playback.EndsAt)
            {
                if (!playback.Instance.TryBegin(source)) return;
                playback.StartedAt = now;
            }

            // Repeated loop requests extend the lifetime without resetting its animation phase.
            playback.Requested = true;
            playback.EndsAt = playTime == 0f ? double.PositiveInfinity : now + playTime;
            if (enabled) UpdatePlayback(playback, now);
        }

        private static void UpdatePlayback(Playback playback, double now)
        {
            if (!playback.Requested) return;
            if (playback.Instance == null || now >= playback.EndsAt)
            {
                StopPlayback(playback);
                return;
            }

            if (!playback.Instance.gameObject.activeSelf) playback.Instance.gameObject.SetActive(true);
            playback.Instance.Sample(now - playback.StartedAt);
        }

        private static void StopPlayback(Playback playback)
        {
            playback.Requested = false;
            if (playback.Instance != null) playback.Instance.gameObject.SetActive(false);
        }

        private void OnEnable() => UpdateEffects();
        private void LateUpdate() => UpdateEffects();

        private void UpdateEffects()
        {
            double now = Time.timeAsDouble;
            foreach (Playback playback in effects.Values) UpdatePlayback(playback, now);
        }

        private void OnDisable()
        {
            if (!gameObject.activeInHierarchy)
            {
                StopAll();
                return;
            }

            // Disabling only the activator hides playback; the game-time deadline is retained.
            foreach (Playback playback in effects.Values)
                if (playback.Instance != null) playback.Instance.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            foreach (Playback playback in effects.Values)
                if (playback.Instance != null) Destroy(playback.Instance.gameObject);
        }

        internal Bounds BodyBounds
        {
            get
            {
                if (body == null) body = GetComponent<Collider>();
                if (body != null && body.enabled && body.bounds.size.sqrMagnitude > 0f)
                    return body.bounds;
                return new Bounds(transform.position + Vector3.up, new Vector3(1f, 2f, 1f));
            }
        }

        internal Transform FindHead()
        {
            if (headAnchor != null) return headAnchor;
            foreach (Animator animator in GetComponentsInChildren<Animator>())
            {
                if (animator.avatar == null || !animator.avatar.isValid || !animator.isHuman) continue;
                Transform bone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (bone != null) return bone;
            }
            return transform.Find("Head");
        }

        private sealed class Playback
        {
            public EffectBase Instance { get; }
            public bool Requested;
            public double StartedAt;
            public double EndsAt;

            public Playback(EffectBase instance) => Instance = instance;
        }
    }
}
