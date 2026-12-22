using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(125), DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerMotor), typeof(Combatant))]
    public sealed class SoilderSfx : MonoBehaviour
    {
        private const float MinFootstepSpeedSqr = 0.01f;
        private const float MinFootstepInterval = 0.08f;

        [Header("Movement")]
        [SerializeField] private AudioClip[] footsteps;
        // Preserve the single-clip setting for older scenes and prefabs.
        [SerializeField, HideInInspector] private AudioClip footstep;
        [SerializeField] private AudioClip jump;
        [SerializeField] private AudioClip landing;
        [SerializeField, Min(0f)] private float minimumLandingHeight = 0.2f;
        [Header("Combat Feedback")]
        [SerializeField] private AudioClip hitConfirmed;
        [SerializeField] private AudioClip criticalHitConfirmed;
        [SerializeField] private AudioClip killConfirmed;
        [SerializeField] private AudioClip damaged;
        [SerializeField] private AudioClip death;

        private PlayerMotor motor;
        private Combatant owner;
        private float lastFootstepTime = float.NegativeInfinity;
        private float previousHeight;
        private float airbornePeak;
        private bool airborne;
        private bool hitPending;
        private bool criticalPending;
        private bool killPending;

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            owner = GetComponent<Combatant>();
        }

        private void OnEnable()
        {
            motor.OnJumpExecuted += HandleJump;
            owner.OnHitConfirmed += HandleHitConfirmed;
            owner.OnKillConfirmed += HandleKillConfirmed;
            owner.Mortal.OnDamaged += HandleDamaged;
            owner.Mortal.OnDead += HandleDeath;
            ResetMovementTracking();
        }

        private void HandleJump() => SfxPlayer.Play2D(jump);

        private void HandleHitConfirmed(bool critical)
        {
            hitPending = true;
            criticalPending |= critical;
        }

        private void HandleKillConfirmed() => killPending = true;
        private void HandleDamaged(int damage, GameObject attacker) => SfxPlayer.Play2D(damaged);
        private void HandleDeath(GameObject attacker) => SfxPlayer.Play2D(death);

        private void LateUpdate()
        {
            if (hitPending) SfxPlayer.Play2D(criticalPending && criticalHitConfirmed != null ? criticalHitConfirmed : hitConfirmed);
            if (killPending) SfxPlayer.Play2D(killConfirmed);
            hitPending = criticalPending = killPending = false;

            if (!owner.IsAlive || owner.IsGameplayBlocked || !motor.isActiveAndEnabled)
            {
                ResetMovementTracking();
                return;
            }
            if (Time.deltaTime > 0f) UpdateLandingSound();
        }

        private void UpdateLandingSound()
        {
            float height = transform.position.y;
            if (!motor.IsGrounded)
            {
                airbornePeak = Mathf.Max(airborne ? airbornePeak : previousHeight, height);
                airborne = true;
            }
            else if (airborne)
            {
                if (airbornePeak - height >= minimumLandingHeight) SfxPlayer.Play2D(landing);
                airborne = false;
            }
            previousHeight = height;
        }

        internal void PlayFootstep()
        {
            if (!isActiveAndEnabled || motor == null || owner == null || !owner.IsAlive ||
                owner.IsGameplayBlocked || !motor.isActiveAndEnabled || Time.deltaTime <= 0f ||
                !motor.IsGrounded || motor.IsDashActionLocked || owner.IsStunned ||
                motor.HorizontalVelocity.sqrMagnitude < MinFootstepSpeedSqr) return;
            // A direction change can advance two blended contacts closely together.
            if (Time.time - lastFootstepTime < MinFootstepInterval) return;
            lastFootstepTime = Time.time;
            AudioClip clip = footsteps != null && footsteps.Length > 0
                ? footsteps[Random.Range(0, footsteps.Length)] : footstep;
            SfxPlayer.Play2D(clip);
        }

        private void ResetMovementTracking()
        {
            previousHeight = transform.position.y;
            airborne = false;
        }

        private void OnDisable()
        {
            motor.OnJumpExecuted -= HandleJump;
            owner.OnHitConfirmed -= HandleHitConfirmed;
            owner.OnKillConfirmed -= HandleKillConfirmed;
            owner.Mortal.OnDamaged -= HandleDamaged;
            owner.Mortal.OnDead -= HandleDeath;
            hitPending = criticalPending = killPending = false;
        }
    }
}
