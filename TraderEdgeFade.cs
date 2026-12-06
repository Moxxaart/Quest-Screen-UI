using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal sealed class TraderEdgeFade : MaskableGraphic
    {
        private bool fadeRight;

        internal static TraderEdgeFade Create(RectTransform viewport, bool right)
        {
            var rect = QuestUi.Rect(viewport, right ? "Right edge fade" : "Left edge fade");
            float anchor = right ? 1 : 0;
            const float width = 26;
            QuestUi.Box(rect, new Vector2(anchor, 0), new Vector2(anchor, 1),
                new Vector2(right ? -width : 0, 0), new Vector2(right ? 0 : width, 0));
            var fade = rect.gameObject.AddComponent<TraderEdgeFade>();
            fade.fadeRight = right;
            fade.raycastTarget = false;
            fade.color = QuestUi.Panel;
            rect.gameObject.SetActive(false);
            return fade;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            Color transparent = color;
            transparent.a = 0;
            Color32 left = fadeRight ? transparent : color;
            Color32 right = fadeRight ? color : transparent;

            mesh.AddVert(new Vector3(rect.xMin, rect.yMin), left, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMin, rect.yMax), left, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMax, rect.yMax), right, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMax, rect.yMin), right, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);
        }
    }
}
