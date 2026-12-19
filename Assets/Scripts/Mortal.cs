using System;
using UnityEngine;

namespace ProjectU
{
    [DisallowMultipleComponent]
    public class Mortal : MonoBehaviour
    {
        [SerializeField, Min(1), Tooltip("Starting HP. Damage cannot reduce HP below zero.")]
        private int hp = 100;
        [SerializeField]
        private bool isInvincible;
        private bool healthInitialized;

        public int HP => hp;
        public bool isDead { get; private set; }
        public virtual bool IsInvincible
        {
            get => isInvincible;
            set => isInvincible = value;
        }

        // Arguments are actual damage taken, including extra HP, and the attacker (null for environmental damage).
        public event Action<int, GameObject> OnDamaged;
        public event Action<GameObject> OnDead;

        // Spawn initialization only: repeated activation must not heal or revive a unit.
        public bool TryInitializeHealth(int maxHealth)
        {
            if (healthInitialized || isDead)
                return false;

            hp = Mathf.Max(1, maxHealth);
            healthInitialized = true;
            return true;
        }

        // Explicit full recovery between stages. A dead unit must never be revived here.
        public bool TryRestoreHealth(int maxHealth)
        {
            if (isDead || maxHealth <= 0)
                return false;
            hp = maxHealth;
            healthInitialized = true;
            return true;
        }

        internal void Heal(int amount, int maxHealth)
        {
            if (isDead || amount <= 0 || hp >= maxHealth) return;
            hp += Mathf.Min(amount, maxHealth - hp);
            healthInitialized = true;
        }

        public virtual int TakeDamage(int damage, GameObject attacker)
        {
            if (isDead || IsInvincible || damage <= 0 || hp <= 0)
                return 0;

            int absorbed = Mathf.Clamp(AbsorbDamage(damage), 0, damage);
            int healthLost = Mathf.Min(hp, damage - absorbed);
            int appliedDamage = absorbed + healthLost;
            healthInitialized = true;
            hp -= healthLost;

            try
            {
                OnDamaged?.Invoke(appliedDamage, attacker);
            }
            finally
            {
                // A failing damage listener must not leave a unit alive at zero HP.
                if (hp == 0)
                    Dead(attacker);
            }
            return appliedDamage;
        }

        protected virtual int AbsorbDamage(int damage) => 0;

        public virtual void Dead(GameObject attacker = null)
        {
            if (isDead)
                return;

            healthInitialized = true;
            hp = 0;
            isDead = true;
            if (TryGetComponent(out EffectActivator effects)) effects.StopAll();
            OnDead?.Invoke(attacker);
        }

        protected virtual void OnValidate()
        {
            if (!Application.isPlaying)
                hp = Mathf.Max(1, hp);
        }
    }
}
