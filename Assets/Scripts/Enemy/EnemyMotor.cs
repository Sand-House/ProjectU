using UnityEngine;
using UnityEngine.AI;

namespace ProjectU
{
    [DefaultExecutionOrder(90), DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent), typeof(Combatant))]
    [RequireComponent(typeof(UnitDataContainer))]
    public sealed class EnemyMotor : MonoBehaviour
    {
        private const float MinDirectionSqrMagnitude = 0.0001f;

        private const float RepathInterval = 0.2f;
        private const float SampleDistance = 2f;
        private NavMeshAgent agent;
        private Combatant owner;
        private EnemyAI brain;
        private CapsuleCollider capsule;
        private float baseMoveSpeed;
        private Vector3 destination, facing;
        private bool wantsMove, wantsFace;
        private double nextRepath;
        public NavMeshAgent Agent => agent != null ? agent : (agent = GetComponent<NavMeshAgent>());
        public bool IsGrounded => isActiveAndEnabled && Agent.enabled && Agent.isOnNavMesh && !Agent.isOnOffMeshLink;
        public bool HasCompletePath => IsGrounded && !Agent.pathPending && Agent.hasPath && Agent.pathStatus == NavMeshPathStatus.PathComplete;

        private void Awake()
        {
            owner = GetComponent<Combatant>();
            brain = GetComponent<EnemyAI>();
            capsule = GetComponent<CapsuleCollider>();
            NavMeshAgent navigation = Agent;
            navigation.updateRotation = false;
            if (!TryGetComponent(out UnitDataContainer container) || container.UnitData == null)
            {
                enabled = false;
                return;
            }

            baseMoveSpeed = container.UnitData.MoveSpeed;
            navigation.speed = baseMoveSpeed;
        }

        private void OnEnable()
        {
            if (owner != null)
            {
                owner.CrowdControl.OnChanged += UpdateCrowdControlSpeed;
                UpdateCrowdControlSpeed();
            }
        }

        private void UpdateCrowdControlSpeed()
        {
            Agent.speed = baseMoveSpeed * owner.CrowdControl.MoveSpeedMultiplier;
        }

        public void Chase(Vector3 point)
        {
            if (!wantsMove) nextRepath = 0d;
            destination = point; wantsMove = true;
            Face(point);
        }
        public void Face(Vector3 point) { facing = point; wantsFace = true; }

        // Normal chase remains locked. Only this frame's authored displacement is allowed.
        internal void ApplyAttackMotion(Vector3 delta)
        {
            if (!IsGrounded || capsule == null || brain == null || !brain.CanAct || owner.IsGameplayBlocked || Time.timeScale <= 0f) return;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.00001f) return;
            Vector3 direction = delta / distance;
            Bounds bounds = capsule.bounds;
            float radius = bounds.extents.x;
            Vector3 halfSegment = Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            const float skin = 0.02f;
            // The player capsule is on Ignore Raycast, but it still blocks a physical lunge.
            foreach (RaycastHit hit in Physics.CapsuleCastAll(bounds.center - halfSegment, bounds.center + halfSegment,
                radius - skin, direction, distance + skin, Physics.AllLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<ProjectileBase>() != null) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - skin));
            }
            if (distance > 0f) Agent.Move(direction * distance);
        }

        public void Stop()
        {
            wantsMove = wantsFace = false;
            if (Agent.enabled && Agent.isOnNavMesh) { Agent.ResetPath(); Agent.isStopped = true; }
        }

        private void Update()
        {
            if (!Agent.enabled || !Agent.isOnNavMesh) return;
            bool locked = owner == null || !owner.IsAlive || owner.IsMovementLocked ||
                (brain != null && !brain.CanAct) || Time.timeScale <= 0f;
            Agent.isStopped = locked || !wantsMove;
            if (locked) return;
            if (wantsFace)
            {
                Vector3 direction = Vector3.ProjectOnPlane(facing - transform.position, Vector3.up);
                if (direction.sqrMagnitude > MinDirectionSqrMagnitude)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), Agent.angularSpeed * Time.deltaTime);
            }
            if (!wantsMove || Time.timeAsDouble < nextRepath) return;
            nextRepath = Time.timeAsDouble + RepathInterval;
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, SampleDistance, Agent.areaMask))
            {
                if (!Agent.SetDestination(hit.position)) Agent.isStopped = true;
            }
            else { Agent.ResetPath(); Agent.isStopped = true; }
        }

        private void OnDisable()
        {
            if (owner != null)
                owner.CrowdControl.OnChanged -= UpdateCrowdControlSpeed;
            Stop();
        }
    }
}
