using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public enum CrowdControlType { Slow, Stun }

    [DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(Mortal))]
    public sealed class CrowdControl : MonoBehaviour
    {
        internal const float MinAttackSpeedMultiplier = 0.01f;

        public sealed class Effect
        {
            public CrowdControlType Type { get; }
            public double? ExpiresAt { get; }
            public float MoveSpeedMultiplier { get; }
            public float AttackSpeedMultiplier { get; }

            internal Effect(CrowdControlType type, double? expiresAt, float moveSpeedMultiplier, float attackSpeedMultiplier)
            {
                Type = type;
                ExpiresAt = expiresAt;
                MoveSpeedMultiplier = moveSpeedMultiplier;
                AttackSpeedMultiplier = attackSpeedMultiplier;
            }
        }

        private readonly List<Effect> effects = new List<Effect>();
        private Mortal mortal;
        private UnitDataContainer unit;
        public bool IsImmune => unit != null && unit.UnitData != null && unit.UnitData.IsBoss;
        public float MoveSpeedMultiplier { get; private set; } = 1f;
        public float AttackSpeedMultiplier { get; private set; } = 1f;
        public bool IsStunned { get; private set; }
        public event Action OnChanged;

        private void Awake()
        {
            mortal = GetComponent<Mortal>();
            TryGetComponent(out unit);
        }

        private void OnEnable() => mortal.OnDead += HandleDeath;

        // A null duration allows the source (for example, a zone) to remove its own effect.
        public Effect ApplySlow(float moveSpeedMultiplier, float attackSpeedMultiplier, float? duration = null)
        {
            if (!float.IsFinite(moveSpeedMultiplier) || moveSpeedMultiplier < 0f || moveSpeedMultiplier > 1f ||
                !float.IsFinite(attackSpeedMultiplier) || attackSpeedMultiplier < MinAttackSpeedMultiplier || attackSpeedMultiplier > 1f)
                return null;
            return Apply(CrowdControlType.Slow, duration, moveSpeedMultiplier, attackSpeedMultiplier);
        }

        public Effect ApplyStun(float duration) => Apply(CrowdControlType.Stun, duration, 1f, 1f);

        public Effect Apply(in CrowdControlData data)
        {
            if (data.Duration <= 0f) return null;
            return data.Type switch
            {
                CrowdControlType.Slow => ApplySlow(data.MoveSpeedMultiplier, data.AttackSpeedMultiplier, data.Duration),
                CrowdControlType.Stun => ApplyStun(data.Duration),
                _ => null
            };
        }

        private Effect Apply(CrowdControlType type, float? duration, float moveSpeedMultiplier, float attackSpeedMultiplier)
        {
            if (IsImmune || !isActiveAndEnabled || mortal == null || !mortal.isActiveAndEnabled || mortal.isDead || mortal.HP <= 0 ||
                (duration.HasValue && (!float.IsFinite(duration.Value) || duration.Value <= 0f))) return null;

            double? expiresAt = duration.HasValue ? Time.timeAsDouble + duration.Value : null;
            var effect = new Effect(type, expiresAt, moveSpeedMultiplier, attackSpeedMultiplier);
            effects.Add(effect);
            Recalculate();
            return effect;
        }

        public bool Remove(Effect effect)
        {
            if (!effects.Remove(effect)) return false;
            Recalculate();
            return true;
        }

        public void Clear()
        {
            effects.Clear();
            Recalculate();
        }

        private void Update()
        {
            double now = Time.timeAsDouble;
            bool changed = false;
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                if (effects[i].ExpiresAt <= now)
                {
                    effects.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) Recalculate();
        }

        private void Recalculate()
        {
            float moveSpeed = 1f, attackSpeed = 1f;
            bool stunned = false;
            foreach (Effect effect in effects)
            {
                moveSpeed = Mathf.Min(moveSpeed, effect.MoveSpeedMultiplier);
                attackSpeed = Mathf.Min(attackSpeed, effect.AttackSpeedMultiplier);
                stunned |= effect.Type == CrowdControlType.Stun;
            }
            if (MoveSpeedMultiplier == moveSpeed && AttackSpeedMultiplier == attackSpeed && IsStunned == stunned) return;
            MoveSpeedMultiplier = moveSpeed;
            AttackSpeedMultiplier = attackSpeed;
            IsStunned = stunned;
            OnChanged?.Invoke();
        }

        private void HandleDeath(GameObject attacker) => Clear();

        private void OnDisable()
        {
            if (mortal != null) mortal.OnDead -= HandleDeath;
            Clear();
        }
    }
}
