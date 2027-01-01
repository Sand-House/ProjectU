using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class VanguardSaberActionBase : EnemyPatternActionBase
    {
        [SerializeField] private GameObject[] plasmaSabers = Array.Empty<GameObject>();
        protected abstract EffectType SlashEffect { get; }

        protected void SetSabers(bool active)
        {
            foreach (GameObject saber in plasmaSabers)
                if (saber != null) saber.SetActive(active);
        }

        protected void FinishSaberAttack()
        {
            SetSabers(false);
            FinishActive();
        }

        protected override void Cleanup(ActionCancelReason reason)
        {
            SetSabers(false);
            Brain?.Effects?.Stop(SlashEffect);
            base.Cleanup(reason);
        }
    }
}
