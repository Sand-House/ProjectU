using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    // Scene-owned voices outlive the projectiles and units that requested them.
    [DefaultExecutionOrder(-300), DisallowMultipleComponent]
    public sealed class SfxPlayer : MonoBehaviour
    {
        private const float MinSpatialDistance = 0.01f;

        [System.Serializable]
        private sealed class ClipVolume
        {
            [SerializeField] private AudioClip clip;
            [SerializeField, Range(0f, 1f)] private float volume = 1f;

            public AudioClip Clip => clip;
            public float Volume => Mathf.Clamp01(volume);
        }

        [Header("Volume")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField] private ClipVolume[] clipVolumes = System.Array.Empty<ClipVolume>();
        [Header("Spatial Audio")]
        [SerializeField, Min(MinSpatialDistance)] private float minDistance = 2f;
        [SerializeField, Min(MinSpatialDistance)] private float maxDistance = 35f;

        private sealed class Voice
        {
            public AudioSource Source;
            public long PlaybackId;
            public int StartedFrame = -1;
        }

        private static SfxPlayer instance;
        private static long nextPlaybackId;
        private readonly List<Voice> voices = new List<Voice>();
        public static float EffectsVolume => GameSettings.Current.Effects / 100f;

        public static void Play2D(AudioClip clip)
        {
            if (instance != null && clip != null) instance.Play(clip, Vector3.zero, false);
        }

        public static long Play3D(AudioClip clip, Vector3 position) =>
            instance != null && clip != null ? instance.Play(clip, position, true) : 0;

        public static void Stop(long playbackId)
        {
            if (instance == null || playbackId == 0) return;
            foreach (Voice voice in instance.voices)
            {
                if (voice.PlaybackId != playbackId) continue;
                voice.Source.Stop();
                voice.PlaybackId = 0;
                return;
            }
        }

        private void OnEnable() => instance = this;

        private long Play(AudioClip clip, Vector3 position, bool spatial)
        {
            Voice voice = null;
            foreach (Voice candidate in voices)
            {
                if (candidate.PlaybackId != 0 && (candidate.StartedFrame == Time.frameCount ||
                    AudioListener.pause || candidate.Source.isPlaying)) continue;
                voice = candidate;
                break;
            }
            if (voice == null)
            {
                var emitter = new GameObject("SFX Voice");
                emitter.transform.SetParent(transform, false);
                var source = emitter.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                voice = new Voice { Source = source };
                voices.Add(voice);
            }

            AudioSource output = voice.Source;
            output.transform.position = spatial ? position : transform.position;
            output.spatialBlend = spatial ? 1f : 0f;
            output.minDistance = Mathf.Max(MinSpatialDistance, minDistance);
            output.maxDistance = Mathf.Max(output.minDistance, maxDistance);
            output.clip = clip;
            output.volume = GetVolume(clip);
            voice.PlaybackId = ++nextPlaybackId;
            voice.StartedFrame = Time.frameCount;
            output.Play();
            return voice.PlaybackId;
        }

        internal static void RefreshVolume()
        {
            if (instance == null) return;
            foreach (Voice voice in instance.voices)
                voice.Source.volume = instance.GetVolume(voice.Source.clip);
        }

        private float GetVolume(AudioClip clip)
        {
            float master = Mathf.Clamp01(masterVolume) * EffectsVolume;
            if (clipVolumes == null) return master;
            foreach (ClipVolume setting in clipVolumes)
                if (setting != null && setting.Clip == clip)
                    return master * setting.Volume;
            return master;
        }

        private void OnDisable()
        {
            if (instance == this) instance = null;
            foreach (Voice voice in voices)
            {
                voice.Source.Stop();
                voice.PlaybackId = 0;
            }
        }
    }
}
