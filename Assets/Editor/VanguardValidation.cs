using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class VanguardValidation
    {
        private const string Running = "ProjectU.VanguardValidation";

        static VanguardValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                SessionState.SetBool(Running, false);
                new GameObject("Vanguard Validation").AddComponent<VanguardValidationDriver>();
            };
        }

        [MenuItem("ProjectU/Validation/Validate Vanguard")]
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }
    }

    public sealed class VanguardValidationDriver : MonoBehaviour
    {
        private const float Frame = 1f / 60f;
        private EnemyAI boss;
        private Combatant player;
        private SfxPlayer playback;
        private GameObject[] sabers;
        private Vector3 start;
        private int checks;

        private IEnumerator Start()
        {
            Time.captureDeltaTime = Frame;
            var validation = new Stack<IEnumerator>();
            validation.Push(Validate());
            int result = 0;
            while (validation.Count > 0)
            {
                object wait;
                try
                {
                    IEnumerator iterator = validation.Peek();
                    if (!iterator.MoveNext())
                    {
                        validation.Pop();
                        continue;
                    }
                    wait = iterator.Current;
                    if (wait is IEnumerator nested)
                    {
                        validation.Push(nested);
                        continue;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    result = 1;
                    break;
                }
                yield return wait;
            }
            if (result == 0) Debug.Log($"VANGUARD VALIDATION PASSED: {checks} checks.");
            Time.captureDeltaTime = 0f;
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }

        private IEnumerator Validate()
        {
            var manager = FindFirstObjectByType<EnemySpawnManager>();
            playback = FindFirstObjectByType<SfxPlayer>();
            Check(manager.TrySpawn(EnemyType.Vanguard, 1, out EnemyAI[] units), manager.LastError);
            boss = units.Single();
            var evasion = boss.GetComponent<VanguardEvasion>();
            Check(evasion != null, "The saved Vanguard has an evasion component.");
            evasion.enabled = false;
            boss.Sensor.SetPlayer(boss.GetComponent<Combatant>());
            Check(NavMesh.SamplePosition(new Vector3(9, 0, -7), out NavMeshHit hit, 1f, NavMesh.AllAreas), "Arena NavMesh position.");
            start = hit.position;
            ResetPosition();

            player = CreateTarget(start + Vector3.forward * 8f);
            sabers = boss.GetComponentsInChildren<MeshRenderer>(true)
                .Select(mesh => mesh.transform)
                .Select(transform => FindSaber(transform))
                .Where(saber => saber != null).Distinct().ToArray();
            Check(sabers.Length == 2 && sabers.All(saber => !saber.activeSelf), "Both imported sabers start hidden.");
            var actions = boss.Combat.Actions;
            Check(actions.Count == 6 && actions.Select(action => action.Cooldown).SequenceEqual(new[] { 8f, 16f, 14f, 24f, 24f, 16f }),
                "Six saved internal cooldowns.");
            Check(actions.OfType<EnemyAttackAction>().Count(action => action.UseAttackAlert) == 5, "Five patterns have alerts.");
            yield return new WaitForSeconds(boss.GetComponent<UnitDataContainer>().UnitData.LandDuration + 0.1f);

            yield return ValidateProjectileReach(Action<VanguardBurstAction>(), Action<VanguardEightWayAction>());
            yield return ValidateEightWay(Action<VanguardEightWayAction>());
            yield return ValidateEightWayVolleyAlert(Action<VanguardEightWayAction>());
            yield return ValidateArenaReach(Action<VanguardEightWayAction>());
            yield return ValidateBurst(Action<VanguardBurstAction>());
            yield return ValidateCharge(Action<VanguardChargedShotAction>());
            yield return ValidateArenaReach(Action<VanguardChargedShotAction>());
            yield return ValidateDash(Action<VanguardDashAction>());
            yield return ValidateDashAtWalls(Action<VanguardDashAction>());
            yield return ValidateSpin(Action<VanguardSpinAction>());
            yield return ValidateGroundSlam(Action<VanguardGroundSlamAction>());
            yield return ValidateWeakPoint();
            evasion.enabled = true;
            float closeRange = new SerializedObject(evasion).FindProperty("closeRange").floatValue;
            Vector3 dashTarget = start + Vector3.forward * Mathf.Max(15f, closeRange + 1f);
            yield return ValidateEvasion(evasion, dashTarget);

            foreach (EnemyActionBase action in actions) action.ResetForStage();
            boss.Sensor.SetPlayer(player);
            boss.Sensor.enabled = true;
            ResetPosition();
            PlaceTarget(start + Vector3.forward * 14f);
            for (int i = 0; i < 20 && !boss.Combat.IsBusy; i++) yield return null;
            Check(Action<VanguardGroundSlamAction>().Phase == ActionPhase.Windup, "AI selects the new leap at medium range.");
            boss.gameObject.SetActive(false);
            Check(ActiveAlert() == null && sabers.All(saber => !saber.activeSelf), "Disable cleans warnings and saber models.");

            boss.gameObject.SetActive(true);
            PrepareEvasion(evasion, start, dashTarget, EnemyState.Chase);
            boss.GetComponent<Mortal>().TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.34f);
            var forearm = FindForearm();
            Check(boss.State == EnemyState.Evasion && forearm.enabled, "A fresh evasion runs after re-enabling the boss.");
            boss.GetComponent<Mortal>().TakeDamage(int.MaxValue, player.gameObject);
            Check(boss.State == EnemyState.Dead && !forearm.enabled && !boss.Motor.Agent.enabled,
                "A lethal hit in Evasion goes directly to Dead and disables the forearm hitbox.");
        }

        private IEnumerator ValidateEvasion(VanguardEvasion evasion, Vector3 dashTarget)
        {
            var animator = boss.GetComponentInChildren<Animator>();
            var mortal = boss.GetComponent<Mortal>();
            Collider forearm = FindForearm();
            Collider head = boss.GetComponentsInChildren<Hitbox>().Single(hitbox => hitbox.IsCritical).GetComponent<Collider>();
            Check(forearm.enabled && forearm.isTrigger && forearm.transform.parent == animator.GetBoneTransform(HumanBodyBones.RightLowerArm),
                "The enabled damage trigger follows the right forearm even outside GuardDash.");
            ValidateCooldownOptions(evasion);
            yield return ValidateEvasionAfterAction(evasion);

            PrepareEvasion(evasion, start, start + Vector3.forward * 3f, EnemyState.Idle);
            mortal.TakeDamage(1, player.gameObject);
            yield return null;
            yield return null;
            Check(boss.State != EnemyState.Evasion && evasion.CooldownRemaining == 0f,
                "An Idle hit may acquire the player but cannot also trigger evasion.");

            var observed = new HashSet<int>();
            UnityEngine.Random.State random = UnityEngine.Random.state;
            for (int seed = 0; seed < 32 && observed.Count < 3; seed++)
            {
                UnityEngine.Random.InitState(seed);
                bool diagonal = UnityEngine.Random.value >= 0.5f;
                int firstSide = diagonal ? (UnityEngine.Random.value < 0.5f ? -1 : 1) : 0;
                if (!observed.Add(firstSide)) continue;
                UnityEngine.Random.InitState(seed);
                PrepareEvasion(evasion, start, start + Vector3.forward * 3f, diagonal ? EnemyState.Combat : EnemyState.Chase);
                mortal.TakeDamage(1, player.gameObject);
                yield return null;
                yield return null;
                Check(boss.State == EnemyState.Evasion && animator.GetCurrentAnimatorStateInfo(0).IsName("Backstep") &&
                    !boss.Combat.IsBusy && ActiveAlert() == null, "A live hit enters Backstep when no attack is in progress.");
                float initialCooldown = evasion.CooldownRemaining;
                Check(new[] { 3f, 8f, 15f, 24f }.Any(value => initialCooldown <= value && initialCooldown >= value - 3f * Frame),
                    "A new cooldown starts on the first step.");
                mortal.TakeDamage(1, player.gameObject);
                yield return new WaitForSeconds(0.75f);
                Vector3 firstEnd = boss.transform.position;
                Vector3 delta = firstEnd - start;
                Check(diagonal ? delta.x * firstSide > 0.8f : Mathf.Abs(delta.x) < 0.15f,
                    "The first step moves along the planned straight or diagonal path.");
                Check(Vector3.Angle(boss.transform.forward, -delta) < 1f, "The boss faces away from its first backstep.");
                if (diagonal)
                {
                    yield return new WaitForSeconds(0.75f);
                    Vector3 secondDelta = boss.transform.position - firstEnd;
                    Check(secondDelta.x * firstSide < -0.1f && Vector3.Angle(boss.transform.forward, -secondDelta) < 1f,
                        "The boss turns to face away from the opposite diagonal before the second backstep moves.");
                }
                yield return WaitForEvasionEnd();
                Check(Mathf.Abs(boss.transform.position.x - start.x) < 0.16f && boss.transform.position.z < start.z - 3.6f &&
                    evasion.CooldownRemaining < initialCooldown - 0.7f, "Both variants finish behind the start and incoming damage preserves the cooldown.");
                mortal.TakeDamage(1, player.gameObject);
                yield return null;
                yield return null;
                Check(boss.State != EnemyState.Evasion, "A hit during cooldown cannot start another evasion.");
            }
            UnityEngine.Random.state = random;
            Check(observed.Count == 3, "Straight, left-first and right-first Backsteps ran.");

            Vector3 wall = new Vector3(23.5f, start.y, -7f);
            Vector3 near = new Vector3(18f, start.y, -7f);
            PrepareEvasion(evasion, wall, near, EnemyState.Chase);
            int playerHp = player.Mortal.HP;
            mortal.TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.38f);
            Check(boss.State == EnemyState.Evasion && !boss.Motor.IsGrounded && boss.transform.position.y > start.y + 1f &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("CornerEscape"), "A blocked rear route switches to the visible escape leap.");
            yield return WaitForEvasionEnd();
            Vector3 landing = boss.transform.position;
            Check(boss.Motor.IsGrounded && boss.Motor.Agent.updatePosition && player.Mortal.HP == playerHp &&
                Vector3.Distance(landing, near - near.normalized * 2.2f) < 0.25f, "Escape lands between the player and arena center without damage.");

            PrepareEvasion(evasion, wall, near, EnemyState.Combat);
            mortal.TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.35f);
            PlaceTarget(near - near.normalized * 2.2f);
            yield return WaitForEvasionEnd();
            Check(boss.Motor.IsGrounded && Vector3.Distance(boss.transform.position, wall) < 0.15f,
                "The boss can return to takeoff if the player occupies the landing point mid-leap.");

            PrepareEvasion(evasion, wall, near, EnemyState.Combat);
            mortal.TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.3f);
            boss.enabled = false;
            Check(boss.Motor.IsGrounded && boss.Motor.Agent.updatePosition && forearm.enabled &&
                Mathf.Abs(boss.transform.position.y - start.y) < 0.08f, "Disabling the AI during the leap restores navigation and position.");
            boss.enabled = true;

            PrepareEvasion(evasion, start, dashTarget, EnemyState.Combat);
            mortal.TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.31f);
            Vector3 early = boss.transform.position;
            yield return new WaitForSeconds(0.16f);
            float earlyTravel = Vector3.Distance(early, boss.transform.position);
            float pausedCooldown = evasion.CooldownRemaining;
            Vector3 beforePause = boss.transform.position;
            Time.timeScale = 0f;
            yield return null;
            yield return null;
            bool unchanged = Mathf.Abs(evasion.CooldownRemaining - pausedCooldown) < 0.001f && boss.transform.position == beforePause;
            Time.timeScale = 1f;
            Check(unchanged, "Pausing freezes both the evasion cooldown and dash movement.");
            PlaceTarget(dashTarget + Vector3.right * 5f);
            yield return new WaitForSeconds(0.34f);
            Vector3 faster = boss.transform.position;
            yield return new WaitForSeconds(0.16f);
            float fastTravel = Vector3.Distance(faster, boss.transform.position);
            Check(forearm.enabled && animator.GetCurrentAnimatorStateInfo(0).IsName("GuardDash") &&
                fastTravel > earlyTravel * 1.7f && boss.transform.position.x > start.x + 0.5f,
                "Guard dash accelerates and steers towards the new player position.");
            ValidateGuardDashStance(animator);
            yield return ValidateGuardShots(forearm, head, mortal);
            yield return WaitForEvasionEnd();
            Vector3 separation = boss.transform.position - player.transform.position;
            float stopDistance = new Vector2(separation.x, separation.z).magnitude;
            Check(forearm.enabled && stopDistance < 1.75f && stopDistance >= 1.45f && player.Mortal.HP == playerHp,
                $"The dash stops near the moving target and lowers the guard without contact damage. " +
                $"Separation {stopDistance:F3}, forearm enabled {forearm.enabled}, player HP {player.Mortal.HP}/{playerHp}.");

            PrepareEvasion(evasion, start, dashTarget, EnemyState.Combat);
            mortal.TakeDamage(1, player.gameObject);
            yield return new WaitForSeconds(0.33f);
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("GuardDash"), "The guard pose is active before a state interruption.");
            SetBossState(EnemyState.Stun);
            Check(boss.State == EnemyState.Stun && forearm.enabled && boss.Motor.IsGrounded,
                "An explicit Stun transition cleans up dash movement and leaves the forearm hittable.");
            SetBossState(EnemyState.Chase);
        }

        private IEnumerator ValidateEvasionAfterAction(VanguardEvasion evasion)
        {
            var action = Action<VanguardDashAction>();
            var mortal = boss.GetComponent<Mortal>();
            Vector3 targetPosition = start + Vector3.forward * 6f;
            foreach (ActionPhase hitPhase in new[] { ActionPhase.Windup, ActionPhase.Active, ActionPhase.Recovery })
            {
                player.Mortal.TryRestoreHealth(500);
                PrepareEvasion(evasion, start, targetPosition, EnemyState.Combat);
                int completionFrame = -1;
                int evasionFrame = -1;
                int cancellations = 0;
                void Completed() => completionFrame = Time.frameCount;
                void Cancelled(ActionCancelReason reason) => cancellations++;
                void StateChanged(EnemyState state)
                {
                    if (state == EnemyState.Evasion) evasionFrame = Time.frameCount;
                }
                action.OnCompleted += Completed;
                action.OnCancelled += Cancelled;
                boss.OnStateChanged += StateChanged;
                try
                {
                    Begin(action);
                    for (int i = 0; i < 360 && action.Phase != hitPhase; i++) yield return null;
                    Check(boss.State == EnemyState.Combat && action.Phase == hitPhase,
                        $"The existing attack reaches {hitPhase} before the hit.");
                    mortal.TakeDamage(1, player.gameObject);

                    yield return null;
                    Check(boss.State == EnemyState.Combat && evasion.CooldownRemaining == 0f,
                        $"A hit during {hitPhase} reserves Evasion while the attack continues.");

                    for (int i = 0; i < 360 && evasionFrame < 0; i++) yield return null;
                    Check(completionFrame >= 0 && evasionFrame == completionFrame + 1 && cancellations == 0 &&
                        !boss.Combat.IsBusy && evasion.CooldownRemaining > 0f,
                        $"After a hit during {hitPhase}, Evasion starts on the first AI tick after the attack completes.");
                }
                finally
                {
                    action.OnCompleted -= Completed;
                    action.OnCancelled -= Cancelled;
                    boss.OnStateChanged -= StateChanged;
                }
                yield return WaitForEvasionEnd();
            }

            player.Mortal.TryRestoreHealth(500);
            PrepareEvasion(evasion, start, targetPosition, EnemyState.Combat);
            Begin(action);
            mortal.TakeDamage(1, player.gameObject);
            yield return null;
            player.gameObject.SetActive(false);
            yield return null;
            Check(boss.State == EnemyState.Idle && !boss.Combat.IsBusy && evasion.CooldownRemaining == 0f,
                "Losing the target cancels the attack and drops the reserved evasion.");
            player.gameObject.SetActive(true);
            boss.AcquireTarget(player);
            yield return null;
            Check(boss.State != EnemyState.Evasion, "Reacquiring the target does not use the old evasion request.");
        }

        private void ValidateCooldownOptions(VanguardEvasion evasion)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo getCooldown = typeof(VanguardEvasion).GetMethod("GetCooldown", flags);
            FieldInfo optionsField = typeof(VanguardEvasion).GetField("cooldownOptions", flags);
            float Sample(float roll) => (float)getCooldown.Invoke(evasion, new object[] { roll });

            Check(Enumerable.Range(0, 10).Select(roll => Sample((roll + 0.5f) / 10f))
                .SequenceEqual(new[] { 3f, 3f, 8f, 8f, 15f, 15f, 15f, 24f, 24f, 24f }),
                "The saved cooldown options match the default weights.");

            var saved = ((Array)optionsField.GetValue(evasion)).Clone();
            try
            {
                var serialized = new SerializedObject(evasion);
                SerializedProperty options = serialized.FindProperty("cooldownOptions");
                var custom = new[] { (Seconds: 4.5f, Weight: 2f), (Seconds: 99f, Weight: 0f), (Seconds: 12f, Weight: 6f) };
                options.arraySize = custom.Length;
                for (int index = 0; index < custom.Length; index++)
                {
                    SerializedProperty option = options.GetArrayElementAtIndex(index);
                    option.FindPropertyRelative("seconds").floatValue = custom[index].Seconds;
                    option.FindPropertyRelative("weight").floatValue = custom[index].Weight;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Check(Sample(0f) == 4.5f && Sample(0.249f) == 4.5f && Sample(0.25f) == 12f && Sample(1f) == 12f,
                    "Custom weights normalize and skip zero-weight entries.");

                options.ClearArray();
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Check(Sample(0.5f) == 15f, "An empty table uses the default cooldowns.");
            }
            finally
            {
                optionsField.SetValue(evasion, saved);
            }
        }

        private Collider FindForearm() => boss.GetComponentsInChildren<Collider>().Single(collider => collider.name == "Right Forearm Hitbox");

        private void ValidateGuardDashStance(Animator animator)
        {
            Vector3 Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone).position;
            Vector3 torso = Bone(HumanBodyBones.UpperChest) - Bone(HumanBodyBones.Hips);
            float pitch = Vector3.SignedAngle(Vector3.up, Vector3.ProjectOnPlane(torso, boss.transform.right), boss.transform.right);
            Check(pitch >= 44f && pitch <= 55f, $"The in-game dash torso pitches forward by {pitch:F1} degrees.");

            (float Knee, float Ankle) LegAngles(HumanBodyBones hip, HumanBodyBones knee, HumanBodyBones ankle, HumanBodyBones toes)
            {
                Vector3 shin = Bone(ankle) - Bone(knee);
                return (Vector3.Angle(Bone(knee) - Bone(hip), shin), Vector3.Angle(-shin, Bone(toes) - Bone(ankle)));
            }

            var left = LegAngles(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            var right = LegAngles(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            Check(left.Knee >= 20f && left.Knee <= 30f && right.Knee >= 20f && right.Knee <= 30f,
                $"The in-game dash keeps both knees flexed ({left.Knee:F1} and {right.Knee:F1} degrees).");
            Check(left.Ankle >= 101f && left.Ankle <= 109f && right.Ankle >= 101f && right.Ankle <= 109f,
                $"The in-game dash keeps the feet relaxed along the shins ({left.Ankle:F1} and {right.Ankle:F1} degrees).");
        }

        private IEnumerator ValidateGuardShots(Collider forearm, Collider head, Mortal mortal)
        {
            var shooter = new GameObject("Guard Rifle Probe");
            HitscanAttack rifle = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(player.gameObject);
            var data = Instantiate(AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/SoldierRifleAttack.asset"));
            PlayerActionValidationUtility.Set(rifle, "data", data);
            PlayerActionValidationUtility.Set(rifle, "origin", shooter.transform);
            PlayerAttackActionBase shot = PlayerActionValidationUtility.For(rifle);
            int hp = mortal.HP;
            Physics.SyncTransforms();
            shooter.transform.position = head.bounds.center + boss.transform.forward * 2.5f;
            Check(forearm.Raycast(new Ray(shooter.transform.position, -boss.transform.forward), out _, 2.5f) &&
                shot.TryStart(shooter.transform, head.bounds.center), "The animated forearm physically covers the front of the head.");
            yield return null; yield return null;
            Check(mortal.HP == hp - 13, "The front guard takes normal rifle damage.");
            Physics.SyncTransforms();
            shooter.transform.position = head.bounds.center - boss.transform.forward * 2.5f;
            Check(shot.TryStart(shooter.transform, head.bounds.center), "A rifle can still target the exposed rear of the head.");
            yield return null; yield return null;
            Check(mortal.HP == hp - 39, "The exposed rear of the head still takes critical rifle damage.");
            PlayerActionValidationUtility.RemoveAction(shot);
            Destroy(shooter);
            Destroy(data);
        }

        private void PrepareEvasion(VanguardEvasion evasion, Vector3 position, Vector3 playerPosition, EnemyState state)
        {
            boss.Combat.CancelAll(ActionCancelReason.Explicit);
            foreach (EnemyActionBase action in boss.Combat.Actions) action.ResetForStage();
            PlayerActionValidationUtility.Set(evasion, "nextEvasionTime", 0d);
            Check(boss.Motor.Agent.Warp(position), "The evasion fixture starts on the arena NavMesh.");
            PlaceTarget(playerPosition);
            boss.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(playerPosition - position, Vector3.up));
            Physics.SyncTransforms();
            boss.AcquireTarget(player);
            SetBossState(state);
        }

        private void SetBossState(EnemyState state) => typeof(EnemyAI).GetMethod("ChangeState",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(boss, new object[] { state });

        private IEnumerator WaitForEvasionEnd()
        {
            for (int i = 0; i < 250 && boss.State == EnemyState.Evasion; i++) yield return null;
            Check(boss.State == EnemyState.Chase || boss.State == EnemyState.Combat, "Evasion returns control to Chase or Combat.");
        }

        private IEnumerator ValidateProjectileReach(VanguardBurstAction burst, VanguardEightWayAction eightWay)
        {
            var executor = (ProjectileAttack)burst.Attack;
            var data = (ProjectileAttackData)executor.Data;
            ProjectileBase prefab = data.ProjectilePrefab;
            var gunner = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/GunnerProjectileAttack.asset");
            var capsule = prefab.GetComponent<CapsuleCollider>();
            Check(prefab == ((ProjectileAttackData)eightWay.Attack.Data).ProjectilePrefab && prefab != gunner.ProjectilePrefab &&
                capsule != null && capsule.direction == 1 && capsule.height > capsule.radius * 6f && capsule.center.y < 0f,
                "Both Vanguard volleys use a dedicated vertical projectile extending below the muzzle.");
            MeshFilter plasmaCore = prefab.GetComponentInChildren<MeshFilter>();
            Bounds renderBounds = plasmaCore != null && plasmaCore.sharedMesh != null ? plasmaCore.sharedMesh.bounds : default;
            Check(renderBounds.size.y > 0f && renderBounds.size.y < capsule.height * 0.2f &&
                renderBounds.size.z > renderBounds.size.y * 2f && Mathf.Abs(plasmaCore.transform.localPosition.y) < 0.01f,
                "The compact plasma core stays at the muzzle and follows the flight axis, independent of the tall hitbox.");

            var scenePlayer = GameObject.FindGameObjectWithTag("Player").GetComponent<Combatant>();
            var controller = scenePlayer.GetComponent<CharacterController>();
            var motor = scenePlayer.GetComponent<PlayerMotor>();
            var input = scenePlayer.GetComponent<PlayerController>();
            Vector3 previousPosition = scenePlayer.transform.position;
            bool motorEnabled = motor.enabled;
            bool inputEnabled = input.enabled;
            bool invincible = scenePlayer.Mortal.IsInvincible;
            int hp = scenePlayer.Mortal.HP;
            float rootHeight = previousPosition.y - controller.bounds.min.y;
            motor.enabled = false;
            input.enabled = false;
            scenePlayer.Mortal.IsInvincible = false;
            controller.enabled = false;
            Vector3 ground = start + new Vector3(-5f, 0f, -8f);
            scenePlayer.transform.position = ground + Vector3.up * rootHeight;
            controller.enabled = true;
            Physics.SyncTransforms();

            ProjectilePool pool = executor.Pool;
            try
            {
                Vector3 muzzleHeight = ground + Vector3.up * 2.9f;
                Check(controller.bounds.max.y < muzzleHeight.y, "The grounded scene player is below the projectile centerline.");
                var launch = new ProjectileLaunchData(new DamageContext(boss.GetComponent<Combatant>(), data),
                    data.PiercesEnemies, data.Speed, data.Lifetime, data.SizeMultiplier);
                ProjectileBase shot = pool.Spawn(prefab, boss.gameObject, muzzleHeight - Vector3.forward * 6f, Vector3.forward, launch);
                Check(shot != null && shot.IsActive, "The saved scene rents the tall projectile through Vanguard's pool binding.");
                int impacts = 0;
                Vector3 hitPoint = default;
                void RecordImpact(ProjectileBase projectile, Vector3 point, Vector3 normal)
                {
                    impacts++;
                    hitPoint = point;
                }
                shot.OnImpacted += RecordImpact;
                for (int frame = 0; frame < 30 && shot.IsActive; frame++) yield return null;
                shot.OnImpacted -= RecordImpact;
                Check(!shot.IsActive && impacts == 1 && scenePlayer.Mortal.HP == hp - (int)data.Damage,
                    $"A projectile at muzzle height hits the real grounded player once and returns to the pool. " +
                    $"Active {shot.IsActive}, impacts {impacts}, player HP {scenePlayer.Mortal.HP}/{hp}.");
                ParticleSystem plasma = pool.GetComponentsInChildren<ParticleSystem>()
                    .SingleOrDefault(effect => effect.name == "Vanguard Plasma Impact(Clone)");
                Check(plasma != null && plasma.isPlaying && Vector3.Distance(plasma.transform.position, hitPoint) < 0.01f,
                    "Vanguard's plasma impact starts at the contact and outlives the shot.");
                Check(shot.GetComponentsInChildren<ParticleSystem>(true).All(effect => effect.particleCount == 0),
                    "Returning the projectile clears the plasma wake and sparks.");
                pool.ReturnAll();
                Check(!plasma.gameObject.activeSelf && !plasma.IsAlive(true), "Stage cleanup removes the active plasma impact.");
            }
            finally
            {
                controller.enabled = false;
                scenePlayer.transform.position = previousPosition;
                controller.enabled = true;
                motor.enabled = motorEnabled;
                input.enabled = inputEnabled;
                scenePlayer.Mortal.IsInvincible = invincible;
                scenePlayer.Mortal.TryRestoreHealth(hp);
                Physics.SyncTransforms();
            }
        }

        private IEnumerator ValidateEightWay(VanguardEightWayAction action)
        {
            var shots = new List<Vector3>();
            var origins = new List<Vector3>();
            var muzzleErrors = new List<float>();
            var roots = new List<float>();
            ProjectileBase openingShot = null;
            for (int i = 0; i < 2; i++)
            {
                var attack = (ProjectileAttack)action.GetAttack(i);
                attack.OnExecuted += () =>
                {
                    ProjectileBase projectile = attack.LastProjectile;
                    if (shots.Count == 0) openingShot = projectile;
                    shots.Add(projectile.GetComponent<Rigidbody>().linearVelocity.normalized);
                    origins.Add(projectile.transform.position);
                    muzzleErrors.Add((projectile.transform.position - attack.Origin.position).sqrMagnitude);
                    roots.Add(boss.transform.eulerAngles.y);
                };
            }

            int damageBefore = player.Mortal.HP;
            PlaceTarget(start + new Vector3(0f, 4f, 8f));
            Begin(action);
            yield return new WaitForSeconds(0.4f);
            Check(ActiveAlert() == null && shots.Count == 0, "Eight-way preparation shows no warning.");
            while (shots.Count == 0 && action.IsActive) yield return null;
            Check(openingShot != null && openingShot.IsActive, "Aiming at an elevated target still launches a live projectile.");
            yield return new WaitForSeconds(0.1f);
            Check(Mathf.Abs(openingShot.transform.position.y - origins[0].y) < 0.001f,
                "The opening projectile keeps its launch height in flight.");
            Vector3 firingLane = origins[0] + shots[0] * 8f;
            firingLane.y = start.y;
            PlaceTarget(firingLane);
            bool warnedDuringVolleys = false;
            while (shots.Count < 8 && action.IsActive)
            {
                warnedDuringVolleys |= ActiveAlert() != null;
                yield return null;
            }
            Check(shots.Count == 8, "Four pairs spawn eight pooled projectiles.");
            Check(!warnedDuringVolleys && ActiveAlert() == null && !action.UseAttackAlert,
                "Saved volley stages are hidden while the action default is off.");
            Check(shots.All(shot => Mathf.Abs(shot.y) < 0.001f) && muzzleErrors.All(error => error < 0.000001f),
                "All eight projectiles launch level from their animated muzzle positions, including height.");
            float[] yaw = { 0f, 180f, 90f, -90f, -45f, 135f, -135f, 45f };
            for (int i = 0; i < yaw.Length; i++)
                Check(Vector3.Angle(Vector3.ProjectOnPlane(shots[i], Vector3.up), Quaternion.Euler(0f, yaw[i], 0f) * Vector3.forward) < 1f,
                    $"Eight-way heading {i + 1}.");
            float[] turns = { 90f, -135f, -90f };
            for (int i = 0; i < turns.Length; i++)
                Check(Mathf.Abs(Mathf.DeltaAngle(roots[i * 2], roots[i * 2 + 2]) - turns[i]) < 1f,
                    $"Eight-way scripted turn {i + 1}.");
            Check(player.Mortal.HP < damageBefore, "Opening projectile at muzzle height damages the grounded target.");
            Check(boss.GetComponentInChildren<VanguardBeamEffect>() == null, "The ordinary eight-way volleys only fire projectiles.");
            PlaceTarget(start + new Vector3(5.6f, 0f, 2.3f));
            Vector3 lockedHeading = player.transform.position - boss.transform.position;
            yield return new WaitForSeconds(0.55f);
            Check(Vector3.Angle(boss.transform.forward, lockedHeading) < 1f,
                "The finisher reacquires the target during its windup.");
            yield return new WaitForSeconds(0.2f);
            Check(ActiveAlert() == null && Mathf.Approximately(action.FinisherLockedAimTime, 1f),
                "The saved finisher locks aim one second before impact, before the alert appears.");
            PlaceTarget(start + Vector3.Cross(Vector3.up, lockedHeading).normalized * 8f);
            damageBefore = player.Mortal.HP;
            while (action.Phase == ActionPhase.Active && ActiveAlert() == null) yield return null;
            Transform finisherAlert = ActiveAlert();
            double alertAt = Time.timeAsDouble;
            var finisherData = (MeleeAttackData)action.GetAttack(2).Data;
            Check(finisherAlert != null && Vector3.Angle(finisherAlert.forward, lockedHeading) < 1f &&
                Vector3.Angle(boss.transform.forward, finisherAlert.forward) < 1f &&
                Mathf.Abs(finisherAlert.lossyScale.z - finisherData.Range) < 0.01f &&
                Mathf.Abs(finisherAlert.lossyScale.x - finisherData.Width) < 0.01f,
                "The finisher's damage rectangle and boss keep the locked heading after the target moves.");
            yield return WaitForRecovery(action);
            Check(Math.Abs(Time.timeAsDouble - alertAt - 0.8d) <= 2f * Frame,
                "The saved finisher override warns 0.8 game seconds before impact.");
            var impact = boss.GetComponentInChildren<VanguardBeamEffect>();
            Check(player.Mortal.HP == damageBefore && ActiveAlert() == null && impact != null &&
                Vector3.Angle(impact.transform.forward, lockedHeading) < 1f,
                "A late dodge avoids the finisher and the beam follows the locked heading.");
            var muzzle = ((ProjectileAttack)action.Attack).Origin;
            Check(Vector3.Distance(impact.transform.position, muzzle.position) < 0.08f &&
                Mathf.Abs(impact.transform.lossyScale.x - 1.15f) < 0.01f &&
                Mathf.Abs(EffectFloat(impact, "_Intensity") - 0.85f) < 0.01f,
                "The finisher uses the animated right muzzle and saved weak beam settings.");
            Check(action.CooldownRemaining > 20f && !action.TryStartFor(player), "Eight-way starts its own cooldown.");
            action.ResetForStage();
        }

        private IEnumerator ValidateEightWayVolleyAlert(VanguardEightWayAction action)
        {
            var stages = new[] { AttackAlertStageMode.Hide, AttackAlertStageMode.Show };
            PlayerActionValidationUtility.Set(action, "attackAlertStages", stages);
            ResetPosition();
            PlaceTarget(start + Vector3.forward * 8f);
            Begin(action);
            while (action.Phase == ActionPhase.Windup) yield return null;
            yield return null;
            yield return null;

            var warnings = boss.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name == "Attack Alert").ToArray();
            Check(warnings.Length == 2 && Vector3.Angle(warnings[0].transform.forward, warnings[1].transform.forward) > 179f,
                "Enabling the second volley previews both opposing projectile paths.");
            action.Cancel();
            Check(ActiveAlert() == null, "Cancelling the volley clears both paths immediately.");
            PlayerActionValidationUtility.Set(action, "attackAlertStages", new[]
            {
                AttackAlertStageMode.Hide, AttackAlertStageMode.Hide, AttackAlertStageMode.Hide,
                AttackAlertStageMode.Hide, AttackAlertStageMode.Show
            });
            action.ResetForStage();
        }

        private IEnumerator ValidateBurst(VanguardBurstAction action)
        {
            ResetPosition();
            Vector3 forward = Quaternion.Euler(0f, 25f, 0f) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            PlaceTarget(start + forward * 8f + Vector3.up * 4f);
            var shots = new List<ProjectileAttack>();
            var velocities = new List<Vector3>();
            var origins = new List<Vector3>();
            var muzzleErrors = new List<float>();
            for (int i = 0; i < action.AttackCount; i++)
            {
                var executor = (ProjectileAttack)action.GetAttack(i);
                executor.OnExecuted += () =>
                {
                    shots.Add(executor);
                    velocities.Add(executor.LastProjectile.GetComponent<Rigidbody>().linearVelocity);
                    Vector3 origin = executor.LastProjectile.transform.position;
                    origins.Add(origin);
                    muzzleErrors.Add((origin - executor.Origin.position).sqrMagnitude);
                };
            }
            int hp = player.Mortal.HP;
            Begin(action);
            Transform alert = ActiveAlert();
            Check(alert != null && Mathf.Abs(alert.lossyScale.x - 3.8f) < 0.01f && Vector3.Angle(alert.forward, forward) < 0.1f,
                "The forward volley warns along the facing direction with a fixed 3.8m width.");
            yield return new WaitForSeconds(1.8f);
            Check(player.Mortal.HP == hp, "Level projectiles pass below an elevated target.");
            Check(origins.Count >= 2, "Both muzzles fire before the player moves.");
            Vector3 leftLane = origins[0] + forward * 8f;
            leftLane.y = start.y;
            PlaceTarget(leftLane);
            yield return WaitForRecovery(action);
            yield return new WaitForSeconds(0.55f);
            Check(shots.Count == 6 && shots.SequenceEqual(Enumerable.Range(0, 6).Select(i => action.GetAttack(i % 2))),
                "Six forward projectiles alternate muzzles.");
            Check(velocities.All(velocity => Vector3.Angle(velocity, forward) < 0.1f),
                "All six projectiles fly horizontally along the boss's facing.");
            float[] offsets = origins.Select(origin => Vector3.Dot(origin - start, right)).ToArray();
            Check(muzzleErrors.All(error => error < 0.000001f) &&
                offsets.Where((offset, index) => index % 2 == 0).All(offset => offset < 0f) &&
                offsets.Where((offset, index) => index % 2 == 1).All(offset => offset > 0f) &&
                offsets.All(offset => Mathf.Abs(offset) < 1.9f),
                "The shots start at their animated muzzles, including height, on separate sides of the warning.");
            Check(ActiveAlert() == null, "Volley warning clears when firing starts.");
            Check(player.Mortal.HP < hp, "Forward projectiles damage a grounded target on the left shot path.");
            action.ResetForStage();
        }

        private IEnumerator ValidateCharge(VanguardChargedShotAction action)
        {
            ResetPosition();
            PlaceTarget(start + Vector3.forward * 8f);
            Begin(action);
            Transform alert = ActiveAlert();
            Check(alert != null, "Charged shot warning starts with the windup.");
            yield return new WaitForSeconds(0.6f);
            PlaceTarget(start + Vector3.right * 7f);
            yield return null;
            yield return null;
            Check(Vector3.Angle(alert.forward, Vector3.right) < 1f && Vector3.Angle(boss.transform.forward, alert.forward) < 1f,
                "Charging boss and rectangle turn together.");

            var alertProperties = new MaterialPropertyBlock();
            var alertRenderer = alert.GetComponent<MeshRenderer>();
            float progress;
            do
            {
                yield return null;
                alertRenderer.GetPropertyBlock(alertProperties);
                progress = alertProperties.GetFloat("_Progress");
            } while (progress < 1f - 1f / action.WindupTime);
            double locked = Time.timeAsDouble;
            PlaceTarget(start + Vector3.back * 7f);
            int hp = player.Mortal.HP;
            yield return new WaitForSeconds(0.3f);
            Check(Vector3.Angle(alert.forward, Vector3.right) < 1f && action.Phase == ActionPhase.Windup,
                "Boss and warning hold the locked heading before the shot.");
            yield return WaitForRecovery(action);
            Check(Mathf.Abs((float)(Time.timeAsDouble - locked) - 1f) <= 2f * Frame, "Aim stays locked for one second.");
            Check(player.Mortal.HP == hp && ActiveAlert() == null, "Dodging after aim lock avoids the area.");
            action.ResetForStage();

            ResetPosition();
            PlaceTarget(start + Vector3.forward * 7f);
            hp = player.Mortal.HP;
            Begin(action);
            yield return WaitForRecovery(action);
            Check(player.Mortal.HP == hp - 35, "Charged rectangle applies real damage once.");
            var beam = boss.GetComponentInChildren<VanguardBeamEffect>();
            Check(beam != null && Vector3.Angle(beam.transform.forward, Vector3.forward) < 1f &&
                Mathf.Abs(beam.transform.lossyScale.x - 2f) < 0.01f && Mathf.Abs(EffectFloat(beam, "_Intensity") - 1.8f) < 0.01f,
                "The dedicated charged shot uses a wider and brighter beam.");
            Vector3 endpoint = beam.transform.TransformPoint(Vector3.forward);
            Transform muzzle = ((ProjectileAttack)Action<VanguardEightWayAction>().Attack).Origin;
            yield return new WaitForSeconds(0.18f);
            Check(Vector3.Distance(beam.transform.position, muzzle.position) < 0.08f &&
                Vector3.Distance(beam.transform.TransformPoint(Vector3.forward), endpoint) < 0.01f,
                "The beam follows the recoiling muzzle and keeps its locked endpoint.");
            yield return new WaitForSeconds(0.3f);
            Check(!beam.gameObject.activeSelf, "The beam expires and is ready for reuse.");
            action.ResetForStage();
        }

        private IEnumerator ValidateArenaReach(EnemyAttackAction action)
        {
            Check(NavMesh.SamplePosition(new Vector3(-23f, 0f, -23f), out NavMeshHit near, 1f, NavMesh.AllAreas) &&
                boss.Motor.Agent.Warp(near.position), "Boss can fire from the southwest corner.");
            // Use an offset diagonal that clears the central device.
            Check(NavMesh.SamplePosition(new Vector3(23f, 0f, 18f), out NavMeshHit far, 1f, NavMesh.AllAreas),
                "The far-side target is inside the arena.");
            PlaceTarget(near.position + (far.position - near.position).normalized * 7f);
            Begin(action);
            if (action is VanguardEightWayAction)
                yield return new WaitForSeconds(action.WindupTime + 1.3f);

            PlaceTarget(far.position);
            int hp = player.Mortal.HP;
            yield return null;
            yield return null;
            if (action is VanguardChargedShotAction)
            {
                Transform alert = ActiveAlert();
                Vector3 offset = alert != null ? alert.InverseTransformPoint(far.position) : Vector3.one;
                Check(alert != null && Mathf.Abs(offset.x) < 0.5f && Mathf.Abs(offset.z) < 0.5f,
                    "The charged shot warning reaches the target across the arena.");
            }

            yield return WaitForRecovery(action);
            Check(player.Mortal.HP == hp - 35, $"{action.GetType().Name} deals finisher damage across the arena.");
            var beam = boss.GetComponentInChildren<VanguardBeamEffect>();
            Check(beam != null, $"{action.GetType().Name} displays its beam.");
            float targetDistance = Vector3.Dot(far.position - beam.transform.position, beam.transform.forward);
            float beamLength = beam.transform.lossyScale.z;
            var arenaMask = ((MeleeAttackData)(action is VanguardEightWayAction ? action.GetAttack(2) : action.Attack).Data).ObstructionMask;
            RaycastHit[] contacts = Physics.RaycastAll(beam.transform.position, beam.transform.forward, 75f, arenaMask, QueryTriggerInteraction.Ignore);
            float wall = contacts.Where(hit => hit.collider.name.EndsWith("Wall", StringComparison.Ordinal))
                .Select(hit => hit.distance).DefaultIfEmpty(float.PositiveInfinity).Min();
            Check(beamLength >= targetDistance - 0.2f && beamLength <= wall + 0.05f,
                $"{action.GetType().Name} reaches across the arena and stops at solid world geometry.");
            action.ResetForStage();
        }

        private IEnumerator ValidateDash(VanguardDashAction action)
        {
            var executed = 0;
            var audibleReleases = 0;
            void RecordDash()
            {
                executed++;
                if (HasSpatialExecutionSound(action.Attack)) audibleReleases++;
            }
            action.Attack.OnExecuted += RecordDash;
            var observed = new HashSet<int>();
            UnityEngine.Random.State saved = UnityEngine.Random.state;
            for (int seed = 0; seed < 32 && observed.Count < 2; seed++)
            {
                UnityEngine.Random.InitState(seed);
                int expected = UnityEngine.Random.Range(2, 4);
                if (observed.Contains(expected)) continue;
                UnityEngine.Random.InitState(seed);
                ResetPosition();
                PlaceTarget(start + Vector3.forward * 3f);
                int hp = player.Mortal.HP;
                int before = executed;
                int beforeAudio = audibleReleases;
                Begin(action);
                Check(ActiveAlert() != null && sabers.All(saber => !saber.activeSelf), "Dash warns with sabers off.");
                yield return new WaitForSeconds(0.76f);
                Check(sabers.All(saber => saber.activeSelf) && boss.transform.position.z > start.z + 0.3f,
                    "Dash deploys both sabers and moves on the arena NavMesh.");
                var slash = boss.GetComponentInChildren<VanguardSlashEffect>();
                Check(slash != null && slash.name == "Vanguard Forward Slash" &&
                    Vector3.Distance(slash.transform.position, boss.transform.position + Vector3.up * 1.75f) < 0.03f,
                    "The forward crescent follows the moving boss through the swing.");
                yield return WaitForRecovery(action);
                Check(executed - before == expected, $"Dash chain executes {expected} contacts.");
                Check(audibleReleases - beforeAudio == expected, $"All {expected} dash releases play the spatial slash sound.");
                Check(player.Mortal.HP == hp - 21 * expected, "A collider in the path takes one hit per dash.");
                Check(sabers.All(saber => !saber.activeSelf) && ActiveAlert() == null, "Dash clears sabers and warning.");
                observed.Add(expected);
                action.ResetForStage();
            }
            action.Attack.OnExecuted -= RecordDash;
            UnityEngine.Random.state = saved;
            Check(observed.SetEquals(new[] { 2, 3 }), "Both chain lengths are reachable.");

            ResetPosition();
            PlaceTarget(start + Vector3.forward * 3f);
            int dodgeHp = player.Mortal.HP;
            PlayerActionValidationUtility.Set(action, "overrideAttackAlertLeadTime", true);
            PlayerActionValidationUtility.Set(action, "attackAlertLeadTime", 0.2f);
            Begin(action);
            Check(ActiveAlert() == null, "A timed dash warning stays hidden at the start of windup.");
            PlaceTarget(start + new Vector3(2.5f, 0f, 3f));
            yield return new WaitForSeconds(0.55f);
            Check(ActiveAlert() != null && action.Phase == ActionPhase.Windup, "Dash shows its warning in the configured lead window.");
            yield return new WaitForSeconds(0.57f);
            Check(player.Mortal.HP == dodgeHp, "Stepping outside the committed dash path avoids contact.");
            boss.Combat.CancelAll(ActionCancelReason.StageTransition);
            Check(!action.IsActive && sabers.All(saber => !saber.activeSelf) && ActiveAlert() == null,
                "Stage transition cancels the dash chain and clears its visuals.");
            action.ResetForStage();
            PlayerActionValidationUtility.Set(action, "overrideAttackAlertLeadTime", false);
        }

        private IEnumerator ValidateDashAtWalls(VanguardDashAction action)
        {
            var body = boss.GetComponent<CapsuleCollider>();
            var eastWall = GameObject.Find("East Wall").GetComponent<BoxCollider>();
            var northWall = GameObject.Find("North Wall").GetComponent<BoxCollider>();
            var origins = new[] { new Vector3(20f, 0f, -12f), new Vector3(20f, 0f, 20f) };
            var targets = new[] { new Vector3(23.3f, 0f, -6f), new Vector3(23f, 0f, 23f) };
            for (int i = 0; i < origins.Length; i++)
            {
                Check(NavMesh.SamplePosition(origins[i], out NavMeshHit hit, 1f, NavMesh.AllAreas) &&
                    boss.Motor.Agent.Warp(hit.position), "Start the dash near the arena perimeter.");
                PlaceTarget(targets[i]);
                Begin(action);
                Vector3 retreat = hit.position - (targets[i] - origins[i]).normalized * 5f;
                PlaceTarget(retreat);
                while (action.Phase == ActionPhase.Windup) yield return null;

                float furthestEast = body.bounds.max.x;
                float furthestNorth = body.bounds.max.z;
                float timeout = Time.time + 8f;
                while (action.Phase == ActionPhase.Active)
                {
                    CheckTimeout(Time.time < timeout, action);
                    furthestEast = Mathf.Max(furthestEast, body.bounds.max.x);
                    furthestNorth = Mathf.Max(furthestNorth, body.bounds.max.z);
                    yield return null;
                }

                float eastOverlap = furthestEast - eastWall.bounds.min.x;
                float northOverlap = furthestNorth - northWall.bounds.min.z;
                Check(eastOverlap >= -0.05f && (i == 0 || northOverlap >= -0.05f), "The dash reaches the inside of the perimeter.");
                Check(eastOverlap <= 0.001f && northOverlap <= 0.001f,
                    $"The body stays out of the walls during the dash (east {eastOverlap:F4}m, north {northOverlap:F4}m).");
                Check(action.Phase == ActionPhase.Recovery && boss.Motor.IsGrounded &&
                    Vector3.Distance(boss.transform.position, retreat) < Vector3.Distance(hit.position, retreat),
                    "The follow-up dashes turn away from the wall and finish back in the arena.");
                action.ResetForStage();
            }

            // The baked NavMesh can place this larger capsule close enough to overlap a wall before the dash.
            Vector3 corner = new Vector3(eastWall.bounds.min.x, 0f, northWall.bounds.min.z);
            Check(NavMesh.SamplePosition(corner, out NavMeshHit edge, 1f, NavMesh.AllAreas) &&
                boss.Motor.Agent.Warp(edge.position), "Start a dash at the closest NavMesh point to the corner.");
            PlaceTarget(edge.position + new Vector3(-4f, 0f, -4f));
            Check(body.bounds.max.x > eastWall.bounds.min.x && body.bounds.max.z > northWall.bounds.min.z,
                $"The corner starts with an existing wall overlap ({body.bounds.max.x:F3}, {body.bounds.max.z:F3}).");
            Begin(action);
            yield return new WaitForSeconds(action.WindupTime + 0.15f);
            Check(action.Phase == ActionPhase.Active && body.bounds.max.x < eastWall.bounds.min.x - 0.5f &&
                body.bounds.max.z < northWall.bounds.min.z - 0.5f, "A dash into the arena exits both existing wall overlaps.");
            boss.Combat.CancelAll(ActionCancelReason.StageTransition);
            action.ResetForStage();
        }

        private IEnumerator ValidateSpin(VanguardSpinAction action)
        {
            ResetPosition();
            PlaceTarget(start - Vector3.forward * 2.5f);
            int hp = player.Mortal.HP;
            bool played = false;
            void RecordSpin() => played = HasSpatialExecutionSound(action.Attack);
            action.Attack.OnExecuted += RecordSpin;
            Begin(action);
            Check(ActiveAlert() != null, "Spin warns even with the target behind the boss.");
            yield return new WaitForSeconds(0.7f);
            action.Attack.OnExecuted -= RecordSpin;
            Check(played, "Spin release plays its spatial slash sound at the attack origin.");
            Check(player.Mortal.HP == hp - 26 && sabers.All(saber => saber.activeSelf), "Spin damages the rear and deploys sabers.");
            Check(boss.GetComponentInChildren<VanguardSlashEffect>()?.name == "Vanguard Spin Slash",
                "The spin starts its circular blade effect at the hit.");
            CrowdControl status = boss.GetComponent<Combatant>().CrowdControl;
            Check(status.IsImmune && status.ApplyStun(1f) == null && status.ApplySlow(0.3f, 0.5f) == null,
                "A boss rejects timed stun and persistent slow.");
            Check(!status.IsStunned && status.MoveSpeedMultiplier == 1f && status.AttackSpeedMultiplier == 1f &&
                action.Phase == ActionPhase.Active && sabers.All(saber => saber.activeSelf),
                "Rejected crowd control leaves the spin and speed unchanged.");
            yield return WaitForRecovery(action);
            Check(sabers.All(saber => !saber.activeSelf) && ActiveAlert() == null, "Spin clears its visuals on recovery.");
            action.ResetForStage();
        }

        private bool HasSpatialExecutionSound(AttackBase attack)
        {
            AudioClip clip = attack.Data.ExecutionSfx;
            return playback != null && clip != null && playback.GetComponentsInChildren<AudioSource>().Any(source =>
                source.clip == clip && Mathf.Approximately(source.spatialBlend, 1f) &&
                (source.transform.position - attack.LastAttackPosition).sqrMagnitude < 0.0001f);
        }

        private IEnumerator ValidateGroundSlam(VanguardGroundSlamAction action)
        {
            var impacts = new List<Vector3>();
            action.Attack.OnExecuted += () => impacts.Add(boss.transform.position);
            var animator = boss.GetComponentInChildren<Animator>();
            Vector3 first = start + Vector3.forward * 7f;
            Vector3 second = start + new Vector3(3f, 0f, 13f);
            UnityEngine.Random.State random = UnityEngine.Random.state;
            int doubleSeed = SeedForRoll(0.67f, 0.7f);
            int singleSeed = SeedForRoll(0.7f, 0.73f);

            ResetPosition();
            PlaceTarget(first);
            int hp = player.Mortal.HP;
            UnityEngine.Random.InitState(doubleSeed);
            Begin(action);
            double started = Time.timeAsDouble;
            Check(Mathf.Abs(action.AttackAlertLeadTime - 0.4f) < 0.001f && ActiveAlert() == null,
                "The saved slam waits to show the warning until 0.4 seconds before touchdown.");
            yield return new WaitForSeconds(0.85f);
            Check(!boss.Motor.IsGrounded && boss.transform.position.y > start.y + 2.2f &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("GroundSlam"), "Leap lifts the body and plays the saved slam animation.");
            Check(ActiveAlert() == null && player.Mortal.HP == hp && impacts.Count == 0,
                "The warning stays hidden through the ascent and no damage is applied in flight.");
            while (ActiveAlert() == null && action.Phase == ActionPhase.Windup) yield return null;
            Transform alert = ActiveAlert();
            double alertAt = Time.timeAsDouble;
            var warning = new MaterialPropertyBlock();
            alert?.GetComponent<MeshRenderer>().GetPropertyBlock(warning);
            Check(alert != null && AtLanding(alert.position, first) &&
                warning.GetFloat("_Shape") == (float)AttackAlertShape.Circle &&
                Mathf.Abs(warning.GetFloat("_Range") - 4.2f) < 0.001f &&
                Mathf.Abs((float)(alertAt - started) - (88f / 60f - action.AttackAlertLeadTime)) < 2f * Frame &&
                warning.GetFloat("_Progress") < 0.1f, "The circle appears on the ground during descent with an empty fill.");
            yield return new WaitForSeconds(0.3f);
            alert.GetComponent<MeshRenderer>().GetPropertyBlock(warning);
            Check(AtLanding(alert.position, first) && warning.GetFloat("_Progress") > 0.5f && impacts.Count == 0,
                "The warning stays at the landing point and fills toward the impact.");
            while (action.Phase == ActionPhase.Windup) yield return null;
            Check(impacts.Count == 1 && AtLanding(impacts[0], first) && player.Mortal.HP == hp - 32 &&
                action.Phase == ActionPhase.Active && boss.Motor.IsGrounded && ActiveAlert() == null,
                "The first landing damages once, restores navigation, and begins the follow-up pause.");
            var slam = boss.GetComponentInChildren<VanguardGroundSlamEffect>();
            Check(slam != null && AtLanding(slam.transform.position, first) &&
                slam.GetComponentsInChildren<ParticleSystem>().Count(particles => particles.particleCount > 0) == 2 &&
                Mathf.Abs(EffectFloat(slam, "_Radius") - 4.2f) < 0.001f,
                "The first strike emits dust and debris at the landing point and sizes the shockwave to the impact.");
            Check(action.CooldownRemaining > 13.8f && action.CooldownRemaining <= 14f, "Cooldown starts on the first impact.");

            PlaceTarget(second);
            yield return new WaitForSeconds(1.45f);
            Check(ActiveAlert() == null && animator.GetCurrentAnimatorStateInfo(0).IsName("GroundSlam"),
                "The second leap also begins without a warning.");
            yield return new WaitForSeconds(1f);
            Check(ActiveAlert() != null && AtLanding(ActiveAlert().position, second) &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("GroundSlam"), "The follow-up warns during its descent at the new player position.");
            yield return WaitForRecovery(action);
            Check(impacts.Count == 2 && AtLanding(impacts[1], second) && player.Mortal.HP == hp - 64 &&
                action.CooldownRemaining < 12f && !action.TryStartFor(player),
                "The second landing deals damage without resetting the cooldown.");
            Check(slam.gameObject.activeSelf && AtLanding(slam.transform.position, second),
                "The follow-up plays the effect again at the new strike point.");
            action.ResetForStage();

            ResetPosition();
            PlaceTarget(first);
            hp = player.Mortal.HP;
            float savedLeadTime = action.AttackAlertLeadTime;
            PlayerActionValidationUtility.Set(action, "attackAlertLeadTime", 0.2f);
            UnityEngine.Random.InitState(singleSeed);
            Begin(action);
            started = Time.timeAsDouble;
            while (ActiveAlert() == null && action.Phase == ActionPhase.Windup) yield return null;
            Check(ActiveAlert() != null &&
                Mathf.Abs((float)(Time.timeAsDouble - started) - (88f / 60f - 0.2f)) < 2f * Frame,
                "Tuning the alert lead time to 0.2 seconds delays the warning.");
            PlaceTarget(first + Vector3.right * 6f);
            yield return WaitForRecovery(action);
            Check(impacts.Count == 3 && AtLanding(impacts[2], first) && player.Mortal.HP == hp,
                "The single-leap roll lands once at its warning and misses a player who left the circle.");
            action.ResetForStage();
            PlayerActionValidationUtility.Set(action, "attackAlertLeadTime", savedLeadTime);

            ResetPosition();
            PlaceTarget(first);
            Begin(action);
            yield return new WaitForSeconds(1.2f);
            Check(ActiveAlert() != null && !boss.Motor.IsGrounded, "The warning is visible before the airborne cancellation.");
            boss.Combat.CancelAll(ActionCancelReason.StageTransition);
            Check(boss.Motor.IsGrounded && boss.Motor.Agent.updatePosition && Mathf.Abs(boss.transform.position.y - start.y) < 0.05f &&
                ActiveAlert() == null, "Cancelling an airborne leap restores the agent and clears the warning.");
            yield return new WaitForSeconds(0.8f);
            Check(impacts.Count == 3 && player.Mortal.HP == hp && !slam.gameObject.activeSelf,
                "Cancelled jumps produce neither a delayed hit nor impact particles.");

            ResetPosition();
            PlaceTarget(first);
            PlayerActionValidationUtility.Set(action, "attackAlertLeadTime", 0f);
            UnityEngine.Random.InitState(singleSeed);
            Begin(action);
            yield return new WaitForSeconds(1.3f);
            Check(ActiveAlert() == null && action.Phase == ActionPhase.Windup, "Zero disables the landing warning.");
            yield return WaitForRecovery(action);
            Check(ActiveAlert() == null && impacts.Count == 4 && player.Mortal.HP == hp - 32,
                "Disabling the warning preserves the landing and its damage.");
            action.ResetForStage();
            PlayerActionValidationUtility.Set(action, "attackAlertLeadTime", savedLeadTime);
            UnityEngine.Random.state = random;
        }

        private static float EffectFloat(EffectBase effect, string name)
        {
            var properties = new MaterialPropertyBlock();
            effect.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
            return properties.GetFloat(name);
        }

        private static bool AtLanding(Vector3 actual, Vector3 destination)
        {
            return Vector3.Distance(actual, destination) < 0.08f;
        }

        private static int SeedForRoll(float min, float max)
        {
            for (int seed = 0; seed < 512; seed++)
            {
                UnityEngine.Random.InitState(seed);
                float roll = UnityEngine.Random.value;
                if (roll >= min && roll < max) return seed;
            }
            throw new InvalidOperationException($"No test seed for a roll between {min} and {max}.");
        }

        private IEnumerator ValidateWeakPoint()
        {
            ResetPosition();
            boss.enabled = false;
            var animator = boss.GetComponentInChildren<Animator>();
            Hitbox head = boss.GetComponentsInChildren<Hitbox>().Single(hitbox => hitbox.IsCritical);
            Collider headCollider = head.GetComponent<Collider>();
            var bossActor = boss.GetComponent<Combatant>();
            Check(headCollider.isTrigger && head.transform.parent == animator.GetBoneTransform(HumanBodyBones.Head) &&
                head.GetComponent<Renderer>() == null && !boss.transform.Find("Head").gameObject.activeSelf,
                "The critical trigger follows the humanoid head and the old visible marker is disabled.");
            Check(bossActor.RequireHitbox && !Hitbox.TryResolve(boss.GetComponent<CapsuleCollider>(), out _, out _),
                "The solid movement capsule cannot intercept shots as body damage.");

            var shooter = new GameObject("Vanguard Rifle Probe");
            HitscanAttack rifle = PlayerActionValidationUtility.CreateAttack<HitscanAttack>(shooter);
            rifle.Owner.Faction = Faction.Player;
            var data = Instantiate(AssetDatabase.LoadAssetAtPath<HitscanAttackData>("Assets/Data/Attacks/SoldierRifleAttack.asset"));
            PlayerActionValidationUtility.Set(data, "crowdControl", new CrowdControlData(CrowdControlType.Stun, 2f));
            PlayerActionValidationUtility.Set(rifle, "data", data);
            PlayerActionValidationUtility.Set(rifle, "origin", shooter.transform);
            PlayerAttackActionBase shot = PlayerActionValidationUtility.For(rifle);
            shooter.transform.position = start + new Vector3(0f, 1.4f, 7f);
            // Keep the rifle path clear of the separate Vanguard target fixture.
            PlaceTarget(start + Vector3.right * 8f);

            int hp = bossActor.Mortal.HP;
            animator.Play("Base Layer.Idle", 0, 0f);
            animator.Update(0f);
            animator.speed = 0f;
            Physics.SyncTransforms();
            Check(shot.TryStart(shooter.transform, start + Vector3.up * 1.4f), "Fire one rifle round at the body.");
            yield return null; yield return null;
            Check(bossActor.Mortal.HP == hp - 13 && !bossActor.IsStunned,
                "A status-inflicting rifle round deals ordinary body damage without stunning the boss.");

            Check(shot.TryStart(shooter.transform, headCollider.bounds.center), "Fire one rifle round at the idle head.");
            yield return null; yield return null;
            Check(bossActor.Mortal.HP == hp - 39, "The idle head takes a critical rifle hit.");
            Vector3 idleHead = headCollider.bounds.center;

            animator.Play("Base Layer.EightWayShot", 0, 0.14f);
            animator.Update(0f);
            Physics.SyncTransforms();
            Check(Vector3.Distance(idleHead, headCollider.bounds.center) > 0.05f, "The head trigger moves with the attack pose.");
            Check(shot.TryStart(shooter.transform, headCollider.bounds.center), "Fire one rifle round at the moving head.");
            yield return null; yield return null;
            Check(bossActor.Mortal.HP == hp - 65, "The head takes critical damage during the attack pose.");

            yield return new WaitForSeconds(data.SpreadResetDelay + Frame);
            animator.Play("Base Layer.Idle", 0, 0f);
            animator.Update(0f);
            Physics.SyncTransforms();
            Collider forearm = FindForearm();
            shooter.transform.position = forearm.bounds.center + boss.transform.right * 2.5f;
            Check(shot.TryStart(shooter.transform, forearm.bounds.center), "Fire a rifle round at the idle right forearm.");
            yield return null; yield return null;
            Check(bossActor.Mortal.HP == hp - 78, "The idle forearm takes normal damage with the arm lowered.");

            Destroy(shooter);
            Destroy(data);
            animator.speed = 1f;
            boss.enabled = true;
        }

        private static GameObject FindSaber(Transform attachment)
        {
            for (Transform current = attachment; current != null; current = current.parent)
                if (current.name == "Melee Unit Saber Tripo") return current.gameObject;
            return null;
        }

        private void Begin(EnemyActionBase action)
        {
            Check(action.TryStartFor(player), $"Start {action.GetType().Name}.");
        }

        private IEnumerator WaitForRecovery(EnemyActionBase action)
        {
            double timeout = Time.timeAsDouble + 8d;
            while (action.Phase == ActionPhase.Windup || action.Phase == ActionPhase.Active)
            {
                CheckTimeout(Time.timeAsDouble < timeout, action);
                yield return null;
            }
            Check(action.Phase == ActionPhase.Recovery, $"{action.GetType().Name} reaches recovery.");
        }

        private static void CheckTimeout(bool withinTime, EnemyActionBase action)
        {
            if (!withinTime) throw new InvalidOperationException($"Timed out waiting for {action.GetType().Name}.");
        }

        private T Action<T>() where T : EnemyActionBase => boss.Combat.Actions.OfType<T>().Single();

        private Transform ActiveAlert()
        {
            return boss.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(renderer => renderer.name == "Attack Alert")?.transform;
        }

        private void ResetPosition()
        {
            Check(boss.Motor.Agent.Warp(start), "Boss can warp to the test position.");
            boss.transform.rotation = Quaternion.identity;
            Physics.SyncTransforms();
        }

        private void PlaceTarget(Vector3 position)
        {
            player.transform.position = position;
            Physics.SyncTransforms();
        }

        private static Combatant CreateTarget(Vector3 position)
        {
            var target = new GameObject("Vanguard Validation Target");
            target.layer = LayerMask.NameToLayer("Ignore Raycast");
            target.transform.position = position;
            var capsule = target.AddComponent<CapsuleCollider>();
            capsule.radius = 0.35f;
            capsule.height = 2f;
            capsule.center = Vector3.up;
            var combatant = target.AddComponent<Combatant>();
            combatant.Faction = Faction.Player;
            PlayerActionValidationUtility.Set(combatant.Mortal, "hp", 500);
            Physics.SyncTransforms();
            return combatant;
        }

        private void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
            checks++;
        }
    }
}
