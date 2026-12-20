using UnityEngine;

namespace ProjectU
{
    [RequireComponent(typeof(PlayerADS))]
    public sealed class SoilderSecondaryFireAction : PlayerActionBase
    {
        [SerializeField] private AudioClip adsEnter;
        [SerializeField] private AudioClip adsExit;
        private PlayerADS ads;
        private bool aimStarted;
        private PlayerADS ADS => ads != null ? ads : (ads = GetComponent<PlayerADS>());

        public override PlayerActionSlot Slot => PlayerActionSlot.SecondaryFire;
        public override PlayerActionStage Stage => PlayerActionStage.BeforeMotor;
        public override bool RequiresHeldInput => true;
        protected override bool UsesDelayLock => false;

        // This is a persistent stance, not an attack delay that buffering may bypass.
        protected override bool BlocksCore(PlayerActionSlot slot) => slot != PlayerActionSlot.PrimaryFire;
        protected override bool CheckRequirements(in ActionContext request)
            => Combat != null && Combat.isActiveAndEnabled && Motor != null && Motor.isActiveAndEnabled && !Motor.IsDashing &&
                ADS != null && ADS.CanBegin(this);
        // Preserve the existing stance timing: effects begin at acceptance, including a configured windup.
        protected override void OnAccepted(in ActionContext request)
        {
            aimStarted = ADS.TryBegin(this);
            if (aimStarted) SfxPlayer.Play2D(adsEnter);
        }
        protected override ActionResult ExecuteCore(in ActionContext request) => ActionResult.Running;
        protected override void TickActive(float deltaTime)
        {
            if (!CheckRequirements(default)) Cancel(ActionCancelReason.Disabled);
        }

        protected override void Cleanup(ActionCancelReason reason) => EndAim();

        private void EndAim()
        {
            if (!aimStarted) return;
            aimStarted = false;
            ADS?.End(this);
            if (gameObject.activeInHierarchy && Owner != null && Owner.IsAlive) SfxPlayer.Play2D(adsExit);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            OnFailed += EndAim;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            OnFailed -= EndAim;
            EndAim();
        }
    }
}

