using UnityEngine;

namespace ProjectU
{
    // Shared adapter for actions whose current effect is an Attack.
    public abstract class PlayerAttackActionBase : PlayerActionBase
    {
        [SerializeField] private AttackBase attack;
        private Transform pendingOrigin;
        private bool fixedPosition;
        private Vector3 pendingPosition;
        private Vector3 requestedAimPoint;
        private bool hasRequestedAim;
        private float damageMultiplier = 1f;
        private float flatDamage;
        private float criticalMultiplierOverride;
        private int bonusEnemyPenetration;

        public AttackBase Attack => attack;
        public Transform Origin => attack != null ? attack.Origin : null;
        public Vector3 WorldAttackPosition => fixedPosition ? pendingPosition :
            pendingOrigin != null ? pendingOrigin.position : Origin != null ? Origin.position : transform.position;
        public override bool IsAttackAction => true;
        private PlayerStat CombatStats
        {
            get
            {
                PlayerCombat combat = Combat;
                return combat != null && combat.GetAction(Slot) == this ? combat.Stat : null;
            }
        }

        public float DamageMultiplier
        {
            get => CombatStats?.GetEffectiveValue(PlayerStatType.AttackMultiplier) ?? damageMultiplier;
            set => damageMultiplier = AttackDataBase.FiniteAtLeast(value, 0f);
        }
        public override float SpeedMultiplier
        {
            get => CombatStats?.GetEffectiveValue(PlayerStatType.AttackSpeed) ?? base.SpeedMultiplier;
            set => base.SpeedMultiplier = value;
        }

        public bool TryStart(Transform anchor, Vector3 point) => TryStart(ActionContext.Aim(anchor, point));
        public bool TryStart(Vector3 position, Vector3 point) => TryStart(ActionContext.Aim(position, point));
        public bool TryStart(Vector3 point) => TryStart(transform, point);

        internal void ApplyDamageAugmentation(float amount, float criticalMultiplier)
        {
            flatDamage = (float)System.Math.Clamp((double)flatDamage + amount, -float.MaxValue, float.MaxValue);
            if (criticalMultiplier > 0f) criticalMultiplierOverride = criticalMultiplier;
        }

        internal void ApplyPenetrationAugmentation(int amount) =>
            bonusEnemyPenetration = (int)System.Math.Min(int.MaxValue, (long)bonusEnemyPenetration + amount);

        internal virtual void ResetAugmentations()
        {
            flatDamage = 0f;
            criticalMultiplierOverride = 0f;
            bonusEnemyPenetration = 0;
        }

        protected override bool CheckRequirements(in ActionContext request)
        {
            if (attack == null || attack.gameObject != gameObject || !attack.IsConfiguredForExecution) return false;
            if (request.HasAimPoint && !AttackDataBase.IsFinite(request.AimPoint)) return false;
            if (request.HasPosition)
            {
                if (!AttackDataBase.IsFinite(request.Position)) return false;
            }
            else
            {
                Transform anchor = request.HasOrigin ? request.Origin : Origin;
                if (anchor == null || !AttackDataBase.IsFinite(anchor.position)) return false;
            }
            if (Combat == null) return true;
            if ((Slot == PlayerActionSlot.PrimaryFire || Slot == PlayerActionSlot.SecondaryFire) && Combat.IsReloading)
                return false;
            return Slot != PlayerActionSlot.PrimaryFire || Combat.CurrentAmmo > 0;
        }

        protected override void OnAccepted(in ActionContext request)
        {
            pendingOrigin = request.HasOrigin ? request.Origin : Origin;
            fixedPosition = request.HasPosition;
            pendingPosition = request.Position;
            hasRequestedAim = request.HasAimPoint;
            requestedAimPoint = request.AimPoint;
            if (Slot == PlayerActionSlot.Skill1 || Slot == PlayerActionSlot.Skill2 || Slot == PlayerActionSlot.Ultimate)
                Combat?.CancelReload();
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            if (!fixedPosition && pendingOrigin == null) return ActionResult.Failed;
            Vector3 position = fixedPosition ? pendingPosition : pendingOrigin.position;
            Vector3 point = Combat != null ? Combat.GetAimPoint() :
                hasRequestedAim ? requestedAimPoint : position + transform.forward;
            return attack.TryExecute(this, position, point, DamageMultiplier, flatDamage, criticalMultiplierOverride, bonusEnemyPenetration)
                ? ActionResult.Completed : ActionResult.Failed;
        }

        protected override void OnExecutionSucceeded()
        {
            if (Slot == PlayerActionSlot.PrimaryFire) Combat?.ConsumePrimaryAmmo();
            Combat?.NotifyAttackExecuted(Slot);
        }
    }
}
