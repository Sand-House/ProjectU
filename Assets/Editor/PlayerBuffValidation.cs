using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class PlayerBuffValidation
    {
        private const string Running = "ProjectU.PlayerBuffValidation";

        static PlayerBuffValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("Player Buff Validation").AddComponent<PlayerBuffValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Player Buffs")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        internal static void Finish(int exitCode)
        {
            SessionState.SetBool(Running, false);
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            else EditorApplication.ExitPlaymode();
        }
    }

    public sealed class PlayerBuffValidationDriver : MonoBehaviour
    {
        private int checks;

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f;
            IEnumerator routine = Validate();
            while (true)
            {
                object step;
                try
                {
                    if (!routine.MoveNext()) break;
                    step = routine.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    PlayerBuffValidation.Finish(1);
                    yield break;
                }
                yield return step;
            }
            Debug.Log($"PLAYER BUFF VALIDATION PASSED: {checks} checks.");
            PlayerBuffValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            GameManager game = FindFirstObjectByType<GameManager>();
            PlayerMortal mortal = FindFirstObjectByType<PlayerMortal>();
            PlayerBuff buffs = mortal.GetComponent<PlayerBuff>();
            PlayerStat stat = mortal.GetComponent<PlayerStat>();
            PlayerCombat combat = mortal.GetComponent<PlayerCombat>();
            PlayerMotor motor = mortal.GetComponent<PlayerMotor>();
            var primary = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var hitscan = (HitscanAttack)primary.Attack;
            var gauge = mortal.GetComponent<PlayerUltimateGauge>();
            PlayerActionValidationUtility.Set(gauge, "passiveChargePerSecond", 0);
            EnemyValidationIsolation.DisableDemoEnemies();

            Check(buffs != null && !buffs.TryApply(1f, extraHealth: 1), "saved buff component rejects grants before combat");
            yield return null;
            Check(game.TryStartStage() && game.State == StageState.OnStage, "saved stage starts");
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (EnemyAI enemy in enemies) enemy.enabled = false;
            var enemyCombatant = enemies[0].GetComponent<Combatant>();
            var playerCombatant = mortal.GetComponent<Combatant>();
            CrowdControl cc = playerCombatant.CrowdControl;
            Check(cc != null && cc.ApplySlow(1.1f, 0.5f) == null && cc.ApplyStun(float.NaN) == null,
                "saved crowd control rejects invalid effects");
            float normalMove = motor.MoveSpeed, normalAttack = primary.SpeedMultiplier;
            CrowdControl.Effect timedSlow = cc.ApplySlow(0.7f, 0.7f, 0.15f);
            CrowdControl.Effect zoneSlow = cc.ApplySlow(0.5f, 0.5f);
            Check(timedSlow != null && zoneSlow != null && Near(motor.MoveSpeed, normalMove * 0.5f) &&
                Near(primary.SpeedMultiplier, normalAttack * 0.5f) && !enemyCombatant.CrowdControl.Remove(zoneSlow),
                "overlapping slow uses strongest multipliers and handles belong to their target");
            Check(cc.Remove(zoneSlow) && Near(motor.MoveSpeed, normalMove * 0.7f) &&
                Near(primary.SpeedMultiplier, normalAttack * 0.7f), "zone exit leaves the timed slow intact");
            Time.timeScale = 0f;
            for (int frame = 0; frame < 10; frame++) yield return null;
            Check(Near(motor.MoveSpeed, normalMove * 0.7f), "pause preserves timed slow");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.2f);
            Check(Near(motor.MoveSpeed, normalMove) && Near(primary.SpeedMultiplier, normalAttack), "timed slow expires and restores player speed");
            float savedWindup = primary.WindupTime;
            PlayerActionValidationUtility.Set(primary, "windupTime", 0.4f);
            int ammoBeforeStun = combat.CurrentAmmo;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "player attack begins before stun");
            yield return new WaitForSeconds(0.05f);
            CrowdControl.Effect attackSlow = cc.ApplySlow(1f, 0.5f);
            Check(Near(primary.TimingSpeedMultiplier, normalAttack * 0.5f), "slow rescales the ongoing windup");
            yield return new WaitForSeconds(0.4f);
            Check(primary.Phase == ActionPhase.Windup && combat.CurrentAmmo == ammoBeforeStun, "slowed windup has not executed at its original deadline");
            cc.ApplyStun(0.12f);
            Check(!primary.IsActive && !combat.TryStartAction(PlayerActionSlot.PrimaryFire) && !motor.CanMove && !motor.CanJump && !motor.CanDash &&
                playerCombatant.IsInteractionBlocked && combat.CurrentAmmo == ammoBeforeStun, "stun cancels attack and prevents movement, jump, dash and interaction");
            yield return new WaitForSeconds(0.15f);
            Check(!cc.IsStunned && motor.CanMove && Near(primary.SpeedMultiplier, normalAttack * 0.5f), "stun expires while independent slow remains");
            cc.Remove(attackSlow);
            PlayerActionValidationUtility.Set(primary, "windupTime", savedWindup);
            Check(Near(primary.SpeedMultiplier, normalAttack) && combat.CurrentAmmo == ammoBeforeStun, "cancelled attack spends no ammo and restored speed allows action");
            PlayerStamina stamina = mortal.GetComponent<PlayerStamina>();
            float staminaBeforeDash = stamina.Current;
            Check(motor.TryDash(mortal.transform.forward) && motor.IsDashing, "player can start a dash before stun");
            float staminaAfterDash = stamina.Current;
            cc.ApplyStun(0.1f);
            Check(!motor.IsDashing && !motor.CanDash && staminaAfterDash < staminaBeforeDash && Near(stamina.Current, staminaAfterDash),
                "stun cancels dash movement and retains the consumed stamina");
            yield return new WaitForSeconds(0.13f);
            Check(!cc.IsStunned && motor.CanMove, "stun after dash releases movement lock");
            stamina.Recover(stamina.Max);
            IEnumerator gaugeAttacks = ValidateGaugeAttacks(combat, primary, hitscan, playerCombatant, gauge);
            while (gaugeAttacks.MoveNext()) yield return gaugeAttacks.Current;
            ValidateGaugeCapacity(stat, gauge);
            Check(!buffs.TryApply(float.NaN, extraHealth: 10) && !buffs.TryApply(1f, extraHealth: -1) &&
                !buffs.TryApply(1f, new[] { new BuffStatChange(PlayerStatType.MaxHealth, 10f) }, 10) &&
                !buffs.TryApply(1f, extraHealth: 10, healingOverTime: -1) &&
                !buffs.TryApply(1f) && buffs.ExtraHealth == 0, "invalid grants cannot add partial effects");

            stat.MoveSpeed = 12f;
            var longEffect = new[] { new BuffStatChange(PlayerStatType.MoveSpeed, 2f) };
            Check(buffs.TryApply(30f, longEffect, 30), "long effect grants movement and extra health");
            longEffect[0] = new BuffStatChange(PlayerStatType.MoveSpeed, 50f);
            Check(buffs.TryApply(0.1f, new[] { new BuffStatChange(PlayerStatType.MoveSpeed, -1f) }, 10) &&
                buffs.TryApply(0.06f, new[] { new BuffStatChange(PlayerStatType.MoveSpeed, 2f) }),
                "a debuff and a second grant of the same bonus stack independently");
            Check(Near(motor.MoveSpeed, 15f) && stat.GetAugmentedValue(PlayerStatType.MoveSpeed) == 12d,
                "effective movement exceeds the card cap and the copied grant preserves its amount");

            int reportedDamage = -1;
            mortal.OnDamaged += (amount, attacker) => reportedDamage = amount;
            var absorbedHit = new DamageContext(enemyCombatant, hitscan.Data, damageMultiplier: 0f, flatDamage: 12f);
            int chargeBeforeIncomingHit = gauge.Current;
            mortal.IsInvincible = true;
            Check(DamageResolver.Apply(absorbedHit, playerCombatant) == 0 && buffs.ExtraHealth == 40 && reportedDamage == -1,
                "invincibility protects extra health");
            mortal.IsInvincible = false;
            Check(DamageResolver.Apply(absorbedHit, playerCombatant) == 12 && reportedDamage == 12 &&
                buffs.ExtraHealth == 28 && mortal.HP == stat.MaxHealth && gauge.Current == chargeBeforeIncomingHit,
                "an absorbed enemy hit counts as actual damage and cannot charge the player's ultimate");

            Time.timeScale = 0f;
            for (int i = 0; i < 8; i++) yield return null;
            Check(Near(motor.MoveSpeed, 15f), "pause freezes effect lifetimes");
            Time.timeScale = 1f;
            yield return new WaitForSeconds(0.11f);
            Check(Near(motor.MoveSpeed, 14f) && buffs.ExtraHealth == 28,
                "each short effect expires separately and the earliest extra health was used first");
            Check(buffs.TryApply(0.03f, extraHealth: 4), "extra-health-only grant succeeds");
            yield return new WaitForSeconds(0.05f);
            Check(buffs.ExtraHealth == 28 && mortal.HP == stat.MaxHealth, "expired extra health drops without hurting regular HP");
            Check(mortal.TakeDamage(40, null) == 40 && reportedDamage == 40 && buffs.ExtraHealth == 0 &&
                mortal.HP == stat.MaxHealth - 12 && Near(motor.MoveSpeed, 14f),
                "overflow damage crosses into regular HP while the linked stat effect stays active");
            Check(mortal.TryRestoreHealth(stat.MaxHealth) && buffs.ExtraHealth == 0, "regular recovery does not refill spent extra health");

            PlayerActionValidationUtility.Set(primary, "windupTime", 0.36f);
            PlayerActionValidationUtility.Set(primary, "recoveryTime", 0.3f);
            PlayerActionValidationUtility.Set(primary, "cooldown", 0.4f);
            var shotData = Instantiate(hitscan.Data);
            PlayerActionValidationUtility.Set(hitscan, "data", shotData);
            PlayerActionValidationUtility.Set(shotData, "spreadStartShot", 1);
            Vector3 origin = hitscan.Origin.position;
            Vector3 direction = (combat.GetAimPoint() - origin).normalized;
            var target = new GameObject("Buff validation target");
            target.transform.position = origin + direction * 4f;
            target.AddComponent<SphereCollider>().radius = 1.5f;
            Mortal targetHealth = target.AddComponent<Combatant>().Mortal;
            Physics.SyncTransforms();

            float recovery = 0f, cooldown = 0f;
            double firedAt = 0d;
            primary.OnExecuted += () =>
            {
                firedAt = Time.timeAsDouble;
                recovery = primary.RecoveryRemaining;
                cooldown = primary.CooldownRemaining;
            };
            Check(buffs.TryApply(0.1f, new[] { new BuffStatChange(PlayerStatType.AttackSpeed, 1f) }), "short attack speed grant succeeds");
            double requestedAt = Time.timeAsDouble;
            int chargeBeforeShot = gauge.Current;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "buffed primary fire enters windup");
            yield return new WaitForSeconds(0.11f);
            Check(primary.Phase == ActionPhase.Windup && Near(primary.SpeedMultiplier, 1f), "windup keeps its accepted duration after the speed buff expires");
            Check(buffs.TryApply(5f, new[] { new BuffStatChange(PlayerStatType.AttackMultiplier, 0.8f),
                new BuffStatChange(PlayerStatType.PrimaryFireSpreadOffset, 4f) }), "a buff can apply during windup");
            yield return new WaitForSeconds(0.10f);
            Check(firedAt - requestedAt >= 0.17d && firedAt - requestedAt <= 0.21d &&
                Near(recovery, 0.3f) && Near(cooldown, 0.4f), "windup uses acceptance speed and recovery and cooldown use execution speed");
            Check(targetHealth.HP == 64 && Near(hitscan.LastSpreadAngle, 7f), "execution-time buffs affect real hit damage and primary spread");
            Check(gauge.Current == chargeBeforeShot + shotData.UltimateChargeOnHit, "actual primary fire grants its fixed charge despite amplified damage");
            Destroy(target);

            yield return new WaitForSeconds(0.42f);
            Check(combat.TryReload(), "reload starts with a partially empty magazine");
            float remaining = combat.ReloadRemaining;
            Check(buffs.TryApply(5f, new[] { new BuffStatChange(PlayerStatType.ReloadSpeedMultiplier, 2f) }) &&
                Near(combat.ReloadRemaining, remaining / 3f), "active reload uses the new speed immediately");
            yield return null;
            Animator animator = mortal.GetComponentInChildren<Animator>();
            Check(Near(animator.GetFloat("ReloadSpeedMultiplier"), 3f), "reload animation uses the effective reload speed");
            Check(buffs.TryApply(5f, new[] { new BuffStatChange(PlayerStatType.AttackSpeed, -100f),
                new BuffStatChange(PlayerStatType.ReloadSpeedMultiplier, -100f) }) &&
                Near(primary.SpeedMultiplier, 0.01f) && Near(stat.GetEffectiveValue(PlayerStatType.ReloadSpeedMultiplier), 0.01f),
                "negative speed effects retain the computation minimum without using card limits");

            mortal.TakeDamage(10, null);
            Check(buffs.TryApply(30f, extraHealth: 20), "extra health is active before clearance");
            cc.ApplySlow(0.5f, 0.5f);
            bool clearedBeforeReward = false;
            int expectedChargeOnClear = gauge.Current;
            var finishingHit = new DamageContext(playerCombatant, shotData, flatDamage: 100000f);
            game.OnRewardRequested += _ => clearedBeforeReward = buffs.ExtraHealth == 0 &&
                buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f && primary.SpeedMultiplier == stat.AttackSpeed &&
                cc.MoveSpeedMultiplier == 1f && cc.AttackSpeedMultiplier == 1f &&
                mortal.HP == stat.MaxHealth && combat.CurrentAmmo == combat.MaxAmmo && gauge.Current == expectedChargeOnClear;
            for (int i = 0; i < 30 && game.State == StageState.OnStage; i++)
            {
                foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
                    if (DamageResolver.Apply(finishingHit, enemy.GetComponent<Combatant>()) > 0)
                        expectedChargeOnClear = Math.Min(gauge.Max, expectedChargeOnClear + finishingHit.UltimateChargeOnHit);
                yield return null;
            }
            Check(game.State == StageState.AfterStage && clearedBeforeReward && !buffs.TryApply(1f, extraHealth: 1),
                "clearance awards the finishing hits, removes effects and recovers regular resources before the reward request");
            Check(game.IsChoosingReward && game.TrySelectReward(game.PendingRewardId, game.RewardChoices[0]), "clearance offers a saved reward");
            for (int i = 0; i < 5 && game.State == StageState.AfterStage; i++) yield return null;
            Check(game.State == StageState.BeforeStage && expectedChargeOnClear > 0 && gauge.Current == expectedChargeOnClear,
                "the gauge retains charge through reward selection and preparation");
            Check(game.TryStartStage() && gauge.Current == expectedChargeOnClear && buffs.ExtraHealth == 0,
                "the next stage retains the ultimate gauge and starts with no prior buff");

            stat.MaxUltimateGauge = 3500;
            game.StopGame();
            Check(game.TryStartStage() && gauge.Current == 0 && gauge.Max == 3000,
                "a stopped run restarts with an empty gauge and its base capacity");
            Check(buffs.TryApply(30f, extraHealth: 5, healingOverTime: 300), "new battle accepts extra HP and healing");
            game.StopGame();
            Check(game.TryStartStage() && buffs.ExtraHealth == 0, "stop and restart discard active effects");
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
            mortal.TakeDamage(10, null);
            int injuredHealth = mortal.HP;
            yield return new WaitForSeconds(0.2f);
            Check(mortal.HP == injuredHealth, "healing installments do not carry into the next run");
            IEnumerator reapplication = ValidateNamedReapplication(buffs, mortal, stat.MaxHealth);
            while (reapplication.MoveNext()) yield return reapplication.Current;
            IEnumerator stageRecharge = ValidateUltimateStageRecharge(game, combat, buffs, gauge, hitscan.Data);
            while (stageRecharge.MoveNext()) yield return stageRecharge.Current;
            Check(buffs.TryApply(30f, extraHealth: 5), "another battle accepts new effects");
            buffs.enabled = false;
            buffs.enabled = true;
            Check(buffs.ExtraHealth == 0 && buffs.TryApply(30f, extraHealth: 5), "disabling clears active effects and re-enabling restores grants");
            mortal.Dead();
            Check(buffs.ExtraHealth == 0 && !buffs.TryApply(1f, extraHealth: 1), "death clears effects immediately and rejects new grants");
        }

        private IEnumerator ValidateUltimateStageRecharge(GameManager game, PlayerCombat combat, PlayerBuff buffs,
            PlayerUltimateGauge gauge, AttackDataBase attack)
        {
            var catalog = new SerializedObject(buffs).FindProperty("catalog").objectReferenceValue;
            var definitions = new SerializedObject(catalog).FindProperty("definitions");
            float duration = 0f;
            for (int i = 0; i < definitions.arraySize; i++)
            {
                var definition = definitions.GetArrayElementAtIndex(i);
                if (definition.FindPropertyRelative("id").intValue == (int)PlayerBuffId.Overclock)
                    duration = definition.FindPropertyRelative("durationSeconds").floatValue;
            }
            Check(duration > 0f, "the saved Overclock has a positive duration for the early-exit probes");

            game.StopGame();
            Check(game.TryStartStage(), "the Overclock clearance probe starts a fresh first stage");
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
            PlayerActionValidationUtility.Set(gauge, "passiveChargePerSecond", 100);
            var ultimate = combat.GetAction(PlayerActionSlot.Ultimate);
            double effectStartedAt = 0d;
            void RecordActivation() => effectStartedAt = Time.timeAsDouble;
            ultimate.OnExecuted += RecordActivation;
            PlayerActionValidationUtility.Set(gauge, "current", gauge.Max);
            Check(combat.TryStartAction(PlayerActionSlot.Ultimate), "the clearance probe casts the saved ultimate");
            yield return new WaitForSeconds(ultimate.WindupTime + 0.1f);
            Check(effectStartedAt > 0d && gauge.Current == 0 && buffs.GetStatModifier(PlayerStatType.MoveSpeed) > 0f,
                "Overclock is active and the gauge is spent before the stage clear");
            double naturalExpiry = effectStartedAt + duration;

            Combatant player = combat.GetComponent<Combatant>();
            var finishingHit = new DamageContext(player, attack, flatDamage: 100000f);
            int finishingHits = 0;
            for (int frame = 0; frame < 30 && game.State == StageState.OnStage; frame++)
            {
                foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
                    if (DamageResolver.Apply(finishingHit, enemy.GetComponent<Combatant>()) > 0) finishingHits++;
                yield return null;
            }
            Check(finishingHits > 0 && game.State == StageState.AfterStage && game.IsChoosingReward &&
                Time.timeAsDouble < naturalExpiry && gauge.Current == 0 && buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f,
                "finishing hits earn no charge during Overclock and clearance removes the effect before natural expiry");

            var probe = new GameObject("Stage ultimate charge target").AddComponent<Combatant>();
            var probeHit = new DamageContext(player, attack, damageMultiplier: 0f, flatDamage: 1f);
            yield return new WaitForSeconds(0.15f);
            Check(DamageResolver.Apply(probeHit, probe) == 1 && gauge.Current == 0,
                "neither passive time nor a damage result charges the gauge during rewards");
            Check(game.TrySelectReward(game.PendingRewardId, game.RewardChoices[0]), "the clearance probe selects a real reward");
            for (int frame = 0; frame < 5 && game.State == StageState.AfterStage; frame++) yield return null;
            yield return new WaitForSeconds(0.15f);
            Check(game.State == StageState.BeforeStage && DamageResolver.Apply(probeHit, probe) == 1 && gauge.Current == 0,
                "neither passive time nor a damage result charges the gauge during preparation");

            Check(game.TryStartStage() && game.CurrentStageIndex == 1 && Time.timeAsDouble < naturalExpiry &&
                buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f && gauge.Current == 0,
                "the next stage starts before the old duration would have expired with no lingering effect");
            foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) enemy.enabled = false;
            Check(DamageResolver.Apply(probeHit, probe) == 1 && gauge.Current == probeHit.UltimateChargeOnHit,
                "the first hit in the next stage immediately earns its full charge");
            yield return new WaitForSeconds(0.15f);
            Check(Time.timeAsDouble < naturalExpiry && gauge.Current > probeHit.UltimateChargeOnHit,
                "passive charge also resumes before the original expiration");

            PlayerActionValidationUtility.Set(gauge, "current", gauge.Max);
            Check(combat.TryStartAction(PlayerActionSlot.Ultimate), "the stop probe casts Overclock again in the next stage");
            yield return new WaitForSeconds(ultimate.WindupTime + 0.1f);
            Check(gauge.Current == 0 && buffs.GetStatModifier(PlayerStatType.MoveSpeed) > 0f,
                "a renewed Overclock is active when the run is stopped");
            naturalExpiry = effectStartedAt + duration;
            ultimate.OnExecuted -= RecordActivation;
            game.StopGame();
            yield return new WaitForSeconds(0.15f);
            Check(game.Result == GameResult.Stopped && game.State == StageState.BeforeStage && gauge.Current == 0 &&
                buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f, "stopping an active Overclock clears the effect and halts charge");
            Check(game.TryStartStage() && game.CurrentStageIndex == 0 && gauge.Current == 0 &&
                Time.timeAsDouble < naturalExpiry && DamageResolver.Apply(probeHit, probe) == 1 &&
                gauge.Current == probeHit.UltimateChargeOnHit, "a fresh run can charge immediately after aborting an active Overclock");
            PlayerActionValidationUtility.Set(gauge, "passiveChargePerSecond", 0);
            Destroy(probe.gameObject);
        }

        private IEnumerator ValidateGaugeAttacks(PlayerCombat combat, PlayerAttackActionBase primary, HitscanAttack hitscan,
            Combatant player, PlayerUltimateGauge gauge)
        {
            Vector3 origin = hitscan.Origin.position;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = origin + (combat.GetAimPoint() - origin).normalized * 3f;
            Physics.SyncTransforms();
            Check(primary.TryStart(), "primary fire starts against solid geometry");
            yield return new WaitForSeconds(primary.WindupTime + primary.RecoveryTime + 0.05f);
            Check(Vector3.Distance(hitscan.LastShotEndPoint, wall.transform.position) < 1.5f && gauge.Current == 0,
                "a shot stopped by a wall earns zero charge");
            Destroy(wall);

            var skill = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.Skill1);
            var launcher = (ProjectileAttack)skill.Attack;
            var data = Instantiate(launcher.Data);
            PlayerActionValidationUtility.Set(launcher, "data", data);
            int charge = data.UltimateChargeOnHit;
            PlayerActionValidationUtility.Set(data, "lifetime", 0.2f);
            Check(charge > 0 && skill.TryStart(), "saved E starts a grenade with its own positive charge award");
            yield return new WaitForSeconds(skill.WindupTime + 0.1f);
            var grenade = (ProjectileGrenade)launcher.LastProjectile;
            Check(grenade != null && grenade.IsActive && gauge.Current == 0, "projectile launch alone earns zero charge");
            var blast = new Vector3(180f, 20f, 0f);
            var body = grenade.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            body.position = blast;
            grenade.transform.position = blast;
            grenade.GetComponent<SphereCollider>().enabled = false;
            Combatant first = CreateGaugeTarget(blast + Vector3.right);
            first.gameObject.AddComponent<BoxCollider>();
            Combatant second = CreateGaugeTarget(blast + Vector3.left);
            Combatant immune = CreateGaugeTarget(blast + Vector3.forward);
            immune.Mortal.IsInvincible = true;
            Physics.SyncTransforms();
            PlayerActionValidationUtility.Set(data, "ultimateChargeOnHit", charge + 100);
            PlayerActionValidationUtility.Set(data, "lifetime", 2.5f);
            yield return new WaitForSeconds(skill.RecoveryTime + 0.3f);
            Check(first.Mortal.HP == 40 && second.Mortal.HP == 40 && immune.Mortal.HP == 100 && gauge.Current == 2 * charge,
                "the grenade awards its launch-time charge once per damaged enemy and skips immune targets");

            var zeroDamage = new DamageContext(player, data, damageMultiplier: 0f);
            immune.Mortal.IsInvincible = false;
            Check(DamageResolver.Apply(zeroDamage, immune) == 0 && gauge.Current == 2 * charge,
                "zero damage earns no charge even against a vulnerable enemy");
            Destroy(first.gameObject);
            Destroy(second.gameObject);
            Destroy(immune.gameObject);
        }

        private static Combatant CreateGaugeTarget(Vector3 position)
        {
            var target = new GameObject("Ultimate charge target");
            target.transform.position = position;
            target.AddComponent<SphereCollider>();
            return target.AddComponent<Combatant>();
        }

        private void ValidateGaugeCapacity(PlayerStat stat, PlayerUltimateGauge gauge)
        {
            var card = ScriptableObject.CreateInstance<StatAugmentation>();
            var cardSettings = new SerializedObject(card);
            var changes = cardSettings.FindProperty("changes");
            changes.arraySize = 1;
            var change = changes.GetArrayElementAtIndex(0);
            change.FindPropertyRelative("stat").enumValueIndex = (int)PlayerStatType.MaxUltimateGauge;
            var amount = change.FindPropertyRelative("amount");
            int charge = gauge.Current;
            const int reducedCapacity = 30;
            int originalCapacity = gauge.Max;
            amount.floatValue = reducedCapacity - originalCapacity;
            cardSettings.ApplyModifiedPropertiesWithoutUndo();
            card.Apply(stat.gameObject);
            Check(charge > reducedCapacity && gauge.Max == reducedCapacity && gauge.Current == reducedCapacity && gauge.IsFull,
                "a capacity card clamps saved charge to the lower integer maximum");
            cardSettings.Update();
            amount.floatValue = originalCapacity - reducedCapacity;
            cardSettings.ApplyModifiedPropertiesWithoutUndo();
            card.Apply(stat.gameObject);
            Check(gauge.Max == originalCapacity && gauge.Current == reducedCapacity && !gauge.IsFull,
                "a capacity increase preserves points without refilling or recovering excess charge");
            Destroy(card);
        }

        private IEnumerator ValidateNamedReapplication(PlayerBuff buffs, PlayerMortal mortal, int maxHealth)
        {
            var playerSettings = new SerializedObject(buffs);
            var catalogField = playerSettings.FindProperty("catalog");
            var savedCatalog = catalogField.objectReferenceValue as PlayerBuffCatalog;
            Check(savedCatalog != null && AssetDatabase.GetAssetPath(savedCatalog) == "Assets/Data/Buffs/PlayerBuffs.asset",
                "saved player references the buff catalog asset");
            Check(!buffs.TryApply(PlayerBuffId.None) && !buffs.TryApply((PlayerBuffId)int.MaxValue),
                "named applications require a registered buff ID");

            var testCatalog = ScriptableObject.CreateInstance<PlayerBuffCatalog>();
            var catalogSettings = new SerializedObject(testCatalog);
            var definitions = catalogSettings.FindProperty("definitions");
            definitions.arraySize = 2;
            for (int i = 0; i < definitions.arraySize; i++)
            {
                var definition = definitions.GetArrayElementAtIndex(i);
                definition.FindPropertyRelative("id").enumValueIndex = (int)PlayerBuffId.FirstAid;
                definition.FindPropertyRelative("durationSeconds").floatValue = 0.6f;
                definition.FindPropertyRelative("canStack").boolValue = i == 1;
                definition.FindPropertyRelative("extraHealth").intValue = 10;
                definition.FindPropertyRelative("healingOverTime").intValue = 12;
                var changes = definition.FindPropertyRelative("statChanges");
                changes.arraySize = 1;
                var change = changes.GetArrayElementAtIndex(0);
                change.FindPropertyRelative("stat").enumValueIndex = (int)PlayerStatType.MoveSpeed;
                change.FindPropertyRelative("amount").floatValue = 2f;
            }
            catalogSettings.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                catalogField.objectReferenceValue = testCatalog;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                Check(!buffs.TryApply(PlayerBuffId.FirstAid) && !buffs.TryApply(PlayerBuffId.Overclock) && buffs.ExtraHealth == 0,
                    "duplicate and absent catalog IDs cannot apply effects");
                definitions.GetArrayElementAtIndex(1).FindPropertyRelative("id").enumValueIndex = (int)PlayerBuffId.Overclock;
                catalogSettings.ApplyModifiedPropertiesWithoutUndo();

                mortal.TryRestoreHealth(maxHealth);
                mortal.TakeDamage(50, null);
                int injuredHealth = mortal.HP;
                Check(buffs.TryApply(PlayerBuffId.FirstAid), "refresh-only buff grants one set of effects");
                yield return new WaitForSeconds(0.3f);
                int partiallyHealed = mortal.HP;
                Check(partiallyHealed > injuredHealth && partiallyHealed < injuredHealth + 12 &&
                    mortal.TakeDamage(7, null) == 7 && mortal.HP == partiallyHealed && buffs.ExtraHealth == 3,
                    "refresh-only fixture has spent additional HP and partially healed");
                Check(buffs.TryApply(PlayerBuffId.FirstAid) && buffs.ExtraHealth == 3 && mortal.HP == partiallyHealed &&
                    Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 2f),
                    "refresh preserves all effect amounts, extra HP spent and healing progress");
                yield return new WaitForSeconds(0.35f);
                Check(Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 2f) && buffs.ExtraHealth == 3 &&
                    mortal.HP == injuredHealth + 12, "refreshed effects outlast the original expiry and healing finishes on schedule");
                yield return new WaitForSeconds(0.3f);
                Check(buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f && buffs.ExtraHealth == 0 &&
                    mortal.HP == injuredHealth + 12, "refresh-only effects end at the new expiry with no repeat healing");

                mortal.TryRestoreHealth(maxHealth);
                mortal.TakeDamage(50, null);
                injuredHealth = mortal.HP;
                Check(buffs.TryApply(PlayerBuffId.Overclock), "stacking buff starts with a single application");
                yield return new WaitForSeconds(0.3f);
                mortal.TakeDamage(7, null);
                Check(buffs.TryApply(PlayerBuffId.Overclock) && Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 4f) &&
                    buffs.ExtraHealth == 13, "reapplication adds one stack and preserves damage to the first shield");
                yield return new WaitForSeconds(0.35f);
                Check(Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 4f) && buffs.ExtraHealth == 13,
                    "both stacks remain active past the first expiry");
                yield return new WaitForSeconds(0.3f);
                Check(buffs.GetStatModifier(PlayerStatType.MoveSpeed) == 0f && buffs.ExtraHealth == 0 &&
                    mortal.HP == injuredHealth + 24, "both stacks share one expiry and each delivers its own healing");

                Check(buffs.TryApply(PlayerBuffId.Overclock) && Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 2f) &&
                    buffs.TryApply(PlayerBuffId.FirstAid) && Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 4f) &&
                    buffs.TryApply(PlayerBuffId.FirstAid) && Near(buffs.GetStatModifier(PlayerStatType.MoveSpeed), 4f),
                    "expired stacks start fresh and different buff IDs can contribute to the same stat");
            }
            finally
            {
                playerSettings.Update();
                catalogField.objectReferenceValue = savedCatalog;
                playerSettings.ApplyModifiedPropertiesWithoutUndo();
                Destroy(testCatalog);
            }
        }

        private void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }

        private static bool Near(float actual, float expected) => Mathf.Abs(actual - expected) < 0.01f;
    }
}
