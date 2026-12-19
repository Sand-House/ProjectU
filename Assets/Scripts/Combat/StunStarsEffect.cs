using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class StunStarsEffect : MeshEffectBase
    {
        private static readonly int Elapsed = Shader.PropertyToID("_Elapsed");
        private Transform head;

        protected override void OnPlay() => head = Activator.FindHead();

        protected override void UpdateVisual(float progress)
        {
            Bounds bounds = Activator.BodyBounds;
            float radius = Mathf.Max(0.25f, bounds.size.y * 0.24f);
            Vector3 position = head != null
                ? head.position + Vector3.up * Mathf.Max(0.30f, bounds.size.y * 0.26f)
                : new Vector3(bounds.center.x, bounds.max.y + radius * 0.85f, bounds.center.z);
            Place(position, radius);
            SetFloat(Elapsed, progress * 2f);
        }

        protected override Mesh CreateMesh()
        {
            // The shader orbits three camera-facing quads around the head in world space.
            var vertices = new Vector3[12];
            var uv = new List<Vector3>(12);
            var triangles = new List<int>(18);
            for (int i = 0; i < 3; i++)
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
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 3f);
            return mesh;
        }
    }
}
