using UnityEngine;

namespace ProjectU
{
    // Runs after camera and Animator, before Launcher requests attacks and Attack executes.
    [DefaultExecutionOrder(75)]
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class PlayerAim : MonoBehaviour
    {
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float MovementSeatStart = 0.08f;
        private const float MovementSeatFull = 0.85f;
        private const float MovingUpperBodyTurnWeight = 0.86f;
        private const float StrafeUpBlendWeight = 0.45f;
        private const float AimClearance = 0.08f;
        private const float StockSeatingDepth = 0.07f;
        private const float StrafeStockShiftMultiplier = 0.3f;
        private const float ReloadReachMargin = 0.018f;
        private const float MinReachRadiusProduct = 0.0001f;
        private const float HipReachMargin = 0.006f;
        private const float MaxHipBackwardSlide = 0.11f;
        private const float MinStockSlideAlignment = 0.4f;
        private const float HipReachTolerance = 0.018f;
        private const float MaxHipForwardSlide = 0.12f;
        private const float StockAlignmentStart = 0.3f;
        private const float StockAlignmentFull = 0.7f;
        private const float MinArmVectorSqrMagnitude = 0.000001f;
        private const float ArmLengthEpsilon = 0.0001f;
        private static readonly Vector3 DefaultAimWeaponPosition = new Vector3(0f, -0.16f, 0.35f);

        private static readonly int MoveX = Animator.StringToHash("MoveX");
        private static readonly int MoveZ = Animator.StringToHash("MoveZ");
        private static readonly int Grounded = Animator.StringToHash("Grounded");

        [SerializeField] private Animator animator;
        [SerializeField] private Transform weapon;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform leftGrip;
        [SerializeField, Tooltip("Right wrist position in weapon-local space relative to its aim axis.")]
        private Vector3 rightGripPosition;
        [SerializeField] private Quaternion rightHandRotationOffset = Quaternion.identity;
        [SerializeField] private Quaternion leftHandRotationOffset = Quaternion.identity;
        [SerializeField, Range(0f, 1f)] private float spineWeight = 0.35f;
        [SerializeField, Range(0f, 90f)] private float maximumBodyAngle = 80f;
        [Header("Hip Aim Pose")]
        [SerializeField] private Transform stockPad;
        [SerializeField, Tooltip("Minimum depth of the stock pad relative to the right shoulder joint, in meters.")]
        private float minimumStockDepth = -0.11f;
        [SerializeField, Tooltip("Inward and upward stock seating offset in the torso's frame, in meters.")]
        private Vector2 stockSeatingShift = new Vector2(-0.03f, 0.11f);
        [SerializeField, Min(0f)] private float strafeShift;
        [SerializeField, Range(0f, 20f)] private float strafeRoll;
        [SerializeField, Tooltip("Stock pad position relative to the right shoulder in the torso's frame while moving.")]
        private Vector3 strafeStockOffset = new Vector3(-0.087f, -0.053f, -0.08f);
        [SerializeField, Tooltip("Additional stock pad offset in torso space at full backward speed.")]
        private Vector3 backpedalStockOffset;
        [SerializeField, Tooltip("Additional stock pad offset in torso space at full forward speed.")]
        private Vector3 forwardStockOffset;
        [Header("Aim Down Sights")]
        [SerializeField, Tooltip("Weapon aim axis position relative to the camera at full ADS.")]
        private Vector3 aimWeaponPosition = DefaultAimWeaponPosition;

        private PlayerAnimationBase animationController;
        private PlayerCombat launcher;
        private PlayerCamera playerCamera;
        private Transform spine;
        private Transform chest;
        private Transform rightHand;
        private Transform rightUpperArm;
        private Transform rightForearm;
        private Transform leftUpperArm;
        private Transform leftForearm;
        private Transform leftHand;

        public Vector3 AimPoint { get; private set; }
        public Transform Muzzle => muzzle;
        public Transform LeftGrip => leftGrip;
        public Vector3 RightGripPosition => weapon.TransformPoint(rightGripPosition);

        private void Awake()
        {
            animationController = GetComponent<PlayerAnimationBase>();
            launcher = GetComponent<PlayerCombat>();
            playerCamera = launcher.AimCamera != null ? launcher.AimCamera.GetComponent<PlayerCamera>() : null;
            if (animationController == null || animator == null || !animator.isHuman ||
                weapon == null || leftGrip == null || muzzle == null)
            {
                FailConfiguration();
                return;
            }
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (spine == null || chest == null || rightHand == null || rightUpperArm == null || rightForearm == null || leftUpperArm == null ||
                leftForearm == null || leftHand == null)
                FailConfiguration();
        }

        private void FailConfiguration()
        {
            Debug.LogError("PlayerAim requires PlayerAnimationBase, Humanoid bones, a weapon, a left grip and a muzzle.", this);
            enabled = false;
        }

        private void LateUpdate()
        {
            if (Time.deltaTime <= 0f)
                return;
            AimPoint = launcher.GetAimPoint();
            bool aim = animationController.CanApplyAimPose;
            if (aim)
            {
                Vector3 bodyDirection = AimPoint - chest.position;
                if (bodyDirection.sqrMagnitude > MinDirectionSqrMagnitude)
                {
                    Quaternion turn = Quaternion.FromToRotation(transform.forward, bodyDirection.normalized);
                    turn = Quaternion.RotateTowards(Quaternion.identity, turn, maximumBodyAngle);
                    TurnUpperBody(turn);
                }
            }

            // The muzzle lies on local +Z. Offset the grip from this axis to fit the model.
            weapon.rotation = rightHand.rotation * Quaternion.Inverse(rightHandRotationOffset);
            weapon.position = rightHand.position - weapon.TransformVector(rightGripPosition);
            if (!aim)
            {
                rightHand.rotation = weapon.rotation * rightHandRotationOffset;
                return;
            }

            bool grounded = animator.GetBool(Grounded);
            float strafe = grounded && (strafeShift > 0f || strafeRoll > 0f)
                ? Mathf.Clamp(animator.GetFloat(MoveX), -1f, 1f) : 0f;
            bool seatStock = grounded && stockPad != null;
            float longitudinal = seatStock ? Mathf.Clamp(animator.GetFloat(MoveZ), -1f, 1f) : 0f;
            float movementSpeed = new Vector2(strafe, longitudinal).magnitude;
            float movementSeat = seatStock ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MovementSeatStart, MovementSeatFull, movementSpeed)) : 0f;
            Vector3 torsoRight = (rightUpperArm.position - leftUpperArm.position).normalized;
            Vector3 torsoUp = (chest.position - spine.position).normalized;
            if (movementSeat > 0f)
            {
                // The run clips twist the shoulders away from the muzzle. Square up the upper body without changing the footwork.
                Vector3 torsoHeading = Vector3.ProjectOnPlane(Vector3.Cross(torsoRight, torsoUp), transform.up);
                Vector3 aimHeading = Vector3.ProjectOnPlane(AimPoint - chest.position, transform.up);
                float yaw = Vector3.SignedAngle(torsoHeading, aimHeading, transform.up);
                TurnUpperBody(Quaternion.AngleAxis(Mathf.Clamp(yaw, -maximumBodyAngle, maximumBodyAngle) * movementSeat * MovingUpperBodyTurnWeight, transform.up));
                torsoRight = (rightUpperArm.position - leftUpperArm.position).normalized;
                torsoUp = (chest.position - spine.position).normalized;
            }
            Vector3 wristPosition = rightHand.position + torsoRight * (strafe * strafeShift);
            Vector3 up = Vector3.Slerp(transform.up, torsoUp, Mathf.Abs(strafe) * StrafeUpBlendWeight);
            Quaternion roll = Quaternion.AngleAxis(-strafe * strafeRoll, Vector3.forward);
            if ((AimPoint - weapon.position).sqrMagnitude > MinDirectionSqrMagnitude)
            {
                weapon.rotation = Quaternion.LookRotation(AimPoint - weapon.position, up) * roll;
                weapon.position = wristPosition - weapon.TransformVector(rightGripPosition);
            }
            float minimumDistance = Vector3.Distance(weapon.position, muzzle.position) + AimClearance;
            FitAimRotation(up, roll, minimumDistance);

