using UnityEngine;

namespace ProjectU
{
    [CreateAssetMenu(menuName = "ProjectU/Combat/Hitscan Attack")]
    public sealed class HitscanAttackData : AttackDataBase
    {
        private const float MinRange = 0.01f;

        internal const float MaxSpreadAngle = 89f;

        [SerializeField, Range(0f, MaxSpreadAngle), Tooltip("Base spread angle in degrees.")]
        private float spreadAngle = 3f;
        [SerializeField, Min(1)] private int spreadStartShot = 4;
        [SerializeField, Min(0f)] private float spreadResetDelay = 0.5f;
        [SerializeField, Min(0)] private int enemyPenetrationCount;
        [SerializeField, Min(MinRange)] private float maxDistance = 100f;

        public float SpreadAngle => Mathf.Min(MaxSpreadAngle, FiniteAtLeast(spreadAngle, 0f));
        public int SpreadStartShot => Mathf.Max(1, spreadStartShot);
        public float SpreadResetDelay => FiniteAtLeast(spreadResetDelay, 0f);
        public int EnemyPenetrationCount => Mathf.Max(0, enemyPenetrationCount);
        public float MaxDistance => FiniteAtLeast(maxDistance, MinRange);

        protected override void OnValidate()
        {
            base.OnValidate();
            spreadAngle = SpreadAngle;
            spreadStartShot = SpreadStartShot;
            spreadResetDelay = SpreadResetDelay;
            enemyPenetrationCount = EnemyPenetrationCount;
            maxDistance = MaxDistance;
        }
    }
}
