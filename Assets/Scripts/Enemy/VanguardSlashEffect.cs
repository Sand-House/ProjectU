using UnityEngine;

namespace ProjectU
{
    public sealed class VanguardSlashEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");

        [SerializeField] private bool forwardSlash;
        private Sweep sweep;
        private Vector3 anchorAtRelease;

        internal override bool TryBegin(object source)
        {
            if (!(source is Sweep strike)) return false;
            sweep = strike;
            if (sweep.Anchor != null) anchorAtRelease = sweep.Anchor.position;
            return base.TryBegin(source);
        }

        protected override void UpdateVisual(float progress)
        {
            Vector3 center = sweep.Center;
            if (sweep.Anchor != null) center += sweep.Anchor.position - anchorAtRelease;
            Place(center, sweep.Radius);
            transform.rotation = Quaternion.LookRotation(sweep.Forward);
            SetFloat(Progress, progress);
        }

        protected override Mesh CreateMesh()
        {
            const int segments = 56;
            const int layers = 2;
            int stride = (segments + 1) * 2;
            var vertices = new Vector3[stride * layers];
            var uv = new Vector2[vertices.Length];
            var channel = new Vector2[vertices.Length];
            var indices = new int[segments * 6 * layers];
            for (int band = 0; band < layers; band++)
            {
                for (int segment = 0; segment <= segments; segment++)
                {
                    float along = segment / (float)segments;
                    float yaw = forwardSlash ? Mathf.Lerp(82f, -78f, along) : Mathf.Lerp(92f, -268f, along) + band * 172f;
                    float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(along * Mathf.PI)), 0.55f);
                    float height = forwardSlash ? Mathf.Lerp(0.15f, -0.18f, along) :
                        Mathf.Sin(along * 2f * Mathf.PI + band * Mathf.PI) * 0.085f + 0.05f - band * 0.1f;
                    Vector3 radial = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    int vertex = band * stride + segment * 2;
                    float radius = (forwardSlash ? 0.92f : 0.96f) - band * 0.14f;
                    vertices[vertex] = radial * (radius - 0.22f * taper) + Vector3.up * (height - 0.085f * taper);
                    vertices[vertex + 1] = radial * radius + Vector3.up * (height + 0.045f * taper);
                    uv[vertex] = new Vector2(along, 0f);
                    uv[vertex + 1] = new Vector2(along, 1f);
                    channel[vertex] = channel[vertex + 1] = new Vector2(band, 0f);
                    if (segment == segments) continue;
                    int index = (band * segments + segment) * 6;
                    indices[index] = indices[index + 3] = vertex;
                    indices[index + 1] = vertex + 1;
                    indices[index + 2] = indices[index + 4] = vertex + 3;
                    indices[index + 5] = vertex + 2;
                }
            }
            return new Mesh { name = "Vanguard Slash", vertices = vertices, uv = uv, uv2 = channel, triangles = indices };
        }

        internal readonly struct Sweep
        {
            internal readonly Vector3 Center, Forward;
            internal readonly float Radius;
            internal readonly Transform Anchor;

            internal Sweep(Vector3 center, Vector3 forward, float radius, Transform anchor)
            {
                Center = center;
                Forward = forward;
                Radius = radius;
                Anchor = anchor;
            }
        }
    }
}