            Vector3 torsoForward = Vector3.Cross(torsoRight, torsoUp).normalized;
            if (seatStock)
            {
                float stockDepth = Vector3.Dot(stockPad.position - rightUpperArm.position, torsoForward);
                float seating = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, StockSeatingDepth, minimumStockDepth - stockDepth));
                float weight = seating * StockAlignment(torsoForward);
                weapon.position += (torsoRight * stockSeatingShift.x + torsoUp * stockSeatingShift.y) * weight;
                Vector3 stockOffset = strafeStockOffset + forwardStockOffset * Mathf.Max(0f, longitudinal) +
                    backpedalStockOffset * Mathf.Max(0f, -longitudinal);
                Vector3 stockTarget = rightUpperArm.position + torsoRight * (stockOffset.x + strafe * strafeShift * StrafeStockShiftMultiplier) +
                    torsoUp * stockOffset.y + torsoForward * stockOffset.z;
                weapon.position += (stockTarget - stockPad.position) * movementSeat;
                FitAimRotation(up, roll, minimumDistance);
            }

            FitHipWeaponPosition(torsoForward, minimumDistance, seatStock);
            if (playerCamera != null && playerCamera.AimBlend > 0f)
            {
                // The camera is placed first. Align the rifle to its sight line without
                // feeding an animated weapon transform back into camera positioning.
                Transform view = playerCamera.transform;
                Vector3 aimPosition = playerCamera.AimCameraPosition + view.rotation * aimWeaponPosition;
                weapon.position = Vector3.Lerp(weapon.position, aimPosition, playerCamera.AimBlend);
                weapon.rotation = Quaternion.Slerp(weapon.rotation, view.rotation, playerCamera.AimBlend);
            }
            SolveArm(rightUpperArm, rightForearm, rightHand, RightGripPosition,
                weapon.rotation * rightHandRotationOffset, transform.right);
            ApplyLeftHandGrip(leftGrip, 1f, 1f);
        }

        private void TurnUpperBody(Quaternion turn)
        {
            spine.rotation = Quaternion.Slerp(Quaternion.identity, turn, spineWeight) * spine.rotation;
            chest.rotation = Quaternion.Slerp(Quaternion.identity, turn, 1f - spineWeight) * chest.rotation;
        }

        private void FitAimRotation(Vector3 up, Quaternion roll, float minimumDistance)
        {
            Vector3 direction = AimPoint - weapon.position;
            if (direction.magnitude < minimumDistance)
            {
                direction = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : transform.forward;
                weapon.position = AimPoint - direction * minimumDistance;
            }
            weapon.rotation = Quaternion.LookRotation(AimPoint - weapon.position, up) * roll;
        }

        private void OnValidate()
        {
            if (!AttackDataBase.IsFinite(aimWeaponPosition)) aimWeaponPosition = DefaultAimWeaponPosition;
            if (!AttackDataBase.IsFinite(rightGripPosition)) rightGripPosition = Vector3.zero;
            if (!AttackDataBase.IsFinite(backpedalStockOffset)) backpedalStockOffset = Vector3.zero;
            if (!AttackDataBase.IsFinite(forwardStockOffset)) forwardStockOffset = Vector3.zero;
        }

        internal void ApplyReloadGrip(Transform grip, float gripWeight, float poseWeight)
        {
            Vector3 target = Vector3.Lerp(leftGrip.position, grip.position, gripWeight);
            TiltWeaponIntoReach(target, gripWeight * poseWeight);
            ApplyLeftHandGrip(grip, gripWeight, poseWeight);
        }

        private void TiltWeaponIntoReach(Vector3 target, float weight)
        {
            Vector3 shoulderToTarget = target - leftUpperArm.position;
            float reach = Vector3.Distance(leftUpperArm.position, leftForearm.position) +
                Vector3.Distance(leftForearm.position, leftHand.position) - ReloadReachMargin;
            if (weight <= 0f || shoulderToTarget.sqrMagnitude <= reach * reach) return;

            // Pivot the rifle in the right hand so the left wrist can follow the magazine.
            Vector3 toTarget = target - rightHand.position;
            Vector3 toShoulder = leftUpperArm.position - rightHand.position;
            float radiusProduct = toTarget.magnitude * toShoulder.magnitude;
            if (radiusProduct < MinReachRadiusProduct) return;
            float cosine = (toTarget.sqrMagnitude + toShoulder.sqrMagnitude - reach * reach) / (2f * radiusProduct);
            float maximumAngle = Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f));
            Vector3 reachableDirection = Vector3.RotateTowards(toShoulder.normalized, toTarget.normalized, maximumAngle, 0f);
            Quaternion tilt = Quaternion.FromToRotation(toTarget, reachableDirection);
            weapon.rotation = Quaternion.Slerp(Quaternion.identity, tilt, weight) * weapon.rotation;
            weapon.position = rightHand.position - weapon.TransformVector(rightGripPosition);
            rightHand.rotation = weapon.rotation * rightHandRotationOffset;
        }

        private void FitHipWeaponPosition(Vector3 torsoForward, float minimumAimDistance, bool seatStock)
        {
            Vector3 shoulderToGrip = leftGrip.position - leftUpperArm.position;
            float reach = Vector3.Distance(leftUpperArm.position, leftForearm.position) +
                Vector3.Distance(leftForearm.position, leftHand.position) - HipReachMargin;
            float depth = Vector3.Dot(shoulderToGrip, weapon.forward);
            float lateralDistanceSquared = shoulderToGrip.sqrMagnitude - depth * depth;
            float reachableDepth = Mathf.Sqrt(Mathf.Max(0f, reach * reach - lateralDistanceSquared));
            float slide = Mathf.Clamp(reachableDepth - depth, -MaxHipBackwardSlide, 0f);

            if (seatStock)
            {
                // Fit the stock to the back edge of the shoulder even when the support grip pulls backward.
                float alignment = Vector3.Dot(torsoForward, weapon.forward);
                float stockDepth = Vector3.Dot(stockPad.position - rightUpperArm.position, torsoForward);
                float stockSlide = (minimumStockDepth - stockDepth) / Mathf.Max(MinStockSlideAlignment, alignment);
                float requestedSlide = Mathf.Lerp(slide, Mathf.Max(slide, stockSlide), StockAlignment(torsoForward));
                float room = Mathf.Max(0f, Vector3.Distance(weapon.position, AimPoint) - minimumAimDistance);
                // Keep the support wrist within its reach when the shoulder and grip compete for space.
                float reachWithTolerance = reach + HipReachTolerance;
                float gripLimit = Mathf.Sqrt(Mathf.Max(0f, reachWithTolerance * reachWithTolerance - lateralDistanceSquared)) - depth;
                float forwardLimit = Mathf.Min(MaxHipForwardSlide, Mathf.Max(slide, gripLimit));
                slide = Mathf.Min(requestedSlide, Mathf.Min(room, forwardLimit));
            }
            // Sliding along the barrel keeps the muzzle ray aligned with the aim point.
            weapon.position += weapon.forward * slide;
        }

        private float StockAlignment(Vector3 torsoForward)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StockAlignmentStart, StockAlignmentFull, Vector3.Dot(torsoForward, weapon.forward)));

        private void ApplyLeftHandGrip(Transform grip, float gripWeight, float poseWeight)
        {
            Vector3 position = Vector3.Lerp(leftGrip.position, grip.position, gripWeight);
            Quaternion rotation = Quaternion.Slerp(leftGrip.rotation, grip.rotation, gripWeight) * leftHandRotationOffset;
            SolveArm(leftUpperArm, leftForearm, leftHand, Vector3.Lerp(leftHand.position, position, poseWeight),
                Quaternion.Slerp(leftHand.rotation, rotation, poseWeight), -transform.right);
        }

        private void SolveArm(Transform upperArm, Transform forearm, Transform hand,
            Vector3 target, Quaternion handRotation, Vector3 fallbackBend)
        {
            Vector3 shoulder = upperArm.position;
            Vector3 elbow = forearm.position;
            float upperLength = Vector3.Distance(shoulder, elbow);
            float lowerLength = Vector3.Distance(elbow, hand.position);
            Vector3 offset = target - shoulder;
            if (offset.sqrMagnitude < MinArmVectorSqrMagnitude || upperLength < ArmLengthEpsilon || lowerLength < ArmLengthEpsilon)
                return;
            Vector3 direction = offset.normalized;
            float distance = Mathf.Clamp(offset.magnitude,
                Mathf.Abs(upperLength - lowerLength) + ArmLengthEpsilon, upperLength + lowerLength - ArmLengthEpsilon);
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, direction);
            if (bend.sqrMagnitude < MinArmVectorSqrMagnitude)
                bend = Vector3.ProjectOnPlane(fallbackBend, direction);
            if (bend.sqrMagnitude < MinArmVectorSqrMagnitude)
                bend = Vector3.ProjectOnPlane(transform.up, direction);
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 desiredElbow = shoulder + direction * along + bend.normalized * height;
            upperArm.rotation = Quaternion.FromToRotation(elbow - shoulder, desiredElbow - shoulder) * upperArm.rotation;
            Vector3 reachableTarget = shoulder + direction * distance;
            forearm.rotation = Quaternion.FromToRotation(hand.position - forearm.position,
                reachableTarget - forearm.position) * forearm.rotation;
            hand.rotation = handRotation;
        }
    }
}
