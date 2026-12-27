using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class PlayerActionBinding
    {
        [Serializable]
        private struct Replacement
        {
            public ActionReplacementAugmentation card;
            [SerializeReference] public PlayerActionBase action;
        }

        [SerializeField] private PlayerActionSlot slot;
        [SerializeReference] private PlayerActionBase action;
        [SerializeField] private Replacement[] replacements = Array.Empty<Replacement>();
        private PlayerActionBase activeReplacement;

        public PlayerActionSlot Slot => slot;
        public PlayerActionBase Action => activeReplacement != null ? activeReplacement : action;
        public AttackBase Attack => Action?.Attack;
        public Transform Origin => Attack != null ? Attack.Origin : null;

        internal PlayerActionBase DefaultAction => action;
        internal IEnumerable<PlayerActionBase> ReplacementActions
        {
            get
            {
                foreach (Replacement replacement in replacements) yield return replacement.action;
            }
        }
        internal bool HasReplacement => !ReferenceEquals(activeReplacement, null);

        internal PlayerActionBase FindReplacement(ActionReplacementAugmentation card)
        {
            if (card == null || replacements == null) return null;
            foreach (Replacement replacement in replacements)
                if (replacement.card == card) return replacement.action;
            return null;
        }

        internal void SetActiveAction(PlayerActionBase next) => activeReplacement = next == action ? null : next;
    }
}
