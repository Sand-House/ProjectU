using UnityEngine;

namespace ProjectU
{
    public sealed class EnemyDeadState : EnemyStateBase
    {
        private readonly Collider[] colliders;

        public EnemyDeadState(EnemyAI enemy) : base(enemy)
        {
            colliders = enemy.GetComponentsInChildren<Collider>(true);
        }
        public override EnemyState Kind => EnemyState.Dead;
        public override void Enter()
        {
            Enemy.Combat.CancelAll(ActionCancelReason.Death);
            Enemy.Motor.Stop();
            foreach (Collider collider in colliders)
                if (collider != null) collider.enabled = false;
        }
    }
}
