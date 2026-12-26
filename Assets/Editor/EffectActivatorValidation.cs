using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class EffectActivatorValidation
    {
        private const string Running = "ProjectU.EffectActivatorValidation";

        static EffectActivatorValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Effect Activator Validation").AddComponent<EffectActivatorValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Effect Activator")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        internal static void Finish(int code)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }

    public sealed class EffectActivatorValidationDriver : MonoBehaviour
    {
        private const string Output = "Logs/EffectActivatorValidation";
        private int checks;
        private Camera preview;
        private RenderTexture target;
        private Texture2D pixels;

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator test = Validate();
            while (true)
            {
                bool more;
                object current;
                try
                {
                    more = test.MoveNext();
                    current = test.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    EffectActivatorValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log($"EFFECT ACTIVATOR VALIDATION PASSED: {checks} checks");
            EffectActivatorValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            EffectCatalog catalog = Resources.Load<EffectCatalog>("EffectCatalog");
            Check(catalog != null, "shared effect catalog is available");
            Check(catalog.TryGetPrefab(EffectType.LandingPlasma, out EffectBase landingPrefab) &&
                landingPrefab is LandingPlasmaEffect && Mathf.Approximately(landingPrefab.CycleDuration, 0.85f) &&
                AssetDatabase.Contains(landingPrefab), "LandingPlasma enum maps to a prefab with a 0.85 second cycle");
            Check(catalog.TryGetPrefab(EffectType.StunStars, out EffectBase stunPrefab) &&
                stunPrefab is StunStarsEffect && Mathf.Approximately(stunPrefab.CycleDuration, 2f) &&
                AssetDatabase.Contains(stunPrefab), "StunStars enum maps to a prefab with a two second cycle");

            Check(catalog.TryGetPrefab(EffectType.PulseRifle, out EffectBase pulsePrefab) &&
                pulsePrefab is SoilderPulseRifleEffect && pulsePrefab.GetComponentInChildren<TrailRenderer>(true) != null,
                "PulseRifle maps to the authored particle and trail prefab");
            foreach (var effect in new[] { landingPrefab, stunPrefab, pulsePrefab })
            {
                ParticleSystem[] layers = effect.GetComponentsInChildren<ParticleSystem>(true);
                Check(layers.Length > 0 && effect.GetComponentInChildren<MeshFilter>(true) == null,
                    effect.name + " uses particle layers saved in the prefab");
                foreach (var layer in layers)
                {
                    var renderer = layer.GetComponent<ParticleSystemRenderer>();
                    Check(!layer.main.playOnAwake && !layer.main.useUnscaledTime && renderer.sharedMaterial != null &&
                        renderer.sharedMaterial.mainTexture != null, layer.name + " uses a textured, game-time particle system");
                }
            }

            var effectOnly = new GameObject("Explicit Effect Probe");
            EffectActivator output = effectOnly.AddComponent<EffectActivator>();
            Check(effectOnly.GetComponent<CrowdControl>() == null && effectOnly.GetComponent<Mortal>() == null,
                "effect output requires no gameplay components");
            output.PlayEffect(EffectType.StunStars);
            ParticleSystem explicitStars = FindEffect(effectOnly, "Stun Stars");
            Check(explicitStars != null && IsVisible(explicitStars), "explicit request starts stun stars without CC");
            output.enabled = false;
            Check(!IsVisible(explicitStars), "disabling output hides requested stars");
            output.enabled = true;
            Check(IsVisible(explicitStars), "re-enabling output restores the active visual request");
            output.PlayEffectAtOnce(EffectType.LandingPlasma);
            ParticleSystem explicitLanding = FindEffect(effectOnly, "Landing Plasma");
            Check(IsVisible(explicitLanding) && IsVisible(explicitStars), "different enum effects play concurrently");
            Material sharedLandingMaterial = explicitLanding.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            yield return new WaitForSeconds(0.95f);
            Check(!IsVisible(explicitLanding) && IsVisible(explicitStars), "one-shot expiry leaves the looping effect active");

            output.PlayEffect(EffectType.LandingPlasma, 1.2f);
            yield return new WaitForSeconds(0.95f);
            Check(IsVisible(explicitLanding) && explicitLanding.time < 0.3f,
                "timed playback repeats an asset cycle until its requested deadline");
            yield return new WaitForSeconds(0.35f);
            Check(!IsVisible(explicitLanding) && IsVisible(explicitStars), "timed playback expires independently");

            output.PlayEffect(EffectType.LandingPlasma, 0f);
            yield return new WaitForSeconds(0.95f);
            Check(IsVisible(explicitLanding) && IsVisible(explicitStars), "zero seconds repeats both effects beyond their asset cycles");
            output.Stop(EffectType.LandingPlasma);
            Check(!IsVisible(explicitLanding) && IsVisible(explicitStars), "Stop disables only the requested enum");

            output.PlayEffect(EffectType.StunStars, 0.3f);
            var starsAtStart = new ParticleSystem.Particle[4];
            Check(explicitStars.GetParticles(starsAtStart) == 3, "one burst emits exactly three stars");
            float orbitStart = explicitStars.time;
            yield return new WaitForSeconds(0.18f);
            var starsInMotion = new ParticleSystem.Particle[4];
            Check(explicitStars.GetParticles(starsInMotion) == 3, "all stars remain visible while orbiting");
            float swept = Vector3.Angle(starsAtStart[0].position, starsInMotion[0].position);
            float expected = (explicitStars.time - orbitStart) * 360f / stunPrefab.CycleDuration;
            Check(expected > 0f && Mathf.Abs(swept - expected) < 1f, "stars orbit once per cycle");
            float beforeRefresh = explicitStars.time;
            output.PlayEffect(EffectType.StunStars, 0.3f);
            Check(Mathf.Abs(explicitStars.time - beforeRefresh) < 0.04f,
                "refreshing an active effect preserves its animation phase");
            yield return new WaitForSeconds(0.18f);
            Check(IsVisible(explicitStars), "refresh renews a finite deadline");
            yield return new WaitForSeconds(0.2f);
            Check(!IsVisible(explicitStars), "renewed deadline eventually stops the effect");

            output.PlayEffectAtOnce(EffectType.StunStars);
            output.PlayEffectAtOnce(EffectType.LandingPlasma);
            yield return new WaitForSeconds(0.25f);
            output.PlayEffectAtOnce(EffectType.LandingPlasma);
            Check(IsVisible(explicitLanding) && explicitLanding.time < 0.01f &&
                FindEffect(effectOnly, "Landing Plasma") == explicitLanding, "one-shot replay restarts and reuses the same instance");
            yield return new WaitForSeconds(0.7f);
            Check(IsVisible(explicitLanding) && IsVisible(explicitStars), "restarted one-shot gets its full duration");
            yield return new WaitForSeconds(1.2f);
            Check(!IsVisible(explicitLanding) && !IsVisible(explicitStars), "one-shot stars stop after their own configured cycle");

            output.PlayEffect(EffectType.StunStars, -1f);
            output.PlayEffect(EffectType.StunStars, float.NaN);
            Check(!IsVisible(explicitStars), "invalid durations do not start playback");
            output.PlayEffect(EffectType.StunStars);
            output.PlayEffect(EffectType.LandingPlasma);
            output.StopAll();
            Check(!IsVisible(explicitLanding) && !IsVisible(explicitStars) &&
                explicitLanding.particleCount == 0 && explicitStars.particleCount == 0, "StopAll clears simultaneous particles");
            Destroy(effectOnly);

            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            motor.GetComponent<PlayerInputReader>().enabled = false;
            motor.GetComponent<PlayerController>().enabled = false;
            Combatant player = motor.GetComponent<Combatant>();
            player.SetGameplayBlocked(false);
            Check(player.GetComponent<EffectActivator>() != null, "saved Soldier has shared EffectActivator");
            yield return new WaitForSeconds(0.2f);
            Check(motor.IsGrounded && FindEffect(player.gameObject, "Landing Plasma") == null,
                "initial grounded player does not play a landing effect");

            CharacterController controller = motor.GetComponent<CharacterController>();
            Vector3 initialPosition = motor.transform.position;
            controller.enabled = false;
            motor.transform.position = new Vector3(-7f, initialPosition.y, 12f);
            controller.enabled = true;
            motor.ResetMovementState();
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = "Landing Step Probe";
            step.transform.position = new Vector3(-4f, 0.07f, 12f);
            step.transform.localScale = new Vector3(2f, 0.14f, 3f);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.3f);
            bool brieflyAirborne = false;
            for (int frame = 0; frame < 150; frame++)
            {
                motor.SetMoveCommand(Vector3.right, 0f);
                yield return null;
                brieflyAirborne |= !motor.IsGrounded;
            }
            Check(brieflyAirborne && motor.IsGrounded && FindEffect(player.gameObject, "Landing Plasma") == null,
                "walking off a small step does not trigger landing plasma");
            Destroy(step);
            controller.enabled = false;
            motor.transform.position = initialPosition;
            controller.enabled = true;
            motor.ResetMovementState();
            yield return new WaitForSeconds(0.3f);
            motor.RequestJump();
            yield return null;
            Check(!motor.IsGrounded && FindEffect(player.gameObject, "Landing Plasma") == null,
                "jump takeoff does not play landing");
            for (int frame = 0; frame < 150 && !motor.IsGrounded; frame++) yield return null;
            Check(motor.IsGrounded && FindEffect(player.gameObject, "Landing Plasma") == null,
                "player touchdown does not play enemy landing plasma");
            yield return new WaitForSeconds(0.85f);
            Check(FindEffect(player.gameObject, "Landing Plasma") == null, "player remains without a landing effect after touchdown");

            string[] prefabs = { "Striker", "TempEnemy", "TempProjectileEnemy", "Gunner" };
            GameObject[] enemies = new GameObject[prefabs.Length];
            for (int i = 0; i < enemies.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Enemies/{prefabs[i]}.prefab");
                GameObject enemy = Instantiate(prefab, new Vector3(8f + i * 4f, 0f, 8f), Quaternion.identity);
                enemies[i] = enemy;
                enemy.GetComponent<EnemySensor>().enabled = false;
                ParticleSystem plasma = FindEffect(enemy, "Landing Plasma");
                EnemyAI enemyAI = enemy.GetComponent<EnemyAI>();
                Check(enemyAI.Effects != null && enemyAI.Effects == enemy.GetComponent<EffectActivator>() && enemyAI.State == EnemyState.Land &&
                    plasma != null && IsVisible(plasma), prefab.name + " plays shared plasma on Land");
            }
            GameObject striker = enemies[0];
            ParticleSystem landing = FindEffect(striker, "Landing Plasma");
            Check(landing.GetComponent<Collider>() == null && landing.GetComponent<ParticleSystemRenderer>().sharedMaterial == sharedLandingMaterial,
                "landing uses shared material and no collision");
            yield return new WaitForSeconds(0.16f);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Capture(striker, landing, "landing", true);
            Vector3 impact = landing.transform.position;
            Check(striker.GetComponent<EnemyMotor>().Agent.Warp(striker.transform.position + Vector3.forward),
                "enemy landing position probe moves on the saved NavMesh");
            yield return null;
            yield return null;
            Check(IsVisible(landing) && Vector3.Distance(impact, landing.transform.position) < 0.01f,
                "enemy landing plasma stays at the point of impact");
            Time.timeScale = 0f;
            yield return null;
            float progress = landing.time;
            yield return null;
            Check(Mathf.Approximately(progress, landing.time), "pause freezes landing plasma");
            Time.timeScale = 1f;

            CrowdControl.Effect first = player.CrowdControl.ApplyStun(0.3f);
            player.CrowdControl.ApplyStun(1.2f);
            ParticleSystem playerStars = FindEffect(player.gameObject, "Stun Stars");
            Check(playerStars != null && IsVisible(playerStars) &&
                player.CrowdControl.Remove(first) && IsVisible(playerStars), "overlapping player stun keeps one star effect");
            foreach (GameObject enemy in enemies)
            {
                CrowdControl cc = enemy.GetComponent<CrowdControl>();
                cc.ApplyStun(1.2f);
                ParticleSystem stars = FindEffect(enemy, "Stun Stars");
                Check(stars != null && IsVisible(stars) && stars.GetComponent<ParticleSystemRenderer>().sharedMaterial == playerStars.GetComponent<ParticleSystemRenderer>().sharedMaterial &&
                    stars.GetComponent<Collider>() == null, enemy.name + " uses common non-colliding stun stars");
            }
            yield return null;
            yield return new WaitForSeconds(0.25f);
            ParticleSystem strikerStars = FindEffect(striker, "Stun Stars");
            Transform head = striker.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Check(Vector3.Distance(Vector3.ProjectOnPlane(strikerStars.transform.position - head.position, Vector3.up), Vector3.zero) < 0.01f &&
                strikerStars.transform.position.y > head.position.y, "stars follow the animated humanoid head");
            Check(FindEffect(enemies[1], "Stun Stars").transform.position.y > enemies[1].transform.position.y + 1.6f,
                "non-humanoid stars sit above the head");
            Check(strikerStars.time > 0.1f, "star orbit advances in game time");
            Time.timeScale = 0f;
            yield return null;
            float elapsed = strikerStars.time;
            yield return null;
            Check(Mathf.Approximately(elapsed, strikerStars.time) && IsVisible(playerStars),
                "pause freezes star orbit while stun remains active");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.5f);
            Check(!IsVisible(landing) && IsVisible(strikerStars), "stars remain visible after landing plasma dissipates");
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Capture(striker, strikerStars, "stun", false);
            yield return new WaitForSeconds(1.3f);
            Check(!IsVisible(playerStars) && !IsVisible(strikerStars) && !IsVisible(landing), "stun expiry and interrupted landing clean up");
            player.CrowdControl.ApplyStun(1f);
            Check(IsVisible(playerStars) && FindEffect(player.gameObject, "Stun Stars") == playerStars, "stun reuses its renderer");
            player.CrowdControl.Clear();
            Check(!IsVisible(playerStars), "clearing CC immediately hides stars");

            EnemyAI brain = striker.GetComponent<EnemyAI>();
            CrowdControl strikerControl = striker.GetComponent<CrowdControl>();
            brain.enabled = false;
            strikerControl.ApplyStun(5f);
            Check(!IsVisible(strikerStars), "CC alone does not play enemy stars with its state machine disabled");
            brain.enabled = true;
            Check(brain.State == EnemyState.Stun && IsVisible(strikerStars), "entering Stun starts stars");
            brain.enabled = false;
            Check(!IsVisible(strikerStars), "exiting the active state on AI disable stops stars");
            brain.enabled = true;
            Check(IsVisible(strikerStars) && brain.State == EnemyState.Stun, "re-entering an ongoing Stun restores stars");
            strikerControl.Clear();
            Check(!IsVisible(strikerStars) && brain.State != EnemyState.Stun, "leaving Stun explicitly stops stars");

            strikerControl.ApplyStun(5f);
            striker.SetActive(false);
            Check(!IsVisible(strikerStars) && !IsVisible(landing), "disabling a unit hides both effects");
            striker.SetActive(true);
            Check(!IsVisible(strikerStars) && !IsVisible(landing), "reactivation does not replay stale visuals");

            GameObject deathEnemy = Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.GunnerPrefabPath),
                new Vector3(20f, 0f, 12f), Quaternion.identity);
            deathEnemy.GetComponent<EnemySensor>().enabled = false;
            ParticleSystem deathLanding = FindEffect(deathEnemy, "Landing Plasma");
            deathEnemy.GetComponent<CrowdControl>().ApplyStun(5f);
            ParticleSystem deathStars = FindEffect(deathEnemy, "Stun Stars");
            Check(IsVisible(deathLanding) && IsVisible(deathStars), "enemy landing and stun effects are active before death");
            deathEnemy.GetComponent<Mortal>().Dead();
            Check(!IsVisible(deathLanding) && !IsVisible(deathStars), "enemy death hides both effects");

            player.CrowdControl.ApplyStun(5f);
            Check(IsVisible(playerStars) && FindEffect(player.gameObject, "Landing Plasma") == null,
                "player stun plays stars without landing plasma");
            player.Mortal.Dead();
            Check(!IsVisible(playerStars) && FindEffect(player.gameObject, "Landing Plasma") == null,
                "player death hides stars without creating landing plasma");
        }

        private static ParticleSystem FindEffect(GameObject unit, string effectName)
        {
            Transform child = unit.transform.Find(effectName);
            return child != null ? child.GetComponent<ParticleSystem>() : null;
        }

        private static bool IsVisible(ParticleSystem system)
        {
            return system != null && system.gameObject.activeInHierarchy && system.particleCount > 0 &&
                system.GetComponent<ParticleSystemRenderer>().enabled;
        }

        private void Capture(GameObject unit, ParticleSystem effect, string name, bool blue)
        {
            if (preview == null)
            {
                preview = new GameObject("Effects Preview Camera").AddComponent<Camera>();
                preview.enabled = false;
                preview.orthographic = true;
                preview.orthographicSize = 1.65f;
                preview.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                target = new RenderTexture(720, 720, 24, RenderTextureFormat.ARGB32);
                pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                preview.targetTexture = target;
            }
            Vector3 center = unit.transform.position + Vector3.up * 1.15f;
            preview.transform.position = center + new Vector3(2f, 1.6f, 5f);
            preview.transform.LookAt(center);
            var layers = effect.GetComponentsInChildren<ParticleSystemRenderer>();
            foreach (var layer in layers) layer.enabled = false;
            Color32[] baseline = Render();
            foreach (var layer in layers) layer.enabled = true;
            Color32[] visible = Render();
            int colored = 0;
            for (int i = 0; i < visible.Length; i++)
            {
                Color32 color = visible[i];
                if (blue
                    ? color.b > color.r + 20 && color.b > baseline[i].b + 20
                    : color.r > color.b + 30 && color.g > color.b + 20 && color.r > baseline[i].r + 20)
                    colored++;
            }
            Directory.CreateDirectory(Output);
            File.WriteAllBytes(Path.Combine(Output, name + ".png"), pixels.EncodeToPNG());
            Check(!ShaderUtil.ShaderHasError(effect.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader) && colored > 120,
                $"{name} shader renders visible colored pixels ({colored})");
        }

        private Color32[] Render()
        {
            preview.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            return pixels.GetPixels32();
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
            Debug.Log("EFFECT ACTIVATOR: " + message);
        }

        private void OnDestroy()
        {
            if (preview != null) Destroy(preview.gameObject);
            if (target != null) Destroy(target);
            if (pixels != null) Destroy(pixels);
        }
    }
}
