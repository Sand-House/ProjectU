using System;
using UnityEngine;

namespace ProjectU
{
    public enum RewardRarity { Common, Rare, Epic, Unique }

    [Serializable]
    public sealed class RewardRarityChances
    {
        private const int MaxTotalWeight = 100;
        private const int DefaultCommonWeight = 50;
        private const int DefaultRareWeight = 30;
        private const int DefaultEpicWeight = 15;
        private const int DefaultUniqueWeight = 5;
        private const int AllRarityMask = 0b1111;

        [Range(0, MaxTotalWeight), SerializeField] private int common = DefaultCommonWeight;
        [Range(0, MaxTotalWeight), SerializeField] private int rare = DefaultRareWeight;
        [Range(0, MaxTotalWeight), SerializeField] private int epic = DefaultEpicWeight;
        [Range(0, MaxTotalWeight), SerializeField] private int unique = DefaultUniqueWeight;

        public int Common => common;
        public int Rare => rare;
        public int Epic => epic;
        public int Unique => unique;
        public int Total => common + rare + epic + unique;

        // Also guard data edited outside the regular Inspector (Debug mode or YAML).
        public void Validate()
        {
            common = Mathf.Clamp(common, 0, MaxTotalWeight);
            rare = Mathf.Clamp(rare, 0, MaxTotalWeight - common);
            epic = Mathf.Clamp(epic, 0, MaxTotalWeight - common - rare);
            unique = Mathf.Clamp(unique, 0, MaxTotalWeight - common - rare - epic);
            if (Total != 0) return;
            common = DefaultCommonWeight; rare = DefaultRareWeight; epic = DefaultEpicWeight; unique = DefaultUniqueWeight;
        }

        public RewardRarity Roll()
        {
            TryRoll(AllRarityMask, out RewardRarity rarity);
            return rarity;
        }

        internal bool TryRoll(int availableRarities, out RewardRarity rarity)
        {
            Validate();
            int commonWeight = (availableRarities & (1 << (int)RewardRarity.Common)) != 0 ? common : 0;
            int rareWeight = (availableRarities & (1 << (int)RewardRarity.Rare)) != 0 ? rare : 0;
            int epicWeight = (availableRarities & (1 << (int)RewardRarity.Epic)) != 0 ? epic : 0;
            int uniqueWeight = (availableRarities & (1 << (int)RewardRarity.Unique)) != 0 ? unique : 0;
            int total = commonWeight + rareWeight + epicWeight + uniqueWeight;
            rarity = default;
            if (total == 0) return false;
            int roll = UnityEngine.Random.Range(0, total);
            if (roll < commonWeight) rarity = RewardRarity.Common;
            else if (roll < commonWeight + rareWeight) rarity = RewardRarity.Rare;
            else if (roll < commonWeight + rareWeight + epicWeight) rarity = RewardRarity.Epic;
            else rarity = RewardRarity.Unique;
            return true;
        }
    }
}
