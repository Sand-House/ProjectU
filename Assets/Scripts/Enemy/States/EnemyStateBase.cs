namespace ProjectU
{
    public enum EnemyState { Idle, Chase, Combat, Dead, Land, Stun, Evasion }

    public abstract class EnemyStateBase
    {
        protected EnemyAI Enemy { get; }
        protected EnemyStateBase(EnemyAI enemy) => Enemy = enemy;
        public abstract EnemyState Kind { get; }
        public virtual void Enter() { }
        public virtual void Tick() { }
        public virtual void Exit() { }
    }
}
