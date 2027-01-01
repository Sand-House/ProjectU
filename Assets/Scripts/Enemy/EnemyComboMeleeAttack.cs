using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class EnemyComboMeleeAttack : EnemyMeleeAttack
    {
        [SerializeReference, Tooltip("One melee executor per strike, in execution order. Each owns its origin and damage settings.")]
        private MeleeAttack[] attacks = { new MeleeAttack(), new MeleeAttack(), new MeleeAttack() };
        [SerializeField, Min(0.01f), Tooltip("Spacing at normal speed when Follow Up Times is empty.")]
        private float hitInterval = 0.35f;
        [SerializeField, Tooltip("Clip seconds after the opening hit. Provide one time per additional attack, or leave empty for equal spacing.")]
        private float[] followUpTimes = Array.Empty<float>();

        private int nextHit;
        private float elapsed;

        public IReadOnlyList<MeleeAttack> Attacks => attacks;
        public override int AttackCount => attacks?.Length ?? 0;
        public override AttackBase GetAttack(int index) => attacks[index];
        public override AttackBase Attack => AttackCount > 0 ? attacks[0] : null;
        protected override AttackBase CurrentAttack => Phase == ActionPhase.Active ? attacks[nextHit] : Attack;
        public int HitCount => AttackCount;
        public override int AttackAlertStageCount => HitCount;
        public float HitInterval => AttackDataBase.FiniteAtLeast(hitInterval, 0.01f);

        internal bool HasValidTiming
        {
            get
            {
                if (HitCount < 2 || followUpTimes == null) return false;
                if (followUpTimes.Length == 0) return true;
                if (followUpTimes.Length != HitCount - 1) return false;
                float previous = 0f;
                foreach (float time in followUpTimes)
                {
                    if (!float.IsFinite(time) || time <= previous) return false;
                    previous = time;
                }
                return true;
            }
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!HasValidTiming || base.ExecuteCore(request) != ActionResult.Completed) return ActionResult.Failed;
            nextHit = 1;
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
            float previousHit = HitTime(nextHit - 1);
            return TryGetTimedAttackAlertProgress(nextHit, ElapsedAfter(Time.deltaTime) - previousHit,
                HitTime(nextHit) - previousHit, out progress);
        }

        protected override void TickActive(float deltaTime)
        {
            elapsed = ElapsedAfter(deltaTime);
            while (Phase == ActionPhase.Active && elapsed >= HitTime(nextHit))
            {
                Transform source = CurrentAttack?.Origin;
                if (source == null)
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                Vector3 origin = source.position;
                if (!TryExecuteActiveAttack(origin, origin + CommittedDirection, DamageMultiplier))
                {
                    Cancel(ActionCancelReason.Disabled);
                    return;
                }
                if (++nextHit == HitCount) FinishActive();
            }
        }
    }
}
