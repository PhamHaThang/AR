using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ScanCornerShade : MaskableGraphic
    {
        internal static void FitBehind(RectTransform frame, Color shade)
        {
            if (frame.parent.TryGetComponent<ScanCornerShade>(out var existing))
            {
                existing.color = shade;
                return;
            }

            var wrapper = new GameObject("Vùng quét", typeof(RectTransform), typeof(ScanCornerShade));
            wrapper.layer = frame.gameObject.layer;
            var rect = (RectTransform)wrapper.transform;
            rect.SetParent(frame.parent, false);
            rect.SetSiblingIndex(frame.GetSiblingIndex());
            rect.pivot = frame.pivot;
            rect.anchorMin = frame.anchorMin;
            rect.anchorMax = frame.anchorMax;
            rect.sizeDelta = frame.sizeDelta;
            rect.anchoredPosition = frame.anchoredPosition;
            frame.SetParent(rect, false);
            AppScreenLayout.Stretch(frame);
            var corners = wrapper.GetComponent<ScanCornerShade>();
            corners.color = shade;
            corners.raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            // In the 320 x 380 artwork the stroke is centered 5 units in from the edge.
            const float center = 30f, radius = center - 5f;
            for (int corner = 0; corner < 4; corner++)
            {
                bool left = (corner & 1) == 0, bottom = corner < 2;
                Vector2 tip = new(left ? r.xMin : r.xMax, bottom ? r.yMin : r.yMax);
                Vector2 scale = new((left ? r.width : -r.width) / 320f, (bottom ? r.height : -r.height) / 380f);
                int first = mesh.currentVertCount;
                mesh.AddVert(tip, color, Vector2.zero);
                mesh.AddVert(tip + new Vector2(0, scale.y * center), color, Vector2.zero);
                const int segments = 16;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * Mathf.PI / (2 * segments);
                    Vector2 arc = new(center - radius * Mathf.Cos(angle), center - radius * Mathf.Sin(angle));
                    mesh.AddVert(tip + Vector2.Scale(scale, arc), color, Vector2.zero);
                    mesh.AddTriangle(first, first + i + 1, first + i + 2);
                }
                mesh.AddVert(tip + new Vector2(scale.x * center, 0), color, Vector2.zero);
                mesh.AddTriangle(first, first + segments + 2, first + segments + 3);
            }
        }
    }
}
