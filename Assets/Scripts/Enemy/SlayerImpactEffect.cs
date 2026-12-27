using System.Collections.Generic;
using UnityEngine;

namespace ProjectU
{
    // The damage rectangle is captured once. Recoil, turning and subsequent movement cannot drag it.
    public sealed class SlayerImpactEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private AttackAlertArea area;

        internal override bool TryBegin(object source)
        {
            if (!(source is AttackAlertArea impact) || impact.Shape != AttackAlertShape.Rectangle) return false;
            area = impact;
            return base.TryBegin(source);
        }

        protected override void UpdateVisual(float progress)
        {
            Place(area.Origin + Vector3.up * 0.045f, 1f);
            transform.rotation = Quaternion.LookRotation(area.Direction);
            transform.localScale = Vector3.Scale(transform.localScale, new Vector3(area.Width, 1f, area.Range));
            SetFloat(Progress, progress);
        }

        protected override Mesh CreateMesh()
        {
            // UV0 describes the ground sheet or the local coordinates of a shard.
            // UV1 carries its release time and travel direction. All layers share one draw.
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var motion = new List<Vector2>();
            var indices = new List<int>();
            var random = new System.Random(873);
            float Sample() => (float)random.NextDouble();
            void Vertex(Vector3 point, float u, float v, Vector2 drift)
            {
                points.Add(point);
                uv.Add(new Vector2(u, v));
                motion.Add(drift);
            }

            Vertex(new Vector3(-0.5f, 0, 0), 0, 0, Vector2.zero);
            Vertex(new Vector3(-0.5f, 0, 1), 0, 1, Vector2.zero);
            Vertex(new Vector3(0.5f, 0, 1), 1, 1, Vector2.zero);
            Vertex(new Vector3(0.5f, 0, 0), 1, 0, Vector2.zero);
            indices.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            for (int i = 0; i < 152; i++)
            {
                float z = (i + Sample()) / 152f;
                float side = i % 2 == 0 ? 1f : -1f;
                bool spark = i % 3 != 0;
                float height = spark ? 0.08f + Sample() * 0.3f : 0.35f + Sample() * 1.65f;
                Vector3 origin = new Vector3(side * Sample() * 0.24f, 0, z);
                Vector3 tip = origin + new Vector3(side * height * 0.09f, height, height * 0.056f);
                Vector3 edge = new Vector3(0.75f, 0, side * (Sample() - 0.5f)) * (spark ? 0.009f : 0.05f);
                var drift = new Vector2(0.01f + z * 0.15f, side * (spark ? 1.2f + Sample() : 0.1f));
                int start = points.Count;
                Vertex(origin - edge, 0, 0, drift);
                Vertex(origin + edge, 1, 0, drift);
                Vertex(tip, 0.5f, 1, drift);
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
            }
            var mesh = new Mesh { name = "Slayer Impact" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, motion);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 1.5f, 0.5f), new Vector3(2f, 5f, 1.5f));
            return mesh;
        }
    }
}
