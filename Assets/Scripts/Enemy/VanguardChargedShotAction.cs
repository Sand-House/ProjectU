using System;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class VanguardChargedShotAction : EnemyPatternActionBase
    {
        internal const float DefaultLockedAimTime = 1f;

        [SerializeField, Min(0f)] private float lockedAimTime = DefaultLockedAimTime;
        private bool aimLocked;

        protected override void OnAccepted(in ActionContext request)
        {
            base.OnAccepted(request);
            aimLocked = false;
            FaceDirection(DirectionToTarget());
        }

        internal override void TickLate()
        {
            if (Phase == ActionPhase.Windup && !aimLocked && IsValidTarget(Target) && Time.deltaTime > 0f)
            {
                if ((1f - WindupProgress) * WindupTime <= lockedAimTime) aimLocked = true;
                else FaceDirection(DirectionToTarget());
            }
            base.TickLate();
        }

        protected override ActionResult ExecuteCore(in ActionContext request)
        {
            Vector3 direction = OwnerTransform.forward;
            if (!ExecuteOpening(Attack.Origin.position, direction)) return ActionResult.Failed;
            HideAttackAlert();
            ShowImpact(Brain, (MeleeAttack)Attack, direction);
            return ActionResult.Completed;
        }

        internal static void ShowImpact(EnemyAI brain, MeleeAttack attack, Vector3 direction)
        {
            var data = (MeleeAttackData)attack.Data;
            attack.GetVolume(attack.LastAttackPosition, direction, out Vector3 center, out Vector3 forward);
            center.y = brain.transform.position.y;
            brain.Effects.PlayEffectAtOnce(EffectType.SlayerImpact,
                new AttackAlertArea(AttackAlertShape.Rectangle, center, forward, data.Range, data.Width));
        }

        protected override bool TryGetAttackAlert(out AttackAlertArea area)
        {
            var attack = (MeleeAttack)Attack;
            var data = (MeleeAttackData)attack.Data;
            attack.GetVolume(Attack.Origin.position, OwnerTransform.forward, out Vector3 center, out Vector3 forward);
            area = new AttackAlertArea(AttackAlertShape.Rectangle, center, forward, data.Range, data.Width);
            return true;
        }
    }
}
