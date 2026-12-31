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
            Check(manager.TrySpawn(EnemyType.Vanguard, 1, out EnemyAI[] units), manager.LastError);
            boss = units.Single();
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
            yield return new WaitForSeconds(0.7f);

            yield return ValidateEightWay(Action<VanguardEightWayAction>());
            yield return ValidateArenaReach(Action<VanguardEightWayAction>());
            yield return ValidateBurst(Action<VanguardBurstAction>());
            yield return ValidateCharge(Action<VanguardChargedShotAction>());
            yield return ValidateArenaReach(Action<VanguardChargedShotAction>());
            yield return ValidateDash(Action<VanguardDashAction>());
            yield return ValidateDashAtWalls(Action<VanguardDashAction>());
            yield return ValidateSpin(Action<VanguardSpinAction>());
            yield return ValidateGroundSlam(Action<VanguardGroundSlamAction>());
            yield return ValidateWeakPoint();

            foreach (EnemyActionBase action in actions) action.ResetForStage();
            boss.Sensor.SetPlayer(player);
            boss.Sensor.enabled = true;
            ResetPosition();
            PlaceTarget(start + Vector3.forward * 14f);
            for (int i = 0; i < 20 && !boss.Combat.IsBusy; i++) yield return null;
            Check(Action<VanguardGroundSlamAction>().Phase == ActionPhase.Windup, "AI selects the new leap at medium range.");
            boss.gameObject.SetActive(false);
            Check(ActiveAlert() == null && sabers.All(saber => !saber.activeSelf), "Disable cleans warnings and saber models.");
        }

        private IEnumerator ValidateEightWay(VanguardEightWayAction action)
        {
            var shots = new List<Vector3>();
            var launchHeights = new List<float>();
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
                    launchHeights.Add(projectile.transform.position.y);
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
            Check(Mathf.Abs(openingShot.transform.position.y - launchHeights[0]) < 0.001f,
                "The opening projectile keeps its launch height in flight.");
            PlaceTarget(start + Vector3.forward * 8f);
            while (shots.Count < 8 && action.IsActive) yield return null;
            Check(shots.Count == 8, "Four pairs spawn eight pooled projectiles.");
            Check(shots.All(shot => Mathf.Abs(shot.y) < 0.001f) &&
                launchHeights.All(height => Mathf.Abs(height - (start.y + 1.2f)) < 0.001f),
                "All eight projectiles launch horizontally at the same grounded height.");
            float[] yaw = { 0f, 180f, 90f, -90f, -45f, 135f, -135f, 45f };
            for (int i = 0; i < yaw.Length; i++)
                Check(Vector3.Angle(Vector3.ProjectOnPlane(shots[i], Vector3.up), Quaternion.Euler(0f, yaw[i], 0f) * Vector3.forward) < 1f,
                    $"Eight-way heading {i + 1}.");
            float[] turns = { 90f, -135f, -90f };
            for (int i = 0; i < turns.Length; i++)
                Check(Mathf.Abs(Mathf.DeltaAngle(roots[i * 2], roots[i * 2 + 2]) - turns[i]) < 1f,
                    $"Eight-way scripted turn {i + 1}.");
            Check(player.Mortal.HP < damageBefore, "Opening projectile damages the target.");
            PlaceTarget(start + new Vector3(5.6f, 0f, 2.3f));
            damageBefore = player.Mortal.HP;
            yield return WaitForRecovery(action);
            Check(player.Mortal.HP == damageBefore - 35 && ActiveAlert() == null, "Eight-way finisher reacquires the target and applies area damage.");
            Check(action.CooldownRemaining > 20f && !action.TryStartFor(player), "Eight-way starts its own cooldown.");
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
                    muzzleErrors.Add(Vector3.ProjectOnPlane(origin - executor.Origin.position, Vector3.up).sqrMagnitude);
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
            Check(velocities.All(velocity => Vector3.Angle(velocity, forward) < 0.1f) &&
                origins.All(origin => Mathf.Abs(origin.y - (start.y + 1.2f)) < 0.001f),
                "All six projectiles fly parallel to the boss's facing at a fixed height.");
            float[] offsets = origins.Select(origin => Vector3.Dot(origin - start, right)).ToArray();
            Check(muzzleErrors.All(error => error < 0.0001f) &&
                offsets.Where((offset, index) => index % 2 == 0).All(offset => offset < 0f) &&
                offsets.Where((offset, index) => index % 2 == 1).All(offset => offset > 0f) &&
                offsets.All(offset => Mathf.Abs(offset) < 1.9f),
                "The shots start at their animated muzzles on separate sides of the warning.");
            Check(ActiveAlert() == null, "Volley warning clears when firing starts.");
            Check(player.Mortal.HP < hp, "Forward projectiles damage a target on the left shot path.");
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
            var impact = boss.GetComponentInChildren<SlayerImpactEffect>();
            Bounds arena = GameObject.Find("Arena Floor (50 x 50)").GetComponent<Collider>().bounds;
            float diagonal = new Vector2(arena.size.x, arena.size.z).magnitude;
            Check(impact != null && impact.transform.lossyScale.z >= diagonal,
                $"{action.GetType().Name} shows an impact at least as long as the arena diagonal.");
            action.ResetForStage();
        }

        private IEnumerator ValidateDash(VanguardDashAction action)
        {
            var executed = 0;
            action.Attack.OnExecuted += () => executed++;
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
                Begin(action);
                Check(ActiveAlert() != null && sabers.All(saber => !saber.activeSelf), "Dash warns with sabers off.");
                yield return new WaitForSeconds(0.76f);
                Check(sabers.All(saber => saber.activeSelf) && boss.transform.position.z > start.z + 0.3f,
                    "Dash deploys both sabers and moves on the arena NavMesh.");
                yield return WaitForRecovery(action);
                Check(executed - before == expected, $"Dash chain executes {expected} contacts.");
                Check(player.Mortal.HP == hp - 21 * expected, "A collider in the path takes one hit per dash.");
                Check(sabers.All(saber => !saber.activeSelf) && ActiveAlert() == null, "Dash clears sabers and warning.");
                observed.Add(expected);
                action.ResetForStage();
            }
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
            Begin(action);
            Check(ActiveAlert() != null, "Spin warns even with the target behind the boss.");
            yield return new WaitForSeconds(0.7f);
            Check(player.Mortal.HP == hp - 26 && sabers.All(saber => saber.activeSelf), "Spin damages the rear and deploys sabers.");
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
            Check(impacts.Count == 3 && player.Mortal.HP == hp, "Cancelled jumps do not apply delayed damage.");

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
