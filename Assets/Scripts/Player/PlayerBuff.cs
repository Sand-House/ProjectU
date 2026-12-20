using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerMortal))]
    public sealed class PlayerBuff : MonoBehaviour, IPlayerStageSubscriber
    {
        private sealed class ActiveEffect
        {
            public readonly PlayerBuffId Id;
            public readonly double StartedAt;
            public readonly double HealingEndsAt;
            public readonly BuffStatChange[] StatChanges;
            public readonly int TotalHealing;
            public double ExpiresAt;
            public int RemainingExtraHealth;
            public int ScheduledHealing;

            public ActiveEffect(PlayerBuffId id, double startedAt, double expiresAt, BuffStatChange[] statChanges,
                int extraHealth, int healingOverTime)
            {
                Id = id;
                StartedAt = startedAt;
                ExpiresAt = expiresAt;
                HealingEndsAt = expiresAt;
                StatChanges = statChanges;
                RemainingExtraHealth = extraHealth;
                TotalHealing = healingOverTime;
            }
        }

        [SerializeField] private PlayerBuffCatalog catalog;
        private readonly List<ActiveEffect> activeEffects = new List<ActiveEffect>();
        private PlayerMortal mortal;
        private PlayerStat stat;
        private PlayerStat Stat => stat != null ? stat : (stat = GetComponent<PlayerStat>());
        private PlayerStageSubscription stageEvents;
        private PlayerStageSubscription StageEvents => stageEvents ??= new PlayerStageSubscription(
            this, HandleStageStateChanged, released: ClearEffects);
        private bool IsInCombat => stageEvents?.IsCurrent(StageState.OnStage) == true &&
            mortal != null && mortal.isActiveAndEnabled && mortal.IsAlive;
        internal event Action OnEffectsEnded;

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

        internal bool CanApply(PlayerBuffId id) => catalog != null && catalog.TryGetDefinition(id, out var definition) &&
            CanApply(definition.DurationSeconds, definition.StatChanges, definition.ExtraHealth, definition.HealingOverTime);

        internal bool IsActive(PlayerBuffId id)
        {
            if (!IsInCombat) return false;

            double now = Time.timeAsDouble;
            foreach (ActiveEffect effect in activeEffects)
                if (effect.Id == id && effect.ExpiresAt > now) return true;
            return false;
        }

        public bool TryApply(PlayerBuffId id) => catalog != null && catalog.TryGetDefinition(id, out var definition) &&
            TryApply(id, definition.DurationSeconds, definition.StatChanges, definition.ExtraHealth, definition.HealingOverTime,
                definition.CanStack);

        public bool TryApply(float durationSeconds, IReadOnlyList<BuffStatChange> statChanges = null,
            int extraHealth = 0, int healingOverTime = 0) =>
            TryApply(PlayerBuffId.None, durationSeconds, statChanges, extraHealth, healingOverTime, canStack: false);

        private bool CanApply(float durationSeconds, IReadOnlyList<BuffStatChange> statChanges,
            int extraHealth, int healingOverTime)
        {
            if (!IsInCombat || !float.IsFinite(durationSeconds) || durationSeconds <= 0f ||
                extraHealth < 0 || healingOverTime < 0 || (healingOverTime > 0 && Stat == null))
                return false;

            int count = statChanges?.Count ?? 0;
            bool hasEffect = extraHealth > 0 || healingOverTime > 0;
            for (int i = 0; i < count; i++)
            {
                BuffStatChange change = statChanges[i];
                if (!Supports(change.Stat) || !float.IsFinite(change.Amount) ||
                    (change.RelativeToAugmentedValue && Stat == null)) return false;
                hasEffect |= change.Amount != 0f;
            }
            return hasEffect;
        }

        private bool TryApply(PlayerBuffId id, float durationSeconds, IReadOnlyList<BuffStatChange> statChanges,
            int extraHealth, int healingOverTime, bool canStack)
        {
            if (!CanApply(durationSeconds, statChanges, extraHealth, healingOverTime)) return false;
            double now = Time.timeAsDouble;
            double expiresAt = now + durationSeconds;
            bool refreshed = false;
            if (id != PlayerBuffId.None)
            {
                foreach (ActiveEffect effect in activeEffects)
                {
                    if (effect.Id != id || effect.ExpiresAt <= now) continue;
                    effect.ExpiresAt = expiresAt;
                    refreshed = true;
                }
            }

            if (!refreshed || canStack)
            {
                int count = statChanges?.Count ?? 0;
                BuffStatChange[] changes = count == 0 ? Array.Empty<BuffStatChange>() : new BuffStatChange[count];
                for (int i = 0; i < count; i++) changes[i] = statChanges[i];
                activeEffects.Add(new ActiveEffect(id, now, expiresAt, changes, extraHealth, healingOverTime));
            }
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
                {
                    if (change.Stat != stat) continue;
                    total += change.RelativeToAugmentedValue
                        ? change.Amount * (Stat?.GetAugmentedValue(stat) ?? 0d)
                        : change.Amount;
                }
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

        private void Update()
        {
            if (activeEffects.Count == 0 || !IsInCombat || Time.timeScale <= 0f) return;
            double now = Time.timeAsDouble;
            bool effectsEnded = false;
            for (int i = activeEffects.Count - 1; i >= 0; i--)
            {
                ActiveEffect effect = activeEffects[i];
                if (effect.ScheduledHealing < effect.TotalHealing) ApplyHealing(effect, now);
                if (effect.ExpiresAt > now) continue;
                activeEffects.RemoveAt(i);
                effectsEnded = true;
            }
            if (effectsEnded) OnEffectsEnded?.Invoke();
        }

        private void ApplyHealing(ActiveEffect effect, double now)
        {
            int due = now >= effect.HealingEndsAt ? effect.TotalHealing :
                (int)(effect.TotalHealing * (now - effect.StartedAt) / (effect.HealingEndsAt - effect.StartedAt));
            int amount = due - effect.ScheduledHealing;
            if (amount <= 0) return;

            // Spend each installment at its scheduled time, even at full HP.
            effect.ScheduledHealing = due;
            if (Stat != null) mortal.Heal(amount, Stat.MaxHealth);
        }

        private void HandleStageStateChanged(StageState state)
        {
            if (state != StageState.OnStage && StageEvents.IsCurrent(state)) ClearEffects();
        }

        private void HandleDeath(GameObject attacker) => ClearEffects();
        private void ClearEffects()
        {
            if (activeEffects.Count == 0) return;
            activeEffects.Clear();
            OnEffectsEnded?.Invoke();
        }

        void IPlayerStageSubscriber.BindStageEvents(GameManager game) => StageEvents.Bind(game);
        void IPlayerStageSubscriber.UnbindStageEvents(GameManager game) => stageEvents?.Unbind(game);
    }
}
