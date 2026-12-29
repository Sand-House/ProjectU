using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace ProjectU
{
    [DisallowMultipleComponent]
    public sealed class SettingsPanel : MonoBehaviour
    {
        [SerializeField] private SettingsView view;
        [SerializeField] private AudioClip clickSound;
        [SerializeField] private AudioClip backgroundMusic;
        [SerializeField] private GameManager game;
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private string mainMenuScene = "MainMenu";

        private GameSettings draft;
        private Action returnToMenu;
        private AudioSource music;
        private AudioSource clicks;
        private double displayDeadline;
        private bool loading;

        public bool IsOpen => view != null && view.gameObject.activeSelf;

        private void Awake()
        {
            clicks = gameObject.AddComponent<AudioSource>();
            clicks.playOnAwake = false;
            view.Bind(PlayClick, () => Open(ShowMenu), ReturnHome, Back, Apply, UpdateDraft);
            if (backgroundMusic == null) return;
            music = gameObject.AddComponent<AudioSource>();
            music.clip = backgroundMusic;
            music.loop = true;
            music.volume = GameSettings.Current.Music / 100f;
            music.Play();
        }

        private void OnEnable()
        {
            if (input != null) input.MenuRequested += ToggleMenu;
            if (game != null) game.OnGameplayEnabledChanged += HandleGameplay;
        }

        private void OnDisable()
        {
            if (input != null) input.MenuRequested -= ToggleMenu;
            if (game != null) game.OnGameplayEnabledChanged -= HandleGameplay;
            Hide();
        }

        private void HandleGameplay(bool enabled)
        {
            if (!enabled && !loading) Hide();
        }

        private void ToggleMenu()
        {
            if (loading || game == null || !game.isActiveAndEnabled || !game.IsGameplayEnabled ||
                game.IsIntroducing || game.IsRestarting) return;
            if (IsOpen)
            {
                Back();
                return;
            }
            if (UICursorRequest.IsRequested) return;
            ShowOverlay();
            ShowMenu();
        }

        private void ShowOverlay()
        {
            EventSystem.current?.SetSelectedGameObject(null);
            view.gameObject.SetActive(true);
        }

        private void ShowMenu()
        {
            returnToMenu = null;
            view.ShowMenu();
        }

        private void ReturnHome()
        {
            if (loading || !Application.CanStreamedLevelBeLoaded(mainMenuScene)) return;
            if (SceneManager.LoadSceneAsync(mainMenuScene) == null) return;
            loading = true;
            view.ShowLoading();
            game.StopGame();
        }

        public void Open(Action onClose)
        {
            ShowOverlay();
            returnToMenu = onClose;
            draft = GameSettings.Current;
            view.ShowSettings(game != null, draft);
        }

        private void UpdateDraft(GameSettings value)
        {
            draft = value;
            view.SetPending(!draft.Equals(GameSettings.Current));
        }

        private void PlayClick()
        {
            if (clickSound != null) clicks.PlayOneShot(clickSound, GameSettings.Current.UI / 100f);
        }

        public void Back()
        {
            if (!IsOpen || loading) return;
            if (view.CancelPopup() || view.FinishNumberEdit()) return;
            if (returnToMenu == null)
            {
                Hide();
                UICursorRequest.SetGameplayCapture(Application.isFocused);
            }
            else if (draft.Equals(GameSettings.Current)) returnToMenu();
            else view.ConfirmDiscard(returnToMenu);
        }

        public void Hide()
        {
            if (displayDeadline > 0) GameSettings.Current.ApplyDisplay();
            displayDeadline = 0;
            returnToMenu = null;
            if (!IsOpen) return;
            view.ClosePopup();
            view.gameObject.SetActive(false);
        }

        private void Apply()
        {
            if (!draft.DisplayChanged)
            {
                Save();
                return;
            }
            draft.ApplyDisplay();
            displayDeadline = Time.realtimeSinceStartupAsDouble + 15d;
            view.ConfirmDisplay(RestoreDisplay, Save);
            Update();
        }

        private void Update()
        {
            if (displayDeadline <= 0) return;
            int seconds = Mathf.CeilToInt((float)(displayDeadline - Time.realtimeSinceStartupAsDouble));
            if (seconds <= 0) view.CancelPopup();
            else view.SetCountdown(seconds);
        }

        private void RestoreDisplay()
        {
            displayDeadline = 0;
            GameSettings saved = GameSettings.Current;
            saved.ApplyDisplay();
            draft.Width = saved.Width;
            draft.Height = saved.Height;
            draft.Mode = saved.Mode;
            view.Refresh(draft);
        }

        private void Save()
        {
            displayDeadline = 0;
            draft.Save();
            if (music != null) music.volume = draft.Music / 100f;
            view.SetPending(false, applied: true);
        }
    }
}
