using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerStat))]
    public sealed class PlayerAugmentation : MonoBehaviour
    {
        [SerializeField] private AugmentationCharacter character;
        [SerializeField] private AugmentationCatalog commonCatalog;
        [SerializeField] private AugmentationCatalog characterCatalog;

        private readonly Dictionary<string, int> acquisitions = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> exclusiveGroups = new Dictionary<string, string>(StringComparer.Ordinal);

        public int GetAcquisitionCount(string cardId) =>
            cardId != null && acquisitions.TryGetValue(cardId, out int count) ? count : 0;

#if UNITY_EDITOR
        internal IEnumerable<AugmentationBase> GetDebugCards()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (AugmentationBase card in EnumerateCatalogCards())
                if (IsCardForPlayer(card) && seen.Add(card.Id)) yield return card;
        }
#endif

        internal AugmentationBase[] DrawRewards(RewardRarityChances chances, int limit)
        {
            if (!isActiveAndEnabled) return Array.Empty<AugmentationBase>();
            var eligibleByRarity = new List<AugmentationBase>[(int)RewardRarity.Unique + 1];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int availableRarities = 0;
            foreach (AugmentationBase card in EnumerateCatalogCards())
            {
                if (!CanApply(card) || !seen.Add(card.Id)) continue;
                int rarity = (int)card.Rarity;
                (eligibleByRarity[rarity] ??= new List<AugmentationBase>()).Add(card);
                availableRarities |= 1 << rarity;
            }

            var choices = new List<AugmentationBase>(limit);
            while (choices.Count < limit && chances.TryRoll(availableRarities, out RewardRarity rarity))
            {
                var eligible = eligibleByRarity[(int)rarity];
                int index = UnityEngine.Random.Range(0, eligible.Count);
                choices.Add(eligible[index]);
                eligible.RemoveAt(index);
                if (eligible.Count == 0) availableRarities &= ~(1 << (int)rarity);
            }
            return choices.ToArray();
        }

        private IEnumerable<AugmentationBase> EnumerateCatalogCards()
        {
            foreach (AugmentationCatalog catalog in new[] { commonCatalog, characterCatalog })
            {
                if (catalog == null) continue;
                foreach (AugmentationBase card in catalog.Cards)
                    yield return card;
            }
        }

        internal bool TryApply(AugmentationBase card)
        {
            if (card == null || !(commonCatalog != null && commonCatalog.Contains(card) ||
                characterCatalog != null && characterCatalog.Contains(card)) || !CanApply(card)) return false;

            if (!card.TryApply(gameObject)) return false;
            int count = GetAcquisitionCount(card.Id);
            if (count < int.MaxValue) acquisitions[card.Id] = count + 1;
            if (!string.IsNullOrEmpty(card.ExclusiveGroup)) exclusiveGroups[card.ExclusiveGroup] = card.Id;
            return true;
        }

        private bool IsCardForPlayer(AugmentationBase card) => card != null && !string.IsNullOrWhiteSpace(card.Id) &&
            (card.Character == AugmentationCharacter.Any || card.Character == character);

        private bool CanApply(AugmentationBase card)
        {
            if (!isActiveAndEnabled || !IsCardForPlayer(card) ||
                !Enum.IsDefined(typeof(RewardRarity), card.Rarity) ||
                card.MaxAcquisitions < 0 ||
                (card.MaxAcquisitions > 0 && GetAcquisitionCount(card.Id) >= card.MaxAcquisitions) ||
                (!string.IsNullOrEmpty(card.ExclusiveGroup) && exclusiveGroups.TryGetValue(card.ExclusiveGroup, out string owner) && owner != card.Id)) return false;

            return card.CanApply(gameObject) && card.MeetsStatRequirements(gameObject);
        }

        internal void ResetForNewRun()
        {
            acquisitions.Clear();
            exclusiveGroups.Clear();
            if (TryGetComponent(out PlayerCombat combat)) combat.RestoreDefaultActions();
            GetComponent<PlayerStat>().ResetForNewRun();
            if (TryGetComponent(out Combatant owner))
                foreach (ActionBase action in owner.OwnedActions)
                    if (action is PlayerAttackActionBase attackAction) attackAction.ResetAugmentations();
        }
    }
}
