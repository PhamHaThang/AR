using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace RungChuongVang
{
    public sealed class DioramaPageContent : BookPageContent, IAssemblyGuidedPage
    {
        [SerializeField] private GameObject prefab;
        [SerializeField] private Material ghostSlotMaterial;
        [SerializeField] private Shader transparentUnlitShader;
        [Header("Hộp AR chứa mảnh ghép (để trống sẽ dùng hộp mẫu 3D)")]
        [SerializeField] private GameObject boxPrefab;
        [Header("Bàn tay 3D hướng dẫn tái sử dụng (ARGuideHand3D)")]
        [SerializeField] private ARGuideHand3D guideHandPrefab;

        private enum Step { TapMilo, PaperWipe, AssembleBooth, AdmireBooth, Complete }

        private Step step;
        private BookPageScanner scanner;
        private DioramaLighting lightingRig;
        private Animation chapterAnimation;
        private Transform booth;
        private Transform booksProp;
        private Transform paperProp;
        private Vector3 boothScale;
        private SkinnedMeshRenderer milo;
        private BoxCollider miloTarget;
        private BoxCollider boothTarget;
        private Renderer[] miloSubjects;
        private Renderer[] boothSubjects;
        private Camera activeCamera;
        private Camera previewCamera;
        private Vector3 miloView, boothView;
        private Quaternion previewBaseRotation;

        // Direct 3D assembly touch/mouse state (tap box, drag floating pieces, pull-to-detach placed pieces,
        // and drag empty space / translucent ghost booth to rotate 360° for easy placement!)
        private int activeAssembleTouchId = -1;
        private bool assemblePointerDown;
        private bool assembleBoxTouchActive;
        private int pendingDetachIndex = -1;
        private Vector2 pendingDetachStartPos;
        private bool assembleRotatingBooth;
        private bool assembleRotateMoved;
        private Vector2 assembleRotateStartPos;
        private Vector2 assembleRotatePrevPos;
        private bool assembleRightRotating;
        private Vector2 assembleRightPrevPos;
        private bool assembleTwoFingerRotating;
        private Vector2 assembleTwoFingerPrevMid;

        // Admire mode gesture state (works on both mobile touch AR and Editor mouse)
        private bool admireDragging;
        private bool admireMoved;
        private bool admirePinching;
        private Vector2 admireStartPointer;
        private Vector2 admirePrevPointer;
        private float admirePrevPinchDist;
        private float admirePressTime;
        private float lastAdmireTapTime = -10f;

        private readonly PaperTransitionWipe paperWipe = new();
        private readonly TollBoothAssemblyGame assemblyGame = new();
        private readonly List<RaycastResult> uiRaycastHits = new();
        private readonly List<Touch> liveTouches = new();
#if UNITY_EDITOR
        private Finger simulatorFinger;
        private double simulatorPressTime;
#endif
        private ARGuideHand3D guideHand3D;

        public event Action<string> HintChanged;
        internal event Action<bool> AdmireStateChanged;
        event Action<bool> IGuidedBookPage.RewardReadyChanged
        {
            add => AdmireStateChanged += value;
            remove => AdmireStateChanged -= value;
        }
        bool IGuidedBookPage.IsRewardReady => IsAdmiring;
        string IGuidedBookPage.RewardCaption => "Xoay ngắm trạm rồi nhận quà nhé!";
        string IGuidedBookPage.Hint => Hint;
        void IGuidedBookPage.ClaimReward() => ClaimReward();
        void IGuidedBookPage.OnTrackingLost() => OnTrackingLost();

        AssemblyGuideState IAssemblyGuidedPage.GetGuideState()
        {
            var guide = new AssemblyGuideState
            {
                CueKind = AssemblyCueKind.None,
                TotalCount = assemblyGame.TotalCount,
                PlacedCount = assemblyGame.PlacedCount,
                TapPhase = -1f,
                GuideAlpha = 1f
            };

            if (step == Step.TapMilo && milo && activeCamera)
            {
                Transform camTf = activeCamera.transform;
                Vector3 tapPoint = milo.bounds.center - camTf.forward * 0.036f - camTf.up * 0.008f;
                Vector3 miloVp = activeCamera.WorldToViewportPoint(tapPoint);
                if (miloVp.z > 0.01f)
                {
                    guide.CueKind = AssemblyCueKind.TapTarget;
                    guide.SourceViewport = new Vector2(Mathf.Clamp(miloVp.x, 0.08f, 0.92f), Mathf.Clamp(miloVp.y, 0.12f, 0.88f));
                    guide.TargetViewport = guide.SourceViewport;
                    guide.ShowHand = guideHand3D == null;
                    if (guideHand3D != null)
                    {
                        guide.TapPhase = guideHand3D.TapNormalizedTime;
                        guide.GuideAlpha = guideHand3D.CurrentAlpha;
                    }
                }
                return guide;
            }

            if (step == Step.AssembleBooth || step == Step.AdmireBooth)
            {
                assemblyGame.FillGuideState(ref guide);
                if (guideHand3D != null)
                {
                    guide.ShowHand = false;
                    if (guide.CueKind == AssemblyCueKind.TapTarget)
                    {
                        guide.TapPhase = guideHand3D.TapNormalizedTime;
                        guide.GuideAlpha = guideHand3D.CurrentAlpha;
                        // Align ripple center right beneath the 3D fingertip on the box lid!
                        if (activeCamera && assemblyGame.TryGet3DGuideTarget(out AssemblyCueKind c, out Vector3 fw, out _) && c == AssemblyCueKind.TapTarget)
                        {
                            Transform camTf = activeCamera.transform;
                            Vector3 lidPos = fw + camTf.up * 0.006f - camTf.forward * 0.022f;
                            Vector3 vp = activeCamera.WorldToViewportPoint(lidPos);
                            if (vp.z > 0.01f)
                                guide.SourceViewport = guide.TargetViewport = new Vector2(Mathf.Clamp(vp.x, 0.04f, 0.96f), Mathf.Clamp(vp.y, 0.04f, 0.96f));
                        }
                    }
                    else
                    {
                        guide.GuideAlpha = guideHand3D.IsVisible ? guideHand3D.CurrentAlpha : 1f;
                    }
                }
                if (step == Step.AdmireBooth)
                    guide.ShowProgressBar = true;
            }
            return guide;
        }

        internal bool IsAdmiring => step == Step.AdmireBooth;

        internal string Hint => step switch
        {
            Step.TapMilo => "Chạm vào bạn Milo để chơi nhé!",
            Step.PaperWipe => "Ú òa! Xây trạm thu phí nào!",
            Step.AssembleBooth => BuildAssembleHint(),
            Step.AdmireBooth => "Hoan hô! Bé xây xong trạm rồi!",
            _ => "Hoàn thành trạm thu phí!"
        };

        private string BuildAssembleHint()
        {
            if (assemblyGame.ReleasedCount == 0)
                return "Chạm hộp mở mảnh đầu nhé!";
            if (assemblyGame.PlacedCount == 0)
            {
                if (assemblyGame.IsDragInSnapZone)
                    return "Thả tay ra ngay nào!";
                return assemblyGame.IsDragging
                    ? "Đưa mảnh vào ô sáng xanh lá!"
                    : "Kéo mảnh vào ô sáng vàng!";
            }
            if (assemblyGame.RemainingInBox > 0 && assemblyGame.PlacedCount >= assemblyGame.ReleasedCount)
                return assemblyGame.PlacedCount == 1
                    ? "Giỏi quá! Chạm hộp mở tiếp!"
                    : "Chạm hộp lấy thêm mảnh!";
            if (assemblyGame.RemainingInBox > 0)
                return "Kéo mảnh vào ô phát sáng!";
            if (assemblyGame.PlacedCount == assemblyGame.TotalCount - 1)
                return "Còn 1 mảnh cuối nữa thôi!";
            return "Cố lên! Sắp xong trạm rồi!";
        }

        internal override void Prepare(Camera camera)
        {
            activeCamera = camera;
            Stage = new GameObject(prefab.name).transform;
            Stage.SetParent(transform, false);
            Stage.gameObject.SetActive(false);

            var art = Instantiate(prefab, Stage, false);
            lightingRig = art.GetComponent<DioramaLighting>();
            scanner = GetComponentInParent<BookPageScanner>();
            chapterAnimation = art.GetComponentInChildren<Animation>(true);

            var content = art.transform.Find("Page axes/Chapter1/AR_Content");
            var props = content.Find("Props");
            booksProp = props.Find("Books");
            paperProp = props.Find("Paper_03") ?? props.Find("Paper_11") ?? props.Find("Paper_01");
            booth = content.Find("TramThuPhi");
            boothScale = booth.localScale;

            milo = art.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Milo");
            miloSubjects = props.GetComponentsInChildren<Renderer>(true).Append(milo).ToArray();
            boothSubjects = booth.GetComponentsInChildren<Renderer>(true);

            miloTarget = new GameObject("Chạm Milo").AddComponent<BoxCollider>();
            miloTarget.transform.SetParent(Stage, false);
            miloTarget.gameObject.AddComponent<ChapterOneTap>().Tapped = TapMilo;

            boothTarget = new GameObject("Chạm Trạm Thu Phí").AddComponent<BoxCollider>();
            boothTarget.transform.SetParent(booth, false);
            boothTarget.center = new Vector3(0f, 0.02f, 0.17f);
            boothTarget.size = new Vector3(0.32f, 0.36f, 0.36f);
            boothTarget.enabled = false;

            assemblyGame.Initialize(content, booth, camera, ghostSlotMaterial, boxPrefab, transparentUnlitShader);
            assemblyGame.PartReleased += OnAssemblyPartChanged;
            assemblyGame.PartPlaced += OnAssemblyPartChanged;
            assemblyGame.PartDetached += OnAssemblyPartChanged;
            assemblyGame.DragStateChanged += OnAssemblyDragStateChanged;
            assemblyGame.AssemblyCompleted += OnAssemblyCompleted;

            booth.gameObject.SetActive(false);
            if (!camera.GetComponent<PhysicsRaycaster>())
                camera.gameObject.AddComponent<PhysicsRaycaster>();
            if (!EnhancedTouchSupport.enabled)
                EnhancedTouchSupport.Enable();
        }

        internal override void FramePreview(Camera camera, Renderer page)
        {
            previewCamera = camera;
            BookPageScanner.FrameFromReader(camera, page, miloSubjects);
            miloView = camera.transform.position;
            previewBaseRotation = camera.transform.rotation;

            Vector3 currentScale = booth.localScale;
            booth.localScale = boothScale;
            BookPageScanner.FrameFromReader(camera, page, boothSubjects);
            // Balanced vertical composition: top hint pill, centered booth + floating pieces, compact 3D box at bottom.
            boothView = camera.transform.position - camera.transform.forward * 0.065f - camera.transform.up * 0.014f;
            booth.localScale = currentScale;

            ApplyPreviewCamera();
        }

        internal void OnTrackingLost()
        {
            if (step == Step.PaperWipe)
            {
                paperWipe.Cancel();
                SwapToBooth();
                FinishPaperWipe();
            }
            else if (step == Step.AssembleBooth)
            {
                ResetAssembleInput();
            }
        }

        private void TapMilo()
        {
            if (step != Step.TapMilo || !scanner.IsTracking(this)) return;
            step = Step.PaperWipe;
            miloTarget.enabled = false;
            ArAudioManager.Instance?.PlayC1MiloTap();
            ArAudioManager.Instance?.PlayC1PaperWhoosh();
            HintChanged?.Invoke(Hint);

            paperWipe.Begin(booksProp, paperProp, activeCamera, SwapToBooth, FinishPaperWipe);
        }

        private void SwapToBooth()
        {
            // Stop the Blender legacy clip so its curves never overwrite TramThuPhi parts during assembly.
            if (chapterAnimation)
            {
                chapterAnimation.Stop();
                chapterAnimation.enabled = false;
            }
            foreach (var subject in miloSubjects)
                if (subject) subject.enabled = false;

            lightingRig.ShowBooth();
            booth.localScale = boothScale;
            booth.gameObject.SetActive(true);
            // Move preview camera to boothView BEFORE StartGame() docks the 3D box at screen bottom.
            ApplyPreviewCamera();
            assemblyGame.StartGame();
        }

        private void FinishPaperWipe()
        {
            if (step != Step.PaperWipe) return;
            step = Step.AssembleBooth;
            HintChanged?.Invoke(Hint);
        }

        private void OnAssemblyPartChanged(int index)
        {
            HintChanged?.Invoke(Hint);
        }

        private void OnAssemblyDragStateChanged()
        {
            if (step == Step.AssembleBooth)
                HintChanged?.Invoke(Hint);
        }

        private void OnAssemblyCompleted()
        {
            if (step != Step.AssembleBooth) return;
            step = Step.AdmireBooth;
            ArAudioManager.Instance?.PlayC1Complete();
            ResetAssembleInput();
            if (boothTarget) boothTarget.enabled = true;
            HintChanged?.Invoke(Hint);
            AdmireStateChanged?.Invoke(true);
        }

        internal void ClaimReward()
        {
            if (step != Step.AdmireBooth) return;
            step = Step.Complete;
            admireDragging = false;
            admirePinching = false;
            if (boothTarget) boothTarget.enabled = false;
            AdmireStateChanged?.Invoke(false);
            CompleteMission();
        }

        internal override void Tick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (step == Step.TapMilo)
            {
                Bounds body = milo.bounds;
                miloTarget.transform.SetPositionAndRotation(body.center, Quaternion.identity);
                miloTarget.size = body.size * (1.08f / Mathf.Max(0.0001f, Stage.lossyScale.x));
                UpdateGuideHand3D();
                return;
            }

            if (step == Step.PaperWipe)
            {
                paperWipe.Tick(dt);
                if (booth && booth.gameObject.activeSelf)
                    assemblyGame.UpdateBoxDocking();
                if (guideHand3D) guideHand3D.Hide();
                assemblyGame.UpdateDragGhostPreview(false, 0f, 0f, activeCamera);
                return;
            }

            if (step == Step.AssembleBooth)
            {
                TickAssembleInput(dt);
                assemblyGame.Tick(dt);
                UpdateGuideHand3D();
                return;
            }

            if (step == Step.AdmireBooth)
            {
                TickAdmireGestures(dt);
                assemblyGame.Tick(dt);
                if (guideHand3D) guideHand3D.Hide();
                assemblyGame.UpdateDragGhostPreview(false, 0f, 0f, activeCamera);
            }
        }

        private void EnsureGuideHand3D()
        {
            if (guideHand3D || !guideHandPrefab || !Stage) return;
            guideHand3D = Instantiate(guideHandPrefab, Stage);
            guideHand3D.name = "ARGuideHand3D_C1";
            guideHand3D.HideImmediate();
        }

        private void UpdateGuideHand3D()
        {
            EnsureGuideHand3D();
            if (!guideHand3D || !activeCamera) return;

            Transform camTf = activeCamera.transform;
            float camDist = Vector3.Distance(camTf.position, Stage ? Stage.position : transform.position);
            float handScale = Mathf.Clamp(camDist * 0.56f, 0.26f, 0.62f);

            if (step == Step.TapMilo && milo)
            {
                // Offset gently toward camera so fingertip kisses Milo's front cleanly without clipping inside mesh!
                Vector3 miloPos = milo.bounds.center
                    - camTf.forward * 0.036f
                    - camTf.up * 0.008f;
                guideHand3D.ShowTap(miloPos, activeCamera, handScale);
                return;
            }

            if (step == Step.AssembleBooth && assemblyGame.TryGet3DGuideTarget(out AssemblyCueKind cue, out Vector3 fromW, out Vector3 toW))
            {
                if (cue == AssemblyCueKind.TapTarget)
                {
                    float boxDist = Vector3.Distance(camTf.position, fromW);
                    float boxScale = Mathf.Clamp(boxDist * 0.56f, 0.24f, 0.52f);
                    // Sit cleanly ON TOP of the cardboard box lid toward camera so the index finger NEVER clips into the box!
                    Vector3 lidPos = fromW + camTf.up * 0.006f - camTf.forward * 0.022f;
                    guideHand3D.ShowTap(lidPos, activeCamera, boxScale);
                    assemblyGame.UpdateDragGhostPreview(false, 0f, 0f, activeCamera);
                    return;
                }
                if (cue == AssemblyCueKind.DragPieceToSlot)
                {
                    Vector3 pullTowardCam = -camTf.forward * 0.028f;
                    guideHand3D.ShowDrag(fromW + pullTowardCam, toW + pullTowardCam, activeCamera, handScale * 1.04f);
                    assemblyGame.UpdateDragGhostPreview(
                        guideHand3D.IsShowingDrag,
                        guideHand3D.DragNormalizedTime,
                        guideHand3D.CurrentAlpha,
                        activeCamera);
                    return;
                }
            }

            guideHand3D.Hide();
            assemblyGame.UpdateDragGhostPreview(false, 0f, 0f, activeCamera);
        }

        private void ResetAssembleInput()
        {
#if UNITY_EDITOR
            simulatorFinger = null;
#endif
            activeAssembleTouchId = -1;
            assemblePointerDown = false;
            assembleBoxTouchActive = false;
            pendingDetachIndex = -1;
            assembleRotatingBooth = false;
            assembleRotateMoved = false;
            assembleRightRotating = false;
            assembleTwoFingerRotating = false;
            assemblyGame.SetBoothRotating(false);
            assemblyGame.CancelDrag();
        }

        private void OnDisable()
        {
            ResetAssembleInput();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && step == Step.AssembleBooth)
                ResetAssembleInput();
        }

