using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectU
{
    public enum GameMode { Normal, Endless }

    [RequireComponent(typeof(UICursorRequest))]
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private GameObject home;
        [SerializeField] private SettingsPanel settings;
        [SerializeField] private GameObject classes;
        [SerializeField] private Text loading;
        [SerializeField] private ModeMenu modes;
        [SerializeField] private string gameplayScene = "SampleScene";

        private bool isLoading;

        private void Update()
        {
            if (isLoading || Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            if (settings.IsOpen) settings.Back();
            else ShowHome();
        }

        public void ShowHome()
        {
            if (isLoading) return;
            settings.Hide();
            classes.SetActive(false);
            modes.Close();
            home.SetActive(true);
        }

        public void ShowSettings()
        {
            if (!home.activeSelf || isLoading) return;
            home.SetActive(false);
            settings.Open(ShowHome);
        }

        public void SelectNormal()
        {
            if (!home.activeSelf || isLoading) return;
            home.SetActive(false);
            classes.SetActive(true);
        }

        public void SelectSoldier()
        {
            if (!classes.activeSelf || isLoading) return;
            isLoading = true;
            classes.SetActive(false);
            loading.gameObject.SetActive(true);
            if (Application.CanStreamedLevelBeLoaded(gameplayScene) &&
                SceneManager.LoadSceneAsync(gameplayScene) != null)
            {
                GameManager.PendingMode = GameMode.Normal;
                return;
            }

            isLoading = false;
            loading.gameObject.SetActive(false);
            classes.SetActive(true);
            Debug.LogError($"Could not load gameplay scene '{gameplayScene}'. Check Build Settings.", this);
        }

        public void Quit()
        {
            if (isLoading || !home.activeSelf) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }
    }
}
