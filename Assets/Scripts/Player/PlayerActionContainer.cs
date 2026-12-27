using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(110)]
    public sealed class PlayerActionContainer : ActionContainerBase
    {
        [SerializeField] private PlayerActionBinding[] actionBindings = Array.Empty<PlayerActionBinding>();

        public IReadOnlyList<PlayerActionBinding> ActionBindings => actionBindings;

        protected override IEnumerable<ActionBase> EnumerateSerializedActions()
        {
            foreach (PlayerActionBinding binding in actionBindings)
            {
                if (binding == null) continue;
                if (binding.DefaultAction != null) yield return binding.DefaultAction;
                foreach (PlayerActionBase replacement in binding.ReplacementActions)
                    if (replacement != null) yield return replacement;
            }
        }
    }
}
