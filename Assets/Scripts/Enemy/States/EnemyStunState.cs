namespace ProjectU
{
    public sealed class EnemyStunState : EnemyStateBase
    {
        public EnemyStunState(EnemyAI enemy) : base(enemy) { }
        public override EnemyState Kind => EnemyState.Stun;

        public override void Enter()
        {
            Enemy.Motor.Stop();
            Enemy.Effects?.PlayEffect(EffectType.StunStars);
        }

        public override void Exit()
        {
            Enemy.Effects?.Stop(EffectType.StunStars);
        }
    }
}
