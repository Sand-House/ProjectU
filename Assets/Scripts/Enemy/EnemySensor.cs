using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent, RequireComponent(typeof(Combatant), typeof(UnitDataContainer))]
    public sealed class EnemySensor : MonoBehaviour
    {
        private const float MinDirectionSqrMagnitude = 0.0001f;

        [SerializeField, Tooltip("Optional scene player. If empty, resolves the Player tag when scanning.")]
        private Combatant player;
        private EnemyUnitData unitData;
        private Combatant owner;
        private double nextScan;
        public float ViewDistance => unitData != null ? unitData.ViewDistance : 0f;
        public float ViewAngle => unitData != null ? unitData.ViewAngle : 0f;
        public Vector3 EyePosition => unitData != null ? transform.TransformPoint(unitData.EyeOffset) : transform.position;
        public void SetPlayer(Combatant value) { player = value; nextScan = 0d; }

        private void Awake()
        {
            owner = GetComponent<Combatant>();
            if (TryGetComponent(out UnitDataContainer container)) unitData = container.UnitData;
        }

        public bool TryDetect(out Combatant detected)
        {
            detected = null;
            if (!isActiveAndEnabled || unitData == null || Time.timeScale <= 0f || Time.timeAsDouble < nextScan) return false;
            nextScan = Time.timeAsDouble + unitData.ScanInterval;
            if (player == null)
            {
                GameObject candidate = GameObject.FindGameObjectWithTag("Player");
                if (candidate != null) player = candidate.GetComponent<Combatant>();
            }
            if (!CanSee(player)) return false;
            detected = player;
            return true;
        }

        public bool CanSee(Combatant candidate)
        {
            if (!isActiveAndEnabled || unitData == null || owner == null || !owner.IsAlive || candidate == null || candidate.Faction != Faction.Player ||
                !owner.CanTarget(candidate)) return false;
            Vector3 eye = EyePosition;
            Vector3 targetPoint = TargetPoint(candidate);
            Vector3 delta = targetPoint - eye;
            float distance = ViewDistance;
            if (delta.sqrMagnitude > distance * distance) return false;
            Vector3 horizontal = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (horizontal.sqrMagnitude > MinDirectionSqrMagnitude && Vector3.Angle(transform.forward, horizontal) > ViewAngle * 0.5f) return false;
            return !WorldObstruction.IsBlocked(eye, targetPoint, unitData.ObstructionMask);
        }

        public static Vector3 TargetPoint(Combatant target)
        {
            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
                if (collider.enabled && collider.gameObject.activeInHierarchy) return collider.bounds.center;
            return target.transform.position;
        }

        private void OnEnable() => nextScan = 0d;
        private void OnDrawGizmosSelected()
        {
            EnemyUnitData unit = !Application.isPlaying && TryGetComponent(out UnitDataContainer container) ? container.UnitData : unitData;
            if (unit == null) return;
            Vector3 eye = transform.TransformPoint(unit.EyeOffset);
            float distance = unit.ViewDistance;
            float halfAngle = unit.ViewAngle * 0.5f;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(eye, distance);
            Gizmos.DrawRay(eye, Quaternion.AngleAxis(-halfAngle, Vector3.up) * transform.forward * distance);
            Gizmos.DrawRay(eye, Quaternion.AngleAxis(halfAngle, Vector3.up) * transform.forward * distance);
        }
    }
}
