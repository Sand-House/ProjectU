using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectU
{
    public sealed class VanguardGroundSlamEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private static readonly int Radius = Shader.PropertyToID("_Radius");

        [SerializeField] private Material dustMaterial;
        [SerializeField] private Material debrisMaterial;
        private Mesh rubble;
        private Impact impact;

        private void Awake()
        {
            rubble = CreateRubble();
            CreateBurst("Dust", false, dustMaterial);
            CreateBurst("Debris", true, debrisMaterial);
        }

        internal override bool TryBegin(object source)
        {
            if (!(source is Impact strike)) return false;
            impact = strike;
            return base.TryBegin(source);
        }

        protected override void UpdateVisual(float progress)
        {
            Place(impact.Center + Vector3.up * 0.045f, 1f);
            SetFloat(Radius, impact.Radius);
            SetFloat(Progress, progress);
        }

        protected override Mesh CreateMesh()
        {
            return new Mesh
            {
                name = "Slam Shockwave",
                vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(-1f, 0f, 1f),
                    new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, -1f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                bounds = new Bounds(Vector3.zero, new Vector3(20f, 0.25f, 20f))
            };
        }

        private void CreateBurst(string layerName, bool debris, Material material)
        {
            var layer = new GameObject(layerName);
            layer.SetActive(false);
            layer.transform.SetParent(transform, false);
            layer.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem particles = layer.AddComponent<ParticleSystem>();
            particles.useAutoRandomSeed = false;
            particles.randomSeed = debris ? 127u : 385u;

            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.startLifetime = debris ? new ParticleSystem.MinMaxCurve(0.42f, 0.86f) : new ParticleSystem.MinMaxCurve(0.68f, 1.26f);
            main.startSpeed = debris ? new ParticleSystem.MinMaxCurve(4.2f, 9.4f) : new ParticleSystem.MinMaxCurve(2.2f, 5.1f);
            main.startSize = debris ? new ParticleSystem.MinMaxCurve(0.1f, 0.41f) : new ParticleSystem.MinMaxCurve(0.58f, 1.42f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = debris ? new ParticleSystem.MinMaxGradient(new Color(0.29f, 0.24f, 0.21f), new Color(0.62f, 0.47f, 0.33f)) :
                new ParticleSystem.MinMaxGradient(new Color(0.32f, 0.29f, 0.26f, 0.62f), new Color(0.71f, 0.57f, 0.42f, 0.65f));
            main.gravityModifier = debris ? 1.35f : 0f;
            main.maxParticles = 64;

            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(debris ? new[] { new ParticleSystem.Burst(0f, 28) } :
                new[] { new ParticleSystem.Burst(0f, 34), new ParticleSystem.Burst(0.075f, 16) });

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = debris ? 62f : 78f;
            shape.radius = debris ? 0.45f : 0.62f;
            shape.radiusThickness = 1f;

            var fading = particles.colorOverLifetime;
            fading.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(debris ? 1f : 0.3f, 0f), new GradientAlphaKey(1f, 0.16f),
                    new GradientAlphaKey(debris ? 1f : 0.64f, 0.58f), new GradientAlphaKey(0f, 1f) });
            fading.color = gradient;

            var spin = particles.rotationOverLifetime;
            spin.enabled = true;
            spin.z = debris ? new ParticleSystem.MinMaxCurve(-8f, 8f) : new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
            if (debris)
            {
                var collision = particles.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.enableDynamicColliders = false;
                collision.quality = ParticleSystemCollisionQuality.Medium;
                collision.bounce = 0.22f;
                collision.dampen = 0.28f;
            }
            else
            {
                var size = particles.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.42f, 1f, 1.8f));
                var drag = particles.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 1.2f;
                drag.dampen = 0.22f;
            }

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.renderMode = debris ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
            if (debris) renderer.mesh = rubble;
            layer.SetActive(true);
        }

        private static Mesh CreateRubble()
        {
            var corners = new[] { new Vector3(-0.48f, -0.25f, -0.35f), new Vector3(0.48f, -0.24f, -0.23f),
                new Vector3(0.39f, -0.16f, 0.33f), new Vector3(-0.28f, -0.19f, 0.43f),
                new Vector3(-0.17f, 0.51f, 0.06f), new Vector3(0.09f, -0.42f, -0.04f) };
            int[] faces = { 0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0, 0, 1, 5, 1, 2, 5, 2, 3, 5, 3, 0, 5 };
            var vertices = new Vector3[faces.Length];
            var uv = new Vector2[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                vertices[i] = corners[faces[i]];
                uv[i].x = 0.53f + (i / 3 % 4) * 0.15f;
                faces[i] = i;
            }
            return new Mesh { name = "Vanguard Rubble", vertices = vertices, uv = uv, triangles = faces };
        }

        protected override void OnDestroy()
        {
            if (rubble != null) Destroy(rubble);
            base.OnDestroy();
        }

        internal readonly struct Impact
        {
            internal readonly Vector3 Center;
            internal readonly float Radius;

            internal Impact(Vector3 center, float radius)
            {
                Center = center;
                Radius = radius;
            }
        }
    }
}
