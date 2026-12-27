using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    public sealed class SlayerChargeEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private SlayerCastingAttack cast;

        internal override bool TryBegin(object source)
        {
            if (!(source is SlayerCastingAttack attack)) return false;
            cast = attack;
            return base.TryBegin(source);
        }

        protected override void UpdateVisual(float progress)
        {
            // The upright vortex spans the body even when the sword swings behind the shoulders.
            Bounds body = Activator.BodyBounds;
            Place(body.center, body.extents.y);
            SetFloat(Progress, cast.WindupProgress);
        }

        protected override Mesh CreateMesh()
        {
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            // Pack distance along the strip, edge and strand index into the vertex position.
            void Strip(int kind, int index, int segments)
            {
                for (int i = 0; i <= segments; i++)
                {
                    int start = points.Count;
                    float t = (float)i / segments;
                    points.Add(new Vector3(t, -1f, index));
                    points.Add(new Vector3(t, 1f, index));
                    uv.Add(new Vector2(kind, 0f));
                    uv.Add(new Vector2(kind, 0f));
                    if (i == segments) continue;
                    triangles.Add(start);
                    triangles.Add(start + 1);
                    triangles.Add(start + 2);
                    triangles.Add(start + 1);
                    triangles.Add(start + 3);
                    triangles.Add(start + 2);
                }
            }

            for (int i = 0; i < 5; i++) Strip(0, i, 56);   // Spiral currents
            for (int i = 0; i < 30; i++) Strip(1, i, 16);  // Rising wisps
            for (int i = 0; i < 84; i++) Strip(2, i, 3);   // Inward sparks
            for (int i = 0; i < 3; i++) Strip(3, i, 40);   // Ground arcs
            var mesh = new Mesh { name = "Slayer Charge" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            return mesh;
        }
    }
}
