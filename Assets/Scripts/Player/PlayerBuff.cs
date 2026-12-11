using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public readonly struct BuffStatChange
    {
        public PlayerStatType Stat { get; }
        public float Amount { get; }

        public BuffStatChange(PlayerStatType stat, float amount)
        {
            Stat = stat;
            Amount = amount;
        }
    }

    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMortal))]
    public sealed class PlayerBuff : MonoBehaviour, IPlayerStageSubscriber
    {
        private sealed class ActiveEffect
        {
            public readonly double ExpiresAt;
            public readonly BuffStatChange[] StatChanges;
            public int RemainingExtraHealth;

            public ActiveEffect(double expiresAt, BuffStatChange[] statChanges, int extraHealth)
            {
                ExpiresAt = expiresAt;
                StatChanges = statChanges;
                RemainingExtraHealth = extraHealth;
            }
        }

        private readonly List<ActiveEffect> activeEffects = new List<ActiveEffect>();
        private PlayerMortal mortal;
        private PlayerStageSubscription stageEvents;
        private PlayerStageSubscription StageEvents => stageEvents ??= new PlayerStageSubscription(
            this, HandleStageStateChanged, released: ClearEffects);
        private bool IsInCombat => stageEvents?.IsCurrent(StageState.OnStage) == true &&
            mortal != null && mortal.isActiveAndEnabled && mortal.IsAlive;

        public int ExtraHealth
        {
            get
            {
                if (activeEffects.Count == 0 || !IsInCombat) return 0;
                double now = Time.timeAsDouble;
                long total = 0;
                foreach (ActiveEffect effect in activeEffects)
                    if (effect.ExpiresAt > now) total += effect.RemainingExtraHealth;
                return (int)Math.Min(total, int.MaxValue);
            }
        }

        public bool TryApply(float durationSeconds, IReadOnlyList<BuffStatChange> statChanges = null, int extraHealth = 0)
        {
            if (!IsInCombat || !float.IsFinite(durationSeconds) || durationSeconds <= 0f || extraHealth < 0)
                return false;

            int count = statChanges?.Count ?? 0;
            BuffStatChange[] changes = count == 0 ? Array.Empty<BuffStatChange>() : new BuffStatChange[count];
            bool hasEffect = extraHealth > 0;
            for (int i = 0; i < count; i++)
            {
                BuffStatChange change = statChanges[i];
                if (!Supports(change.Stat) || !float.IsFinite(change.Amount)) return false;
                changes[i] = change;
                hasEffect |= change.Amount != 0f;
            }

            if (!hasEffect) return false;
            activeEffects.Add(new ActiveEffect(Time.timeAsDouble + durationSeconds, changes, extraHealth));
            return true;
        }

        public float GetStatModifier(PlayerStatType stat)
        {
            if (activeEffects.Count == 0 || !IsInCombat) return 0f;
            double now = Time.timeAsDouble;
            double total = 0d;
            foreach (ActiveEffect effect in activeEffects)
            {
                if (effect.ExpiresAt <= now) continue;
                foreach (BuffStatChange change in effect.StatChanges)
                    if (change.Stat == stat) total += change.Amount;
            }
            return (float)Math.Clamp(total, -float.MaxValue, float.MaxValue);
        }

        internal int AbsorbDamage(int damage)
        {
            if (damage <= 0 || activeEffects.Count == 0 || !IsInCombat) return 0;
            double now = Time.timeAsDouble;
            int remaining = damage;
            while (remaining > 0)
            {
                ActiveEffect next = null;
                foreach (ActiveEffect effect in activeEffects)
                {
                    if (effect.RemainingExtraHealth > 0 && effect.ExpiresAt > now &&
                        (next == null || effect.ExpiresAt < next.ExpiresAt))
                        next = effect;
                }
                if (next == null) break;

                int absorbed = Math.Min(remaining, next.RemainingExtraHealth);
                next.RemainingExtraHealth -= absorbed;
                remaining -= absorbed;
            }
            return damage - remaining;
        }

        private static bool Supports(PlayerStatType stat) => stat is PlayerStatType.AttackSpeed or
            PlayerStatType.MoveSpeed or PlayerStatType.ReloadSpeedMultiplier or PlayerStatType.AttackMultiplier or
            PlayerStatType.PrimaryFireSpreadOffset;

        private void Awake() => mortal = GetComponent<PlayerMortal>();

        private void OnEnable()
        {
            mortal.OnDead += HandleDeath;
            stageEvents?.Enable();
        }

        private void OnDisable()
        {
            stageEvents?.Disable();
            if (mortal != null) mortal.OnDead -= HandleDeath;
        }

        private void Update() => RemoveExpired();

        private void RemoveExpired()
        {
            if (activeEffects.Count == 0) return;
            double now = Time.timeAsDouble;
            for (int i = activeEffects.Count - 1; i >= 0; i--)
                if (activeEffects[i].ExpiresAt <= now) activeEffects.RemoveAt(i);
        }

        private void HandleStageStateChanged(StageState state)
        {
            if (state != StageState.OnStage && StageEvents.IsCurrent(state)) ClearEffects();
        }

        private void HandleDeath(GameObject attacker) => ClearEffects();
        private void ClearEffects() => activeEffects.Clear();

        void IPlayerStageSubscriber.BindStageEvents(GameManager game) => StageEvents.Bind(game);
        void IPlayerStageSubscriber.UnbindStageEvents(GameManager game) => stageEvents?.Unbind(game);
    }
}
