using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class StunStarsEffect : MeshEffectBase
    {
        private const int StarCount = 3;
        private const float MinOrbitRadius = 0.25f;
        private const float OrbitRadiusPerHeight = 0.24f;
        private const float MinHeadOffset = 0.30f;
        private const float HeadOffsetPerHeight = 0.26f;
        private const float FallbackHeadOffsetMultiplier = 0.85f;
        private const float ShaderOrbitPeriod = 2f;
        private const float MeshBoundsSize = 3f;

        private static readonly int Elapsed = Shader.PropertyToID("_Elapsed");
        private Transform head;

        protected override void OnPlay() => head = Activator.FindHead();

        protected override void UpdateVisual(float progress)
        {
            Bounds bounds = Activator.BodyBounds;
            float radius = Mathf.Max(MinOrbitRadius, bounds.size.y * OrbitRadiusPerHeight);
            Vector3 position = head != null
                ? head.position + Vector3.up * Mathf.Max(MinHeadOffset, bounds.size.y * HeadOffsetPerHeight)
                : new Vector3(bounds.center.x, bounds.max.y + radius * FallbackHeadOffsetMultiplier, bounds.center.z);
            Place(position, radius);
            SetFloat(Elapsed, progress * ShaderOrbitPeriod);
        }

        protected override Mesh CreateMesh()
        {
            // The shader orbits three camera-facing quads around the head in world space.
            var vertices = new Vector3[StarCount * 4];
            var uv = new List<Vector3>(StarCount * 4);
            var triangles = new List<int>(StarCount * 6);
            for (int i = 0; i < StarCount; i++)
            {
                uv.Add(new Vector3(-1, -1, i));
                uv.Add(new Vector3(-1, 1, i));
                uv.Add(new Vector3(1, 1, i));
                uv.Add(new Vector3(1, -1, i));
                int index = i * 4;
                triangles.AddRange(new[] { index, index + 1, index + 2, index, index + 2, index + 3 });
            }
            var mesh = new Mesh { name = "Stun Stars Mesh", vertices = vertices };
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * MeshBoundsSize);
            return mesh;
        }
    }
}
