using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectU
{
    public enum AttackAlertShape { Rectangle, Circle, Sector }

    public readonly struct AttackAlertArea
    {
        public AttackAlertShape Shape { get; }
        public Vector3 Origin { get; }
        public Vector3 Direction { get; }
        public float Range { get; }
        public float Width { get; }
        public float SectorAngle { get; }
        public float? GroundHeight { get; }

        public AttackAlertArea(AttackAlertShape shape, Vector3 origin, Vector3 direction, float range,
            float width = 0f, float sectorAngle = 360f, float? groundHeight = null)
        {
            Shape = shape;
            Origin = origin;
            Direction = direction;
            Range = range;
            Width = width;
            SectorAngle = sectorAngle;
            GroundHeight = groundHeight;
        }
    }

    // Each action owns its visual and supplies the same progress as its attack windup.
    internal sealed class AttackAlert
    {
        private const float GroundOffset = 0.025f;
        private const float MinDirectionSqrMagnitude = 0.0001f;
        private const float MinParentScale = 0.001f;

        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int ShapeId = Shader.PropertyToID("_Shape");
        private static readonly int RangeId = Shader.PropertyToID("_Range");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int AngleId = Shader.PropertyToID("_SectorAngle");
        private readonly Transform owner;
        private readonly GameObject visual;
        private readonly Mesh mesh;
        private readonly MeshRenderer renderer;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        public AttackAlert(Transform owner)
        {
            this.owner = owner;
            visual = new GameObject("Attack Alert");
            visual.SetActive(false);
            visual.transform.SetParent(owner, false);
            mesh = new Mesh { name = "Attack Alert Quad" };
            mesh.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f),
                new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("AttackAlert");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Show(AttackAlertArea area, float progress)
        {
            bool rectangle = area.Shape == AttackAlertShape.Rectangle;
            if (!float.IsFinite(area.Range) || area.Range <= 0f || (rectangle && area.Width <= 0f) ||
                (area.Shape == AttackAlertShape.Sector && area.SectorAngle <= 0f) || renderer.sharedMaterial == null)
            {
                Hide();
                return;
            }

            Vector3 forward = Vector3.ProjectOnPlane(area.Direction, Vector3.up).normalized;
            if (forward.sqrMagnitude < MinDirectionSqrMagnitude) forward = owner.forward;
            Vector3 position = area.Origin;
            position.y = (area.GroundHeight ?? owner.position.y) + GroundOffset;
            if (rectangle) position += forward * (area.Range * 0.5f);
            float width = rectangle ? area.Width : area.Range * 2f;
            float length = rectangle ? area.Range : area.Range * 2f;
            visual.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            Vector3 scale = owner.lossyScale;
            visual.transform.localScale = new Vector3(width / Mathf.Max(MinParentScale, Mathf.Abs(scale.x)),
                1f, length / Mathf.Max(MinParentScale, Mathf.Abs(scale.z)));
            properties.SetFloat(ProgressId, Mathf.Clamp01(progress));
            properties.SetFloat(ShapeId, (float)area.Shape);
            properties.SetFloat(RangeId, area.Range);
            properties.SetFloat(WidthId, width);
            properties.SetFloat(AngleId, area.SectorAngle);
            renderer.SetPropertyBlock(properties);
            visual.SetActive(true);
        }

        public void Hide()
        {
            if (visual != null) visual.SetActive(false);
        }

        public void Dispose()
        {
            if (visual != null) Object.Destroy(visual);
            if (mesh != null) Object.Destroy(mesh);
        }
    }
}
