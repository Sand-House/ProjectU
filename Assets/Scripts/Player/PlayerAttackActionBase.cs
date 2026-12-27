using System;
using UnityEngine;

namespace ProjectU
{
    // Shared adapter for actions whose current effect is an Attack.
    [Serializable]
    public abstract class PlayerAttackActionBase : PlayerActionBase
    {
        [SerializeReference] private AttackBase attack;
        private Transform pendingOrigin;
        private bool fixedPosition;
        private Vector3 pendingPosition;
        private Vector3 requestedAimPoint;
        private bool hasRequestedAim;
        private PlayerStat stat;
        private float flatDamage;
        private float criticalMultiplierOverride;
        private int bonusEnemyPenetration;

        public override AttackBase Attack => attack;
        public Transform Origin => attack != null ? attack.Origin : null;
        public Vector3 WorldAttackPosition => fixedPosition ? pendingPosition :
            pendingOrigin != null ? pendingOrigin.position : Origin != null ? Origin.position : OwnerTransform?.position ?? Vector3.zero;
        public override bool IsAttackAction => true;
        protected PlayerStat Stat => stat != null ? stat : (stat = GetOwnerComponent<PlayerStat>());
        public virtual float DamageMultiplier => Stat?.GetEffectiveValue(PlayerStatType.AttackMultiplier) ?? 1f;
        public override float SpeedMultiplier => (Stat?.GetEffectiveValue(PlayerStatType.AttackSpeed) ?? 1f) * base.SpeedMultiplier;

        public bool TryStart(Transform anchor, Vector3 point) => TryStart(ActionContext.Aim(anchor, point));
        public bool TryStart(Vector3 position, Vector3 point) => TryStart(ActionContext.Aim(position, point));
        public bool TryStart(Vector3 point) => TryStart(OwnerTransform, point);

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
            if (attack == null || attack.OwningAction != this || !attack.IsConfiguredForExecution) return false;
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
                hasRequestedAim ? requestedAimPoint : position + OwnerTransform.forward;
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
