using System;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerStat), typeof(Combatant))]
    public sealed class PlayerUltimateGauge : MonoBehaviour, IPlayerStageSubscriber
    {
        [SerializeField, Min(0), Tooltip("Ultimate charge points gained per second of combat.")]
        private int passiveChargePerSecond = 10;

        private PlayerStat stat;
        private Combatant owner;
        private PlayerStageSubscription stageEvents;
        private int current;
        private double passiveRemainder;
        private Func<bool> isUltimateEffectActive;

        public int Current => current;
        public int Max => (stat != null ? stat : (stat = GetComponent<PlayerStat>())).MaxUltimateGauge;
        public bool IsFull => Current == Max;

        internal bool CanUse => IsFull && CanCharge;

        private bool CanCharge => stageEvents?.IsCurrent(StageState.OnStage) == true &&
            owner != null && owner.IsAlive && !owner.IsGameplayBlocked && Time.timeScale > 0f &&
            !HasActiveUltimateEffect();

        private void Awake() => owner = GetComponent<Combatant>();

        void IPlayerStageSubscriber.BindStageEvents(GameManager game)
        {
            stageEvents ??= new PlayerStageSubscription(this);
            stageEvents.Bind(game);
        }

        void IPlayerStageSubscriber.UnbindStageEvents(GameManager game) => stageEvents?.Unbind(game);
        private void OnEnable() => stageEvents?.Enable();
        private void OnDisable() => stageEvents?.Disable();

        private void Update()
        {
            if (IsFull || !CanCharge) return;

            // Keep fractional frame credit while the spendable amount stays in whole points.
            passiveRemainder += (double)Math.Max(0, passiveChargePerSecond) * Time.deltaTime;
            int points = (int)Math.Min(passiveRemainder, Max - current);
            passiveRemainder -= points;
            AddCharge(points);
        }

        internal void ChargeFromHit(int points)
        {
            if (points > 0 && CanCharge) AddCharge(points);
        }

        private bool HasActiveUltimateEffect()
        {
            if (isUltimateEffectActive == null) return false;
            if (isUltimateEffectActive()) return true;
            isUltimateEffectActive = null;
            return false;
        }

        private void AddCharge(int points)
        {
            current += Math.Min(points, Max - current);
            if (IsFull) passiveRemainder = 0d;
        }

#if UNITY_EDITOR
        internal void DebugFill() => AddCharge(Max - current);
#endif

        internal void ClampToMaximum(int maximum)
        {
            current = Math.Min(current, maximum);
            if (current == maximum) passiveRemainder = 0d;
        }

        internal void ClearCharge()
        {
            current = 0;
            passiveRemainder = 0d;
            isUltimateEffectActive = null;
        }

        // Call after the ultimate effect succeeds. Instant effects need no lifetime check.
        internal void ConsumeCharge(Func<bool> isEffectActive = null)
        {
            ClearCharge();
            isUltimateEffectActive = isEffectActive;
        }

        private void OnValidate() => passiveChargePerSecond = Math.Max(0, passiveChargePerSecond);
    }
}
