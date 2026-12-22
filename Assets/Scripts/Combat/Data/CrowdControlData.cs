using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public struct CrowdControlData
    {
        [SerializeField] private CrowdControlType type;
        [SerializeField, Min(0f), Tooltip("Effect duration in game seconds. Zero disables the effect.")]
        private float duration;
        [SerializeField, Range(0f, 1f)] private float moveSpeedMultiplier;
        [SerializeField, Range(CrowdControl.MinAttackSpeedMultiplier, 1f)] private float attackSpeedMultiplier;

        public CrowdControlType Type => type;
        public float Duration => AttackDataBase.FiniteAtLeast(duration, 0f);
        public float MoveSpeedMultiplier => float.IsFinite(moveSpeedMultiplier) ? Mathf.Clamp01(moveSpeedMultiplier) : 1f;
        public float AttackSpeedMultiplier => float.IsFinite(attackSpeedMultiplier)
            ? Mathf.Clamp(attackSpeedMultiplier, CrowdControl.MinAttackSpeedMultiplier, 1f) : 1f;

        public CrowdControlData(CrowdControlType type, float duration, float moveSpeedMultiplier = 1f, float attackSpeedMultiplier = 1f)
        {
            this.type = type;
            this.duration = duration;
            this.moveSpeedMultiplier = moveSpeedMultiplier;
            this.attackSpeedMultiplier = attackSpeedMultiplier;
            Validate();
        }

        internal void Validate()
        {
            duration = Duration;
            moveSpeedMultiplier = MoveSpeedMultiplier;
            attackSpeedMultiplier = AttackSpeedMultiplier;
        }
    }
}
