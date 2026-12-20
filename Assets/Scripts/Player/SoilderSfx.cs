using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(125), DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerMotor), typeof(Combatant))]
    public sealed class SoilderSfx : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private AudioClip footstep;
        [SerializeField, Min(0.1f)] private float stepDistance = 1.7f;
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
        private float stepTravel;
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
            motor.OnDashExecuted += HandleDash;
            owner.OnHitConfirmed += HandleHitConfirmed;
            owner.OnKillConfirmed += HandleKillConfirmed;
            owner.Mortal.OnDamaged += HandleDamaged;
            owner.Mortal.OnDead += HandleDeath;
            ResetMovementTracking();
        }

        private void HandleJump() => SfxPlayer.Play2D(jump);
        private void HandleDash() => stepTravel = 0f;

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
            if (Time.deltaTime > 0f) UpdateMovementSounds();
        }

        private void UpdateMovementSounds()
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

            if (!motor.IsGrounded || motor.IsDashActionLocked || owner.IsStunned ||
                motor.HorizontalVelocity.sqrMagnitude < 0.01f)
            {
                stepTravel = 0f;
                return;
            }
            stepTravel += motor.HorizontalVelocity.magnitude * Time.deltaTime;
            float distance = Mathf.Max(0.1f, stepDistance);
            if (stepTravel < distance) return;
            stepTravel %= distance;
            SfxPlayer.Play2D(footstep);
        }

        private void ResetMovementTracking()
        {
            stepTravel = 0f;
            previousHeight = transform.position.y;
            airborne = false;
        }

        private void OnDisable()
        {
            motor.OnJumpExecuted -= HandleJump;
            motor.OnDashExecuted -= HandleDash;
            owner.OnHitConfirmed -= HandleHitConfirmed;
            owner.OnKillConfirmed -= HandleKillConfirmed;
            owner.Mortal.OnDamaged -= HandleDamaged;
            owner.Mortal.OnDead -= HandleDeath;
            hitPending = criticalPending = killPending = false;
        }
    }
}
