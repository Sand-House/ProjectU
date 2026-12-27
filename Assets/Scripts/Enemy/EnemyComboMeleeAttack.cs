using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyComboMeleeAttack : EnemyMeleeAttack
    {
        [SerializeField, Min(2)] private int hitCount = 3;
        [SerializeField, Min(0.01f), Tooltip("Seconds between strikes at normal attack speed.")]
        private float hitInterval = 0.35f;

        private int remainingHits;
        private float elapsed;

        public int HitCount => Mathf.Max(2, hitCount);
        public float HitInterval => AttackDataBase.FiniteAtLeast(hitInterval, 0.01f);

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (base.ExecuteCore(request) != ActionResult.Completed) return ActionResult.Failed;
            remainingHits = HitCount - 1;
            elapsed = 0f;
            return ActionResult.Running;
        }

        protected override void TickActive(float deltaTime)
        {
            elapsed += deltaTime * TimingSpeedMultiplier;
            while (elapsed >= HitInterval && Phase == ActionPhase.Active)
            {
                elapsed -= HitInterval;
                if (Attack.Origin == null)
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                Vector3 origin = Attack.Origin.position;
                if (!TryExecuteActiveAttack(origin, origin + CommittedDirection, AttackMultiplier))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                if (--remainingHits == 0) FinishActive();
            }
        }
    }
}
