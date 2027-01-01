using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    public sealed class SfxFootstepEventProbe : MonoBehaviour
    {
        private readonly Dictionary<string, int> countsByClip = new Dictionary<string, int>();
        public int Count { get; private set; }
        public int CountFor(string clipName) => countsByClip.TryGetValue(clipName, out int count) ? count : 0;

        public void OnFootstep(AnimationEvent animationEvent)
        {
            if (!animationEvent.isFiredByAnimator) return;
            Count++;
            string clipName = animationEvent.animatorClipInfo.clip.name;
            countsByClip[clipName] = CountFor(clipName) + 1;
        }
    }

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
            SoldierSfx sounds = FindFirstObjectByType<SoldierSfx>();
            var combat = sounds.GetComponent<PlayerCombat>();
            var motor = sounds.GetComponent<PlayerMotor>();
            var player = sounds.GetComponent<Combatant>();
            var game = FindFirstObjectByType<GameManager>();
            sounds.GetComponent<PlayerController>().enabled = false;
            Check(playback != null && FindFirstObjectByType<AudioListener>() != null, "saved scene playback and listener");
            Check(Asset<GameObject>("Prefabs/Enemies/Striker.prefab").GetComponent<EnemySfx>() != null &&
                Asset<GameObject>("Prefabs/Enemies/Gunner.prefab").GetComponent<EnemySfx>() != null,
                "both saved enemy variants inherit audio fields");
            AudioClip[] footsteps = ValidateSavedClips(sounds, combat);
            var animator = sounds.GetComponentInChildren<Animator>();
            Check(animator.GetComponent<SoldierFootstepEvents>() != null, "saved Animator has its footstep event receiver");
            ValidateFootstepEvents(animator);
            SfxPlayer.Play2D(null);
            SfxPlayer.Play3D(null, Vector3.one);
            Check(playback.GetComponentsInChildren<AudioSource>().Length == 0, "null clip has no playback or allocation");
            ValidateVolumeSettings();

            var primary = (PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire);
            var rifleData = Instantiate((HitscanAttackData)primary.Attack.Data);
            var rifle = rifleData.ExecutionSfx;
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
            var jump = Assign(sounds, "jump");
            var land = Assign(sounds, "landing");
            var dash = Assign(combat.GetAction(PlayerActionSlot.Dash), "dashSfx");
            var firstAid = Assign(combat.GetAction(PlayerActionSlot.Skill2), "firstAid");
            var ultimateAction = combat.GetAction(PlayerActionSlot.Ultimate);
            var ultimate = Assign(ultimateAction, "overclockActivate");
            var ultimateEnd = Assign(ultimateAction, "overclockEnd");
            var hit = CheckField(sounds, "hitConfirmed", "PlayerHitConfirm");
            CheckField(FindFirstObjectByType<SettingsPanel>(FindObjectsInactive.Include), "clickSound", "PlayerHitConfirm");
            Check(Asset<AudioClip>("Sound/HitConfirmed.wav") == null, "the old hit confirmation asset was removed");
            var critical = CheckField(sounds, "criticalHitConfirmed", "CriticalHitConfirmed");
            var kill = Assign(sounds, "killConfirmed");
            var damaged = CheckField(sounds, "damaged", "Damaged");
            var death = Assign(sounds, "death");

            yield return null;
            Check(game.TryStartStage(), "saved stage starts");
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (EnemyAI enemy in enemies) enemy.enabled = false;
            Check(combat.TryStartAction(PlayerActionSlot.PrimaryFire), "real fire action accepts");
            yield return new WaitForSeconds(0.35f);
            Check(riflePlayedAtAttackEvent && Voice(rifle, false) != null && combat.CurrentAmmo == combat.MaxAmmo - 1,
                "AttackBase executes the 2D sound before publishing its own attack event");
            rifle = Assign(rifleData, "executionSfx");

            // A different player action and attack component can reuse the exact attack asset.
            var otherPlayer = new GameObject("Alternate Player Attack Fixture");
            otherPlayer.transform.position = Vector3.one * 1000f;
            var otherAttack = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(otherPlayer);
            otherPlayer.GetComponent<Combatant>().Faction = Faction.Player;
            var otherAction = (PlayerActionAttackProbe)otherAttack.OwningAction;
            otherAction.ActionSlot = PlayerActionSlot.PrimaryFire;
            PlayerActionValidationUtility.Set(otherAttack, "data", rifleData);
            PlayerActionValidationUtility.Set(otherAttack, "origin", otherPlayer.transform);
            int rifleVoices = playback.GetComponentsInChildren<AudioSource>().Count(source => source.clip == rifle);
            Check(otherAttack.Data == primary.Attack.Data && otherPlayer.GetComponent<SoldierSfx>() == null &&
                otherAction.TryStart(), "another player action accepts the shared attack without SoldierSfx");
            yield return new WaitForSeconds(0.05f);
            Check(playback.GetComponentsInChildren<AudioSource>().Count(source => source.clip == rifle && source.spatialBlend == 0f) > rifleVoices,
                "shared attack data plays the same 2D execution sound on another player");

            // The same executor and data can run behind an enemy action with an independent windup.
            var otherEnemy = new GameObject("Enemy Hitscan SFX Fixture");
            otherEnemy.transform.position = otherPlayer.transform.position + Vector3.back * 3f;
            var enemyHitscan = new HitscanAttack();
            var enemyHitscanAction = PlayerActionValidationUtility.AddAction<EnemyAttackAction>(otherEnemy, enemyHitscan);
            otherEnemy.GetComponent<Combatant>().Faction = Faction.Enemy;
            PlayerActionValidationUtility.Set(enemyHitscan, "data", rifleData);
            PlayerActionValidationUtility.Set(enemyHitscan, "origin", otherEnemy.transform);
            PlayerActionValidationUtility.Set(enemyHitscanAction, "windupTime", 0.15f);
            var enemyHitscanPrepare = Assign(enemyHitscanAction, "preparationSfx");
            var alternateTarget = otherPlayer.GetComponent<Combatant>();
            Check(enemyHitscanAction.TryStartFor(alternateTarget) && otherEnemy.GetComponent<EnemySfx>() == null &&
                Voice(enemyHitscanPrepare, true) != null && Voice(rifle, true) == null,
                "enemy action owns its independent preparation sound with the same hitscan attack data");
            enemyHitscan.Enabled = false;
            yield return new WaitForSeconds(0.2f);
            Check(Voice(rifle, true) == null && !Voice(enemyHitscanPrepare, true).isPlaying,
                "failed execution stops preparation and emits no attack sound");
            enemyHitscan.Enabled = true;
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

            var eventProbe = animator.gameObject.AddComponent<SfxFootstepEventProbe>();
            var playbackId = typeof(SfxPlayer).GetField("nextPlaybackId", BindingFlags.Static | BindingFlags.NonPublic);
            var lastFootstep = typeof(SoldierSfx).GetField("lastFootstepTime", BindingFlags.Instance | BindingFlags.NonPublic);
            var observedFootsteps = new bool[footsteps.Length];
            var randomState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(20261221);
            Vector3[] directions = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back,
                (Vector3.forward + Vector3.right).normalized, (Vector3.back + Vector3.left).normalized,
                (Vector3.forward + Vector3.left).normalized, (Vector3.back + Vector3.right).normalized };
            string[] cardinalClips = { "Run Right", "Rifle Run", "Run Left", "Run Backward" };
            for (int direction = 0; direction < directions.Length; direction++)
            {
                int played = 0;
                int events = 0;
                int cardinalEvents = 0;
                bool cardinal = direction < cardinalClips.Length;
                bool synchronized = true;
                for (int frame = 0; frame < 90; frame++)
                {
                    long previousId = (long)playbackId.GetValue(null);
                    int previousEvents = eventProbe.Count;
                    int previousCardinalEvents = cardinal ? eventProbe.CountFor(cardinalClips[direction]) : 0;
                    motor.SetMoveCommand(directions[direction], 0f);
                    yield return null;
                    int newEvents = eventProbe.Count - previousEvents;
                    int newSounds = (int)((long)playbackId.GetValue(null) - previousId);
                    if (frame >= 24)
                    {
                        played += newSounds;
                        events += newEvents;
                        if (cardinal) cardinalEvents += eventProbe.CountFor(cardinalClips[direction]) - previousCardinalEvents;
                        synchronized &= newSounds <= 1 && newSounds <= newEvents;
                    }
                    for (int index = 0; index < footsteps.Length; index++)
                        observedFootsteps[index] |= Voice(footsteps[index], false) != null;
                }
                Check(played >= 2 && synchronized, $"movement {directions[direction]} plays only on animation contact events ({played} sounds, {events} events)");
                Check(cardinal ? played == cardinalEvents : played < events,
                    $"movement {directions[direction]} emits one sound per dominant motion contact ({cardinalEvents} cardinal events)");
            }
            UnityEngine.Random.state = randomState;
            Check(observedFootsteps.All(observed => observed), "grounded steps select all four imported clips in 2D");

            float previousFootstepTime = (float)lastFootstep.GetValue(sounds);
            animator.fireEvents = false;
            for (int frame = 0; frame < 80; frame++)
            {
                motor.SetMoveCommand(frame < 40 ? Vector3.right : Vector3.left, 0f);
                yield return null;
            }
            Check((float)lastFootstep.GetValue(sounds) == previousFootstepTime, "movement with Animator events disabled produces no footsteps");
            animator.fireEvents = true;
            yield return new WaitForSeconds(0.5f);
            Check((float)lastFootstep.GetValue(sounds) == previousFootstepTime, "stopping suppresses residual blended footstep events");
            motor.RequestJump();
            yield return new WaitForSeconds(0.1f);
            Check(Voice(jump, false) != null && !motor.IsGrounded, "executed jump plays 2D");
            yield return new WaitForSeconds(0.8f);
            Check(Voice(land, false) != null && motor.IsGrounded, "real landing plays 2D");
            Check((float)lastFootstep.GetValue(sounds) == previousFootstepTime, "jump and landing emit no locomotion footsteps");
            Check(motor.TryDash(Vector3.left), "dash accepts");
            yield return new WaitForSeconds(0.6f);
            Check(Voice(dash, false) != null, "executed dash plays 2D");
            Check((float)lastFootstep.GetValue(sounds) == previousFootstepTime, "dash emits no locomotion footsteps");
            Destroy(eventProbe);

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
            ultimateAction.Enabled = false;
            yield return new WaitForSeconds(6.7f);
            Check(Voice(ultimateEnd, false) != null, "actual overclock expiration plays 2D even if the original action was disabled");
            ultimateAction.Enabled = true;

            var grenadeAction = (SoldierSkill1Action)combat.GetAction(PlayerActionSlot.Skill1);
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
            var strikerAttack = striker.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>();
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
                enemy.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>().Enabled);
            var gunnerAudio = gunner.GetComponent<EnemySfx>();
            var gunnerDeath = Assign(gunnerAudio, "death");
            var gunnerAttack = gunner.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>();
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

        private void ValidateVolumeSettings()
        {
            var serialized = new SerializedObject(playback);
            var master = serialized.FindProperty("masterVolume");
            var settings = serialized.FindProperty("clipVolumes");
            var configured = new HashSet<AudioClip>();
            for (int i = 0; i < settings.arraySize; i++)
            {
                var setting = settings.GetArrayElementAtIndex(i);
                configured.Add((AudioClip)setting.FindPropertyRelative("clip").objectReferenceValue);
            }
            AudioClip[] imported = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Sound" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            Check(configured.SetEquals(imported) && settings.arraySize == configured.Count,
                "all imported SFX have one adjustable clip volume");

            var first = settings.GetArrayElementAtIndex(0);
            var second = settings.GetArrayElementAtIndex(1);
            var firstClip = (AudioClip)first.FindPropertyRelative("clip").objectReferenceValue;
            var secondClip = (AudioClip)second.FindPropertyRelative("clip").objectReferenceValue;
            var firstVolume = first.FindPropertyRelative("volume");
            var secondVolume = second.FindPropertyRelative("volume");
            float savedMaster = master.floatValue;
            float savedFirst = firstVolume.floatValue;
            float savedSecond = secondVolume.floatValue;
            master.floatValue = 0.5f;
            firstVolume.floatValue = 0.4f;
            secondVolume.floatValue = 0.8f;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            long firstId = SfxPlayer.Play3D(firstClip, Vector3.one);
            AudioSource firstVoice = Voice(firstClip, true);
            Check(firstVoice != null && Mathf.Approximately(firstVoice.volume, 0.2f * SfxPlayer.EffectsVolume),
                "3D playback multiplies effects, master and clip volumes");
            SfxPlayer.Stop(firstId);
            SfxPlayer.Play2D(secondClip);
            AudioSource secondVoice = Voice(secondClip, false);
            Check(secondVoice == firstVoice && Mathf.Approximately(secondVoice.volume, 0.4f * SfxPlayer.EffectsVolume),
                "reused voice applies the new clip volume in 2D");
            secondVoice.Stop();

            var unconfigured = AudioClip.Create("Volume fallback fixture", 8000, 1, 8000, false);
            long fallbackId = SfxPlayer.Play3D(unconfigured, Vector3.zero);
            Check(Mathf.Approximately(Voice(unconfigured, true).volume, 0.5f * SfxPlayer.EffectsVolume),
                "a clip without a volume entry uses the master volume");
            SfxPlayer.Stop(fallbackId);

            master.floatValue = savedMaster;
            firstVolume.floatValue = savedFirst;
            secondVolume.floatValue = savedSecond;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private void ValidateFootstepEvents(Animator animator)
        {
            string[] names = { "Rifle Run", "Run Backward", "Run Left", "Run Right" };
            int[] leftFrames = { 9, 8, 11, 11 };
            int[] rightFrames = { 28, 23, 25, 24 };
            for (int index = 0; index < names.Length; index++)
            {
                AnimationClip clip = animator.runtimeAnimatorController.animationClips.First(item => item.name == names[index]);
                AnimationEvent[] events = AnimationUtility.GetAnimationEvents(clip).Where(item => item.functionName == "OnFootstep").ToArray();
                Check(events.Length == 2 && events[0].intParameter == 0 && events[1].intParameter == 1 &&
                    Mathf.Abs(events[0].time * clip.frameRate - leftFrames[index]) < 0.01f &&
                    Mathf.Abs(events[1].time * clip.frameRate - rightFrames[index]) < 0.01f,
                    $"{names[index]} has a left and right foot contact event at the sampled frames");
            }
        }

        private AudioClip[] ValidateSavedClips(SoldierSfx sounds, PlayerCombat combat)
        {
            var array = new SerializedObject(sounds).FindProperty("footsteps");
            Check(array.arraySize == 4, "saved footstep array has four entries");
            var footsteps = new AudioClip[array.arraySize];
            for (int index = 0; index < footsteps.Length; index++)
            {
                footsteps[index] = (AudioClip)array.GetArrayElementAtIndex(index).objectReferenceValue;
                CheckImportedClip(footsteps[index], $"Footsteps{index + 1:D2}");
            }
            CheckField(sounds, "jump", "Jump");
            CheckField(sounds, "landing", "Land");
            CheckField(combat.GetAction(PlayerActionSlot.Dash), "dashSfx", "SoldierDash");
            CheckField(combat.GetAction(PlayerActionSlot.Reload), "magazineRemove", "SoldierRemoveMagazine");
            CheckField(combat.GetAction(PlayerActionSlot.Reload), "magazineInsert", "SoldierLoadMagazine");
            CheckField(combat.GetAction(PlayerActionSlot.Skill2), "firstAid", "SoldierSkill2");
            CheckField(combat.GetAction(PlayerActionSlot.Ultimate), "overclockActivate", "SoldierUltimateOn");
            CheckField(combat.GetAction(PlayerActionSlot.Ultimate), "overclockEnd", "SoldierUltimateOff");

            var rifle = ((PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.PrimaryFire)).Attack.Data;
            CheckImportedClip(rifle.ExecutionSfx, "SoldierPrimaryFire");
            var grenade = (ProjectileAttackData)((PlayerAttackActionBase)combat.GetAction(PlayerActionSlot.Skill1)).Attack.Data;
            CheckImportedClip(grenade.ExecutionSfx, "GrenadeThrow");
            CheckImportedClip(grenade.ImpactSfx, "GrenadeExplosion");
            var emp = Asset<ProjectileAttackData>("Data/Attacks/SoldierEmpGrenadeAttack.asset");
            CheckImportedClip(emp.ExecutionSfx, "GrenadeThrow");
            CheckImportedClip(emp.ImpactSfx, "EMPExplosion");

            var striker = Asset<GameObject>("Prefabs/Enemies/Striker.prefab");
            CheckField(striker.GetComponent<EnemySfx>(), "landing", "EnemyLand");
            CheckField(striker.GetComponent<EnemySfx>(), "death", "EnemyDown");
            CheckField(striker.GetComponent<Combatant>().ActionContainer.GetAction<EnemyMeleeAttack>(), "preparationSfx", "StrikerAttackReady");
            var strikerAttack = striker.GetComponent<UnitDataContainer>().UnitData.Attacks
                .First(settings => settings.Data is MeleeAttackData).Data;
            CheckImportedClip(strikerAttack.ExecutionSfx, "StrikerAttackExecute");
            var gunner = Asset<GameObject>("Prefabs/Enemies/Gunner.prefab");
            CheckField(gunner.GetComponent<EnemySfx>(), "landing", "EnemyLand");
            CheckField(gunner.GetComponent<EnemySfx>(), "death", "EnemyDown");
            CheckField(gunner.GetComponent<Combatant>().ActionContainer.GetAction<EnemyProjectileAttack>(), "preparationSfx", "GunnerAttackReady");
            var gunnerAttack = gunner.GetComponent<UnitDataContainer>().UnitData.Attacks
                .First(settings => settings.Data is ProjectileAttackData).Data;
            CheckImportedClip(gunnerAttack.ExecutionSfx, "GunnerAttackExecute");
            CheckImportedClip(Asset<MeleeAttackData>("Data/Attacks/VanguardSpinArea.asset").ExecutionSfx, "VanguardSpinSlash");
            CheckImportedClip(Asset<MeleeAttackData>("Data/Attacks/VanguardDashContact.asset").ExecutionSfx, "VanguardDashSlash");
            return footsteps;
        }

        private AudioClip CheckField(object target, string field, string name)
        {
            var clip = (AudioClip)PlayerActionValidationUtility.Read(target, field);
            CheckImportedClip(clip, name);
            return clip;
        }

        private void CheckImportedClip(AudioClip clip, string name)
        {
            Check(clip != null && clip == Asset<AudioClip>($"Sound/{name}.wav") && clip.samples > 0,
                $"saved AudioClip resolves to {name}.wav");
        }

        private AudioClip Assign(object target, string field)
        {
            AudioClip clip = AudioClip.Create(target.GetType().Name + " " + field, 160000, 1, 8000, false);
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
