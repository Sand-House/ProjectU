using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectU
{
    [Serializable]
    public sealed class RewardCardView
    {
        [SerializeField] private Button button;
        [SerializeField] private Image background;
        [SerializeField] private Text rarityLabel;
        [SerializeField] private Text titleLabel;
        [SerializeField] private Text descriptionLabel;

        public Button Button => button;
        public AugmentationBase Definition { get; private set; }
        public RewardRarity Rarity => Definition != null ? Definition.Rarity : default;
        public bool IsAssigned => button != null && background != null &&
            rarityLabel != null && titleLabel != null && descriptionLabel != null;

        public void Show(AugmentationBase definition, Color color)
        {
            Definition = definition;
            background.color = color;
            rarityLabel.text = Rarity.ToString();
            titleLabel.text = definition.Title;
            descriptionLabel.text = definition.Description;
            Color textColor = Rarity == RewardRarity.Unique ? new Color(0.08f, 0.1f, 0.14f, 1f) : Color.white;
            foreach (Text label in button.GetComponentsInChildren<Text>(true)) label.color = textColor;
            button.interactable = true;
            button.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Definition = null;
            button.interactable = false;
            button.gameObject.SetActive(false);
        }
    }
}
