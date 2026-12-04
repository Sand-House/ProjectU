using UnityEngine;

namespace ProjectU
{
    public enum AugmentationCharacter { Any, Soilder }
    public abstract class AugmentationBase : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [TextArea, SerializeField] private string description;
        [SerializeField] private RewardRarity rarity;
        [SerializeField] private AugmentationCharacter character;
        [Min(0), SerializeField, Tooltip("Zero allows unlimited acquisitions.")] private int maxAcquisitions;
        [SerializeField] private string exclusiveGroup;

        public string Id => id;
        public string Title => title;
        public string Description => description;
        public RewardRarity Rarity => rarity;
        public AugmentationCharacter Character => character;
        public int MaxAcquisitions => maxAcquisitions;
        public string ExclusiveGroup => exclusiveGroup;

        // Eligibility checks are also used when drawing offers, so they must be read-only.
        public abstract bool CanApply(GameObject player);

        // Called immediately after CanApply succeeds for the same player.
        public abstract void Apply(GameObject player);
    }
}
