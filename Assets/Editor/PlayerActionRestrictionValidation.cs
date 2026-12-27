using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerActionRestrictionValidation
    {
        private const string Running = "ProjectU.PlayerActionRestrictionValidation";
        static PlayerActionRestrictionValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Action Restriction Validation").AddComponent<PlayerActionRestrictionValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Action Restrictions")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        internal static void Finish(int result)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }
    }

    public sealed class PlayerActionMovementProbe : PlayerActionBase
    {
        public override PlayerActionSlot Slot => PlayerActionSlot.Skill2;
        protected override bool UsesDelayLock => false;
        protected override bool BlocksCore(PlayerActionSlot slot) => false;
        protected override bool CheckRequirements(in ActionContext request) => true;
        protected override ActionResult ExecuteCore(in ActionContext request) => ActionResult.Running;
    }

    [DefaultExecutionOrder(-150)]
    public sealed class PlayerActionRestrictionValidationDriver : MonoBehaviour
    {
        private PlayerInputReader input;
        private PlayerController controller;
        private PlayerMotor motor;
        private PlayerCombat combat;
        private PlayerActionBase skill, ultimate, dash, primary;
        private int pressed;
        private Vector2 movement;
        private int skillExecutions, ultimateExecutions, attackExecutions, failures;
        private double started;
        private readonly List<string> checks = new List<string>();

        private IEnumerator Start()
        {
            EnemyValidationIsolation.DisableDemoEnemies();
            IEnumerator validation = Validate();
            while (true)
            {
                bool more;
                object current = null;
                try { more = validation.MoveNext(); if (more) current = validation.Current; }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    PlayerActionRestrictionValidation.Finish(1);
                    yield break;
                }
                if (!more) break;
                yield return current;
            }
            Debug.Log("PLAYER ACTION RESTRICTION VALIDATION PASSED: " + checks.Count + " checks; " + string.Join(", ", checks));
            PlayerActionRestrictionValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            started = EditorApplication.timeSinceStartup;
            Time.captureDeltaTime = 1f / 60f;
            input = FindFirstObjectByType<PlayerInputReader>();
            controller = input.GetComponent<PlayerController>();
            motor = input.GetComponent<PlayerMotor>();
            combat = input.GetComponent<PlayerCombat>();
            skill = combat.GetAction(PlayerActionSlot.Skill2);
            ultimate = combat.GetAction(PlayerActionSlot.Ultimate);
            dash = combat.GetAction(PlayerActionSlot.Dash);
            primary = combat.GetAction(PlayerActionSlot.PrimaryFire);
            var game = FindFirstObjectByType<GameManager>();
            var health = input.GetComponent<PlayerMortal>();
            var stat = input.GetComponent<PlayerStat>();
            var buffs = input.GetComponent<PlayerBuff>();
            var gauge = input.GetComponent<PlayerUltimateGauge>();
            var ultimateNumber = GameObject.Find("Ultimate Percentage").GetComponent<UnityEngine.UI.Text>();
            var ultimateFill = GameObject.Find("Ultimate Fill").GetComponent<UnityEngine.UI.Image>();
            GameObject ultimateIcon = ultimateFill.transform.parent.Find("Ultimate").gameObject;
            double healedAt = 0d, overclockedAt = 0d;
            combat.ActionExecuted += slot =>
            {
                if (slot == PlayerActionSlot.Skill2) { skillExecutions++; healedAt = Time.timeAsDouble; }
                if (slot == PlayerActionSlot.Ultimate) { ultimateExecutions++; overclockedAt = Time.timeAsDouble; }
            };
            combat.AttackExecuted += _ => attackExecutions++;
            skill.OnFailed += () => failures++;
            yield return new WaitForSeconds(0.15f);

            Check(skill.RequiresGrounded && skill.CanMove && skill.WindupTime == 0.48f && skill.RecoveryTime == 0.62f,
                "saved Skill2 is ground-only and movable with 0.48/0.62 second delays");
            Check(!ultimate.RequiresGrounded && !ultimate.CanMove && ultimate.WindupTime == 0.3f && ultimate.RecoveryTime == 0.4f,
                "saved Ultimate locks movement and supports airborne use with 0.30/0.40 second delays");
            Check(skill.Cooldown == 15f && ultimate.Cooldown == 0f, "First Aid has a 15-second cooldown and Overclock has none");
            Check(!skill.CanBuffer && !ultimate.CanBuffer, "buff skills cannot be started or buffered before combat");
            Check(gauge.Max == 3000 && gauge.Current == 0 && ultimateNumber.text == "0%",
                "saved integer gauge starts empty and displays a percentage before combat");
            Check(game.TryStartStage(), "buff skills are exercised in the saved combat stage");
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
            Check(!ultimate.CanStart && !ultimate.TryStart(), "Q cannot start without a full gauge");
            int passiveRate = new SerializedObject(gauge).FindProperty("passiveChargePerSecond").intValue;
            yield return new WaitForSeconds(0.5f);
            int passiveCharge = gauge.Current;
            Check(Mathf.Abs(passiveCharge - passiveRate * 0.5f) <= 1f,
                "the saved passive rate accumulates whole points across frames in combat");
            Time.timeScale = 0f;
            for (int index = 0; index < 5; index++) yield return null;
            Check(gauge.Current == passiveCharge, "pause freezes passive charge");
            Time.timeScale = 1f;
            Set(gauge, "passiveChargePerSecond", 0);
            yield return null;
            Check(dash.RequiresGrounded && dash.CanMove && !primary.RequiresGrounded && primary.CanMove,
                "saved dash stays grounded and existing attacks keep movement and airborne use");
            var probe = PlayerActionValidationUtility.AddAction<PlayerActionMovementProbe>(input.gameObject);
            Check(probe.CanMove && !probe.RequiresGrounded, "new actions default to movable without a ground requirement");
            PlayerActionValidationUtility.RemoveAction(probe);

            Position(10f);
            Check(!motor.IsGrounded && !skill.CanBuffer && !skill.CanStart && !skill.TryStart() &&
                !combat.TryStartAction(PlayerActionSlot.Skill2), "common ground condition rejects direct and combat skill requests in air");
            PlayerStamina stamina = input.GetComponent<PlayerStamina>();
            stamina.RecoveryRate = 0f;
            float resource = stamina.Current;
            Check(!dash.CanBuffer && !motor.CanDash && !motor.TryDash(Vector3.forward) && stamina.Current == resource,
                "common ground condition rejects dash without stamina use");
            // Turning off the action flag proves Motor no longer owns the grounding rule.
            Set(dash, "requiresGrounded", false);
            Check(motor.TryDash(Vector3.forward) && motor.IsDashing, "action setting permits airborne dash without a Motor ground gate");
            dash.Enabled = false;
            dash.Enabled = true;
            Set(dash, "requiresGrounded", true);
            yield return null;

            Position(1.05f);
            yield return new WaitForSeconds(0.1f);
            Check(motor.IsGrounded && skill.CanBuffer && skill.CanStart, "ground contact enables Skill2");
            Check(skill.TryStart(), "grounded Skill2 enters windup");
            Position(10f);
            yield return new WaitForSeconds(skill.WindupTime + 0.05f);
            Check(failures == 1 && skillExecutions == 0 && skill.Phase == ActionPhase.Ready &&
                skill.CooldownRemaining == 0f, "leaving ground during windup fails execution without recovery or cooldown");

            // Exercise receipt and consumption through the real Controller buffer.
            Position(1.05f);
            Set(primary, "recoveryTime", 0.35f);
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "attack starts buffer eligibility scenario");
            yield return null;
            yield return null;
            Position(10f);
            pressed = 1;
            yield return null;
            yield return null;
            Check(controller.BufferedAction == PlayerActionSlot.None, "airborne F is rejected while another action is delayed");
            yield return new WaitForSeconds(0.4f);
            Position(1.05f);
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "attack starts grounded reservation scenario");
            yield return null;
            yield return null;
            pressed = 1;
            yield return null;
            yield return null;
            Check(controller.BufferedAction == PlayerActionSlot.Skill2, "grounded F buffers during attack recovery");
            Position(10f);
            yield return new WaitForSeconds(0.4f);
            Check(controller.BufferedAction == PlayerActionSlot.None && skillExecutions == 0,
                "buffered ground-only skill is consumed and discarded when execution is airborne");
            Position(1.05f);
            yield return new WaitForSeconds(0.1f);
            Check(skillExecutions == 0 && skill.Phase == ActionPhase.Ready, "discarded skill does not execute on landing");

            int attacksBefore = attackExecutions;
            health.TakeDamage(45, null);
            int injuredHealth = health.HP;
            movement = Vector2.right;
            Vector3 position = input.transform.position;
            pressed = 1;
            yield return null;
            yield return null;
            Check(skill.Phase == ActionPhase.Windup && skillExecutions == 0 && health.HP == injuredHealth,
                "F enters windup before any healing");
            yield return new WaitForSeconds(0.1f);
            Check(HorizontalDistance(position) > 0.2f && motor.CanMove && motor.CanJump, "movable Skill2 permits movement and jump during windup");
            Time.timeScale = 0f;
            for (int index = 0; index < 5; index++) yield return null;
            Check(skill.Phase == ActionPhase.Windup && skillExecutions == 0, "pause freezes First Aid windup");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(skill.WindupTime - 0.08f);
            Check(skillExecutions == 1 && skill.Phase == ActionPhase.Recovery && attackExecutions == attacksBefore &&
                health.HP < injuredHealth + 30, "First Aid starts gradual healing after windup and publishes one action event");
            Check(skill.CooldownRemaining > 14.8f && !skill.CanBuffer && !skill.TryStart(),
                "First Aid begins its cooldown on execution and cannot be buffered while on cooldown");
            position = input.transform.position;
            yield return new WaitForSeconds(0.15f);
            Check(HorizontalDistance(position) > 0.2f && motor.CanJump, "movable Skill2 permits movement and jump during recovery");
            Check(health.HP > injuredHealth && health.HP < injuredHealth + 30 && buffs.ExtraHealth == 0,
                "First Aid restores regular HP in installments during its duration");
            int pausedHealth = health.HP;
            float pausedCooldown = skill.CooldownRemaining;
            Time.timeScale = 0f;
            for (int index = 0; index < 12; index++) yield return null;
            Check(health.HP == pausedHealth && skill.CooldownRemaining == pausedCooldown,
                "pause freezes First Aid healing and cooldown");
            Time.timeScale = 1f;
            movement = Vector2.zero;
            yield return new WaitForSeconds(1f);

            // A queued immobile action must not lock movement before acceptance.
            stat.MoveSpeed = 8f;
            stat.AttackSpeed = 1.4f;
            stat.ReloadSpeedMultiplier = 1.6f;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "attack starts Ultimate reservation scenario");
            yield return null;
            yield return null;
            Set(gauge, "current", gauge.Max - 1);
            pressed = 2;
            yield return null;
            yield return null;
            Check(controller.BufferedAction == PlayerActionSlot.None && ultimateNumber.text == "99%" &&
                ultimateFill.fillAmount < 1f && !ultimateIcon.activeSelf, "an almost full gauge displays 99 percent, hides the icon and rejects Q buffering");
            Set(gauge, "current", gauge.Max);
            movement = Vector2.right;
            pressed = 2;
            yield return null;
            yield return null;
            Check(controller.BufferedAction == PlayerActionSlot.Ultimate && motor.CanMove && ultimateNumber.text == "100%" &&
                ultimateFill.fillAmount == 1f && ultimateIcon.activeInHierarchy &&
                ultimateIcon.transform.Find("Key").GetComponent<UnityEngine.UI.Text>().text == "Q",
                "full gauge displays the ultimate icon and Q key and allows buffering without locking movement");
            while (ultimate.Phase == ActionPhase.Ready) yield return null;
            position = input.transform.position;
            Check(!motor.CanMove && !motor.CanJump && ultimate.BlocksMovement, "accepted Ultimate locks movement and jump during windup");
            pressed = 4;
            yield return new WaitForSeconds(0.1f);
            Check(HorizontalDistance(position) < 0.001f && motor.VerticalSpeed <= 0f && motor.HorizontalVelocity.sqrMagnitude < 0.001f,
                "WASD and jump commands cannot move the grounded casting player");
            Time.timeScale = 0f;
            for (int index = 0; index < 5; index++) yield return null;
            Check(!motor.CanMove && ultimateExecutions == 0 && gauge.IsFull && Near(primary.SpeedMultiplier, 1.4f),
                "pause preserves Overclock windup and its movement lock before applying the buff");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(ultimate.WindupTime - 0.08f);
            Check(ultimateExecutions == 1 && ultimate.Phase == ActionPhase.Recovery &&
                gauge.Current == 0 && ultimateNumber.text == "0%" && !ultimateIcon.activeSelf &&
                !motor.CanMove && !motor.CanJump && HorizontalDistance(position) < 0.001f,
                "Overclock executes once after windup and keeps movement locked through recovery");
            Check(Near(primary.SpeedMultiplier, 1.75f) && Near(motor.MoveSpeed, 10f) &&
                Near(stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier), 2f),
                "Overclock adds 25 percent of each augmented speed");
            double firstOverclockAt = overclockedAt;
            Set(gauge, "passiveChargePerSecond", 100);
            var chargeTarget = new GameObject("Ultimate recharge target").AddComponent<Combatant>();
            var chargeHit = new DamageContext(primary.Owner, combat.GetBinding(PlayerActionSlot.PrimaryFire).Attack.Data,
                damageMultiplier: 0f, flatDamage: 1f);
            yield return new WaitForSeconds(ultimate.RecoveryTime + 0.1f);
            Check(motor.CanMove && motor.CanJump && HorizontalDistance(position) > 0.1f,
                "movement and jump resume after recovery without a stale lock");
            Check(chargeHit.UltimateChargeOnHit > 0 && gauge.Current == 0 &&
                DamageResolver.Apply(chargeHit, chargeTarget) == 1 && gauge.Current == 0,
                "Overclock blocks passive and successful hit charge after action recovery");

            movement = Vector2.zero;
            while (Time.timeAsDouble < healedAt + 3.05d) yield return null;
            Check(health.HP == injuredHealth + 30,
                "First Aid delivers exactly 30 HP by the end of three game seconds");
            stat.MoveSpeed = 10f;
            Check(Near(motor.MoveSpeed, 12.5f), "active Overclock follows a change to the augmented speed");
            Check(!ultimate.CanStart && !ultimate.TryStart(), "Overclock cannot repeat after spending its charge");
            Set(gauge, "current", gauge.Max);
            pressed = 2;
            yield return new WaitForSeconds(0.6f);
            Check(ultimateExecutions == 1 && gauge.IsFull && ultimateNumber.text == "100%" && !ultimate.CanBuffer,
                "an active Overclock blocks Q even with a full gauge");
            Set(gauge, "current", 0);
            double refreshedAt = Time.timeAsDouble;
            Check(buffs.TryApply(PlayerBuffId.Overclock) && Near(primary.SpeedMultiplier, 1.75f),
                "a separate grant refreshes Overclock without stacking its speed bonuses");
            while (Time.timeAsDouble < firstOverclockAt + 7.05d) yield return null;
            Check(Near(motor.MoveSpeed, 12.5f) && DamageResolver.Apply(chargeHit, chargeTarget) == 1 && gauge.Current == 0,
                "both charge sources remain blocked beyond the original expiration after a refresh");
            while (Time.timeAsDouble < refreshedAt + 6.95d) yield return null;
            Check(Near(motor.MoveSpeed, 12.5f) && gauge.Current == 0, "the refreshed duration lasts until its new expiration");
            while (Time.timeAsDouble < refreshedAt + 7.05d) yield return null;
            Check(Near(primary.SpeedMultiplier, 1.4f) && Near(motor.MoveSpeed, 10f) &&
                Near(stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier), 1.6f),
                "Overclock expiry restores all three augmented speeds");
            int passiveAfterExpiry = gauge.Current;
            Check(passiveAfterExpiry > 0 && passiveAfterExpiry < 15 &&
                DamageResolver.Apply(chargeHit, chargeTarget) == 1 && gauge.Current == passiveAfterExpiry + chargeHit.UltimateChargeOnHit,
                "passive and hit charge resume after expiry without banking points from the blocked interval");
            Set(gauge, "passiveChargePerSecond", 0);

            Set(gauge, "current", gauge.Max);
            typeof(PlayerUltimateGauge).GetMethod("ConsumeCharge", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(gauge, new object[] { Type.Missing });
            Check(gauge.Current == 0 && DamageResolver.Apply(chargeHit, chargeTarget) == 1 &&
                gauge.Current == chargeHit.UltimateChargeOnHit,
                "an instant ultimate spends the gauge and the next hit can charge immediately");
            Destroy(chargeTarget.gameObject);

            Position(10f);
            Set(gauge, "current", gauge.Max);
            Check(ultimate.TryStart(), "full gauge starts an execution-time requirement probe");
            stat.MaxUltimateGauge += 100;
            yield return new WaitForSeconds(ultimate.WindupTime + 0.05f);
            Check(ultimateExecutions == 1 && gauge.Current == 3000 && !gauge.IsFull,
                "a capacity increase during windup rejects execution without spending charge");
            stat.MaxUltimateGauge = 3000;
            Position(10f);
            Check(ultimate.CanBuffer && ultimate.CanStart && ultimate.TryStart(), "Ultimate without a ground requirement accepts airborne use");
            float height = input.transform.position.y;
            yield return new WaitForSeconds(0.15f);
            Check(!motor.CanMove && input.transform.position.y < height - 0.05f, "immobile airborne skill preserves gravity");
            Check(ultimate.Cancel() && motor.CanMove && gauge.IsFull, "cancelling windup releases the movement lock without spending charge");
            yield return null;

            Position(1.05f);
            var first = PlayerActionValidationUtility.AddAction<PlayerActionMovementProbe>(input.gameObject);
            var second = PlayerActionValidationUtility.AddAction<PlayerActionMovementProbe>(input.gameObject);
            Set(first, "canMove", false);
            Set(second, "canMove", false);
            Check(first.TryStart() && second.TryStart(), "unbound nonblocking actions accept concurrent requests");
            yield return null;
            yield return null;
            Check(first.Phase == ActionPhase.Active && second.Phase == ActionPhase.Active && !motor.CanMove,
                "movement restriction also covers Active actions without a delay lock or binding");
            first.Cancel();
            Check(!motor.CanMove, "cancelling one of two immobile actions preserves the other lock");
            second.Enabled = false;
            Check(motor.CanMove, "disabling the remaining action releases movement restriction");
            PlayerActionValidationUtility.RemoveAction(first);
            PlayerActionValidationUtility.RemoveAction(second);
            yield return null;

            // Skill acceptance retains the existing reload cancellation rule.
            while (Time.timeAsDouble < healedAt + 15.05d) yield return null;
            health.TryRestoreHealth(stat.MaxHealth);
            Set(combat, "currentAmmo", 29);
            Check(combat.TryReload() && combat.IsReloading, "partial magazine starts reload before First Aid");
            yield return null;
            Check(skill.TryStart() && !combat.IsReloading && combat.CurrentAmmo == 29,
                "First Aid can start after cooldown and cancels reload without refilling ammo");
            yield return new WaitForSeconds(1.6f);
            Check(health.HP == stat.MaxHealth && buffs.ExtraHealth == 0, "First Aid cannot exceed max HP or grant extra HP");
            health.TakeDamage(20, null);
            yield return new WaitForSeconds(0.55f);
            Check(health.HP > stat.MaxHealth - 20 && health.HP < stat.MaxHealth - 10,
                "healing missed at full HP is not banked for later damage");
            Check(ultimate.TryStart() && !motor.CanMove, "Ultimate can start again after cancellation");
            health.Dead();
            Check(motor.CanMove && gauge.IsFull, "death releases action-owned movement restriction without spending an interrupted cast");
        }

        private void Position(float height)
        {
            CharacterController body = input.GetComponent<CharacterController>();
            body.enabled = false;
            input.transform.position = new Vector3(0f, height, 0f);
            Set(motor, "verticalSpeed", 0f);
            body.enabled = true;
            Physics.SyncTransforms();
            body.Move(Vector3.down * 0.1f);
        }

        private float HorizontalDistance(Vector3 position)
            => Vector2.Distance(new Vector2(position.x, position.z), new Vector2(input.transform.position.x, input.transform.position.z));

        private void Update()
        {
            if (input == null) return;
            if (EditorApplication.timeSinceStartup - started > 90d)
            {
                Debug.LogError("Action restriction validation timed out.");
                PlayerActionRestrictionValidation.Finish(1);
            }
            SetInput("IsGameplayInputEnabled", input.isActiveAndEnabled && Time.timeScale > 0f);
            SetInput("Move", movement);
            SetInput("Look", Vector2.zero);
            foreach (string name in new[] { "PrimaryFire", "SecondaryFire", "Skill1", "Reload", "Dash" })
                SetInput(name, default(ButtonInputState));
            SetInput("Skill2", Snapshot((pressed & 1) != 0));
            SetInput("Ultimate", Snapshot((pressed & 2) != 0));
            SetInput("Jump", Snapshot((pressed & 4) != 0));
            pressed = 0;
        }

        private static bool Near(float value, float expected) => Mathf.Abs(value - expected) < 0.001f;
        private static void Set(object target, string field, object value) => PlayerActionValidationUtility.Set(target, field, value);
        private void SetInput(string name, object value) => typeof(PlayerInputReader).GetProperty(name).SetValue(input, value);
        private static ButtonInputState Snapshot(bool pressed)
            => (ButtonInputState)Activator.CreateInstance(typeof(ButtonInputState), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { pressed, pressed, false }, null);
        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks.Add(message);
        }
    }
}
