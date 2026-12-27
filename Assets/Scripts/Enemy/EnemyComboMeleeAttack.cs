using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyComboMeleeAttack : EnemyMeleeAttack, IMeleeSectorModifier
    {
        [SerializeField, Range(0f, 1f), Tooltip("Fraction of the sector covered by the opening strike.")]
        private float firstHitSectorScale = 1f;
        [SerializeField, Min(2)] private int hitCount = 3;
        [SerializeField, Min(0.01f), Tooltip("Seconds between strikes at normal attack speed.")]
        private float hitInterval = 0.35f;
        [SerializeField, Tooltip("Optional times in clip seconds after the first hit. Overrides Hit Count and Hit Interval when set.")]
        private float[] followUpTimes = Array.Empty<float>();

        private int remainingHits;
        private float elapsed;

        public int HitCount => followUpTimes.Length > 0 ? followUpTimes.Length + 1 : Mathf.Max(2, hitCount);
        public float HitInterval => AttackDataBase.FiniteAtLeast(hitInterval, 0.01f);
        // The first strike executes before the action enters Active. Only follow-ups use the full sector.
        float IMeleeSectorModifier.SectorAngleScale => Phase == ActionPhase.Active ? 1f : firstHitSectorScale;

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (base.ExecuteCore(request) != ActionResult.Completed) return ActionResult.Failed;
            remainingHits = HitCount - 1;
            elapsed = 0f;
            return ActionResult.Running;
        }

        private float HitTime(int index)
        {
            if (index == 0) return 0f;
            return followUpTimes.Length > 0 ? followUpTimes[index - 1] : index * HitInterval;
        }

        private float ElapsedAfter(float deltaTime) => elapsed + deltaTime * TimingSpeedMultiplier;

        protected override bool TryGetAttackAlertProgress(out float progress)
        {
            if (Phase != ActionPhase.Active) return base.TryGetAttackAlertProgress(out progress);

            // TickLate draws before TickActive, so sample the same clip time as this frame's hit test.
            int next = HitCount - remainingHits;
            progress = Mathf.InverseLerp(HitTime(next - 1), HitTime(next), ElapsedAfter(Time.deltaTime));
            return true;
        }

        protected override void TickActive(float deltaTime)
        {
            elapsed = ElapsedAfter(deltaTime);
            while (Phase == ActionPhase.Active)
            {
                if (elapsed < HitTime(HitCount - remainingHits)) break;
                if (Attack.Origin == null)
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                Vector3 origin = Attack.Origin.position;
                if (!TryExecuteActiveAttack(origin, origin + CommittedDirection, DamageMultiplier))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                if (--remainingHits == 0) FinishActive();
            }
        }

        internal override void Validate()
        {
            base.Validate();
            float previous = 0f;
            for (int index = 0; index < followUpTimes.Length; index++)
                previous = followUpTimes[index] = AttackDataBase.FiniteAtLeast(followUpTimes[index], previous + 0.01f);
        }
    }
}
