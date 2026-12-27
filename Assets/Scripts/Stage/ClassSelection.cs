using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectU
{
    public sealed class ClassSelection : MonoBehaviour
    {
        [SerializeField] private CanvasGroup[] columns;
        [SerializeField] private GameObject preview;
        [SerializeField, Min(0.01f)] private float duration = 0.42f;
        [SerializeField, Min(0f)] private float stagger = 0.17f;

        private void OnEnable()
        {
            preview.SetActive(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null);
            StartCoroutine(RevealColumns());
        }

        private IEnumerator RevealColumns()
        {
            float elapsed = 0f;
            while (true)
            {
                bool finished = true;
                for (int i = 0; i < columns.Length; i++)
                {
                    CanvasGroup column = columns[i];
                    float t = Mathf.Clamp01((elapsed - i * stagger) / duration);
                    float eased = 1f - Mathf.Pow(1f - t, 3f);
                    var rect = (RectTransform)column.transform;
                    rect.anchoredPosition = Vector2.down * (rect.rect.height * (1f - eased));
                    column.alpha = eased;
                    column.interactable = column.blocksRaycasts = t >= 1f;
                    finished &= t >= 1f;
                }
                if (finished) yield break;
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (preview != null) preview.SetActive(false);
        }
    }
}
