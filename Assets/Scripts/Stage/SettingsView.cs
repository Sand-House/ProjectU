using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectU
{
    [DisallowMultipleComponent]
    public sealed class SettingsView : MonoBehaviour
    {
        private static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440), new Vector2Int(3840, 2160)
        };

        [SerializeField] private GameObject gameMenu;
        [SerializeField] private GameObject loading;
        [SerializeField] private CanvasGroup settings;
        [SerializeField] private GameObject menuOrigin;
        [SerializeField] private GameObject gameOrigin;
        [SerializeField] private Button openSettings;
        [SerializeField] private Button returnHome;
        [SerializeField] private Button closeSettings;
        [SerializeField] private Button back;
        [SerializeField] private Button defaults;
        [SerializeField] private Button apply;
        [SerializeField] private GameObject pendingStatus;
        [SerializeField] private GameObject appliedStatus;
        [SerializeField] private Tab[] tabs;

        [Header("Graphics")]
        [SerializeField] private Choice mode;
        [SerializeField] private Choice resolution;
        [SerializeField] private Choice frameRate;
        [SerializeField] private Choice quality;
        [SerializeField] private Switch vSync;
        [Header("Audio")]
        [SerializeField] private NumberField master;
        [SerializeField] private NumberField music;
        [SerializeField] private NumberField effects;
        [SerializeField] private NumberField ui;
        [Header("Game")]
        [SerializeField] private NumberField sensitivity;
        [SerializeField] private NumberField aimSensitivity;
        [SerializeField] private Switch crosshair;

        [Header("Popups")]
        [SerializeField] private GameObject choices;
        [SerializeField] private Button dismissChoices;
        [SerializeField] private GameObject confirmation;
        [SerializeField] private Confirmation discard;
        [SerializeField] private Confirmation display;
        [SerializeField] private Text countdown;

        private GameSettings values;
        private Action<GameSettings> publish;
        private Action rejectPopup;
        private Action acceptPopup;
        private GameObject popup;
        private Choice openChoice;
        private Vector2Int customResolution;
        private int category;
        private string countdownFormat;

        internal void Bind(Action playClick, Action showSettings, Action home, Action goBack,
            Action save, Action<GameSettings> update)
        {
            publish = update;
            countdownFormat = countdown.text;

            BindButton(openSettings, showSettings);
            BindButton(returnHome, home);
            BindButton(closeSettings, goBack);
            BindButton(back, goBack);
            BindButton(defaults, ResetTab);
            BindButton(apply, save);
            dismissChoices.onClick.AddListener(ClosePopup);

            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                BindButton(tabs[i].Button, () => Select(index));
            }

            BindChoice(mode, index => values.Mode = GameSettings.Modes[index]);
            BindChoice(resolution, index =>
            {
                Vector2Int size = index < Resolutions.Length ? Resolutions[index] : customResolution;
                values.Width = size.x;
                values.Height = size.y;
            });
            BindChoice(frameRate, index => values.FrameRate = GameSettings.FrameRates[index]);
            BindChoice(quality, index => values.Quality = index);
            vSync.Bind(playClick, state => { values.VSync = state; publish(values); });
            crosshair.Bind(playClick, state => { values.Crosshair = state; publish(values); });

            BindNumber(master, value => values.Master = (int)value);
            BindNumber(music, value => values.Music = (int)value);
            BindNumber(effects, value => values.Effects = (int)value);
            BindNumber(ui, value => values.UI = (int)value);
            BindNumber(sensitivity, value => values.Sensitivity = value);
            BindNumber(aimSensitivity, value => values.AimSensitivity = value);

            foreach (Confirmation dialog in new[] { discard, display })
            {
                BindButton(dialog.Reject, () => CancelPopup());
                BindButton(dialog.Accept, () =>
                {
                    Action accept = acceptPopup;
                    ClosePopup();
                    accept?.Invoke();
                });
            }

            void BindButton(Button button, Action action)
            {
                button.onClick.AddListener(() =>
                {
                    playClick();
                    action();
                });
            }

            void BindChoice(Choice choice, Action<int> set)
            {
                BindButton(choice.Trigger, () => OpenChoice(choice));
                for (int i = 0; i < choice.Items.Length; i++)
                {
                    int index = i;
                    BindButton(choice.Items[index], () =>
                    {
                        ClosePopup();
                        choice.Select(index);
                        set(index);
                        publish(values);
                    });
                }
            }

            void BindNumber(NumberField field, Action<float> set)
            {
                field.Bind(value =>
                {
                    set(value);
                    publish(values);
                });
            }
        }

        internal void ShowMenu() => ShowPage(gameMenu);
        internal void ShowLoading() => ShowPage(loading);

        internal void ShowSettings(bool gameplay, GameSettings saved)
        {
            menuOrigin.SetActive(!gameplay);
            gameOrigin.SetActive(gameplay);
            Select(0);
            Refresh(saved);
            ShowPage(settings.gameObject);
        }

        private void ShowPage(GameObject page)
        {
            ClosePopup();
            gameMenu.SetActive(page == gameMenu);
            loading.SetActive(page == loading);
            settings.gameObject.SetActive(page == settings.gameObject);
        }

        private void Select(int index)
        {
            category = index;
            for (int i = 0; i < tabs.Length; i++) tabs[i].SetActive(i == index);
        }

        internal void SetPending(bool pending, bool applied = false)
        {
            apply.interactable = pending;
            pendingStatus.SetActive(pending);
            appliedStatus.SetActive(applied);
        }

        internal void Refresh(GameSettings saved)
        {
            values = saved;
            RefreshGraphics();
            RefreshAudio();
            RefreshGameplay();
            publish(values);
        }

        private void RefreshGraphics()
        {
            mode.Select(Array.IndexOf(GameSettings.Modes, values.Mode));
            int index = Array.IndexOf(Resolutions, new Vector2Int(values.Width, values.Height));
            if (index < 0) customResolution = new Vector2Int(values.Width, values.Height);
            resolution.SetCustomOption(index < 0, $"{values.Width} × {values.Height}");
            resolution.Select(index < 0 ? Resolutions.Length : index);
            frameRate.Select(Array.IndexOf(GameSettings.FrameRates, values.FrameRate));
            quality.Select(values.Quality);
            vSync.Set(values.VSync);
        }

        private void RefreshAudio()
        {
            master.Set(values.Master);
            music.Set(values.Music);
            effects.Set(values.Effects);
            ui.Set(values.UI);
        }

        private void RefreshGameplay()
        {
            sensitivity.Set(values.Sensitivity);
            aimSensitivity.Set(values.AimSensitivity);
            crosshair.Set(values.Crosshair);
        }

        private void ResetTab()
        {
            GameSettings saved = GameSettings.Defaults;
            if (category == 0)
            {
                values.Mode = saved.Mode;
                values.Width = saved.Width;
                values.Height = saved.Height;
                values.VSync = saved.VSync;
                values.FrameRate = saved.FrameRate;
                values.Quality = saved.Quality;
                RefreshGraphics();
            }
            else if (category == 1)
            {
                values.Master = saved.Master;
                values.Music = saved.Music;
                values.Effects = saved.Effects;
                values.UI = saved.UI;
                RefreshAudio();
            }
            else
            {
                values.Sensitivity = saved.Sensitivity;
                values.AimSensitivity = saved.AimSensitivity;
                values.Crosshair = saved.Crosshair;
                RefreshGameplay();
            }
            publish(values);
        }

        internal bool FinishNumberEdit()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events?.currentSelectedGameObject;
            if (selected == null || !selected.transform.IsChildOf(transform) ||
                !selected.TryGetComponent(out InputField field) || (!field.isFocused && !field.wasCanceled)) return false;
            events.SetSelectedGameObject(null);
            return true;
        }

        private void OpenChoice(Choice choice)
        {
            OpenPopup(choices);
            openChoice = choice;
            choice.List.SetActive(true);
            choice.FocusCurrent();
        }

        private void OpenPopup(GameObject target)
        {
            ClosePopup();
            EventSystem.current?.SetSelectedGameObject(null);
            settings.interactable = false;
            popup = target;
            popup.SetActive(true);
        }

        internal void ClosePopup()
        {
            if (openChoice != null) openChoice.List.SetActive(false);
            if (popup != null) popup.SetActive(false);
            openChoice = null;
            popup = null;
            rejectPopup = acceptPopup = null;
            settings.interactable = true;
        }

        internal bool CancelPopup()
        {
            if (popup == null) return false;
            Action reject = rejectPopup;
            ClosePopup();
            reject?.Invoke();
            return true;
        }

        internal void ConfirmDiscard(Action accept) => ShowConfirmation(discard, null, accept);
        internal void ConfirmDisplay(Action reject, Action accept) => ShowConfirmation(display, reject, accept);

        private void ShowConfirmation(Confirmation dialog, Action reject, Action accept)
        {
            OpenPopup(confirmation);
            discard.Root.SetActive(dialog == discard);
            display.Root.SetActive(dialog == display);
            rejectPopup = reject;
            acceptPopup = accept;
        }

        internal void SetCountdown(int seconds)
        {
            countdown.text = countdownFormat.Replace("{0}", seconds.ToString(CultureInfo.InvariantCulture));
        }

        [Serializable]
        private sealed class Tab
        {
            [SerializeField] private Button button;
            [SerializeField] private GameObject body;
            [SerializeField] private GameObject selected;
            [SerializeField] private GameObject idle;

            internal Button Button => button;

            internal void SetActive(bool active)
            {
                body.SetActive(active);
                selected.SetActive(active);
                idle.SetActive(!active);
            }
        }

        [Serializable]
        private sealed class Choice
        {
            [SerializeField] private Button trigger;
            [SerializeField] private Text caption;
            [SerializeField] private GameObject list;
            [SerializeField] private Button[] items;
            [SerializeField] private Text[] captions;
            [SerializeField] private Text customOption;
            private int index;

            internal Button Trigger => trigger;
            internal Button[] Items => items;
            internal GameObject List => list;

            internal void Select(int selected)
            {
                index = selected;
                caption.text = captions[index].text;
            }

            internal void FocusCurrent() => items[index].Select();

            internal void SetCustomOption(bool available, string text)
            {
                items[items.Length - 1].gameObject.SetActive(available);
                customOption.text = text;
            }
        }

        [Serializable]
        private sealed class Switch
        {
            [SerializeField] private Button button;
            [SerializeField] private GameObject onState;
            [SerializeField] private GameObject offState;
            private bool value;

            internal void Bind(Action click, Action<bool> changed)
            {
                button.onClick.AddListener(() =>
                {
                    click();
                    Set(!value);
                    changed(value);
                });
            }

            internal void Set(bool state)
            {
                value = state;
                onState.SetActive(state);
                offState.SetActive(!state);
            }
        }

        [Serializable]
        private sealed class NumberField
        {
            [SerializeField] private Slider slider;
            [SerializeField] private InputField input;
            private float committed;

            internal void Bind(Action<float> changed)
            {
                slider.onValueChanged.AddListener(raw =>
                {
                    Set(Normalize(raw));
                    changed(committed);
                });
                input.onValueChanged.AddListener(raw =>
                {
                    if (!TryRead(raw, out float value)) return;
                    slider.SetValueWithoutNotify(value);
                    changed(value);
                });
                input.onEndEdit.AddListener(raw =>
                {
                    Set(TryRead(raw, out float value) ? value : committed);
                    changed(committed);
                });
            }

            internal void Set(float value)
            {
                committed = value;
                slider.SetValueWithoutNotify(value);
                input.SetTextWithoutNotify(value.ToString(slider.wholeNumbers ? "F0" : "F2", CultureInfo.InvariantCulture));
            }

            private float Normalize(double value) => slider.wholeNumbers
                ? (float)Math.Round(Math.Clamp(value, slider.minValue, slider.maxValue), MidpointRounding.AwayFromZero)
                : GameSettings.NormalizeSensitivity(value);

            private bool TryRead(string raw, out float value)
            {
                value = 0;
                if (!double.TryParse(raw.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double parsed) || !double.IsFinite(parsed)) return false;
                value = Normalize(parsed);
                return true;
            }
        }

        [Serializable]
        private sealed class Confirmation
        {
            [SerializeField] private GameObject root;
            [SerializeField] private Button reject;
            [SerializeField] private Button accept;

            internal GameObject Root => root;
            internal Button Reject => reject;
            internal Button Accept => accept;
        }
    }
}
