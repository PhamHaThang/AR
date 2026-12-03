using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    [AddComponentMenu("UI/AR App Shape")]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class UiShape : MaskableGraphic
    {
        public float radius;
        public bool ellipse;
        public Color border;
        public float borderWidth;
        public float dash;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect outer = GetPixelAdjustedRect();
            if (outer.width <= 0 || outer.height <= 0)
                return;

            float width = Mathf.Clamp(borderWidth, 0, Mathf.Min(outer.width, outer.height) * 0.5f);
            Rect inner = Rect.MinMaxRect(outer.xMin + width, outer.yMin + width,
                outer.xMax - width, outer.yMax - width);
            float pixelsPerUnit = 1;
            if (canvas != null)
            {
                Canvas root = canvas.rootCanvas;
                Vector3 unit = root.transform.InverseTransformVector(rectTransform.TransformVector(Vector3.right));
                pixelsPerUnit = Mathf.Max(0.01f, unit.magnitude * root.scaleFactor);
            }
            float curve = ellipse ? Mathf.Max(outer.width, outer.height) * 0.5f
                : Mathf.Min(radius, Mathf.Min(outer.width, outer.height) * 0.5f);
            // Limit the chord error as the same shape grows on higher density displays.
            int pointsPerCorner = Mathf.Clamp(Mathf.CeilToInt(2 * Mathf.Sqrt(curve * pixelsPerUnit)) + 1, 4, 64);
            int points = pointsPerCorner * 4;
            if (curve > 0 && dash <= 0 && (color.a > 0 || (width > 0 && border.a > 0))
                && !TryGetComponent<Mask>(out _))
            {
                float halfPixel = Mathf.Min(0.5f / pixelsPerUnit, Mathf.Min(outer.width, outer.height) * 0.25f);
                if (width > 0)
                    halfPixel = Mathf.Min(halfPixel, width * 0.5f);
                Color edge = width > 0 ? border : color;
                Color clearEdge = new Color(edge.r, edge.g, edge.b, 0);
                int ring = AddRing(-halfPixel, clearEdge);
                ring = JoinRing(ring, halfPixel, edge);
                if (width > 0)
                {
                    ring = JoinRing(ring, width - halfPixel, border);
                    Color face = color.a > 0 ? color : new Color(border.r, border.g, border.b, 0);
                    ring = JoinRing(ring, width + halfPixel, face);
                }
                if (color.a > 0)
                {
                    int center = mesh.currentVertCount;
                    mesh.AddVert(outer.center, color, Vector2.zero);
                    for (int i = 0; i < points; i++)
                        mesh.AddTriangle(center, ring + i, ring + (i + 1) % points);
                }
                return;
            }

            if (width > 0 && dash > 0)
            {
                float traveled = 0;
                for (int i = 0; i < points; i++)
                {
                    int next = (i + 1) % points;
                    Vector2 a = Perimeter(outer, radius, i);
                    Vector2 b = Perimeter(outer, radius, next);
                    Vector2 c = Perimeter(inner, radius - width, i);
                    Vector2 d = Perimeter(inner, radius - width, next);
                    float length = Vector2.Distance(a, b);
                    for (float position = 0; position < length;)
                    {
                        float phase = Mathf.Repeat(traveled + position, dash * 2);
                        bool visible = phase < dash;
                        float end = Mathf.Min(length, position + Mathf.Max(0.005f, (visible ? dash : dash * 2) - phase));
                        if (visible)
                        {
                            int start = mesh.currentVertCount;
                            mesh.AddVert(Vector2.Lerp(a, b, position / length), border, Vector2.zero);
                            mesh.AddVert(Vector2.Lerp(c, d, position / length), border, Vector2.zero);
                            mesh.AddVert(Vector2.Lerp(a, b, end / length), border, Vector2.zero);
                            mesh.AddVert(Vector2.Lerp(c, d, end / length), border, Vector2.zero);
                            mesh.AddTriangle(start, start + 1, start + 2);
                            mesh.AddTriangle(start + 2, start + 1, start + 3);
                        }
                        position = end;
                    }
                    traveled += length;
                }
            }
            else if (width > 0)
            {
                for (int i = 0; i < points; i++)
                {
                    mesh.AddVert(Perimeter(outer, radius, i), border, Vector2.zero);
                    mesh.AddVert(Perimeter(inner, radius - width, i), border, Vector2.zero);
                }

                for (int i = 0; i < points; i++)
                {
                    int current = i * 2;
                    int next = (i + 1) % points * 2;
                    mesh.AddTriangle(current, current + 1, next);
                    mesh.AddTriangle(next, current + 1, next + 1);
                }
            }

            if (color.a <= 0 && !raycastTarget)
                return;

            int first = mesh.currentVertCount;
            mesh.AddVert(inner.center, color, Vector2.zero);
            for (int i = 0; i < points; i++)
                mesh.AddVert(Perimeter(inner, radius - width, i), color, Vector2.zero);
            for (int i = 0; i < points; i++)
                mesh.AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % points);

            int AddRing(float inset, Color tint)
            {
                inset = Mathf.Min(inset, Mathf.Min(outer.width, outer.height) * 0.5f);
                Rect rect = Rect.MinMaxRect(outer.xMin + inset, outer.yMin + inset,
                    outer.xMax - inset, outer.yMax - inset);
                int start = mesh.currentVertCount;
                for (int i = 0; i < points; i++)
                    mesh.AddVert(Perimeter(rect, radius - inset, i), tint, Vector2.zero);
                return start;
            }

            int JoinRing(int previous, float inset, Color tint)
            {
                int start = AddRing(inset, tint);
                for (int i = 0; i < points; i++)
                {
                    int next = (i + 1) % points;
                    mesh.AddTriangle(previous + i, start + i, previous + next);
                    mesh.AddTriangle(previous + next, start + i, start + next);
                }
                return start;
            }

            Vector2 Perimeter(Rect rect, float rounding, int index)
            {
                if (ellipse)
                {
                    float angle = index * Mathf.PI * 2 / points;
                    return rect.center + new Vector2(Mathf.Cos(angle) * rect.width, Mathf.Sin(angle) * rect.height) * 0.5f;
                }

                rounding = Mathf.Clamp(rounding, 0, Mathf.Min(rect.width, rect.height) * 0.5f);
                int corner = index / pointsPerCorner;
                float cornerAngle = (corner + (index % pointsPerCorner) / (pointsPerCorner - 1f)) * Mathf.PI * 0.5f;
                var cornerCenter = new Vector2(corner == 0 || corner == 3 ? rect.xMax - rounding : rect.xMin + rounding,
                    corner < 2 ? rect.yMax - rounding : rect.yMin + rounding);
                return cornerCenter + new Vector2(Mathf.Cos(cornerAngle), Mathf.Sin(cornerAngle)) * rounding;
            }
        }

    }
}
