using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectU
{
    [Serializable]
    internal struct GameSettings
    {
        private const string SaveKey = "ProjectU.Settings.v2";
        private const string LegacySaveKey = "ProjectU.Settings.v1";
        internal const float MinSensitivity = 1f;
        internal const float MaxSensitivity = 100f;
        internal const float DefaultSensitivity = 50f;
        internal const float DefaultAimSensitivity = 37.5f;
        internal static readonly int[] FrameRates = { 30, 60, 120, 144, -1 };
        internal static readonly FullScreenMode[] Modes =
        {
            FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow, FullScreenMode.Windowed
        };

        public FullScreenMode Mode;
        public int Width, Height, FrameRate, Quality;
        public bool VSync;
        public int Master, Music, Effects, UI;
        public float Sensitivity, AimSensitivity;
        public bool Crosshair;

        internal static GameSettings Defaults => new GameSettings
        {
            Mode = FullScreenMode.ExclusiveFullScreen, Width = 1920, Height = 1080,
            FrameRate = 120, Quality = 2, Master = 80, Music = 65, Effects = 90, UI = 75,
            Sensitivity = DefaultSensitivity, AimSensitivity = DefaultAimSensitivity, Crosshair = true
        };

        internal static GameSettings Current { get; private set; } = Defaults;
        private static UniversalRenderPipelineAsset original;
        private static UniversalRenderPipelineAsset scaled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            original = null;
            scaled = null;
            GameSettings settings = Defaults;
            string json = PlayerPrefs.GetString(SaveKey);
            bool legacy = json.Length == 0;
            if (legacy) json = PlayerPrefs.GetString(LegacySaveKey);
            if (json.Length > 0)
            {
                try
                {
                    settings = ReadSettings(json, legacy);
                }
                catch (ArgumentException)
                {
                    Debug.LogWarning("Could not read saved settings. Using defaults.");
                }
            }
            if (Array.IndexOf(Modes, settings.Mode) < 0 || settings.Width < 640 || settings.Height < 360 ||
                settings.Width > 16384 || settings.Height > 16384 || Array.IndexOf(FrameRates, settings.FrameRate) < 0 ||
                settings.Quality < 0 || settings.Quality > 2)
                settings = Defaults;
            settings.Sensitivity = float.IsFinite(settings.Sensitivity) ? NormalizeSensitivity(settings.Sensitivity) : DefaultSensitivity;
            settings.AimSensitivity = float.IsFinite(settings.AimSensitivity) ? NormalizeSensitivity(settings.AimSensitivity) : DefaultAimSensitivity;
            settings.Master = Mathf.Clamp(settings.Master, 0, 100);
            settings.Music = Mathf.Clamp(settings.Music, 0, 100);
            settings.Effects = Mathf.Clamp(settings.Effects, 0, 100);
            settings.UI = Mathf.Clamp(settings.UI, 0, 100);
            settings.ApplyDisplay();
            settings.ApplyRuntime();
        }

        private static GameSettings ReadSettings(string json, bool legacy)
        {
            GameSettings settings = JsonUtility.FromJson<GameSettings>(json);
            if (legacy)
            {
                float normal = settings.Sensitivity is >= 25 and <= 200 ? settings.Sensitivity : 100f;
                float aiming = settings.AimSensitivity is >= 25 and <= 200 ? settings.AimSensitivity : 75f;
                settings.Sensitivity = normal / 2f;
                settings.AimSensitivity = normal * aiming / 200f;
            }
            return settings;
        }

        internal static float NormalizeSensitivity(double value) =>
            (float)Math.Round(Math.Clamp(value, MinSensitivity, MaxSensitivity), 2, MidpointRounding.AwayFromZero);

        internal readonly bool DisplayChanged =>
            Mode != Current.Mode || Width != Current.Width || Height != Current.Height;

        internal readonly void ApplyDisplay()
        {
            if (!Application.isEditor && !Application.isBatchMode)
                Screen.SetResolution(Width, Height, Mode);
        }

        internal readonly void Save()
        {
            ApplyRuntime();
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        private readonly void ApplyRuntime()
        {
            Current = this;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : FrameRate;
            AudioListener.volume = Master / 100f;
            SfxPlayer.RefreshVolume();

            // Never edit the shared URP asset in Play mode.
            if (original == null) original = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (original == null) return;
            if (Quality == 2)
            {
                if (scaled != null)
                {
                    QualitySettings.renderPipeline = original;
                    UnityEngine.Object.Destroy(scaled);
                    scaled = null;
                }
                return;
            }
            if (scaled == null) scaled = UnityEngine.Object.Instantiate(original);
            scaled.renderScale = Quality == 0 ? 0.7f : 0.85f;
            scaled.shadowDistance = Quality == 0 ? 20f : 35f;
            QualitySettings.renderPipeline = scaled;
        }
    }
}
