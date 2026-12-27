using UnityEngine;
using UnityEngine.UI;

namespace ProjectU
{
    // Fade a plain UI quad so the arena remains visible behind the text.
    public sealed class MenuFade : BaseMeshEffect
    {
        [SerializeField] private bool vertical;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            UIVertex vertex = default;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                float blend = vertical ? vertex.uv0.y : vertex.uv0.x;
                vertex.color.a = (byte)(vertex.color.a * (1f - blend));
                mesh.SetUIVertex(vertex, i);
            }
        }
    }
}
