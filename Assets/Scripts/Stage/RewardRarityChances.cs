using System;
using UnityEngine;

namespace ProjectU
{
    public enum RewardRarity { Common, Rare, Epic, Unique }

    [Serializable]
    public sealed class RewardRarityChances
    {
        [Range(0, 100), SerializeField] private int common = 50;
        [Range(0, 100), SerializeField] private int rare = 30;
        [Range(0, 100), SerializeField] private int epic = 15;
        [Range(0, 100), SerializeField] private int unique = 5;

        public int Common => common;
        public int Rare => rare;
        public int Epic => epic;
        public int Unique => unique;
        public int Total => common + rare + epic + unique;

        // Also guard data edited outside the regular Inspector (Debug mode or YAML).
        public void Validate()
        {
            common = Mathf.Clamp(common, 0, 100);
            rare = Mathf.Clamp(rare, 0, 100 - common);
            epic = Mathf.Clamp(epic, 0, 100 - common - rare);
            unique = Mathf.Clamp(unique, 0, 100 - common - rare - epic);
            if (Total != 0) return;
            common = 50; rare = 30; epic = 15; unique = 5;
        }

        public RewardRarity Roll()
        {
            TryRoll(0b1111, out RewardRarity rarity);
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
