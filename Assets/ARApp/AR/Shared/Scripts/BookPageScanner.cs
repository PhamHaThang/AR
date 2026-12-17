using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RungChuongVang
{
    public sealed class BookPageScanner : MonoBehaviour
    {
        public enum Chapter { C1, C2, C3, C4 }

        [Serializable]
        private struct Page
        {
            [InspectorName("Tên ảnh trong XR Reference Image Library")] public string imageName;
            [InspectorName("Nội dung trên trang")] public BookPageContent content;
        }

        [SerializeField] private ARTrackedImageManager images;
        [SerializeField] private ARSession session;
        [SerializeField] private XROrigin origin;
        [SerializeField] private GameObject previewPage;
        [Header("Mỗi chương một trang in 22 × 27 cm")]
        [SerializeField] private Page chapter1, chapter2, chapter3, chapter4;

        private readonly Dictionary<Guid, BookPageContent> pages = new();
        private BookPageContent active, previewContent;
        private bool preview, visible;
        private float lostTime, previewAspect;
        public bool IsTracking(BookPageContent page) => visible && lostTime == 0 && active == page;
        public bool HasPreview => previewContent != null;
        internal ChapterSpatialHud ActiveHud => visible ? active.GetSpatialHud(origin.Camera) : null;
        public event Action<BookPageContent> VisibilityChanged;
        public event Action<Chapter> MissionCompleted;

        private void OnMissionCompleted(BookPageContent page)
        {
            if (IsTracking(page)) MissionCompleted?.Invoke(page.Chapter);
        }

        // The rig stays inactive until its camera and reference library are ready.
        public void Begin(bool editorPreview, AppDefaults settings)
        {
            preview = editorPreview;
            var library = (XRReferenceImageLibrary)images.referenceLibrary;
            Page[] chapters = { chapter1, chapter2, chapter3, chapter4 };
            XRReferenceImage previewImage = default;
            for (int i = 0; i < chapters.Length; i++)
            {
                var page = chapters[i];
                if (!page.content && string.IsNullOrEmpty(page.imageName)) continue;
                bool registered = false;
                foreach (var image in library)
                {
                    if (image.name != page.imageName || !page.content) continue;
                    var size = new Vector2(BookPageContent.PageWidth, BookPageContent.PageHeight);
                    if (!image.specifySize || (image.size - size).sqrMagnitude > .000001f) break;
                    registered = pages.TryAdd(image.guid, page.content);
                    if (registered)
                    {
                        page.content.Chapter = (Chapter)i;
                        page.content.MissionCompleted += OnMissionCompleted;
                    }
                    if (registered && preview && i == (int)settings.previewChapter)
                    {
                        previewContent = page.content;
                        previewImage = image;
                    }
                    break;
                }
                if (!registered)
                    Debug.LogWarning($"C{i + 1}: kiểm tra nội dung, tên ảnh riêng và kích thước 22 × 27 cm.", this);
            }
            if (preview) ConfigurePreview(previewImage);
            // Pre-warm Chapter 2's 3D diorama while inactive so page recognition pops in with zero frame hitch!
            if (chapter2.content && !chapter2.content.Stage && origin && origin.Camera)
                chapter2.content.Prepare(origin.Camera);
            gameObject.SetActive(true);
        }

        private void ConfigurePreview(XRReferenceImage image)
        {
            session.gameObject.SetActive(false);
            images.enabled = false;
            var camera = origin.Camera;
            camera.GetComponent<ARCameraBackground>().enabled = false;
            camera.GetComponent<ARCameraManager>().enabled = false;
            camera.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>().enabled = false;
            origin.enabled = false;
            if (!UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline)
                camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(51, 64, 69, 255);
            if (!HasPreview) return;
            previewPage.transform.localScale = new Vector3(image.size.x, image.size.y, 1);
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_BaseMap", image.texture);
            properties.SetTexture("_MainTex", image.texture);
            previewPage.GetComponent<Renderer>().SetPropertyBlock(properties);
            previewPage.SetActive(true);
            FramePreview();
        }

        private void FramePreview()
        {
            var camera = origin.Camera;
            previewAspect = Mathf.Max(.01f, camera.aspect);
            var page = previewPage.GetComponent<Renderer>();
            if (visible) active.FramePreview(camera, page);
            else FrameFromReader(camera, page);
        }

        internal static void FrameFromReader(Camera camera, Renderer page, IEnumerable<Renderer> subjects = null)
        {
            // The reader faces the top of the printed page (+Z) from its bottom edge.
            var rotation = Quaternion.Euler(53f, 0f, 0f);
            var toView = Matrix4x4.Rotate(Quaternion.Inverse(rotation));
            var frame = new Bounds(toView.MultiplyPoint3x4(page.bounds.center), Vector3.zero);
            Include(page);
            if (subjects != null)
                foreach (var subject in subjects) Include(subject);

            camera.orthographic = false;
            camera.fieldOfView = 50f;
            float slope = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float width = subjects == null ? .80f : .90f;
            float height = subjects == null ? .42f : .74f;
            float distance = frame.extents.z + Mathf.Max(frame.extents.x / (slope * camera.aspect * width),
                frame.extents.y / (slope * height));
            camera.transform.SetPositionAndRotation(rotation * (frame.center - Vector3.forward * distance), rotation);

            void Include(Renderer subject)
            {
                Bounds bounds = subject.localBounds;
                Matrix4x4 matrix = toView * subject.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                    frame.Encapsulate(matrix.MultiplyPoint3x4(corner));
                }
            }
        }

        public void RecognizePreview()
        {
            if (preview && !visible && HasPreview)
                Track(previewContent, Vector3.zero, Quaternion.identity, BookPageContent.PageWidth);
        }

        private void LateUpdate()
        {
            if (preview)
            {
                if (HasPreview && !Mathf.Approximately(origin.Camera.aspect, previewAspect)) FramePreview();
                if (visible) active.Tick();
                return;
            }
            if (ARSession.state == ARSessionState.SessionTracking)
            {
                ARTrackedImage candidate = null;
                BookPageContent content = null;
                foreach (var image in images.trackables)
                {
                    if (image.trackingState != TrackingState.Tracking || image.size.x <= 0 ||
                        !pages.TryGetValue(image.referenceImage.guid, out var page)) continue;
                    if (candidate && page != active) continue;
                    candidate = image;
                    content = page;
                    if (page == active) break;
                }
                if (candidate)
                {
                    Track(content, candidate.transform.position, candidate.transform.rotation, candidate.size.x);
                    content.Tick();
                    return;
                }
            }
            if (!visible) return;
            lostTime += Time.unscaledDeltaTime;
            if (lostTime >= .8f) HidePage();
        }

        private void Track(BookPageContent page, Vector3 center, Quaternion rotation, float width)
        {
            if (page != active)
            {
                HidePage();
                active = page;
            }
            if (!page.Stage) page.Prepare(origin.Camera);
            var stage = page.Stage;
            bool snap = !visible || Vector3.Distance(stage.position, center) > width * .28f;
            float blend = snap ? 1 : 1 - Mathf.Exp(-24 * Time.unscaledDeltaTime);
            stage.SetPositionAndRotation(Vector3.Lerp(stage.position, center, blend),
                Quaternion.Slerp(stage.rotation, rotation, blend));
            stage.localScale = Vector3.one * Mathf.Lerp(stage.localScale.x, width / BookPageContent.PageWidth, blend);
            lostTime = 0;
            if (!visible)
            {
                visible = true;
                stage.gameObject.SetActive(true);
                if (preview) FramePreview();
                VisibilityChanged?.Invoke(page);
            }
        }

        private void HidePage()
        {
            if (!visible) return;
            visible = false;
            active.Stage.gameObject.SetActive(false);
            VisibilityChanged?.Invoke(null);
        }
    }
}