#if UNITY_EDITOR
        private void OnApplicationFocus(bool focused)
        {
            if (!focused && step == Step.AssembleBooth)
                ResetAssembleInput();
        }

        // Device Simulator converts one mouse into a virtual touchscreen. If the mouse
        // leaves the window before release, an old contact can remain stationary.
        // Only the latest press owns the simulated pointer, even when IDs are reused.
        private void TickSimulatorPointer(float dt)
        {
            Touch? pressed = null;
            Touch? held = null;
            foreach (var touch in Touch.activeTouches)
            {
                if (touch.screen.native) continue;
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Began &&
                    (!pressed.HasValue || touch.startTime > pressed.Value.startTime))
                    pressed = touch;
                if (touch.finger == simulatorFinger && touch.startTime == simulatorPressTime)
                    held = touch;
            }

            if (pressed.HasValue)
            {
                ResetAssembleInput();
                var touch = pressed.Value;
                if (IsScreenPosOverUI(touch.screenPosition)) return;
                simulatorFinger = touch.finger;
                simulatorPressTime = touch.startTime;
                HandleAssemblePointerDown(touch.screenPosition);
            }
            else if (simulatorFinger != null)
            {
                if (!held.HasValue || held.Value.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    ResetAssembleInput();
                else if (held.Value.phase == UnityEngine.InputSystem.TouchPhase.Ended)
                {
                    simulatorFinger = null;
                    HandleAssemblePointerUp(held.Value.screenPosition, true);
                }
                else
                    HandleAssemblePointerMove(held.Value.screenPosition, dt);
            }
        }
