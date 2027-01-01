using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectU
{
    public abstract class MeshEffectBase : EffectBase
    {
        [SerializeField] private Material material;
        private Mesh mesh;
        private MeshRenderer effectRenderer;
        private MaterialPropertyBlock properties;

        protected override void InitializeVisual()
        {
            mesh = CreateMesh();
            if (!TryGetComponent(out MeshFilter filter)) filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            if (!TryGetComponent(out effectRenderer)) effectRenderer = gameObject.AddComponent<MeshRenderer>();
            effectRenderer.sharedMaterial = material;
            effectRenderer.shadowCastingMode = ShadowCastingMode.Off;
            effectRenderer.receiveShadows = false;
            effectRenderer.lightProbeUsage = LightProbeUsage.Off;
            effectRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            properties = new MaterialPropertyBlock();
        }

        protected void SetFloat(int property, float value)
        {
            properties.SetFloat(property, value);
            effectRenderer.SetPropertyBlock(properties);
        }

        protected abstract Mesh CreateMesh();

        protected virtual void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
