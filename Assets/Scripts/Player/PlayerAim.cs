using UnityEngine;

namespace ProjectU
{
    // Runs after camera and Animator, before Launcher requests attacks and Attack executes.
    [DefaultExecutionOrder(75)]
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class PlayerAim : MonoBehaviour
    {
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
        [Header("Aim Down Sights")]
        [SerializeField, Tooltip("Weapon aim axis position relative to the camera at full ADS.")]
        private Vector3 aimWeaponPosition = new Vector3(0f, -0.16f, 0.35f);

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
                if (bodyDirection.sqrMagnitude > 0.0001f)
                {
                    Quaternion turn = Quaternion.FromToRotation(transform.forward, bodyDirection.normalized);
                    turn = Quaternion.RotateTowards(Quaternion.identity, turn, maximumBodyAngle);
                    spine.rotation = Quaternion.Slerp(Quaternion.identity, turn, spineWeight) * spine.rotation;
                    chest.rotation = Quaternion.Slerp(Quaternion.identity, turn, 1f - spineWeight) * chest.rotation;
                }
            }

            // The muzzle lies on local +Z. Offset the grip from this axis to fit the model.
            weapon.rotation = rightHand.rotation * Quaternion.Inverse(rightHandRotationOffset);
            weapon.position = rightHand.position - weapon.TransformVector(rightGripPosition);
            Vector3 direction = AimPoint - weapon.position;
            if (aim)
            {
                if (direction.sqrMagnitude > 0.0001f)
                {
                    weapon.rotation = Quaternion.LookRotation(direction, transform.up);
                    weapon.position = rightHand.position - weapon.TransformVector(rightGripPosition);
                    direction = AimPoint - weapon.position;
                }
                float minimumDistance = Vector3.Distance(weapon.position, muzzle.position) + 0.08f;
                if (direction.magnitude < minimumDistance)
                {
                    direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
                    weapon.position = AimPoint - direction * minimumDistance;
                }
                weapon.rotation = Quaternion.LookRotation(AimPoint - weapon.position, transform.up);
            }
            if (aim && playerCamera != null && playerCamera.AimBlend > 0f)
            {
                // The camera is placed first. Align the rifle to its sight line without
                // feeding an animated weapon transform back into camera positioning.
                Transform view = playerCamera.transform;
                Vector3 aimPosition = playerCamera.AimCameraPosition + view.rotation * aimWeaponPosition;
                weapon.position = Vector3.Lerp(weapon.position, aimPosition, playerCamera.AimBlend);
                weapon.rotation = Quaternion.Slerp(weapon.rotation, view.rotation, playerCamera.AimBlend);
            }
            else if (aim)
            {
                FitSupportGripToReach();
            }
            if (aim)
            {
                SolveArm(rightUpperArm, rightForearm, rightHand, RightGripPosition,
                    weapon.rotation * rightHandRotationOffset, transform.right);
                ApplyLeftHandGrip(leftGrip, 1f, 1f);
            }
            else
                rightHand.rotation = weapon.rotation * rightHandRotationOffset;
        }

        private void OnValidate()
        {
            if (!AttackDataBase.IsFinite(aimWeaponPosition)) aimWeaponPosition = new Vector3(0f, -0.16f, 0.35f);
            if (!AttackDataBase.IsFinite(rightGripPosition)) rightGripPosition = Vector3.zero;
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
                Vector3.Distance(leftForearm.position, leftHand.position) - 0.018f;
            if (weight <= 0f || shoulderToTarget.sqrMagnitude <= reach * reach) return;

            // Pivot the rifle in the right hand so the left wrist can follow the magazine.
            Vector3 toTarget = target - rightHand.position;
            Vector3 toShoulder = leftUpperArm.position - rightHand.position;
            float radiusProduct = toTarget.magnitude * toShoulder.magnitude;
            if (radiusProduct < 0.0001f) return;
            float cosine = (toTarget.sqrMagnitude + toShoulder.sqrMagnitude - reach * reach) / (2f * radiusProduct);
            float maximumAngle = Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f));
            Vector3 reachableDirection = Vector3.RotateTowards(toShoulder.normalized, toTarget.normalized, maximumAngle, 0f);
            Quaternion tilt = Quaternion.FromToRotation(toTarget, reachableDirection);
            weapon.rotation = Quaternion.Slerp(Quaternion.identity, tilt, weight) * weapon.rotation;
            weapon.position = rightHand.position - weapon.TransformVector(rightGripPosition);
            rightHand.rotation = weapon.rotation * rightHandRotationOffset;
        }

        private void FitSupportGripToReach()
        {
            Vector3 shoulderToGrip = leftGrip.position - leftUpperArm.position;
            float reach = Vector3.Distance(leftUpperArm.position, leftForearm.position) +
                Vector3.Distance(leftForearm.position, leftHand.position) - 0.006f;
            if (shoulderToGrip.sqrMagnitude <= reach * reach) return;

            // Sliding back along the barrel keeps the shot direction while bringing the support grip closer.
            float depth = Vector3.Dot(shoulderToGrip, weapon.forward);
            float lateralDistanceSquared = shoulderToGrip.sqrMagnitude - depth * depth;
            float reachableDepth = Mathf.Sqrt(Mathf.Max(0f, reach * reach - lateralDistanceSquared));
            weapon.position -= weapon.forward * Mathf.Clamp(depth - reachableDepth, 0f, 0.11f);
        }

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
            if (offset.sqrMagnitude < 0.000001f || upperLength < 0.0001f || lowerLength < 0.0001f)
                return;
            Vector3 direction = offset.normalized;
            float distance = Mathf.Clamp(offset.magnitude,
                Mathf.Abs(upperLength - lowerLength) + 0.0001f, upperLength + lowerLength - 0.0001f);
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f)
                bend = Vector3.ProjectOnPlane(fallbackBend, direction);
            if (bend.sqrMagnitude < 0.000001f)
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
