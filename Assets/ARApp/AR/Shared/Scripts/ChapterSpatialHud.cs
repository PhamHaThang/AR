using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    // Anchor the app's single progress card above the tracked book.
    internal sealed class ChapterSpatialHud
    {
        private readonly Camera camera;
        private readonly Vector3[] corners = new Vector3[4];
        internal RectTransform Face { get; }

        internal ChapterSpatialHud(Transform stage, Camera pageCamera, BookPageScanner.Chapter chapter)
        {
            camera = pageCamera;
            Face = new GameObject(chapter + " - Bảng nhiệm vụ AR", typeof(RectTransform)).GetComponent<RectTransform>();
            Face.SetParent(stage, false);
            Face.gameObject.SetActive(false);
            Face.localRotation = Quaternion.Euler(48f, 0f, 0f);
            var canvas = Face.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            Face.gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        }

        internal bool Fit(Vector2 cardSize, bool assembly, float topInset)
        {
            if (!camera || !Face || !Face.parent.gameObject.activeInHierarchy || cardSize.x <= 0f)
                return false;

            // Keep the app's layout units. At close range bring the anchor nearer the page centre
            // and cap the projected width so the same card still fits a portrait phone.
            var stage = Face.parent;
            var eye = stage.InverseTransformPoint(camera.transform.position);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, .70f, eye.magnitude));
            var anchor = Vector3.Lerp(new Vector3(0, .12f, -.03f), new Vector3(0, .164f, .086f), t);
            if (assembly)
            {
                // Milo is framed closer than the booth. Leave the roof and floating pieces clear.
                float wide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, .80f, eye.magnitude));
                anchor += new Vector3(0f, .043f, .036f) * wide;
            }
            // Bring the face in front of passing treetops along the viewing ray. Scaling by
            // the same fraction preserves the projection of the page-space anchor.
            const float depthRatio = .72f;
            Face.localPosition = Vector3.Lerp(eye, anchor, depthRatio);
            float depth = camera.WorldToViewportPoint(Face.position).z;
            if (depth <= camera.nearClipPlane) return false;
            float viewWidth = 2f * depth / (Mathf.Abs(camera.projectionMatrix.m00) * stage.lossyScale.x);
            Face.sizeDelta = cardSize;
            Face.localScale = Vector3.one * (Mathf.Min(.20f * depthRatio, viewWidth * .73f) / cardSize.x);

            // Leave room for the back button. Different entry and exit thresholds prevent
            // tracking jitter at a screen edge from switching canvases every frame.
            bool shown = Face.gameObject.activeSelf;
            float margin = shown ? .035f : .065f;
            if (Vector3.Dot(Face.forward, (Face.position - camera.transform.position).normalized)
                < (shown ? .64f : .74f)) return false;
            Face.GetWorldCorners(corners);
            if (topInset > 0f)
            {
                // Include the quest ribbon in the screen-edge and back-button checks.
                var top = Face.TransformVector(Vector3.up * topInset);
                corners[1] += top;
                corners[2] += top;
            }
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 p = camera.WorldToViewportPoint(corners[i]);
                if (p.z <= camera.nearClipPlane || p.x < margin || p.x > 1f - margin ||
                    p.y < margin || p.y > .96f - margin || (p.x < .17f && p.y > .86f)) return false;
                corners[i] = p;
            }
            float width = Mathf.Min(corners[2].x - corners[1].x, corners[3].x - corners[0].x);
            return width > (shown ? .52f : .58f);
        }
    }
}
