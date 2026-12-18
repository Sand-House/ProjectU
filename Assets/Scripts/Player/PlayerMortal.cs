using UnityEngine;

namespace ProjectU
{
    public sealed class PlayerMortal : Mortal, IPlayerStageSubscriber
    {
        private PlayerStageSubscription stageEvents;
        private PlayerBuff buffs;
        private bool protectionApplied;
        private bool previousInvincibility;
        public bool IsAlive => !isDead;
#if UNITY_EDITOR
        internal bool DebugInvincibility { get; set; }
        public override bool IsInvincible
        {
            get => base.IsInvincible || DebugInvincibility;
            set => base.IsInvincible = value;
        }
#endif
        private PlayerStageSubscription StageEvents => stageEvents ?? (stageEvents = new PlayerStageSubscription(
            this, HandleStageStateChanged, synchronize: ApplyStageProtection, released: ReleaseStageProtection));

        void IPlayerStageSubscriber.BindStageEvents(GameManager game) => StageEvents.Bind(game);
        void IPlayerStageSubscriber.UnbindStageEvents(GameManager game) => stageEvents?.Unbind(game);
        private void OnEnable() => stageEvents?.Enable();
        private void OnDisable() => stageEvents?.Disable();

        protected override int AbsorbDamage(int damage)
        {
            if (buffs == null) TryGetComponent(out buffs);
            return buffs != null ? buffs.AbsorbDamage(damage) : 0;
        }

        private void ApplyStageProtection(StageState state)
        {
            if (!protectionApplied) { previousInvincibility = base.IsInvincible; protectionApplied = true; }
            base.IsInvincible = state != StageState.OnStage;
        }

        private void ReleaseStageProtection()
        {
            if (protectionApplied) base.IsInvincible = previousInvincibility;
            protectionApplied = false;
            if (TryGetComponent(out CrowdControl crowdControl)) crowdControl.Clear();
        }

        private void HandleStageStateChanged(StageState state)
        {
            if (!StageEvents.IsCurrent(state)) return;
            ApplyStageProtection(state);
            if (state != StageState.OnStage && TryGetComponent(out CrowdControl crowdControl)) crowdControl.Clear();
            if (state == StageState.AfterStage && IsAlive)
            {
                PlayerStat stat = GetComponent<PlayerStat>();
                if (stat != null) TryRestoreHealth(stat.MaxHealth);
            }
        }
    }
}
