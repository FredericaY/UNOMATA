using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DamageVignette : MaskableGraphic
    {
        // 只画四边，牌面与中心准星保持原色。
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector2(i == 0 || i == 3 ? rect.xMin : rect.xMax,
                    i < 2 ? rect.yMin : rect.yMax);
                mesh.AddVert(corner, color, Vector2.zero);
                mesh.AddVert(Vector2.Lerp(corner, rect.center, .30f), Color.clear, Vector2.zero);
                int a = i * 2, b = (a + 2) % 8;
                mesh.AddTriangle(a, a + 1, b);
                mesh.AddTriangle(b, a + 1, b + 1);
            }
        }
    }
}
