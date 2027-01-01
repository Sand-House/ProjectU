using UnityEngine;

namespace ProjectU
{
    public sealed class EnemyLandState : EnemyStateBase
    {
        private readonly EnemyUnitData unitData;
        private double endsAt;

        public EnemyLandState(EnemyAI enemy, EnemyUnitData unitData) : base(enemy) => this.unitData = unitData;
        public override EnemyState Kind => EnemyState.Land;

        public override void Enter()
        {
            Enemy.Motor.Stop();
            endsAt = Time.timeAsDouble + unitData.LandDuration;
            if (unitData.PlaySpawnPlasma) Enemy.Effects?.PlayEffectAtOnce(EffectType.LandingPlasma);
        }

        public override void Tick()
        {
            if (Time.timeAsDouble >= endsAt) Enemy.ChangeState(EnemyState.Idle);
        }
    }
}
