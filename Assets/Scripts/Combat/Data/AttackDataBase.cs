using UnityEngine;

namespace ProjectU
{
    public abstract class AttackDataBase : ScriptableObject
    {
        [SerializeField, Min(0f)] private float damage = 20f;
        [SerializeField, Min(0), Tooltip("Ultimate charge points per enemy that takes damage from this player attack.")]
        private int ultimateChargeOnHit;
        [SerializeField] private bool canCritical;
        [SerializeField, Min(1f)] private float criticalMultiplier = 2f;
        [SerializeField] private AttackTargetRule targetRule = AttackTargetRule.Hostile;
        [SerializeField, Tooltip("Include character hitboxes and blocking world geometry. Includes Ignore Raycast by default.")]
        private LayerMask hitMask = ~0;

        public float Damage => FiniteAtLeast(damage, 0f);
        public int UltimateChargeOnHit => Mathf.Max(0, ultimateChargeOnHit);
        public bool CanCritical => canCritical;
        public float CriticalMultiplier => FiniteAtLeast(criticalMultiplier, 1f);
        public AttackTargetRule TargetRule => targetRule;
        public LayerMask HitMask => hitMask;

        protected virtual void OnValidate()
        {
            damage = Damage;
            ultimateChargeOnHit = UltimateChargeOnHit;
            criticalMultiplier = CriticalMultiplier;
        }

        internal static float FiniteAtLeast(float value, float minimum)
            => float.IsNaN(value) || float.IsInfinity(value) ? minimum : Mathf.Max(minimum, value);

        internal static bool IsFinite(Vector3 value)
            => !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
