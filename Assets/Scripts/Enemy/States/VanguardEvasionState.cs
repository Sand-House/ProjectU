namespace ProjectU
{
    public sealed class VanguardEvasionState : EnemyStateBase
    {
        private readonly VanguardEvasion evasion;

        public VanguardEvasionState(EnemyAI enemy, VanguardEvasion evasion) : base(enemy)
        {
            this.evasion = evasion;
        }

        public override EnemyState Kind => EnemyState.Evasion;

        public override void Enter()
        {
            Enemy.Motor.Stop();
            evasion.TryBegin(Enemy.Target);
        }

        public override void Tick()
        {
            if (Enemy.HasTarget && evasion.Tick(Enemy.Target)) return;
            Enemy.ChangeState(Enemy.HasTarget && Enemy.Motor.IsGrounded && Enemy.Combat.IsInPosition(Enemy.Target)
                ? EnemyState.Combat : EnemyState.Chase);
        }

        public override void Exit() => evasion.End();
    }
}
