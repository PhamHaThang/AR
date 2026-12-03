using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RungChuongVang
{
    public sealed class DioramaPageContent : BookPageContent
    {
        [SerializeField] private GameObject prefab;
        private enum Step { TapMilo, RevealBooth, TapBooth, Complete }
        private const float RevealSeconds = .9f;
        private Step step;
        private BookPageScanner scanner;
        private DioramaLighting lightingRig;
        private Transform booth;
        private Vector3 boothScale;
        private SkinnedMeshRenderer milo;
        private BoxCollider miloTarget;
        private Renderer[] miloSubjects;
        private Renderer[] boothSubjects;
        private Camera previewCamera;
        private Vector3 miloView, boothView;
        private float revealTime;
        internal event Action<string> HintChanged;
        internal string Hint => step switch
        {
            Step.TapMilo => "Chạm vào Milo để bắt đầu!",
            Step.RevealBooth => "Trạm thu phí đang xuất hiện…",
            _ => "Chạm vào trạm thu phí để hoàn thành!"
        };

        internal override void Prepare(Camera camera)
        {
            Stage = new GameObject(prefab.name).transform;
            Stage.SetParent(transform, false);
            Stage.gameObject.SetActive(false);
            var art = Instantiate(prefab, Stage, false);
            lightingRig = art.GetComponent<DioramaLighting>();
            scanner = GetComponentInParent<BookPageScanner>();
            var content = art.transform.Find("Page axes/Chapter1/AR_Content");
            booth = content.Find("TramThuPhi");
            boothScale = booth.localScale;
            milo = art.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Milo");
            miloSubjects = content.Find("Props").GetComponentsInChildren<Renderer>(true).Append(milo).ToArray();
            boothSubjects = booth.GetComponentsInChildren<Renderer>(true);

            miloTarget = new GameObject("Chạm Milo").AddComponent<BoxCollider>();
            miloTarget.transform.SetParent(Stage, false);
            miloTarget.gameObject.AddComponent<ChapterOneTap>().Tapped = TapMilo;
            foreach (var mesh in booth.GetComponentsInChildren<MeshFilter>(true))
                mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
            booth.gameObject.AddComponent<ChapterOneTap>().Tapped = TapBooth;
            booth.gameObject.SetActive(false);
            if (!camera.GetComponent<PhysicsRaycaster>())
                camera.gameObject.AddComponent<PhysicsRaycaster>();
        }

        internal override void FramePreview(Camera camera, Renderer page)
        {
            previewCamera = camera;
            BookPageScanner.FrameFromReader(camera, page, miloSubjects);
            miloView = camera.transform.position;
            Vector3 currentScale = booth.localScale;
            booth.localScale = boothScale;
            BookPageScanner.FrameFromReader(camera, page, boothSubjects);
            boothView = camera.transform.position;
            booth.localScale = currentScale;
            camera.transform.position = Vector3.Lerp(miloView, boothView, RevealProgress);
        }

        private float RevealProgress => Mathf.SmoothStep(0, 1, revealTime / RevealSeconds);

        private void TapMilo()
        {
            if (step != Step.TapMilo || !scanner.IsTracking(this)) return;
            step = Step.RevealBooth;
            miloTarget.enabled = false;
            foreach (var subject in miloSubjects)
                subject.enabled = false;
            lightingRig.ShowBooth();
            booth.localScale = boothScale * .01f;
            booth.gameObject.SetActive(true);
            HintChanged?.Invoke(Hint);
        }

        internal override void Tick()
        {
            if (step == Step.TapMilo)
            {
                Bounds body = milo.bounds;
                miloTarget.transform.SetPositionAndRotation(body.center, Quaternion.identity);
                miloTarget.size = body.size * (1.08f / Stage.lossyScale.x);
                return;
            }
            if (step != Step.RevealBooth) return;
            revealTime = Mathf.Min(RevealSeconds, revealTime + Mathf.Min(Time.unscaledDeltaTime, .1f));
            booth.localScale = boothScale * Mathf.Lerp(.01f, 1f, RevealProgress);
            if (previewCamera) previewCamera.transform.position = Vector3.Lerp(miloView, boothView, RevealProgress);
            if (revealTime < RevealSeconds) return;
            step = Step.TapBooth;
            HintChanged?.Invoke(Hint);
        }

        private void TapBooth()
        {
            if (step != Step.TapBooth || !scanner.IsTracking(this)) return;
            step = Step.Complete;
            CompleteMission();
        }
    }
}
