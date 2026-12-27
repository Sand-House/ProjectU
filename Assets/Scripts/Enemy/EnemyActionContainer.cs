using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(110)]
    public sealed class EnemyActionContainer : ActionContainerBase
    {
        [SerializeReference] private EnemyActionBase[] actions = Array.Empty<EnemyActionBase>();

        protected override IEnumerable<ActionBase> EnumerateSerializedActions()
        {
            foreach (EnemyActionBase action in actions)
                if (action != null) yield return action;
        }
    }
}
