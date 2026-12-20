using UnityEngine;

namespace ProjectU
{
    [DefaultExecutionOrder(125), DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyAI), typeof(Mortal))]
    public sealed class EnemySfx : MonoBehaviour
    {
        [SerializeField] private AudioClip landing;
        [SerializeField] private AudioClip death;

        private EnemyAI brain;
        private Mortal mortal;
        private long landingPlayback;
        private bool landingPlayed;

        private void Awake()
        {
            brain = GetComponent<EnemyAI>();
            mortal = GetComponent<Mortal>();
        }

        private void OnEnable()
        {
            brain.OnStateChanged += HandleStateChanged;
            mortal.OnDead += HandleDeath;
            HandleStateChanged(brain.State);
        }

        private void HandleStateChanged(EnemyState state)
        {
            if (state != EnemyState.Land) landingPlayed = false;
            else if (!landingPlayed)
            {
                landingPlayed = true;
                landingPlayback = SfxPlayer.Play3D(landing, transform.position);
            }
        }

        private void HandleDeath(GameObject attacker)
        {
            SfxPlayer.Play3D(death, transform.position);
        }

        private void OnDisable()
        {
            brain.OnStateChanged -= HandleStateChanged;
            mortal.OnDead -= HandleDeath;
            if (!mortal.isDead) SfxPlayer.Stop(landingPlayback);
            landingPlayback = 0;
        }
    }
}
