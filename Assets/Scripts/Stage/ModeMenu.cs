using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectU
{
    // The start button and its flyout share one pointer boundary.
    public sealed class ModeMenu : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private GameObject options;

        public void OnPointerEnter(PointerEventData eventData) => Open();

        public void OnPointerExit(PointerEventData eventData)
        {
            // Allow diagonal travel to the second row.
            if (isActiveAndEnabled) Invoke(nameof(Close), 0.16f);
        }

        public void Open()
        {
            CancelInvoke(nameof(Close));
            options.SetActive(true);
        }

        public void Close()
        {
            CancelInvoke(nameof(Close));
            options.SetActive(false);
        }

        private void OnDisable() => Close();
    }
}
