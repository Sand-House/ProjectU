namespace ProjectU
{
    public sealed class EnemyChaseState : EnemyStateBase
    {
        public EnemyChaseState(EnemyAI enemy) : base(enemy) { }
        public override EnemyState Kind => EnemyState.Chase;
        public override void Tick()
        {
            if (!Enemy.HasTarget) return;
            var target = Enemy.Target;
            int firstInPosition = Enemy.Combat.FindActionInPosition(target);
            if (firstInPosition >= 0)
            {
                Enemy.Motor.Stop();
                Enemy.Motor.Face(target.transform.position);
                if (Enemy.Combat.TryStartAvailable(target, firstInPosition)) Enemy.ChangeState(EnemyState.Combat);
            }
            else Enemy.Motor.Chase(target.transform.position);
        }
    }
}
