using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Augmentation/Catalog")]
    public sealed class AugmentationCatalog : ScriptableObject
    {
        [SerializeField] private AugmentationBase[] cards = Array.Empty<AugmentationBase>();

        public IReadOnlyList<AugmentationBase> Cards => cards;

        internal bool Contains(AugmentationBase card) => Array.IndexOf(cards, card) >= 0;
    }
}