#endif

        private void CollectLiveTouches()
        {
            liveTouches.Clear();
            var touches = Touch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                var phase = touches[i].phase;
                if (phase != UnityEngine.InputSystem.TouchPhase.Ended &&
                    phase != UnityEngine.InputSystem.TouchPhase.Canceled)
                {
                    liveTouches.Add(touches[i]);
                }
            }
        }

        private void TickAssembleInput(float dt)
        {
            if (!activeCamera) return;

#if UNITY_EDITOR
            // Game View uses the real mouse. Never fold stale simulator contacts into
            // a two-finger gesture when switching between the two editor views.
            var editorMouse = Mouse.current;
            bool usingMouse = editorMouse != null && editorMouse.enabled &&
                (editorMouse.leftButton.isPressed || editorMouse.rightButton.isPressed ||
                 editorMouse.leftButton.wasReleasedThisFrame || editorMouse.rightButton.wasReleasedThisFrame);
            if (usingMouse)
            {
                if (simulatorFinger != null || activeAssembleTouchId >= 0 || assembleTwoFingerRotating)
                    ResetAssembleInput();
                TickAssemblyMouse(dt);
                return;
            }
            if (simulatorFinger != null || (Touchscreen.current != null && !Touchscreen.current.native))
            {
                TickSimulatorPointer(dt);
                return;
            }
#endif

            // 1. Mobile Touch input (ignore Ended/Canceled ghosts so rapid taps never trigger 2-finger rotate!)
            var touches = Touch.activeTouches;
            if (touches.Count > 0)
            {
                if (activeAssembleTouchId >= 0)
                {
                    bool found = false;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var t = touches[i];
                        if (t.touchId != activeAssembleTouchId) continue;
                        found = true;
                        var phase = t.phase;
                        // Tracking can skip the release frame and Android can reuse the same touch ID.
                        if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                        {
                            ResetAssembleInput();
                        }
                        else if (phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                                 phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                        {
                            HandleAssemblePointerUp(t.screenPosition, phase == UnityEngine.InputSystem.TouchPhase.Ended);
                            activeAssembleTouchId = -1;
                        }
                        break;
                    }
                    if (!found)
                    {
                        HandleAssemblePointerUp(pendingDetachStartPos, false);
                        activeAssembleTouchId = -1;
                    }
                }

                CollectLiveTouches();

                if (liveTouches.Count >= 2 && !assemblyGame.IsDragging && !assembleBoxTouchActive)
                {
                    var t0 = liveTouches[0];
                    var t1 = liveTouches[1];
                    if (!IsScreenPosOverUI(t0.screenPosition) && !IsScreenPosOverUI(t1.screenPosition))
                    {
                        if (assemblePointerDown || pendingDetachIndex >= 0)
                        {
                            activeAssembleTouchId = -1;
                            assemblePointerDown = false;
                            assembleBoxTouchActive = false;
                            pendingDetachIndex = -1;
                            assembleRotatingBooth = false;
                            assembleRotateMoved = false;
                        }
                        Vector2 mid = (t0.screenPosition + t1.screenPosition) * 0.5f;
                        if (!assembleTwoFingerRotating)
                        {
                            assembleTwoFingerRotating = true;
                            assembleTwoFingerPrevMid = mid;
                            assemblyGame.SetBoothRotating(true);
                        }
                        else
                        {
                            Vector2 delta = mid - assembleTwoFingerPrevMid;
                            assembleTwoFingerPrevMid = mid;
                            if (Mathf.Abs(delta.x) > 0.01f)
                            {
                                float minScreen = Mathf.Max(300f, Mathf.Min(Screen.width, Screen.height));
                                assemblyGame.RotateDuringAssembly((delta.x / minScreen) * 260f, dt);
                            }
                        }
                        return;
                    }
                }
                if (assembleTwoFingerRotating)
                {
                    assembleTwoFingerRotating = false;
                    assemblyGame.SetBoothRotating(false);
                }

                if (activeAssembleTouchId < 0)
                {
                    for (int i = 0; i < liveTouches.Count; i++)
                    {
                        var t = liveTouches[i];
                        if (t.phase == UnityEngine.InputSystem.TouchPhase.Began && !IsScreenPosOverUI(t.screenPosition))
                        {
                            activeAssembleTouchId = t.touchId;
                            HandleAssemblePointerDown(t.screenPosition);
                            break;
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < liveTouches.Count; i++)
                    {
                        var t = liveTouches[i];
                        if (t.touchId != activeAssembleTouchId) continue;
                        HandleAssemblePointerMove(t.screenPosition, dt);
                        break;
                    }
                }
                return;
            }
            if (assembleTwoFingerRotating)
            {
                assembleTwoFingerRotating = false;
                assemblyGame.SetBoothRotating(false);
            }
            if (activeAssembleTouchId >= 0)
            {
                HandleAssemblePointerUp(pendingDetachStartPos, false);
                activeAssembleTouchId = -1;
            }

            TickAssemblyMouse(dt);
        }

        private void TickAssemblyMouse(float dt)
        {
            var mouse = Mouse.current;
            if (mouse == null)
            {
                if (assemblePointerDown) HandleAssemblePointerUp(pendingDetachStartPos, false);
                if (assembleRightRotating)
                {
                    assembleRightRotating = false;
                    assemblyGame.SetBoothRotating(false);
                }
                return;
            }

            Vector2 pos = mouse.position.ReadValue();

            // Right-drag anywhere rotates the translucent booth smoothly (convenient even over placed walls)
            if (assembleRightRotating && !mouse.rightButton.isPressed)
            {
                assembleRightRotating = false;
                assemblyGame.SetBoothRotating(false);
            }

            if (!assemblyGame.IsDragging && !assemblePointerDown)
            {
                if (mouse.rightButton.wasPressedThisFrame && !IsScreenPosOverUI(pos))
                {
                    assembleRightRotating = true;
                    assembleRightPrevPos = pos;
                    assemblyGame.SetBoothRotating(true);
                    return;
                }
                if (assembleRightRotating && mouse.rightButton.isPressed)
                {
                    Vector2 delta = pos - assembleRightPrevPos;
                    assembleRightPrevPos = pos;
                    if (Mathf.Abs(delta.x) > 0.01f)
                    {
                        float minScreen = Mathf.Max(300f, Mathf.Min(Screen.width, Screen.height));
                        assemblyGame.RotateDuringAssembly((delta.x / minScreen) * 260f, dt);
                    }
                    return;
                }
            }

            if (mouse.leftButton.wasPressedThisFrame && !IsScreenPosOverUI(pos))
            {
                if (assemblePointerDown)
                    ResetAssembleInput();
                HandleAssemblePointerDown(pos);
            }
            else if (assemblePointerDown && mouse.leftButton.isPressed)
            {
                HandleAssemblePointerMove(pos, dt);
            }
            else if (assemblePointerDown && !mouse.leftButton.isPressed)
            {
                HandleAssemblePointerUp(pos, true);
            }
        }

        private void HandleAssemblePointerDown(Vector2 screenPos)
        {
            assemblyGame.PreparePointerDown();
            Ray ray = activeCamera.ScreenPointToRay(screenPos);

            // 1. Grab any floating piece immediately (always prioritized over placed pieces!).
            int hitPart = assemblyGame.RaycastPart(ray, screenPos, out bool isPlaced);
            if (hitPart >= 0 && !isPlaced)
            {
                assemblePointerDown = true;
                assembleBoxTouchActive = false;
                assembleRotatingBooth = false;
                assembleRotateMoved = false;
                pendingDetachStartPos = screenPos;
                pendingDetachIndex = -1;
                assemblyGame.SetBoothRotating(false);
                assemblyGame.BeginDrag(hitPart, screenPos);
                return;
            }

            // 2. Tap the 3D AR box to pop out the next single piece (prioritized over placed pieces behind it).
            if (assemblyGame.RaycastBox(ray, screenPos))
            {
                assemblePointerDown = true;
                assembleBoxTouchActive = true;
                assembleRotatingBooth = false;
                assembleRotateMoved = false;
                assembleRightRotating = false;
                pendingDetachIndex = -1;
                assemblyGame.SetBoothRotating(false);
                assemblyGame.TapBox();
                return;
            }

            // 3. Pull an already-placed piece to detach it.
            if (hitPart >= 0 && isPlaced)
            {
                assemblePointerDown = true;
                assembleBoxTouchActive = false;
                assembleRotatingBooth = false;
                assembleRotateMoved = false;
                pendingDetachStartPos = screenPos;
                pendingDetachIndex = hitPart;
                return;
            }

            // 4. Dragging empty space or anywhere on the translucent ghost booth ("cái mờ") rotates it 360°!
            assemblePointerDown = true;
            assembleBoxTouchActive = false;
            assembleRotatingBooth = true;
            assembleRotateMoved = false;
            assembleRotateStartPos = assembleRotatePrevPos = screenPos;
        }

        private void HandleAssemblePointerMove(Vector2 screenPos, float dt)
        {
            if (assembleBoxTouchActive)
                return;

            if (assembleRotatingBooth)
            {
                Vector2 delta = screenPos - assembleRotatePrevPos;
                assembleRotatePrevPos = screenPos;
                float dragDeadzone = Screen.dpi > 0f ? Mathf.Max(6f, Screen.dpi * 0.04f) : 6f;
                if (!assembleRotateMoved && Vector2.Distance(screenPos, assembleRotateStartPos) >= dragDeadzone)
                {
                    assembleRotateMoved = true;
                    assemblyGame.SetBoothRotating(true);
                }
                if (assembleRotateMoved && Mathf.Abs(delta.x) > 0.01f)
                {
                    float minScreen = Mathf.Max(300f, Mathf.Min(Screen.width, Screen.height));
                    float yawDelta = (delta.x / minScreen) * 260f;
                    assemblyGame.RotateDuringAssembly(yawDelta, dt);
                }
                return;
            }

            if (pendingDetachIndex >= 0)
            {
                // Slightly firmer pull threshold so kids don't accidentally detach placed parts on light brushes.
                float pullThreshold = Screen.dpi > 0f ? Mathf.Max(22f, Screen.dpi * 0.14f) : 22f;
                if (Vector2.Distance(screenPos, pendingDetachStartPos) >= pullThreshold)
                {
                    int detachIdx = pendingDetachIndex;
                    pendingDetachIndex = -1;
                    assemblyGame.BeginDrag(detachIdx, screenPos);
                }
                return;
            }

            if (assemblyGame.IsDragging)
                assemblyGame.UpdateDrag(screenPos);
        }

        private void HandleAssemblePointerUp(Vector2 screenPos, bool completed)
        {
            assemblePointerDown = false;
            assembleBoxTouchActive = false;
            pendingDetachIndex = -1;
            if (assembleRotatingBooth)
            {
                assembleRotatingBooth = false;
                assembleRotateMoved = false;
                assemblyGame.SetBoothRotating(false);
                return;
            }
            if (!assemblyGame.IsDragging) return;

            if (completed) assemblyGame.EndDrag(screenPos);
            else assemblyGame.CancelDrag();
        }

        private void TickAdmireGestures(float dt)
        {
            // 1. Mobile Multi-Touch (2-finger pinch to zoom, 1-finger drag to rotate, tap / double-tap)
            var touches = Touch.activeTouches;
            if (touches.Count >= 2)
            {
                admireDragging = false;
                var t0 = touches[0];
                var t1 = touches[1];
                if (IsScreenPosOverUI(t0.screenPosition) || IsScreenPosOverUI(t1.screenPosition))
                {
                    admirePinching = false;
                    return;
                }

                float dist = Vector2.Distance(t0.screenPosition, t1.screenPosition);
                if (!admirePinching)
                {
                    admirePinching = true;
                    admirePrevPinchDist = Mathf.Max(1f, dist);
                }
                else if (admirePrevPinchDist > 1f && dist > 1f)
                {
                    assemblyGame.ZoomAdmireByFactor(dist / admirePrevPinchDist);
                    admirePrevPinchDist = dist;
                }
                return;
            }

            if (admirePinching)
            {
                admirePinching = false;
                if (touches.Count == 1 && !IsScreenPosOverUI(touches[0].screenPosition))
                {
                    admireDragging = true;
                    admireMoved = true;
                    admirePrevPointer = touches[0].screenPosition;
                }
                else
                {
                    admireDragging = false;
                }
                return;
            }

            if (touches.Count == 1)
            {
                var t = touches[0];
                var phase = t.phase;
                if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                {
                    if (!IsScreenPosOverUI(t.screenPosition))
                    {
                        admireDragging = true;
                        admireMoved = false;
                        admireStartPointer = admirePrevPointer = t.screenPosition;
                        admirePressTime = Time.unscaledTime;
                    }
                }
                else if (admireDragging && (phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                                            phase == UnityEngine.InputSystem.TouchPhase.Stationary))
                {
                    HandleAdmireDragMove(t.screenPosition, dt);
                }
                else if (admireDragging && (phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                                            phase == UnityEngine.InputSystem.TouchPhase.Canceled))
                {
                    HandleAdmireRelease(t.screenPosition, phase == UnityEngine.InputSystem.TouchPhase.Ended);
                }
                return;
            }

            // 2. Desktop / Unity Editor Mouse (left/right drag to rotate, scroll wheel to zoom, click / double-click)
            var mouse = Mouse.current;
            if (mouse == null)
            {
                admireDragging = false;
                return;
            }

            Vector2 pos = mouse.position.ReadValue();
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f && !IsScreenPosOverUI(pos))
            {
                float factor = 1f + Mathf.Clamp(scrollY * 0.0014f, -0.25f, 0.25f);
                assemblyGame.ZoomAdmireByFactor(factor);
            }

            bool pressedThisFrame = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
            bool isHeld = mouse.leftButton.isPressed || mouse.rightButton.isPressed;

            if (pressedThisFrame && !IsScreenPosOverUI(pos))
            {
                admireDragging = true;
                admireMoved = false;
                admireStartPointer = admirePrevPointer = pos;
                admirePressTime = Time.unscaledTime;
            }
            else if (admireDragging && isHeld)
            {
                HandleAdmireDragMove(pos, dt);
            }
            else if (admireDragging && !isHeld)
            {
                HandleAdmireRelease(pos, true);
            }
        }

        private void HandleAdmireDragMove(Vector2 pos, float dt)
        {
            Vector2 delta = pos - admirePrevPointer;
            admirePrevPointer = pos;
            float dragThreshold = Screen.dpi > 0f ? Mathf.Max(12f, Screen.dpi * 0.08f) : 12f;
            if (!admireMoved && Vector2.Distance(pos, admireStartPointer) > dragThreshold)
                admireMoved = true;

            if (admireMoved && Mathf.Abs(delta.x) > 0.01f)
            {
                float minScreen = Mathf.Max(300f, Mathf.Min(Screen.width, Screen.height));
                float yawDelta = (delta.x / minScreen) * 260f;
                assemblyGame.RotateAdmire(yawDelta, dt);
            }
        }

        private void HandleAdmireRelease(Vector2 pos, bool completed)
        {
            admireDragging = false;
            if (!completed || admireMoved || Time.unscaledTime - admirePressTime > 0.35f) return;

            if (activeCamera && boothTarget && boothTarget.enabled)
            {
                Ray ray = activeCamera.ScreenPointToRay(pos);
                if (boothTarget.Raycast(ray, out _, 10f))
                {
                    float now = Time.unscaledTime;
                    if (now - lastAdmireTapTime < 0.34f)
                    {
                        lastAdmireTapTime = -10f;
                        assemblyGame.ResetAdmireView();
                    }
                    else
                    {
                        lastAdmireTapTime = now;
                        assemblyGame.CelebrateTap();
                    }
                }
            }
        }

        private bool IsScreenPosOverUI(Vector2 screenPos)
        {
            if (!EventSystem.current) return false;
            var pointer = new PointerEventData(EventSystem.current) { position = screenPos };
            uiRaycastHits.Clear();
            EventSystem.current.RaycastAll(pointer, uiRaycastHits);
            for (int i = 0; i < uiRaycastHits.Count; i++)
                if (uiRaycastHits[i].module is GraphicRaycaster)
                    return true;
            return false;
        }

        private void ApplyPreviewCamera()
        {
            if (!previewCamera) return;
            bool showBooth = step >= Step.AssembleBooth || (step == Step.PaperWipe && booth && booth.gameObject.activeSelf);
            previewCamera.transform.SetPositionAndRotation(showBooth ? boothView : miloView, previewBaseRotation);
        }

        private void OnDestroy()
        {
            if (guideHand3D)
                Destroy(guideHand3D.gameObject);
            paperWipe.Dispose();
            assemblyGame.PartReleased -= OnAssemblyPartChanged;
            assemblyGame.PartPlaced -= OnAssemblyPartChanged;
            assemblyGame.PartDetached -= OnAssemblyPartChanged;
            assemblyGame.DragStateChanged -= OnAssemblyDragStateChanged;
            assemblyGame.AssemblyCompleted -= OnAssemblyCompleted;
            assemblyGame.Dispose();
        }
    }
}
