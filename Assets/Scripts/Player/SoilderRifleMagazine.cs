using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(125)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerAim), typeof(SoilderAnimation))]
    public sealed class SoilderRifleMagazine : MonoBehaviour
    {
        [SerializeField] private Transform magazine;
        [SerializeField] private Transform magazineGrip;
        [SerializeField] private Vector3 extractedOffset = new Vector3(-0.055f, -0.13f, -0.055f);
        [SerializeField] private Vector3 extractedEulerAngles = new Vector3(0f, 0f, -14f);

        private PlayerAim aim;
        private SoilderAnimation animationController;
        private PlayerCombat combat;
        private Vector3 seatedPosition;
        private Quaternion seatedRotation;
        private bool magazineMoved;

        public Transform Magazine => magazine;
        public Transform MagazineGrip => magazineGrip;

        private void Awake()
        {
            aim = GetComponent<PlayerAim>();
            animationController = GetComponent<SoilderAnimation>();
            combat = GetComponent<PlayerCombat>();
            if (magazine == null || magazineGrip == null || !magazineGrip.IsChildOf(magazine))
            {
                Debug.LogError("SoilderRifleMagazine requires a magazine and its child grip.", this);
                enabled = false;
                return;
            }
            seatedPosition = magazine.localPosition;
            seatedRotation = magazine.localRotation;
        }

        private void LateUpdate()
        {
            // Combat can cancel after the aim pose has already placed the weapon this frame.
            if (!aim.isActiveAndEnabled || !animationController.isActiveAndEnabled || !combat.isActiveAndEnabled ||
                !(combat.GetAction(PlayerActionSlot.Reload) is SoilderReloadAction reload) || !reload.IsReloading)
            {
                SeatMagazine();
                return;
            }
            if (Time.timeScale <= 0f || Time.deltaTime <= 0f) return;

            float progress = animationController.ReloadVisualProgress;
            float extraction = Ease(0.18f, SoilderReloadAction.MagazineRemovedProgress, progress);
            float insertion = Ease(0.57f, SoilderReloadAction.MagazineInsertedProgress, progress);
            float travel = extraction * (1f - insertion);
            // Clear the well along its axis before canting the magazine, and straighten before insertion.
            float cant = Ease(0.46f, 0.94f, travel);
            Vector3 offset = new Vector3(extractedOffset.x * cant, extractedOffset.y * travel, extractedOffset.z * cant);
            if (travel > 0f)
            {
                magazineMoved = true;
                magazine.SetLocalPositionAndRotation(seatedPosition + offset,
                    seatedRotation * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(extractedEulerAngles), cant));
            }
            else SeatMagazine();
            if (progress > 0f)
                aim.ApplyReloadGrip(magazineGrip, 1f - Ease(0.82f, 0.98f, progress), Ease(0.03f, 0.18f, progress));
        }

        private void OnDisable() => SeatMagazine();

        private void SeatMagazine()
        {
            if (!magazineMoved) return;
            magazineMoved = false;
            magazine.SetLocalPositionAndRotation(seatedPosition, seatedRotation);
        }

        private static float Ease(float start, float end, float progress) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, progress));
    }
}
