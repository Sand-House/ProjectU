using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class SfxValidation
    {
        private const string Running = "ProjectU.SfxValidation";

        static SfxValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Running, false))
                    new GameObject("SFX Validation Driver").AddComponent<SfxValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate SFX")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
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

    public sealed class SfxValidationDriver : MonoBehaviour
    {
        private SfxPlayer playback;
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
                    SfxValidation.Finish(1);
                    yield break;
                }
                yield return step;
            }
            Debug.Log($"SFX VALIDATION PASSED: {checks} checks.");
            SfxValidation.Finish(0);
        }

        private IEnumerator Validate()
        {
            playback = FindFirstObjectByType<SfxPlayer>();
            SoilderSfx sounds = FindFirstObjectByType<SoilderSfx>();
            var combat = sounds.GetComponent<PlayerCombat>();
            var motor = sounds.GetComponent<PlayerMotor>();
            var player = sounds.GetComponent<Combatant>();
            var game = FindFirstObjectByType<GameManager>();
            sounds.GetComponent<PlayerController>().enabled = false;
            Check(playback != null && FindFirstObjectByType<AudioListener>() != null, "saved scene playback and listener");
            Check(Asset<GameObject>("Prefabs/Enemies/Striker.prefab").GetComponent<EnemySfx>() != null &&
                Asset<GameObject>("Prefabs/Enemies/Gunner.prefab").GetComponent<EnemySfx>() != null,
                "both saved enemy variants inherit audio fields");
            SfxPlayer.Play2D(null);
            SfxPlayer.Play3D(null, Vector3.one);
            Check(playback.GetComponentsInChildren<AudioSource>().Length == 0, "null clip has no playback or allocation");

            var primary = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var rifleData = Instantiate((HitscanAttackData)primary.Attack.Data);
            var rifle = Assign(rifleData, "executionSfx");
            PlayerActionValidationUtility.Set(primary.Attack, "data", rifleData);
            bool riflePlayedAtAttackEvent = false;
            primary.Attack.OnExecuted += () => riflePlayedAtAttackEvent = Voice(rifle, false) != null;
            var reloadAction = combat.GetAction(PlayerActionSlot.Reload);
            var remove = Assign(reloadAction, "magazineRemove");
            var insert = Assign(reloadAction, "magazineInsert");
            var reloadComplete = Assign(reloadAction, "reloadComplete");
            var aimAction = combat.GetAction(PlayerActionSlot.SecondaryFire);
            var aimIn = Assign(aimAction, "adsEnter");
            var aimOut = Assign(aimAction, "adsExit");
            var footsteps = Assign(sounds, "footstep");
            var jump = Assign(sounds, "jump");
            var land = Assign(sounds, "landing");
            var dash = Assign(combat.GetAction(PlayerActionSlot.Dash), "dashSfx");
            var firstAid = Assign(combat.GetAction(PlayerActionSlot.Skill2), "firstAid");
            var ultimateAction = combat.GetAction(PlayerActionSlot.Ultimate);
            var ultimate = Assign(ultimateAction, "overclockActivate");
            var ultimateEnd = Assign(ultimateAction, "overclockEnd");
            var hit = Assign(sounds, "hitConfirmed");
            var critical = Assign(sounds, "criticalHitConfirmed");
            var kill = Assign(sounds, "killConfirmed");
            var damaged = Assign(sounds, "damaged");
            var death = Assign(sounds, "death");

            yield return null;
            Check(game.TryStartStage(), "saved stage starts");
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (EnemyAI enemy in enemies) enemy.enabled = false;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "real fire action accepts");
            yield return new WaitForSeconds(0.35f);
            Check(riflePlayedAtAttackEvent && Voice(rifle, false) != null && combat.CurrentAmmo == combat.MaxAmmo - 1,
                "AttackBase executes the 2D sound before publishing its own attack event");

            // A different player action and attack component can reuse the exact attack asset.
            var otherPlayer = new GameObject("Alternate Player Attack Fixture");
            otherPlayer.transform.position = Vector3.one * 1000f;
            var otherAttack = otherPlayer.AddComponent<HitscanAttack>();
            otherPlayer.GetComponent<Combatant>().Faction = Faction.Player;
            var otherAction = otherPlayer.AddComponent<PlayerActionAttackProbe>();
            otherAction.ActionSlot = PlayerActionSlot.PrimaryFire;
            PlayerActionValidationUtility.Set(otherAttack, "data", rifleData);
            PlayerActionValidationUtility.Set(otherAttack, "origin", otherPlayer.transform);
            PlayerActionValidationUtility.Set(otherAction, "attack", otherAttack);
            int rifleVoices = playback.GetComponentsInChildren<AudioSource>().Count(source => source.clip == rifle);
            Check(otherAttack.Data == primary.Attack.Data && otherPlayer.GetComponent<SoilderSfx>() == null &&
                otherAction.TryStart(), "another player action accepts the shared attack without SoilderSfx");
            yield return new WaitForSeconds(0.05f);
            Check(playback.GetComponentsInChildren<AudioSource>().Count(source => source.clip == rifle && source.spatialBlend == 0f) > rifleVoices,
                "shared attack data plays the same 2D execution sound on another player");

            // The same executor and data can run behind an enemy action with an independent windup.
            var otherEnemy = new GameObject("Enemy Hitscan SFX Fixture");
            otherEnemy.transform.position = otherPlayer.transform.position + Vector3.back * 3f;
            var enemyHitscan = otherEnemy.AddComponent<HitscanAttack>();
            otherEnemy.GetComponent<Combatant>().Faction = Faction.Enemy;
            var enemyHitscanAction = otherEnemy.AddComponent<EnemyAttackAction>();
            PlayerActionValidationUtility.Set(enemyHitscan, "data", rifleData);
            PlayerActionValidationUtility.Set(enemyHitscan, "origin", otherEnemy.transform);
            PlayerActionValidationUtility.Set(enemyHitscanAction, "attack", enemyHitscan);
            PlayerActionValidationUtility.Set(enemyHitscanAction, "windupTime", 0.15f);
            var enemyHitscanPrepare = Assign(enemyHitscanAction, "preparationSfx");
            var alternateTarget = otherPlayer.GetComponent<Combatant>();
            Check(enemyHitscanAction.TryStartFor(alternateTarget) && otherEnemy.GetComponent<EnemySfx>() == null &&
                Voice(enemyHitscanPrepare, true) != null && Voice(rifle, true) == null,
                "enemy action owns its independent preparation sound with the same hitscan attack data");
            enemyHitscan.enabled = false;
            yield return new WaitForSeconds(0.2f);
            Check(Voice(rifle, true) == null && !Voice(enemyHitscanPrepare, true).isPlaying,
                "failed execution stops preparation and emits no attack sound");
            enemyHitscan.enabled = true;
            bool enemyRiflePlayedAtAttackEvent = false;
            enemyHitscan.OnExecuted += () => enemyRiflePlayedAtAttackEvent = Voice(rifle, true) != null;
            Check(enemyHitscanAction.TryStartFor(alternateTarget), "enemy hitscan restarts after failed windup");
            yield return new WaitForSeconds(0.2f);
            Check(enemyRiflePlayedAtAttackEvent && Voice(rifle, true) != null &&
                (Voice(rifle, true).transform.position - enemyHitscan.LastAttackPosition).sqrMagnitude < 0.01f,
                "shared attack data plays 3D at the enemy attack origin before the attack event");
            Destroy(otherEnemy);
            Destroy(otherPlayer);

            Check(combat.TryReload(), "reload accepts");
            yield return new WaitForSeconds(1.4f);
            Check(Voice(remove, false) != null && Voice(insert, false) == null, "magazine extraction progress plays once");
            Check(combat.CancelReload(), "in-progress reload cancels");
            yield return new WaitForSeconds(0.1f);
            Check(Voice(insert, false) == null && Voice(reloadComplete, false) == null, "cancelled reload has no insertion or completion");
            Check(combat.TryReload(), "reload restarts");
            yield return new WaitForSeconds(3.5f);
            Check(Voice(insert, false) != null && Voice(reloadComplete, false) != null && combat.CurrentAmmo == combat.MaxAmmo,
                "successful reload inserts and completes in 2D");

            Check(combat.TryStartAction(PlayerActionSlot.SecondaryFire), "ADS accepts");
            yield return new WaitForSeconds(0.05f);
            Check(Voice(aimIn, false) != null, "ADS enter uses 2D");
            combat.GetAction(PlayerActionSlot.SecondaryFire).Release();
            yield return new WaitForSeconds(0.05f);
            Check(Voice(aimOut, false) != null, "ADS release uses 2D");

            for (int frame = 0; frame < 35; frame++)
            {
                motor.SetMoveCommand(Vector3.right, 0f);
                yield return null;
            }
            Check(Voice(footsteps, false) != null, "real grounded movement plays footsteps");
            motor.RequestJump();
            yield return new WaitForSeconds(0.1f);
            Check(Voice(jump, false) != null && !motor.IsGrounded, "executed jump plays 2D");
            yield return new WaitForSeconds(0.8f);
            Check(Voice(land, false) != null && motor.IsGrounded, "real landing plays 2D");
            Check(motor.TryDash(Vector3.left), "dash accepts");
            yield return new WaitForSeconds(0.6f);
            Check(Voice(dash, false) != null, "executed dash plays 2D");

            var victim = enemies.First(enemy => enemy.GetComponent<Mortal>().HP >= 80).GetComponent<Combatant>();
            var context = new DamageContext(player, rifleData);
            Check(DamageResolver.Apply(context, victim) > 0, "ordinary damage resolves");
            yield return new WaitForSeconds(0.05f);
            Check(Voice(hit, false) != null, "ordinary hit confirmation is 2D");
            Check(DamageResolver.Apply(context, victim, true) > 0, "critical damage resolves");
            yield return new WaitForSeconds(0.05f);
            Check(Voice(critical, false) != null, "critical hit confirmation is 2D");
            while (victim.IsAlive) DamageResolver.Apply(context, victim);
            yield return new WaitForSeconds(0.05f);
            Check(Voice(kill, false) != null, "hostile lethal damage confirms kill in 2D");

            player.Mortal.TakeDamage(10, victim.gameObject);
            Check(Voice(damaged, false) != null, "actual player damage plays 2D");
            Check(combat.TryStartAction(PlayerActionSlot.Skill2), "first aid accepts");
            Check(Voice(firstAid, false) == null, "first aid silent during windup");
            yield return new WaitForSeconds(1.3f);
            Check(Voice(firstAid, false) != null, "first aid plays at effect execution");
            var gauge = player.GetComponent<PlayerUltimateGauge>();
            PlayerActionValidationUtility.Set(gauge, "current", gauge.Max);
            Check(combat.TryStartAction(PlayerActionSlot.Ultimate), "charged ultimate accepts");
            yield return new WaitForSeconds(0.8f);
            Check(Voice(ultimate, false) != null, "overclock effect activation plays 2D");
            ultimateAction.enabled = false;
            yield return new WaitForSeconds(6.7f);
            Check(Voice(ultimateEnd, false) != null, "actual overclock expiration plays 2D even if the original action was disabled");
            ultimateAction.enabled = true;

            var grenadeAction = (SoilderSkill1Action)combat.GetAction(PlayerActionSlot.Skill1);
            var grenadeAttack = (ProjectileAttack)grenadeAction.Attack;
            var grenadeData = Instantiate((ProjectileAttackData)grenadeAttack.Data);
            var grenadeThrow = Assign(grenadeData, "executionSfx");
            var explosion = Assign(grenadeData, "impactSfx");
            var empData = Instantiate(Asset<ProjectileAttackData>("Data/Attacks/SoldierEmpGrenadeAttack.asset"));
            var empThrow = Assign(empData, "executionSfx");
            var empExplosion = Assign(empData, "impactSfx");
            PlayerActionValidationUtility.Set(grenadeAttack, "data", grenadeData);
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "grenade action accepts");
            yield return new WaitForSeconds(0.1f);
            var grenade = (ProjectileGrenade)grenadeAttack.LastProjectile;
            Check(Voice(grenadeThrow, false) != null && grenade.AttackInfo.ImpactSfx == explosion,
                "real throw is 2D and launch snapshot preserves explosion clip through modifier");
            var bounce = Assign(grenade, "bounceSfx");
            grenade.transform.position = motor.transform.position + new Vector3(4f, 2f, 0f);
            grenade.GetComponent<Rigidbody>().linearVelocity = Vector3.down * 6f;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.4f);
            Check(Voice(bounce, true) != null, "grenade physical bounce plays 3D");
            PlayerActionValidationUtility.Set(grenadeAttack, "data", empData);
            yield return new WaitForSeconds(2.4f);
            Check(!grenade.IsActive && Voice(explosion, true) != null && Voice(empExplosion, true) == null,
                "in-flight normal grenade retains its own 3D explosion after data changes and despawn");
            yield return new WaitForSeconds(3.3f);
            Check(combat.TryStartAction(PlayerActionSlot.Skill1), "EMP throw accepts");
            yield return new WaitForSeconds(0.1f);
            Check(grenadeAttack.LastProjectile.AttackInfo.ImpactSfx == empExplosion && Voice(empThrow, false) != null,
                "EMP uses both execution and impact clips from the replacement attack asset");
            yield return new WaitForSeconds(2.7f);
            Check(Voice(empExplosion, true) != null, "EMP detonation plays its own 3D sound");

            // Configure an inactive test instance before its first Land state. No prefab asset is edited.
            var inactiveParent = new GameObject("Inactive Striker SFX Fixture");
            inactiveParent.SetActive(false);
            Vector3 strikerPosition = motor.transform.position + Vector3.back * 1.4f;
            var strikerObject = Instantiate(Asset<GameObject>("Prefabs/Enemies/Striker.prefab"),
                strikerPosition, Quaternion.identity, inactiveParent.transform);
            var striker = strikerObject.GetComponent<EnemyAI>();
            var strikerAudio = strikerObject.GetComponent<EnemySfx>();
            var strikerLanding = Assign(strikerAudio, "landing");
            var strikerAttack = striker.GetComponent<EnemyMeleeAttack>();
            var strikerPrepare = Assign(strikerAttack, "preparationSfx");
            var strikerDeath = Assign(strikerAudio, "death");
            inactiveParent.SetActive(true);
            var strikerData = Instantiate((MeleeAttackData)strikerAttack.Attack.Data);
            var strikerSlash = Assign(strikerData, "executionSfx");
            PlayerActionValidationUtility.Set(strikerAttack.Attack, "data", strikerData);
            Check(striker.State == EnemyState.Land && Voice(strikerLanding, true) != null &&
                (Voice(strikerLanding, true).transform.position - striker.transform.position).sqrMagnitude < 0.01f,
                "first enemy Land state plays 3D at spawn location");
            yield return new WaitForSeconds(1.4f);
            striker.AcquireTarget(player);
            Check(strikerAttack.Phase == ActionPhase.Windup || strikerAttack.TryStartFor(player), "Striker windup accepts");
            Check(Voice(strikerPrepare, true) != null && Voice(strikerSlash, true) == null, "Striker preparation is 3D");
            yield return new WaitForSeconds(0.75f);
            Check(Voice(strikerSlash, true) != null && Voice(strikerSlash, false) == null, "Striker melee execution is 3D");
            striker.GetComponent<Mortal>().Dead();
            Check(Voice(strikerDeath, true) != null, "Striker death is 3D");
            yield return new WaitForSeconds(3.3f);
            Check(!strikerObject.activeSelf && Voice(strikerDeath, true) != null, "death voice survives enemy deactivation");

            var gunner = enemies.First(enemy => enemy != null && enemy.GetComponent<Mortal>().HP > 0 &&
                enemy.GetComponent<EnemyProjectileAttack>().enabled);
            var gunnerAudio = gunner.GetComponent<EnemySfx>();
            var gunnerDeath = Assign(gunnerAudio, "death");
            var gunnerAttack = gunner.GetComponent<EnemyProjectileAttack>();
            var preparation = Assign(gunnerAttack, "preparationSfx");
            var gunnerProjectile = (ProjectileAttack)gunnerAttack.Attack;
            var gunnerData = Instantiate((ProjectileAttackData)gunnerProjectile.Data);
            var impact = Assign(gunnerData, "impactSfx");
            var gunnerFire = Assign(gunnerData, "executionSfx");
            PlayerActionValidationUtility.Set(gunnerProjectile, "data", gunnerData);
            Vector3 gunnerPosition = motor.transform.position + Vector3.forward * 5f;
            Check(gunner.Motor.Agent.Warp(gunnerPosition), "Gunner moves to attack test position");
            gunner.transform.LookAt(new Vector3(motor.transform.position.x, gunner.transform.position.y, motor.transform.position.z));
            gunner.enabled = true;
            gunner.AcquireTarget(player);
            Check(gunnerAttack.TryStartFor(player), "Gunner windup accepts");
            Check(Voice(preparation, true) != null && Voice(gunnerFire, true) == null, "only 3D preparation plays before attack");
            Check(gunnerAttack.Cancel(), "windup cancels");
            Check(!Voice(preparation, true).isPlaying, "cancelled preparation stops");
            Check(gunnerAttack.TryStartFor(player), "Gunner windup restarts");
            yield return new WaitForSeconds(0.8f);
            Check(Voice(gunnerFire, true) != null && Voice(gunnerFire, false) == null &&
                playback.GetComponentsInChildren<AudioSource>().Count(source => source.clip == gunnerFire) == 1 &&
                (Voice(gunnerFire, true).transform.position - gunnerProjectile.LastAttackPosition).sqrMagnitude < 0.01f,
                "Gunner attack data emits one spatial shot at its actual execution origin");
            gunner.enabled = false;
            yield return new WaitForSeconds(0.9f);
            Check(Voice(impact, true) != null, "Gunner projectile collision plays 3D");
            Vector3 deathPosition = gunner.transform.position;
            gunner.GetComponent<Mortal>().Dead();
            Check((Voice(gunnerDeath, true).transform.position - deathPosition).sqrMagnitude < 0.01f, "enemy death is spatial at its location");

            player.Mortal.Dead();
            yield return new WaitForSecondsRealtime(0.05f);
            Check(Voice(death, false) != null && game.Result == GameResult.Lost, "player death plays 2D on actual loss");
        }

        private AudioClip Assign(UnityEngine.Object target, string field)
        {
            AudioClip clip = AudioClip.Create(target.name + " " + field, 160000, 1, 8000, false);
            PlayerActionValidationUtility.Set(target, field, clip);
            return clip;
        }

        private AudioSource Voice(AudioClip clip, bool spatial) => playback.GetComponentsInChildren<AudioSource>()
            .FirstOrDefault(source => source.clip == clip && Mathf.Approximately(source.spatialBlend, spatial ? 1f : 0f));

        private static T Asset<T>(string path) where T : UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>("Assets/" + path);

        private void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("SFX validation failed: " + description);
            checks++;
            Debug.Log("SFX OK: " + description);
        }
    }
}
