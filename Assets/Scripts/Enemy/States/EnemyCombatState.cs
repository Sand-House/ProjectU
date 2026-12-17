namespace ProjectU
{
    public sealed class EnemyCombatState : EnemyStateBase
    {
        public EnemyCombatState(EnemyAI enemy) : base(enemy) { }
        public override EnemyState Kind => EnemyState.Combat;
        public override void Enter() => Enemy.Motor.Stop();
        public override void Tick()
        {
            if (!Enemy.HasTarget || Enemy.Combat.IsBusy) return;
            var target = Enemy.Target;
            Enemy.Motor.Face(target.transform.position);
            int firstInPosition = Enemy.Combat.FindActionInPosition(target);
            if (firstInPosition < 0) Enemy.ChangeState(EnemyState.Chase);
            else Enemy.Combat.TryStartAvailable(target, firstInPosition);
        }
    }
}
