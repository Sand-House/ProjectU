using UnityEngine;

namespace ProjectU
{
    public sealed class VanguardBeamEffect : MeshEffectBase
    {
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private static readonly int Intensity = Shader.PropertyToID("_Intensity");
        private Shot shot;

        internal static void Play(EffectActivator effects, MeleeAttack attack, Transform muzzle, Vector3 direction,
            float intensity, float width)
        {
            if (!float.IsFinite(intensity) || intensity <= 0f || !float.IsFinite(width) || width <= 0f) return;
            var data = (MeleeAttackData)attack.Data;
            attack.GetVolume(attack.LastAttackPosition, direction, out Vector3 center, out Vector3 forward);
            forward.Normalize();
            Vector3 origin = muzzle != null ? attack.GetExecutionOrigin(muzzle.position) : center;
            float range = Mathf.Max(0f, data.Range - Vector3.Dot(origin - center, forward));
            float length = WorldObstruction.DistanceToWorld(origin, forward, range, data.ObstructionMask);
            if (length <= 0.01f) return;
            effects.PlayEffectAtOnce(EffectType.VanguardBeam, new Shot(origin, forward * length, muzzle, width, intensity));
        }

        internal override bool TryBegin(object source)
        {
            if (!(source is Shot release)) return false;
            shot = release;
            return base.TryBegin(source);
        }

        protected override void UpdateVisual(float progress)
        {
            Vector3 origin = progress > 0f && shot.Muzzle != null ? shot.Muzzle.position : shot.Origin;
            Vector3 delta = shot.Origin + shot.Travel - origin;
            if (Vector3.Dot(delta, shot.Travel) <= 0f)
            {
                origin = shot.Origin;
                delta = shot.Travel;
            }
            Place(origin, 1f);
            transform.rotation = Quaternion.LookRotation(delta);
            transform.localScale = Vector3.Scale(transform.localScale, new Vector3(shot.Width, shot.Width, delta.magnitude));
            SetFloat(Intensity, shot.Brightness);
            SetFloat(Progress, progress);
        }

        protected override Mesh CreateMesh()
        {
            // Longitudinal ribbon and two billboards for the muzzle and far end.
            var vertices = new Vector3[12];
            var uv = new Vector2[12];
            var layers = new Vector2[12];
            var indices = new int[18];
            for (int quad = 0; quad < 3; quad++)
            {
                int vertex = quad * 4;
                uv[vertex] = Vector2.zero;
                uv[vertex + 1] = Vector2.right;
                uv[vertex + 2] = Vector2.one;
                uv[vertex + 3] = Vector2.up;
                for (int corner = 0; corner < 4; corner++)
                {
                    vertices[vertex + corner].z = quad == 0 ? uv[vertex + corner].x : quad - 1;
                    layers[vertex + corner].x = quad;
                }
                int index = quad * 6;
                indices[index] = indices[index + 3] = vertex;
                indices[index + 1] = vertex + 1;
                indices[index + 2] = indices[index + 4] = vertex + 2;
                indices[index + 5] = vertex + 3;
            }
            return new Mesh
            {
                name = "Vanguard Beam",
                vertices = vertices,
                uv = uv,
                uv2 = layers,
                triangles = indices,
                bounds = new Bounds(Vector3.forward * 0.5f, new Vector3(4f, 4f, 2f))
            };
        }

        private readonly struct Shot
        {
            internal readonly Vector3 Origin, Travel;
            internal readonly Transform Muzzle;
            internal readonly float Width, Brightness;

            internal Shot(Vector3 origin, Vector3 travel, Transform muzzle, float width, float brightness)
            {
                Origin = origin;
                Travel = travel;
                Muzzle = muzzle;
                Width = width;
                Brightness = brightness;
            }
        }
    }
}
