using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class SlayerValidation
    {
        private const string Running = "ProjectU.SlayerValidation";

        static SlayerValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                {
                    SessionState.SetBool(Running, false);
                    new GameObject("Slayer Validation").AddComponent<SlayerValidationDriver>();
                }
            };
        }

        [MenuItem("ProjectU/Validation/Validate Slayer")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }
    }

    public sealed class SlayerValidationDriver : MonoBehaviour
    {
        private int checks;

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator validation = Validate();
            int result = 0;
            while (true)
            {
                try
                {
                    if (!validation.MoveNext()) break;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    result = 1;
                    break;
                }
                yield return validation.Current;
            }
            if (result == 0) Debug.Log($"SLAYER VALIDATION PASSED: {checks} checks.");
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }

        private static Combatant Target(Vector3 position)
        {
            var go = new GameObject("Slayer Test Target");
            go.transform.position = position;
            go.layer = LayerMask.NameToLayer("Ignore Raycast");
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = 0.35f;
            capsule.height = 2f;
            capsule.center = Vector3.up;
            var actor = go.AddComponent<Combatant>();
            actor.Faction = Faction.Player;
            PlayerActionValidationUtility.Set(actor.Mortal, "hp", 1000);
            return actor;
        }

        private void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
            checks++;
        }

        private static float AlertProgress(MeshRenderer alert, MaterialPropertyBlock properties)
        {
            if (!alert.gameObject.activeInHierarchy) return -1f;
            alert.GetPropertyBlock(properties);
            return properties.GetFloat("_Progress");
        }

        private IEnumerator Validate()
        {
            var manager = FindFirstObjectByType<EnemySpawnManager>();
            Check(manager.TrySpawn(EnemyType.Slayer, 1, out EnemyAI[] units), "Slayer spawn: " + manager.LastError);
            var unit = units.Single();
            unit.Sensor.enabled = false;
            Check(NavMesh.SamplePosition(new Vector3(9, 0, -7), out NavMeshHit hit, 1f, NavMesh.AllAreas) &&
                unit.Motor.Agent.Warp(hit.position), "Slayer starts on the arena NavMesh");
            unit.transform.rotation = Quaternion.identity;
            Vector3 start = unit.transform.position;
            var animator = unit.GetComponentInChildren<Animator>();
            var attacks = unit.Combat.Actions;
            Check(attacks.Count == 3 && attacks[0] is SlayerCastingAttack && attacks[1] is EnemyComboMeleeAttack &&
                attacks[2] is EnemyMeleeAttack && attacks[0].Cooldown == 12f && attacks[1].Cooldown == 5f &&
                attacks[2].Cooldown == 0f, "Saved action types, order and cooldowns");
            var combo = (EnemyComboMeleeAttack)attacks[1];
            Check(combo.HitCount == 3 && combo.Attacks.Distinct().Count() == 3 && combo.Attack == combo.Attacks[0] &&
                combo.Attacks.All(strike => strike.OwningAction == combo && strike.Origin != null && strike.Data.Damage == 12f) &&
                combo.Attacks.Select(strike => strike.Data).Distinct().Count() == 3, "Three independent melee attacks and damage assets");
            Check(unit.GetComponent<UnitDataContainer>().UnitData.AttackMultiplier == 1f &&
                attacks.Select(action => action.Attack.Data.Damage).SequenceEqual(new[] { 32f, 12f, 16f }),
                "Casting, each combo hit and Slash use their own base damage");
            Check(unit.GetComponentsInChildren<Hitbox>().Count(h => h.IsCritical) == 1 &&
                unit.GetComponentsInChildren<Hitbox>().Length == 12, "Animated body and critical head hitboxes");
            Check(animator.isHuman && animator.GetComponent<EnemyRootMotion>() && animator.GetComponent<SlayerSwordGrip>(),
                "Humanoid animation and both weapon and motion adapters");
            var target = Target(start + Vector3.forward * 10f);
            var flank = Target(start + new Vector3(2.5f, 0, 7f));
            var far = Target(start + Vector3.forward * 13f);
            var edge = Target(start + new Vector3(-1.55f, 0, 11.65f));
            Physics.SyncTransforms();
            yield return null;
            Check(unit.State == EnemyState.Land && animator.GetCurrentAnimatorStateInfo(0).IsName("Land"), "Landing state");
            float height = animator.GetBoneTransform(HumanBodyBones.Hips).position.y;
            for (int i = 0; i < 70 && unit.State == EnemyState.Land; i++) yield return null;
            Check(unit.State == EnemyState.Idle && height > animator.GetBoneTransform(HumanBodyBones.Hips).position.y + 0.45f,
                "Landing reaches idle on the ground");
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var sword = hand.Find("Greatsword Mount/Greatsword");
            Check(sword && sword.GetComponentsInChildren<MeshRenderer>().Length == 2 &&
                Vector3.Distance(sword.TransformPoint(Vector3.forward * 0.785f), hand.position) < 0.18f,
                "The authored hilt sits in the right hand with the blade and guard attached");
            Check(!attacks[0].IsInPosition(flank) && !attacks[0].IsInPosition(far) && attacks[0].IsInPosition(edge),
                "Long rectangular reach with finite width and length");
            Check(unit.Combat.TryStartAvailable(target) && attacks[0].IsActive, "Casting can begin at 10 m");
            for (int i = 0; i < 90; i++) yield return null;
            var warning = unit.transform.Find("Attack Alert");
            var properties = new MaterialPropertyBlock();
            var charge = unit.GetComponentInChildren<SlayerChargeEffect>();
            Bounds body = unit.GetComponent<CapsuleCollider>().bounds;
            Check(charge && Vector3.Distance(charge.transform.position, body.center) < 0.01f &&
                Mathf.Approximately(charge.transform.lossyScale.y, body.extents.y) &&
                Vector3.Dot(charge.transform.up, Vector3.up) > 0.999f,
                "The charging aura is upright, centered on the body and scaled to its height");
            var glow = charge.GetComponent<MeshRenderer>();
            float energy = AlertProgress(glow, properties);
            Check(!ShaderUtil.ShaderHasError(glow.sharedMaterial.shader) && energy > 0.55f && energy < 0.65f &&
                Mathf.Approximately(energy, AlertProgress(warning.GetComponent<MeshRenderer>(), properties)),
                "The charge shader compiles and samples the same progress as the rectangle");
            Time.timeScale = 0f;
            // Let this frame's LateUpdate sample the windup before comparing paused frames.
            yield return null;
            energy = AlertProgress(glow, properties);
            for (int i = 0; i < 4; i++) yield return null;
            Check(Mathf.Approximately(energy, AlertProgress(glow, properties)), "Charging pauses with the game");
            Time.timeScale = 1f;
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Casting") && warning && warning.gameObject.activeSelf &&
                Vector3.Distance(warning.lossyScale, new Vector3(3.6f, 1f, 12f)) < 0.01f && target.Mortal.HP == 1000,
                "Casting shows its full rectangle before damage");
            Vector3 raisedTip = sword.position;
            for (int i = 0; i < 22; i++) yield return null;
            Check(Vector3.Distance(raisedTip, sword.position) > 0.5f &&
                Vector3.Distance(charge.transform.position, unit.GetComponent<CapsuleCollider>().bounds.center) < 0.01f,
                "The energy stays on the body as the blade swings back");
            for (int i = 0; i < 70 && attacks[0].Phase == ActionPhase.Windup; i++) yield return null;
            Check(target.Mortal.HP == 968 && edge.Mortal.HP == 968 && flank.Mortal.HP == 1000 && far.Mortal.HP == 1000,
                "Impact damages the inside and far corner exactly once, excluding side and beyond-end targets");
            var impact = unit.GetComponentInChildren<SlayerImpactEffect>();
            Check(!charge.gameObject.activeSelf, "Charge ends on the impact frame");
            Check(impact && impact.GetComponent<MeshRenderer>().sharedMaterial.shader.name == "ProjectU/Slayer Impact" &&
                Mathf.Approximately(impact.transform.lossyScale.z, 12f), "Impact uses the attack dimensions");
            Check(!ShaderUtil.ShaderHasError(impact.GetComponent<MeshRenderer>().sharedMaterial.shader),
                "Impact shader compiles");
            for (int i = 0; i < 165 && unit.Combat.IsBusy; i++) yield return null;
            Check(!impact.gameObject.activeSelf && Vector3.ProjectOnPlane(unit.transform.position - start, Vector3.up).magnitude < 0.04f,
                "Impact finishes and Casting does not move navigation");
            target.transform.position = start + Vector3.forward * 2.35f;
            flank.transform.position = start + Quaternion.Euler(0, 32.5f, 0) * Vector3.forward * 2.3f;
            Physics.SyncTransforms();
            Check(!attacks[1].IsInPosition(flank) && attacks[2].IsInPosition(flank),
                "32.5 degrees is outside the opening combo sector but inside Slash");
            Vector3 diagonal = new Vector3(1.55f, 0, 1.55f);
            flank.transform.position = start + diagonal;
            Physics.SyncTransforms();
            Check(!attacks[1].IsInPosition(flank) && !attacks[2].IsInPosition(flank),
                "Neither opener can start on a target 45 degrees off axis");
            var times = new List<double>();
            double began = Time.timeAsDouble;
            Check(unit.Combat.TryStartAvailable(target) && attacks[1].IsActive, "Combo follows Casting");
            var alert = unit.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Attack Alert");
            var fills = new List<float>();
            var flankHP = new List<int>();
            var executed = new List<MeleeAttack>();
            foreach (MeleeAttack strike in combo.Attacks)
                strike.OnExecuted += () =>
                {
                    executed.Add(strike);
                    times.Add(Time.timeAsDouble - began);
                    fills.Add(AlertProgress(alert, properties));
                    flankHP.Add(flank.Mortal.HP);
                };
            for (int i = 0; i < 230 && unit.Combat.IsBusy; i++)
            {
                flank.transform.position = unit.transform.position + diagonal;
                Physics.SyncTransforms();
                if (i == 32 || i == 80 || i == 134)
                {
                    float progress = AlertProgress(alert, properties);
                    int expectedHits = i == 32 ? 0 : i == 80 ? 1 : 2;
                    Check(progress > 0.42f && progress < 0.65f && times.Count == expectedHits &&
                        Mathf.Approximately(properties.GetFloat("_Range"), 2.65f) &&
                        Mathf.Approximately(properties.GetFloat("_SectorAngle"), expectedHits == 0 ? 62.5f : 125f) &&
                        Vector3.Dot(alert.transform.forward, Vector3.forward) > 0.999f &&
                        Vector3.ProjectOnPlane(alert.transform.position - unit.transform.position, Vector3.up).magnitude < 0.02f,
                        $"Strike {times.Count + 1} refills its forward sector at the moving origin");
                }
                if (i == 80)
                {
                    Time.timeScale = 0f;
                    Vector3 paused = unit.transform.position;
                    float fill = AlertProgress(alert, properties);
                    for (int n = 0; n < 5; n++) yield return null;
                    Check(Vector3.Distance(unit.transform.position, paused) < 0.005f, "Root motion pauses");
                    Check(Mathf.Approximately(AlertProgress(alert, properties), fill), "Follow-up alert pauses");
                    Time.timeScale = 1f;
                }
                yield return null;
            }
            float travel = unit.transform.position.z - start.z;
            Debug.Log($"SLAYER COMBO travel={travel:F3} hits={string.Join(", ", times)} HP={target.Mortal.HP}");
            Check(times.Count == 3 && Math.Abs(times[0] - 0.9) < 0.05 && Math.Abs(times[1] - 53d / 30) < 0.05 &&
                Math.Abs(times[2] - 80d / 30) < 0.05 && target.Mortal.HP == 932, "Slash2 strikes at three clip times");
            Check(executed.SequenceEqual(combo.Attacks), "Combo executes each attack once in array order");
            Check(fills.All(fill => fill >= 0.999f) && !alert.gameObject.activeSelf,
                "All three sectors fill on impact and the last one clears");
            Check(flankHP.SequenceEqual(new[] { 1000, 988, 976 }), "Only the two wider follow-ups hit the flank");
            Check(travel > 1f && travel < 1.65f && unit.Motor.IsGrounded, "Root motion approaches without crossing the target");
            Check(unit.Combat.TryStartAvailable(target) && attacks[2].IsActive, "Slash fills both cooldowns");
            var slashAlert = unit.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Attack Alert");
            slashAlert.GetPropertyBlock(properties);
            Check(Mathf.Approximately(properties.GetFloat("_SectorAngle"), 67.5f), "Slash shows half of 135 degrees");
            for (int i = 0; i < 110 && unit.Combat.IsBusy; i++) yield return null;
            Check(target.Mortal.HP == 916 && flank.Mortal.HP == 976, "Slash hits once and misses the flank");
            attacks[1].ResetForStage();
            Check(attacks[1].TryStartFor(target), "Restart combo for interruption");
            target.transform.position += Vector3.forward * 6f;
            for (int i = 0; i < 65; i++) yield return null;
            var control = unit.GetComponent<CrowdControl>();
            float beforeSlow = AlertProgress(alert, properties);
            var slow = control.ApplySlow(1f, 0.5f);
            for (int i = 0; i < 12; i++) yield return null;
            Check(beforeSlow > 0f && Mathf.Abs(AlertProgress(alert, properties) - beforeSlow - 6f / 52f) < 0.025f,
                "Slow halves the second fill rate without resetting it");
            control.Remove(slow);
            control.ApplyStun(0.6f);
            Check(!alert.gameObject.activeSelf, "Stun clears the follow-up warning immediately");
            Vector3 stopped = unit.transform.position;
            for (int i = 0; i < 60; i++) yield return null;
            Check(times.Count == 4 && !attacks[1].IsActive && Vector3.Distance(stopped, unit.transform.position) < 0.02f,
                "Stun interrupts root motion and prevents remaining damage");
            foreach (var dummy in new[] { flank, far, edge }) dummy.gameObject.SetActive(false);
            var speedData = Instantiate(unit.GetComponent<UnitDataContainer>().UnitData);
            var fixture = new GameObject("Accelerated Slayer");
            fixture.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StageSetup.SlayerPrefabPath);
            GameObject fast = Instantiate(prefab, start + Vector3.left * 4f, Quaternion.identity, fixture.transform);
            PlayerActionValidationUtility.Set(speedData, "attackSpeed", 2f);
            PlayerActionValidationUtility.Set(fast.GetComponent<UnitDataContainer>(), "unitData", speedData);
            fast.GetComponent<EnemySensor>().enabled = false;
            fixture.SetActive(true);
            var fastBrain = fast.GetComponent<EnemyAI>();
            for (int i = 0; i < 65 && fastBrain.State == EnemyState.Land; i++) yield return null;
            Vector3 origin = fast.transform.position;
            target.transform.position = origin + Vector3.forward * 2.2f;
            Physics.SyncTransforms();
            var fastCombo = (EnemyComboMeleeAttack)fastBrain.Combat.Actions[1];
            times.Clear();
            began = Time.timeAsDouble;
            foreach (MeleeAttack strike in fastCombo.Attacks)
                strike.OnExecuted += () => times.Add(Time.timeAsDouble - began);
            Check(fastCombo.TryStartFor(target), "Double speed combo starts");
            var fastAlert = fast.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Attack Alert");
            target.transform.position += Vector3.forward * 7f;
            for (int i = 0; i < 125 && fastBrain.Combat.IsBusy; i++)
            {
                if (i == 40 || i == 67)
                    Check(Mathf.Abs(AlertProgress(fastAlert, properties) - 0.5f) < 0.08f,
                        "Double speed also accelerates the follow-up alert");
                yield return null;
            }
            float displacement = fast.transform.position.z - origin.z;
            Debug.Log($"SLAYER DOUBLE SPEED travel={displacement:F3} hits={string.Join(", ", times)}");
            Check(times.Count == 3 && Math.Abs(times[0] - 0.45) < 0.04 && Math.Abs(times[1] - 53d / 60) < 0.04 &&
                Math.Abs(times[2] - 80d / 60) < 0.04, "Attack speed scales the three individual timings");
            Check(displacement > 3f && displacement < 4.1f && fastBrain.Motor.IsGrounded,
                "Unobstructed root motion follows the retargeted clip without doubling its travel");
            PlayerActionValidationUtility.Set(speedData, "attackSpeed", 1f);
            fastCombo.ResetForStage();
            Check(fastBrain.Motor.Agent.Warp(origin), "Restart unobstructed motion at normal speed");
            target.transform.position = origin + Vector3.forward * 2.2f;
            Physics.SyncTransforms();
            Check(fastCombo.TryStartFor(target), "Normal speed combo starts");
            target.transform.position += Vector3.forward * 7f;
            for (int i = 0; i < 230 && fastBrain.Combat.IsBusy; i++) yield return null;
            float normalTravel = fast.transform.position.z - origin.z;
            Debug.Log($"SLAYER NORMAL SPEED travel={normalTravel:F3}");
            Check(Mathf.Abs(normalTravel - displacement) < 0.12f, "Attack speed preserves the total distance");
            PlayerActionValidationUtility.Set(speedData, "attackSpeed", 2f);
            target.transform.position = fast.transform.position + Vector3.forward * 15f;
            Physics.SyncTransforms();
            Check(fastBrain.AcquireTarget(target), "AI accepts a distant target");
            for (int i = 0; i < 100 && !fastBrain.Combat.IsBusy; i++) yield return null;
            Check(fastBrain.State == EnemyState.Combat && fastBrain.Combat.Actions[0].Phase == ActionPhase.Windup,
                "Chase closes to Casting range and chooses it first");
            var interruptedCharge = fast.GetComponentInChildren<SlayerChargeEffect>();
            var fastGlow = interruptedCharge.GetComponent<MeshRenderer>();
            for (int i = 0; i < 24; i++) yield return null;
            float fastFill = AlertProgress(fastGlow, properties);
            Check(Mathf.Abs(fastFill - 24f / 73f) < 0.03f, "Double attack speed also doubles charge speed");
            var fastControl = fast.GetComponent<CrowdControl>();
            fastControl.ApplySlow(1f, 0.5f);
            for (int i = 0; i < 24; i++) yield return null;
            Check(Mathf.Abs(AlertProgress(fastGlow, properties) - fastFill - 24f / 146f) < 0.02f,
                "Slow preserves the energy already gathered and halves further charge speed");
            fastControl.ApplyStun(0.6f);
            Check(interruptedCharge && !interruptedCharge.gameObject.activeSelf &&
                !fast.GetComponentInChildren<SlayerImpactEffect>(), "Interrupting the charge removes it without impact");
            fixture.SetActive(false);
            Destroy(fixture);
            Destroy(speedData);
            yield return null;
            Check(fastCombo.Attacks.All(hit => hit.OwningAction == null), "Teardown detaches every combo attack");

            PlayerActionValidationUtility.Set(combo, "overrideAttackAlertLeadTime", true);
            PlayerActionValidationUtility.Set(combo, "attackAlertLeadTime", 0.18f);
            combo.ResetForStage();
            times.Clear();
            target.transform.position = unit.transform.position + unit.transform.forward * 2.2f;
            Physics.SyncTransforms();
            Check(combo.TryStartFor(target) && !alert.gameObject.activeSelf, "A short lead hides the opening combo warning.");
            for (int i = 0; i < 75 && times.Count == 0; i++) yield return null;
            double firstStrikeAt = began + times.Single();
            yield return null;
            yield return null;
            Check(!alert.gameObject.activeSelf, "The opening warning clears during the gap before the next strike.");
            for (int i = 0; i < 56 && !alert.gameObject.activeSelf; i++) yield return null;
            Check(alert.gameObject.activeSelf && times.Count == 1 &&
                Math.Abs(Time.timeAsDouble - firstStrikeAt - (26d / 30d - 0.18d)) < 0.045d,
                "The follow-up sector first appears at the same tuned lead time.");
            combo.Cancel();
            PlayerActionValidationUtility.Set(combo, "overrideAttackAlertLeadTime", false);

            PlayerActionValidationUtility.Set(combo, "attackAlertStages", new[]
            {
                AttackAlertStageMode.Hide, AttackAlertStageMode.UseDefault, AttackAlertStageMode.Hide
            });
            combo.ResetForStage();
            times.Clear();
            Check(combo.TryStartFor(target) && !alert.gameObject.activeSelf, "A stage can hide the opening warning while the default is on.");
            for (int i = 0; i < 75 && times.Count == 0; i++) yield return null;
            yield return null;
            yield return null;
            Check(times.Count == 1 && alert.gameObject.activeSelf, "The second hit inherits the action's warning.");
            for (int i = 0; i < 60 && times.Count < 2; i++) yield return null;
            yield return null;
            yield return null;
            Check(times.Count == 2 && !alert.gameObject.activeSelf, "The hidden third stage clears the second hit's warning.");
            combo.Cancel();
            PlayerActionValidationUtility.Set(combo, "attackAlertStages", Array.Empty<AttackAlertStageMode>());

            for (int strike = 2; strike <= 3; strike++)
            {
                attacks[1].ResetForStage();
                times.Clear();
                target.transform.position = unit.transform.position + unit.transform.forward * 2.2f;
                target.gameObject.SetActive(true);
                Physics.SyncTransforms();
                Check(attacks[1].TryStartFor(target), $"Start combo for cancellation before hit {strike}");
                for (int i = 0; i < 125 && times.Count < strike - 1; i++) yield return null;
                for (int i = 0; i < 6; i++) yield return null;
                Check(times.Count == strike - 1 && AlertProgress(alert, properties) > 0f,
                    $"Warning visible before cancelling hit {strike}");
                if (strike == 2)
                {
                    target.gameObject.SetActive(false);
                    yield return null;
                    Check(!alert.gameObject.activeSelf && !attacks[1].IsActive, "Target loss clears the second warning");
                }
                else
                {
                    unit.GetComponent<Mortal>().Dead();
                    Check(!alert.gameObject.activeSelf, "Death clears the third warning immediately");
                    target.gameObject.SetActive(false);
                }
            }
            yield return null;
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Dead"), "Two-handed death plays");
            for (int i = 0; i < 215 && unit.gameObject.activeSelf; i++) yield return null;
            Check(!unit.gameObject.activeSelf, "Death ends after fade");

            var stage = AssetDatabase.LoadAssetAtPath<StageData>(StageSetup.UpgradeStagePath);
            Check(manager.TrySpawnWave(stage.Waves.Last(), out EnemyAI[] wave) && wave.Length == 8 &&
                wave.Count(enemy => enemy.Combat.Actions[0] is SlayerCastingAttack) == 1,
                "Saved stage two final wave spawns one Slayer in eight units");
        }
    }
}
