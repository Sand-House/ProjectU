using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class LandingPlasmaEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private Vector3 landingPosition;
        private float landingRadius;

        protected override void OnPlay()
        {
            Bounds bounds = Activator.BodyBounds;
            landingPosition = new Vector3(bounds.center.x, bounds.min.y + 0.04f, bounds.center.z);
            landingRadius = Mathf.Max(0.25f, Mathf.Max(bounds.extents.x, bounds.extents.z)) * 2.7f;
        }

        protected override void UpdateVisual(float progress)
        {
            // Keep the portal at the point of impact as the unit moves away.
            Place(landingPosition, landingRadius);
            SetFloat(Progress, progress);
        }

        protected override Mesh CreateMesh()
        {
            // A ground disc and an open cylinder share one material. UV.z selects the plasma surface.
            var vertices = new List<Vector3>
            {
                new Vector3(-1, 0, -1), new Vector3(-1, 0, 1),
                new Vector3(1, 0, 1), new Vector3(1, 0, -1)
            };
            var uv = new List<Vector3>
            {
                new Vector3(-1, -1, 0), new Vector3(-1, 1, 0),
                new Vector3(1, 1, 0), new Vector3(1, -1, 0)
            };
            var triangles = new List<int> { 0, 1, 2, 0, 2, 3 };
            const int segments = 48;
            for (int i = 0; i <= segments; i++)
            {
                float fraction = (float)i / segments;
                float angle = fraction * Mathf.PI * 2f;
                Vector3 edge = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.69f;
                int index = vertices.Count;
                vertices.Add(edge);
                vertices.Add(edge + Vector3.up * 1.12f);
                uv.Add(new Vector3(fraction, 0f, 1f));
                uv.Add(new Vector3(fraction, 1f, 1f));
                if (i < segments)
                    triangles.AddRange(new[] { index, index + 1, index + 2, index + 2, index + 1, index + 3 });
            }
            var mesh = new Mesh { name = "Landing Plasma Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
