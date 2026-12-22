using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectU
{
    [DefaultExecutionOrder(120)]
    public sealed class EnemyAnimation : MonoBehaviour
    {
        private const float AttackReleaseProgress = 0.5f;

        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int ChaseState = Animator.StringToHash("Base Layer.Chase");
        private static readonly int CombatState = Animator.StringToHash("Base Layer.Combat");
        private static readonly int LandState = Animator.StringToHash("Base Layer.Land");
        private static readonly int StunState = Animator.StringToHash("Base Layer.Stun");
        private static readonly int DeadState = Animator.StringToHash("Base Layer.Dead");
        private static readonly int AttackSpeed = Animator.StringToHash("AttackSpeed");
        private static readonly int MoveSpeedMultiplier = Animator.StringToHash("MoveSpeedMultiplier");

        [SerializeField] private GameObject visual;
        [SerializeField] private AnimationClip attackClip;
        [SerializeField] private Animator animator;
        [SerializeField, Min(0f)] private float locomotionBlendDuration;
        [SerializeField, Min(0.01f)] private float deathFadeDuration = 0.75f;

        private EnemyCombat combat;
        private EnemyAI brain;
        private Combatant owner;
        private bool playing;
        private bool playingDeath;
        private Action deathCompleted;
        private readonly List<(Material Material, Color InitialColor)> fadeMaterials = new List<(Material, Color)>();

        private void Awake()
        {
            combat = GetComponent<EnemyCombat>();
            brain = GetComponent<EnemyAI>();
            owner = GetComponent<Combatant>();
        }

        private void OnEnable()
        {
            if (brain == null || brain.PreventDeadActivation()) return;
            brain.OnStateChanged += PlayState;
            if (animator != null) SetAttackSubscriptions(true);
            PlayState(brain.State);
        }

        private void PlayState(EnemyState state)
        {
            if (animator == null) { ResetPose(); return; }
            switch (state)
            {
                case EnemyState.Idle:
                    PlayBlendedState(IdleState);
                    break;
                case EnemyState.Chase:
                    PlayBlendedState(ChaseState);
                    break;
                case EnemyState.Land:
                    animator.Play(animator.HasState(0, LandState) ? LandState : IdleState, 0, 0f);
                    break;
                case EnemyState.Stun:
                    animator.Play(animator.HasState(0, StunState) ? StunState : IdleState, 0, 0f);
                    break;
            }
        }

        private void PlayBlendedState(int state)
        {
            if (locomotionBlendDuration > 0f)
                animator.CrossFadeInFixedTime(state, locomotionBlendDuration, 0, 0f);
            else animator.Play(state, 0, 0f);
        }

        private void SetAttackSubscriptions(bool subscribe)
        {
            foreach (EnemyActionBase action in combat.Actions)
            {
                if (action == null || !action.IsAttackAction) continue;
                if (subscribe)
                {
                    action.OnStarted += PlayAttack;
                    action.OnFailed += EndAttack;
                    action.OnCancelled += CancelAttack;
                }
                else
                {
                    action.OnStarted -= PlayAttack;
                    action.OnFailed -= EndAttack;
                    action.OnCancelled -= CancelAttack;
                }
            }
        }

        private void PlayAttack()
        {
            foreach (EnemyActionBase action in combat.Actions)
            {
                if (action == null || !action.IsAttackAction || action.Phase != ActionPhase.Windup) continue;
                animator.SetFloat(AttackSpeed, action.TimingSpeedMultiplier);
                PlayBlendedState(CombatState);
                return;
            }
        }

        private void EndAttack()
        {
            if (brain.State == EnemyState.Combat) animator.Play(CombatState, 0, 1f);
            else PlayState(brain.State);
        }

        private void CancelAttack(ActionCancelReason reason)
        {
            if (reason != ActionCancelReason.Stunned) EndAttack();
        }

        private void Update()
        {
            if (animator == null || playingDeath) return;
            if (owner != null)
                animator.SetFloat(MoveSpeedMultiplier, owner.CrowdControl.MoveSpeedMultiplier);
            foreach (EnemyActionBase action in combat.Actions)
                if (action != null && action.IsAttackAction && action.IsActive)
                {
                    animator.SetFloat(AttackSpeed, action.TimingSpeedMultiplier);
                    break;
                }
        }

        private void LateUpdate()
        {
            if (playingDeath || animator != null || visual == null || attackClip == null) return;
            for (int index = 0; index < combat.Actions.Count; index++)
            {
                EnemyActionBase action = combat.Actions[index];
                if (!action.IsActive) continue;
                float progress = action.Phase == ActionPhase.Windup
                    ? action.WindupProgress * AttackReleaseProgress
                    : AttackReleaseProgress + action.RecoveryProgress * (1f - AttackReleaseProgress);
                attackClip.SampleAnimation(visual, progress * attackClip.length);
                playing = true;
                return;
            }
            ResetPose();
        }

        internal void PlayDeath(Action onCompleted)
        {
            if (playingDeath) return;
            playingDeath = true;
            deathCompleted = onCompleted;
            ResetPose();
            StartCoroutine(DeathSequence());
        }

        private IEnumerator DeathSequence()
        {
            if (animator != null && animator.isActiveAndEnabled && animator.HasState(0, DeadState))
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Play(DeadState, 0, 0f);
                yield return null;
                // A death requested in LateUpdate may still be waiting for the next Animator evaluation.
                while (animator != null && animator.isActiveAndEnabled && animator.GetCurrentAnimatorStateInfo(0).fullPathHash != DeadState)
                    yield return null;
                while (animator != null && animator.isActiveAndEnabled && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == DeadState &&
                    animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
                    yield return null;
            }

            PrepareFadeMaterials();
            float elapsed = 0f;
            while (elapsed < deathFadeDuration)
            {
                yield return null;
                if (Time.timeScale <= 0f) continue;
                elapsed += Time.deltaTime;
                float opacity = 1f - Mathf.Clamp01(elapsed / deathFadeDuration);
                foreach (var fadeMaterial in fadeMaterials)
                {
                    Color color = fadeMaterial.InitialColor;
                    color.a *= opacity;
                    fadeMaterial.Material.SetColor("_BaseColor", color);
                }
            }
            CompleteDeathPresentation();
        }

        private void PrepareFadeMaterials()
        {
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    Material source = materials[index];
                    if (source == null || !source.HasProperty("_BaseColor") || !source.HasProperty("_Surface")) continue;
                    Material material = new Material(source);
                    material.SetFloat("_Surface", 1f);
                    material.SetFloat("_Blend", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                    material.SetFloat("_BlendModePreserveSpecular", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    material.DisableKeyword("_ALPHAMODULATE_ON");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.renderQueue = (int)RenderQueue.Transparent;
                    material.SetShaderPassEnabled("ShadowCaster", false);
                    fadeMaterials.Add((material, material.GetColor("_BaseColor")));
                    materials[index] = material;
                }
                renderer.sharedMaterials = materials;
            }
        }

        private void OnDisable()
        {
            if (brain != null)
            {
                brain.OnStateChanged -= PlayState;
                if (animator != null) SetAttackSubscriptions(false);
            }
            ResetPose();
            if (deathCompleted == null) return;
            StopAllCoroutines();
            if (gameObject.activeInHierarchy)
                CompleteDeathPresentation();
            else
                deathCompleted = null;
        }

        private void CompleteDeathPresentation()
        {
            Action onCompleted = deathCompleted;
            deathCompleted = null;
            onCompleted?.Invoke();
        }

        private void OnDestroy()
        {
            foreach (var fadeMaterial in fadeMaterials) Destroy(fadeMaterial.Material);
        }

        private void ResetPose()
        {
            if (playing && visual != null && attackClip != null) attackClip.SampleAnimation(visual, 0f);
            playing = false;
        }
    }
}
