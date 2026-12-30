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
        private bool attackLeap, restoreNavigationPosition;
        private Vector3 leapStart, leapEnd, leapGroundPosition;
        private double nextRepath;
        public NavMeshAgent Agent => agent != null ? agent : (agent = GetComponent<NavMeshAgent>());
        public bool IsGrounded => !attackLeap && isActiveAndEnabled && Agent.enabled && Agent.isOnNavMesh && !Agent.isOnOffMeshLink;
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

        internal bool TryGetAttackLanding(Vector3 target, out Vector3 point)
        {
            point = default;
            if (!IsGrounded) return false;
            target.y = Agent.nextPosition.y;
            var filter = new NavMeshQueryFilter { agentTypeID = Agent.agentTypeID, areaMask = Agent.areaMask };
            if (!NavMesh.SamplePosition(target, out NavMeshHit landing, SampleDistance, filter) ||
                Agent.Raycast(landing.position, out _)) return false;
            point = landing.position;
            return true;
        }

        internal bool BeginAttackLeap(Vector3 landing)
        {
            if (!IsGrounded) return false;
            Stop();
            leapStart = leapGroundPosition = Agent.nextPosition;
            leapEnd = landing;
            restoreNavigationPosition = Agent.updatePosition;
            Agent.updatePosition = false;
            attackLeap = true;
            return true;
        }

        internal void SampleAttackLeap(float progress, float height)
        {
            if (!attackLeap) return;
            leapGroundPosition = Vector3.Lerp(leapStart, leapEnd, progress);
            transform.position = leapGroundPosition + Vector3.up * height;
        }

        internal bool LandAttackLeap() => attackLeap && EndAttackLeap(leapEnd);

        internal void CancelAttackLeap()
        {
            if (attackLeap) EndAttackLeap(leapGroundPosition);
        }

        private bool EndAttackLeap(Vector3 point)
        {
            NavMeshAgent navigation = Agent;
            bool canWarp = navigation.isActiveAndEnabled && navigation.isOnNavMesh;
            bool reached = canWarp && navigation.Warp(point);
            if (!reached)
            {
                point = leapStart;
                if (canWarp) navigation.Warp(point);
            }
            transform.position = point;
            navigation.updatePosition = restoreNavigationPosition;
            attackLeap = false;
            return reached;
        }

        // Normal chase remains locked. Only this frame's authored displacement is allowed.
        internal float ApplyAttackMotion(Vector3 delta, out Collider contact, bool limitToNavMesh = false)
        {
            contact = null;
            if (!IsGrounded || capsule == null || brain == null || !brain.CanAct || owner.IsGameplayBlocked || Time.timeScale <= 0f) return 0f;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.00001f) return 0f;
            Vector3 direction = delta / distance;
            Bounds bounds = GetAttackCapsuleBounds(capsule);
            float radius = bounds.extents.x;
            Vector3 halfSegment = Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            const float skin = 0.02f;
            Vector3 navigationPosition = Agent.nextPosition;
            if (limitToNavMesh && Agent.Raycast(navigationPosition + delta, out NavMeshHit edge))
                distance = Mathf.Clamp(Vector3.Dot(edge.position - navigationPosition, direction) - skin, 0f, distance);
            // The player capsule is on Ignore Raycast, but it still blocks a physical lunge.
            float nearestHit = distance + skin;
            foreach (RaycastHit hit in Physics.CapsuleCastAll(bounds.center - halfSegment, bounds.center + halfSegment,
                radius, direction, nearestHit, Physics.AllLayers, QueryTriggerInteraction.Ignore))
            {
                Collider obstacle = hit.collider;
                Transform obstacleTransform = obstacle.transform;
                if (hit.distance >= nearestHit || obstacleTransform.IsChildOf(transform) ||
                    obstacle.GetComponentInParent<ProjectileBase>() != null) continue;
                // A cast that starts overlapped reports zero distance even when moving out of the collider.
                if (hit.distance == 0f && Physics.ComputePenetration(capsule, transform.position, transform.rotation,
                    obstacle, obstacleTransform.position, obstacleTransform.rotation, out Vector3 separation, out _) &&
                    Vector3.Dot(direction, separation) > 0f) continue;
                nearestHit = hit.distance;
                contact = obstacle;
            }
            distance = Mathf.Min(distance, Mathf.Max(0f, nearestHit - skin));
            if (distance > 0f) Agent.Move(direction * distance);
            return distance;
        }

        internal static Bounds GetAttackCapsuleBounds(CapsuleCollider capsule)
        {
            // The collider bounds may still have their previous physics pose after Agent.Move.
            Bounds bounds = capsule.bounds;
            bounds.center = capsule.transform.TransformPoint(capsule.center);
            return bounds;
        }

        public void Stop()
        {
            wantsMove = wantsFace = false;
            if (Agent.enabled && Agent.isOnNavMesh) { Agent.ResetPath(); Agent.isStopped = true; }
        }

        private void Update()
        {
            if (attackLeap || !Agent.enabled || !Agent.isOnNavMesh) return;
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
            CancelAttackLeap();
            Stop();
        }
    }
}
