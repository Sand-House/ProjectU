using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    [Serializable]
    public sealed class HitscanAttack : AttackBase
    {
        private const float MinDebugLineWidth = 0.001f;

        [SerializeField] private HitscanAttackData data;
        [Header("Debug")]
        [SerializeField] private bool drawDebugLine = true;
        [SerializeField] private Color debugLineColor = Color.yellow;
        [SerializeField, Min(0f)] private float debugLineDuration = 1f;
        [SerializeField, Min(MinDebugLineWidth)] private float debugLineWidth = 0.02f;
        private readonly List<DebugShot> debugShots = new List<DebugShot>();
        private Material debugLineMaterial;
        private int consecutiveShots;
        private double lastShotAt = double.NegativeInfinity;
        private float spreadAngleMultiplier = 1f;

        public override AttackDataBase Data => data;
        public int ConsecutiveShots => data == null || Time.timeAsDouble - lastShotAt >= data.SpreadResetDelay ? 0 : consecutiveShots;
        public Vector3 LastShotDirection { get; private set; }
        public Vector3 LastShotEndPoint { get; private set; }
        public float LastSpreadAngle { get; private set; }
        // Runtime modifiers for the executing shot.
        internal float SpreadAngleOffset { get; set; }
        public float SpreadAngleMultiplier
        {
            get => spreadAngleMultiplier;
            set => spreadAngleMultiplier = Mathf.Clamp01(AttackDataBase.FiniteAtLeast(value, 0f));
        }

        protected override bool ExecuteAttack(ActionBase action, Vector3 origin, Vector3 direction, in DamageContext context,
            int bonusEnemyPenetration)
        {
            consecutiveShots = ConsecutiveShots == int.MaxValue ? int.MaxValue : ConsecutiveShots + 1;
            lastShotAt = Time.timeAsDouble;
            float spreadAngle = Mathf.Clamp(data.SpreadAngle + SpreadAngleOffset, 0f, HitscanAttackData.MaxSpreadAngle);
            LastSpreadAngle = consecutiveShots >= data.SpreadStartShot ? spreadAngle * SpreadAngleMultiplier : 0f;
            if (LastSpreadAngle > 0f)
            {
                // Uniform solid-angle distribution inside the cone.
                float cosine = Mathf.Lerp(1f, Mathf.Cos(LastSpreadAngle * Mathf.Deg2Rad), UnityEngine.Random.value);
                float sine = Mathf.Sqrt(Mathf.Max(0f, 1f - cosine * cosine));
                float azimuth = UnityEngine.Random.value * Mathf.PI * 2f;
                direction = Quaternion.LookRotation(direction) * new Vector3(sine * Mathf.Cos(azimuth), sine * Mathf.Sin(azimuth), cosine);
            }
            LastShotDirection = direction;
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, data.MaxDistance, data.HitMask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var visited = new HashSet<Combatant>();
            long remainingTargets = 1L + data.EnemyPenetrationCount + Mathf.Max(0, bonusEnemyPenetration);
            Vector3 endPoint = origin + direction * data.MaxDistance;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<ProjectileBase>() != null) continue;
                if (Hitbox.TryResolve(hit.collider, out Combatant target, out bool critical))
                {
                    if (!context.CanHit(target) || !visited.Add(target)) continue;
                    DamageResolver.Apply(context, target, critical);
                    if (--remainingTargets == 0)
                    {
                        endPoint = hit.point;
                        break;
                    }
                }
                else if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Combatant>() == null)
                {
                    endPoint = hit.point;
                    break;
                }
            }
            LastShotEndPoint = endPoint;
            if (drawDebugLine) DrawShotLine(origin, endPoint);
            return true; // A miss still counts as a shot.
        }

        private void DrawShotLine(Vector3 start, Vector3 end)
        {
            if (debugLineMaterial == null)
            {
                // Resources keeps this shader available in player builds as well as the Editor.
                Shader shader = Resources.Load<Shader>("HitscanDebugLine");
                if (shader == null) return;
                debugLineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            DebugShot shot = debugShots.Find(item => !item.Renderer.enabled);
            if (shot == null)
            {
                var lineObject = new GameObject("Hitscan Debug Line")
                {
                    layer = Owner.gameObject.layer,
                    hideFlags = HideFlags.DontSave
                };
                lineObject.transform.SetParent(OwnerTransform, false);
                var line = lineObject.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.sharedMaterial = debugLineMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                line.allowOcclusionWhenDynamic = false;
                shot = new DebugShot { Renderer = line };
                debugShots.Add(shot);
            }

            shot.Renderer.SetPosition(0, start);
            shot.Renderer.SetPosition(1, end);
            shot.Renderer.startColor = shot.Renderer.endColor = debugLineColor;
            shot.Renderer.widthMultiplier = AttackDataBase.FiniteAtLeast(debugLineWidth, MinDebugLineWidth);
            shot.Renderer.enabled = true;
            shot.ExpiresAt = Time.timeAsDouble + AttackDataBase.FiniteAtLeast(debugLineDuration, 0f);
            shot.Frame = Time.frameCount;
        }

        internal override void Tick()
        {
            foreach (DebugShot shot in debugShots)
            {
                // A zero duration still displays the firing frame, like Debug.DrawLine.
                if (shot.Renderer != null && (!Enabled || !drawDebugLine ||
                    (shot.Frame != Time.frameCount && Time.timeAsDouble >= shot.ExpiresAt)))
                    shot.Renderer.enabled = false;
            }
        }

        internal override void Deactivate()
        {
            foreach (DebugShot shot in debugShots)
                if (shot.Renderer != null) shot.Renderer.enabled = false;
        }

        protected override void Dispose()
        {
            foreach (DebugShot shot in debugShots)
                if (shot.Renderer != null) UnityEngine.Object.Destroy(shot.Renderer.gameObject);
            debugShots.Clear();
            if (debugLineMaterial != null) UnityEngine.Object.Destroy(debugLineMaterial);
            debugLineMaterial = null;
        }

        private sealed class DebugShot
        {
            public LineRenderer Renderer;
            public double ExpiresAt;
            public int Frame;
        }
    }
}
