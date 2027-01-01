using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectU
{
    [DefaultExecutionOrder(105), DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyMotor), typeof(Combatant))]
    public sealed class VanguardEvasion : MonoBehaviour
    {
        private enum Move { None, Backstep, CornerEscape, GuardDash }

        [Serializable]
        private struct CooldownOption
        {
            [SerializeField, Min(0f)] private float seconds;
            [SerializeField, Min(0f)] private float weight;

            public float Seconds => AttackDataBase.FiniteAtLeast(seconds, 0f);
            public float Weight => AttackDataBase.FiniteAtLeast(weight, 0f);

            public CooldownOption(float seconds, float weight)
            {
                this.seconds = seconds;
                this.weight = weight;
            }
        }

        private const float BackstepMotionStart = 0.13f;
        private const float BackstepMotionEnd = 0.72f;
        private const float BackstepDuration = 1.1f;
        private const float EscapeTakeoff = 0.12f;
        private const float EscapeTouchdown = 0.70f;
        private const float EscapeDuration = 0.92f;
        private const float GuardRaiseTime = 0.2f;
        private const float GuardLowerTime = 0.25f;
        // The clip holds the guard until this point. A short dash jumps ahead to the lower-arm animation.
        private const float GuardLowerPose = 3.6f / 3.85f;

        private static readonly int IdlePose = Animator.StringToHash("Base Layer.Idle");
        private static readonly int BackstepPose = Animator.StringToHash("Base Layer.Backstep");
        private static readonly int EscapePose = Animator.StringToHash("Base Layer.CornerEscape");
        private static readonly int GuardDashPose = Animator.StringToHash("Base Layer.GuardDash");
        private static readonly CooldownOption[] DefaultCooldownOptions =
        {
            new CooldownOption(3f, 20f),
            new CooldownOption(8f, 20f),
            new CooldownOption(15f, 30f),
            new CooldownOption(24f, 30f)
        };

        [SerializeField] private Animator animator;
        [SerializeField, Tooltip("Each option's chance is its weight divided by the total weight. An empty or zero-weight list uses the defaults.")]
        private CooldownOption[] cooldownOptions = (CooldownOption[])DefaultCooldownOptions.Clone();
        [SerializeField, Min(0.1f)] private float closeRange = 8f;
        [SerializeField, Min(0.1f)] private float backstepDistance = 4f;
        [SerializeField, Min(0.1f)] private float diagonalStepDistance = 2.5f;
        [SerializeField, Range(5f, 75f), Tooltip("Each diagonal step turns this many degrees left or right from straight backward.")]
        private float diagonalAngle = 35f;
        [SerializeField, Min(0.1f)] private float escapeLandingOffset = 2.2f;
        [SerializeField, Min(0.1f)] private float escapeHeight = 1.8f;
        [SerializeField, Min(0.1f)] private float dashStartSpeed = 3f;
        [SerializeField, Min(0.1f)] private float dashTopSpeed = 26f;
        [SerializeField, Min(0.1f)] private float dashAccelerationTime = 0.85f;
        [SerializeField, Range(0.1f, 3.4f)] private float dashMaxDuration = 3.4f;
        [SerializeField, Min(0.1f)] private float dashStopDistance = 1.6f;

        private Combatant owner;
        private EnemyMotor motor;
        private Transform arenaCenter;
        private Move move;
        private Vector3 step;
        private Vector3 secondStep;
        private Quaternion backstepStartRotation;
        private float elapsed;
        private bool hasLanded;
        private bool isLoweringGuard;
        private double nextEvasionTime;

        public float CooldownRemaining => Mathf.Max(0f, (float)(nextEvasionTime - Time.timeAsDouble));
        internal bool IsReady => isActiveAndEnabled && move == Move.None && CooldownRemaining <= 0f;

        private void Awake()
        {
            owner = GetComponent<Combatant>();
            motor = GetComponent<EnemyMotor>();
        }

        internal void SetArenaCenter(Transform value) => arenaCenter = value;

        internal bool TryBegin(Combatant target)
        {
            if (!IsReady || !motor.IsGrounded || target == null || animator == null || !animator.isActiveAndEnabled)
                return false;

            Vector3 playerPosition = target.transform.position;
            Vector3 towardPlayer = Horizontal(playerPosition - transform.position);
            if (towardPlayer.sqrMagnitude >= closeRange * closeRange)
            {
                if (!Play(GuardDashPose)) return false;
                move = Move.GuardDash;
                motor.Face(playerPosition);
            }
            else
            {
                Vector3 backwards = towardPlayer.sqrMagnitude > 0.0001f ? -towardPlayer.normalized : -transform.forward;
                if (PlanBackstep(backwards))
                {
                    if (!BeginBackstep()) return false;
                    move = Move.Backstep;
                }
                else
                {
                    if (!TryFindEscapeLanding(playerPosition, out Vector3 landing) ||
                        !animator.HasState(0, EscapePose) || !motor.BeginAttackLeap(landing)) return false;
                    move = Move.CornerEscape;
                    Play(EscapePose);
                }
            }

            nextEvasionTime = Time.timeAsDouble + GetCooldown(Random.value);
            return true;
        }

        private float GetCooldown(float roll)
        {
            CooldownOption[] options = cooldownOptions ?? DefaultCooldownOptions;
            double totalWeight = GetTotalWeight(options);
            if (totalWeight <= 0d)
            {
                options = DefaultCooldownOptions;
                totalWeight = GetTotalWeight(options);
            }

            double remaining = roll * totalWeight;
            float selectedSeconds = 0f;
            foreach (CooldownOption option in options)
            {
                if (option.Weight <= 0f) continue;
                selectedSeconds = option.Seconds;
                remaining -= option.Weight;
                if (remaining < 0d) break;
            }
            return selectedSeconds;
        }

        private static double GetTotalWeight(CooldownOption[] options)
        {
            double total = 0d;
            foreach (CooldownOption option in options) total += option.Weight;
            return total;
        }

        private bool PlanBackstep(Vector3 backwards)
        {
            Vector3 straight = backwards * backstepDistance;
            Vector3 left = Quaternion.AngleAxis(diagonalAngle, Vector3.up) * backwards * diagonalStepDistance;
            Vector3 right = Quaternion.AngleAxis(-diagonalAngle, Vector3.up) * backwards * diagonalStepDistance;
            bool canStepStraight = motor.HasEvasionPath(Vector3.zero, straight);
            bool canStartLeft = motor.HasEvasionPath(Vector3.zero, left) && motor.HasEvasionPath(left, right);
            bool canStartRight = motor.HasEvasionPath(Vector3.zero, right) && motor.HasEvasionPath(right, left);
            if (!canStepStraight && !canStartLeft && !canStartRight) return false;

            if (canStepStraight && ((!canStartLeft && !canStartRight) || Random.value < 0.5f))
            {
                step = straight;
                secondStep = Vector3.zero;
            }
            else
            {
                bool leftFirst = canStartLeft && (!canStartRight || Random.value < 0.5f);
                step = leftFirst ? left : right;
                secondStep = leftFirst ? right : left;
            }
            return true;
        }

        private bool TryFindEscapeLanding(Vector3 playerPosition, out Vector3 landing)
        {
            landing = default;
            if (arenaCenter == null) return false;
            Vector3 toCenter = Horizontal(arenaCenter.position - playerPosition);
            float length = toCenter.magnitude;
            if (length < 0.001f) return false;
            Vector3 direction = toCenter / length;
            float offset = Mathf.Min(escapeLandingOffset, length);
            while (true)
            {
                Vector3 candidate = playerPosition + direction * offset;
                if (motor.TryGetEvasionLanding(candidate, out landing) &&
                    Horizontal(landing - transform.position).sqrMagnitude >= 1f)
                {
                    float along = Vector3.Dot(Horizontal(landing - playerPosition), direction);
                    if (along > 0f && along <= length + 0.001f) return true;
                }
                if (offset >= length) return false;
                offset = Mathf.Min(offset + 0.5f, length);
            }
        }

        internal bool Tick(Combatant target)
        {
            if (!isActiveAndEnabled || owner.IsGameplayBlocked) return false;
            float previous = elapsed;
            elapsed += Time.deltaTime;
            switch (move)
            {
                case Move.Backstep: return TickBackstep(previous);
                case Move.CornerEscape: return TickEscape();
                case Move.GuardDash: return TickGuardDash(previous, target.transform.position);
                default: return false;
            }
        }

        private bool TickBackstep(float previous)
        {
            if (previous < BackstepMotionStart)
            {
                float turn = Mathf.SmoothStep(0f, 1f, elapsed / BackstepMotionStart);
                transform.rotation = Quaternion.Slerp(backstepStartRotation, Quaternion.LookRotation(-step), turn);
            }
            float movement = BackstepProgress(elapsed) - BackstepProgress(previous);
            Vector3 delta = step * movement;
            if (movement > 0f && motor.ApplyAttackMotion(delta, out _, limitToNavMesh: true) + 0.001f < delta.magnitude)
                return false;
            if (elapsed < BackstepDuration) return true;
            if (secondStep == Vector3.zero || !motor.HasEvasionPath(Vector3.zero, secondStep)) return false;
            step = secondStep;
            secondStep = Vector3.zero;
            return BeginBackstep();
        }

        private bool BeginBackstep()
        {
            backstepStartRotation = transform.rotation;
            elapsed = 0f;
            return Play(BackstepPose);
        }

        private static float BackstepProgress(float time) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BackstepMotionStart, BackstepMotionEnd, time));

        private bool TickEscape()
        {
            if (elapsed < EscapeTakeoff) return true;
            if (!hasLanded)
            {
                float progress = Mathf.InverseLerp(EscapeTakeoff, EscapeTouchdown, elapsed);
                motor.SampleAttackLeap(Mathf.SmoothStep(0f, 1f, progress), escapeHeight * Mathf.Sin(Mathf.PI * progress));
                if (progress >= 1f)
                {
                    hasLanded = motor.LandEvasionLeap();
                    if (!hasLanded) return false;
                }
            }
            return elapsed < EscapeDuration;
        }

        private bool TickGuardDash(float previous, Vector3 playerPosition)
        {
            if (isLoweringGuard) return elapsed < GuardLowerTime;
            Vector3 towards = Horizontal(playerPosition - transform.position);
            float distance = towards.magnitude;
            motor.Face(playerPosition);
            float remaining = distance - dashStopDistance;
            if (remaining <= 0.001f || elapsed >= GuardRaiseTime + dashMaxDuration)
                return LowerGuard();
            if (elapsed < GuardRaiseTime) return true;

            float start = Mathf.Max(0f, previous - GuardRaiseTime);
            float finish = elapsed - GuardRaiseTime;
            float ramp = (start + finish) * 0.5f / dashAccelerationTime;
            float speed = Mathf.SmoothStep(dashStartSpeed, Mathf.Max(dashTopSpeed, dashStartSpeed), ramp);
            float requested = Mathf.Min(remaining, speed * (finish - start));
            float moved = motor.ApplyAttackMotion(towards.normalized * requested, out _, limitToNavMesh: true);
            if (moved + 0.001f < requested || requested >= remaining) return LowerGuard();
            return true;
        }

        private bool LowerGuard()
        {
            isLoweringGuard = true;
            elapsed = 0f;
            return Play(GuardDashPose, GuardLowerPose);
        }

        private bool Play(int state, float time = 0f)
        {
            if (animator == null || !animator.isActiveAndEnabled || !animator.HasState(0, state)) return false;
            animator.Play(state, 0, time);
            return true;
        }

        internal void End()
        {
            if (move == Move.CornerEscape) motor.CancelAttackLeap();
            if (move != Move.None) Play(IdlePose);
            move = Move.None;
            elapsed = 0f;
            hasLanded = isLoweringGuard = false;
            secondStep = Vector3.zero;
        }

        private void OnDisable() => End();

        private void LateUpdate()
        {
            // The fast-moving hitboxes must be in the physics query pose before player actions fire.
            if (move == Move.GuardDash) Physics.SyncTransforms();
        }

        private static Vector3 Horizontal(Vector3 direction)
        {
            direction.y = 0f;
            return direction;
        }
    }
}
