using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public abstract class EnemyActionBase : ActionBase
    {
        private EnemyMotor motor;
        private EnemyCombat combat;
        private EnemyAI brain;
        protected EnemyMotor Motor => motor != null ? motor : (motor = GetOwnerComponent<EnemyMotor>());
        protected EnemyCombat Combat => combat != null ? combat : (combat = GetOwnerComponent<EnemyCombat>());
        protected EnemyAI Brain => brain != null ? brain : (brain = GetOwnerComponent<EnemyAI>());
        protected override bool IsGrounded => Motor != null && Motor.IsGrounded;
        protected override bool CanRequest => (Combat == null || Combat.isActiveAndEnabled) &&
            (Brain == null || (Brain.CanAct && Brain.State != EnemyState.Evasion));

        public bool CanStartFor(Combatant candidate) => CanStartWithContext(ActionContext.Targeting(candidate));
        public bool TryStartFor(Combatant candidate) => TryStart(ActionContext.Targeting(candidate));
        public virtual bool IsInPosition(Combatant candidate) => IsValidTarget(candidate);
        protected bool IsValidTarget(Combatant candidate)
            => candidate != null && candidate.Faction == Faction.Player && Owner != null && Owner.CanTarget(candidate);
        protected override bool CheckRequirements(in ActionContext request) => IsValidTarget(request.Target);

        internal override void TickLate()
        {
            if (IsActive && (!CanRequest || !IsValidTarget(Target)))
            {
                CancelAndClear(ActionCancelReason.TargetLost);
                return;
            }
            ProcessAction();
        }
    }
}
