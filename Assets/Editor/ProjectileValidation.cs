using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectU.Editor
{
    [InitializeOnLoad]
    public static class ProjectileValidation
    {
        private const string Running = "ProjectU.ProjectileValidation";
        private static ProjectilePool pool;
        private static ProjectileBase bullet;
        private static ProjectileBase grenade;
        private static ProjectileBase empGrenade;
        private static ProjectileAttackData bulletData;
        private static ProjectileAttackData grenadeData;
        private static GameObject owner;
        private static float started;
        private static int phase;
        private static int impactCount;

        private static void CountImpact(ProjectileBase shot, Vector3 point, Vector3 normal)
        {
            if (shot.IsActive && normal.y > 0.9f && Mathf.Abs(point.y) < 0.1f) impactCount++;
        }

        static ProjectileValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                EditorApplication.update += Tick;
            };
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            GameFlowValidationUtility.DisableAutomaticGameFlow();
            SessionState.SetBool(Running, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Tick()
        {
            try
            {
                if (phase == 0)
                {
                    pool = UnityEngine.Object.FindFirstObjectByType<ProjectilePool>();
                    owner = UnityEngine.Object.FindFirstObjectByType<PlayerInputReader>().gameObject;
                    bulletData = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/TempSecondaryFire.asset");
                    grenadeData = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/SoldierGrenadeAttack.asset");
                    var empData = AssetDatabase.LoadAssetAtPath<ProjectileAttackData>("Assets/Data/Attacks/SoldierEmpGrenadeAttack.asset");
                    Check(pool.TotalCount == 40, "Bullet, tactical grenade and EMP grenade prewarm count");
                    Check(pool.Spawn(bulletData.ProjectilePrefab, owner, Vector3.zero, Vector3.forward, default(ProjectileLaunchData)) == null &&
                        pool.ActiveCount == 0, "Missing flight data does not rent a projectile");
                    bullet = pool.Spawn(bulletData.ProjectilePrefab, owner, new Vector3(0, 10, 0), Vector3.forward, bulletData.Speed, bulletData.Lifetime);
                    grenade = pool.Spawn(grenadeData.ProjectilePrefab, owner, new Vector3(2, 10, 0), Vector3.forward, grenadeData.Speed, grenadeData.Lifetime);
                    empGrenade = pool.Spawn(empData.ProjectilePrefab, owner, new Vector3(4, 10, 0), Vector3.forward, empData.Speed, empData.Lifetime);
                    Check(grenade != null && empGrenade != null && grenade.GetComponentInChildren<ParticleSystem>(true).name == "Explosion" &&
                        empGrenade.GetComponentInChildren<ParticleSystem>(true).name == "EMP Magnetic Field" && pool.TotalCount == 40,
                        "Both grenade types rent the correct prewarmed prefab");
                    Check(Mathf.Approximately(bullet.GetComponent<Rigidbody>().linearVelocity.magnitude, bulletData.Speed) &&
                        Mathf.Approximately(grenade.MaxLifeTime, grenadeData.Lifetime), "Explicit launch speed and lifetime");
                    Check(Physics.GetIgnoreCollision(bullet.GetComponent<Collider>(), owner.GetComponent<Collider>()), "Owner collision ignored");
                    started = Time.time;
                    phase = 1;
                }
                else if (phase == 1 && Time.time - started > 0.25f)
                {
                    Check(Mathf.Abs(bullet.transform.position.y - 10f) < 0.05f, "Bullet straight flight");
                    Check(grenade.transform.position.y < 9.9f, "Grenade gravity");
                    bullet.Despawn();
                    Check(!Physics.GetIgnoreCollision(bullet.GetComponent<Collider>(), owner.GetComponent<Collider>()), "Owner collision restored");
                    // Fire into the arena floor to check collision-driven return.
                    bullet = pool.Spawn(bulletData.ProjectilePrefab, owner, new Vector3(5, 2, 0), Vector3.down, bulletData.Speed, bulletData.Lifetime);
                    impactCount = 0;
                    bullet.OnImpacted += CountImpact;
                    phase = 2;
                }
                else if (phase == 2 && Time.time - started > 3.2f)
                {
                    bullet.OnImpacted -= CountImpact;
                    Check(impactCount == 1, "Floor collision reports one impact at the contact surface");
                    Check(!bullet.IsActive, "Bullet collision return");
                    Check(!grenade.IsActive && !empGrenade.IsActive && pool.ActiveCount == 0, "Both grenade fuses and returns");
                    ProjectileBase prefab = bulletData.ProjectilePrefab;
                    for (int i = 0; i < 128; i++)
                        Check(pool.Spawn(prefab, owner, new Vector3(i * 2, 100, 0), Vector3.forward, bulletData.Speed, bulletData.Lifetime) != null, "Pool growth");
                    Check(pool.Spawn(prefab, owner, Vector3.zero, Vector3.forward, bulletData.Speed, bulletData.Lifetime) == null, "Pool capacity");
                    pool.ReturnAll();
                    Check(pool.ActiveCount == 0, "Return all");
                    ProjectileBase reused = pool.Spawn(prefab, owner, new Vector3(0, 10, 0), Vector3.forward, bulletData.Speed * 2f, bulletData.Lifetime * 0.5f);
                    Check(reused.IsActive && reused.Owner == owner && Mathf.Approximately(reused.Speed, bulletData.Speed * 2f) &&
                        Mathf.Approximately(reused.EffectiveLifeTime, bulletData.Lifetime * 0.5f), "Reuse resets state and uses the new flight data");
                    pool.gameObject.SetActive(false);
                    Check(pool.ActiveCount == 0 && !reused.IsActive, "Pool disable returns active instances");
                    pool.gameObject.SetActive(true);
                    Debug.Log("PROJECTILE VALIDATION PASSED: prewarm, straight flight, gravity, collision return, fuse, owner filtering, capacity, reuse.");
                    Finish(0);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        private static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(code);
        }
    }
}


