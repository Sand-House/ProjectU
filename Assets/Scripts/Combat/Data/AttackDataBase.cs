using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectU
{
    public abstract class AttackDataBase : ScriptableObject, ISerializationCallbackReceiver
    {
        [SerializeField, Min(0f)] private float damage = 20f;
        [SerializeField, Min(0), Tooltip("Ultimate charge points per enemy that takes damage from this player attack.")]
        private int ultimateChargeOnHit;
        [SerializeField, Tooltip("Crowd control applied to each surviving target hit.")]
        private CrowdControlData crowdControl = new CrowdControlData(CrowdControlType.Slow, 0f);
        // Preserve older attack assets until they are deserialized and saved in the new format.
        [SerializeField, HideInInspector, FormerlySerializedAs("stunDuration")]
        private float legacyStunDuration;
        [SerializeField] private bool canCritical;
        [SerializeField, Min(1f)] private float criticalMultiplier = 2f;
        [SerializeField] private AttackTargetRule targetRule = AttackTargetRule.Hostile;
        [SerializeField, Tooltip("Include character hitboxes and blocking world geometry. Includes Ignore Raycast by default.")]
        private LayerMask hitMask = ~0;
        [SerializeField, Tooltip("Sound played when this attack successfully executes. Player attacks use 2D, enemy attacks use 3D.")]
        private AudioClip executionSfx;

        public float Damage => FiniteAtLeast(damage, 0f);
        public int UltimateChargeOnHit => Mathf.Max(0, ultimateChargeOnHit);
        public CrowdControlData CrowdControl => crowdControl;
        public bool CanCritical => canCritical;
        public float CriticalMultiplier => FiniteAtLeast(criticalMultiplier, 1f);
        public AttackTargetRule TargetRule => targetRule;
        public LayerMask HitMask => hitMask;
        public AudioClip ExecutionSfx => executionSfx;

        protected virtual void OnValidate()
        {
            damage = Damage;
            ultimateChargeOnHit = UltimateChargeOnHit;
            crowdControl.Validate();
            criticalMultiplier = CriticalMultiplier;
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (crowdControl.Duration <= 0f && FiniteAtLeast(legacyStunDuration, 0f) > 0f)
                crowdControl = new CrowdControlData(CrowdControlType.Stun, legacyStunDuration);
            legacyStunDuration = 0f;
        }

        internal static float FiniteAtLeast(float value, float minimum)
            => float.IsNaN(value) || float.IsInfinity(value) ? minimum : Mathf.Max(minimum, value);

        internal static bool IsFinite(Vector3 value)
            => !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
