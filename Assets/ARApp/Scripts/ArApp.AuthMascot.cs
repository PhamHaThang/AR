using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private enum AuthMascotPose
        {
            IdleGlance,
            WatchPhone,
            CoverEyes,
            PeekPassword
        }

        private enum AuthMascotDock
        {
            AtBottom,
            DivingFromBottom,
            RisingAtCard,
            AtCard,
            DivingFromCard,
            RisingAtBottom
        }

        private sealed class AuthMascotEye
        {
            public RectTransform irisGroup;
            public RectTransform eyelidUpper;
            public Vector2 irisRestPos;
            public float eyeHeight;
        }

        private sealed class AuthMascotPaw
        {
            public RectTransform root;
            public UiShape faceShadow;
            public float progress;
            public float progressVel;
            public float peekBlend;
            public float peekVel;
            public Vector2 tuckedPos;
            public Vector2 coverPos;
            public Vector2 peekPos;
            public float tuckedAngle;
            public float coverAngle;
            public float peekAngle;
            public float arcOutX;
            public float staggerDelay;
            public float delayTimer;
            public AuthMascotPose lastGoalPose;
        }

        private sealed class AuthMascotRig
        {
            public ScreenId screen;
            public RectTransform container;
            public RectTransform mover;
            public RectTransform bodyRig;
            public AuthMascotEye leftEye;
            public AuthMascotEye rightEye;
            public AuthMascotPaw leftPaw;
            public AuthMascotPaw rightPaw;

            // Dual-dock geometry (Bottom Figma rest <-> Top-of-card keyboard-safe peek!)
            public RectTransform screenRoot;
            public RectTransform titleLabel;
            public Vector2 bottomAnchor;
            public Vector2 bottomPos;
            public int bottomSiblingIndex;
            public RectTransform cardShadow;
            public RectTransform cardFrame;
            public float cardBaseY;
            public Vector2 cardMascotPos;
            public float cardMascotScale = 0.72f;
            public float cardTuckPx = 7f;
            public float formDropPx = -76f;

            public List<(RectTransform rt, float baseY, float shiftY)> layoutShiftItems;
            public List<(RectTransform rt, float baseY)> keyboardShiftItems;

            public AuthMascotDock dock = AuthMascotDock.AtBottom;
            public float dockTimer;
            public float idleReturnTimer;
            public float diveOffsetY;
            public float layoutBlend;
            public float layoutBlendVel;
            public float keyboardLiftY;
            public float keyboardLiftVel;

            public AuthMascotPose pose = AuthMascotPose.IdleGlance;
            public InputField activePasswordField;
            public bool passwordFieldWasVisible;
            public int lastPhoneLen = -1;
            public int lastPassLen = -1;

            // Smooth spring & gaze state
            public float gazeX, gazeY;
            public float targetGazeX, targetGazeY;
            public float glanceTimer;
            public int glanceIndex;

            public float blinkTimer;
            public float blinkElapsed = -1f;
            public bool doubleBlinkPending;
            public float lidClosed;
            public float lidVel;

            public float headY, headYVel;
            public float headRot, headRotVel;
            public float eyePop, eyePopVel;
            public float typeBounce, typeBounceVel;
            public float errorShakeTimer;
            public float breathClock;

            public bool IsAtTopDock => dock == AuthMascotDock.RisingAtCard || dock == AuthMascotDock.AtCard || dock == AuthMascotDock.DivingFromCard;
        }

        // Exact flat-vector palette sampled from forest-squirrel.png & avatar-full-0.png
        private static readonly Color32 SquirrelFurOrange = new(231, 123, 25, 255);
        private static readonly Color32 SquirrelArmAmber = new(197, 100, 6, 255); // Exact RGB(197,100,6) of Sóc's arms, feet & tail in Figma
        private static readonly Color32 SquirrelIrisBrown = new(151, 76, 54, 255);
        private static readonly Color32 SquirrelPupilDeep = new(102, 46, 30, 255);
        private static readonly Color SquirrelFaceShadow = new(0.58f, 0.28f, 0.03f, 0.20f); // Matches tail inner shadow tone

        private readonly Dictionary<ScreenId, AuthMascotRig> authMascots = new();
        private readonly Dictionary<InputField, GameObject> passwordToggleButtons = new();
        private readonly Vector3[] authFieldCorners = new Vector3[4];

        // Gentle, calm glance choreography for idle state (at bottom bush, looking ahead & softly up)
        private static readonly (Vector2 gaze, float hold)[] IdleGlanceSteps =
        {
            (new Vector2(0.0f, 0.14f), 1.7f),    // nhìn thẳng dịu dàng
            (new Vector2(-0.50f, 0.16f), 1.4f),  // liếc trái nhẹ
            (new Vector2(0.0f, 0.14f), 2.3f),    // quay lại nhìn thẳng
            (new Vector2(0.52f, 0.16f), 1.4f),   // liếc phải nhẹ
            (new Vector2(0.0f, 0.14f), 2.1f),    // nhìn thẳng tự nhiên
            (new Vector2(0.02f, 0.42f), 1.65f),  // liếc lên nhẹ nhìn ô nhập
            (new Vector2(0.0f, 0.14f), 2.8f),    // nghỉ nhìn thẳng êm dịu
        };

        private void BindAuthMascots()
        {
            authMascots.Clear();
            BindAuthMascotForScreen(ScreenId.Login);
            BindAuthMascotForScreen(ScreenId.Register);
        }

        private void RegisterPasswordToggleButton(InputField field, Button toggleButton)
        {
            if (field != null && toggleButton != null)
                passwordToggleButtons[field] = toggleButton.gameObject;
        }

        private void OnAuthPasswordToggled(ScreenId screen, InputField field, bool isVisible)
        {
            if (!authMascots.TryGetValue(screen, out var rig) || rig == null)
                return;

            rig.activePasswordField = field;
            rig.passwordFieldWasVisible = isVisible;

            if (isVisible)
            {
                // Pop eyes joyfully open as paws drop to peek DOWN at the revealed password!
                rig.eyePopVel += 5.5f;
                rig.blinkElapsed = -1f;
                rig.blinkTimer = 2.6f;
                rig.targetGazeX = ComputeTextGazeX(field != null ? field.text : "");
                rig.targetGazeY = rig.IsAtTopDock ? -0.76f : 0.78f;
            }
            else
            {
                // Keep password context active so toggling eye OFF smoothly sweeps paws back UP!
                rig.targetGazeX = 0f;
                rig.targetGazeY = -0.10f;
            }
        }

        private void OnAuthMascotError()
        {
            if (authMascots.TryGetValue(current, out var rig) && rig != null)
                rig.errorShakeTimer = 0.40f;
        }

        private void ResetAuthMascot(ScreenId screen, bool immediate = false)
        {
            if (!authMascots.TryGetValue(screen, out var rig) || rig == null)
                return;

            rig.activePasswordField = null;
            rig.passwordFieldWasVisible = false;
            rig.pose = AuthMascotPose.IdleGlance;
            rig.lastPhoneLen = -1;
            rig.lastPassLen = -1;
            rig.errorShakeTimer = 0f;
            rig.glanceIndex = 0;
            rig.glanceTimer = 1.15f;
            rig.targetGazeX = IdleGlanceSteps[0].gaze.x;
            rig.targetGazeY = IdleGlanceSteps[0].gaze.y;
            rig.blinkTimer = 1.9f;
            rig.blinkElapsed = -1f;
            rig.doubleBlinkPending = false;
            rig.idleReturnTimer = 0f;

            if (immediate)
            {
                rig.dock = AuthMascotDock.AtBottom;
                rig.dockTimer = 0f;
                rig.diveOffsetY = 0f;
                rig.layoutBlend = 0f;
                rig.layoutBlendVel = 0f;
                rig.keyboardLiftY = 0f;
                rig.keyboardLiftVel = 0f;
                PlaceMascotAtBottomDock(rig);
                ApplyAuthLayoutOffsets(rig);

                rig.gazeX = 0f;
                rig.gazeY = 0.14f;
                rig.lidClosed = 0f;
                rig.lidVel = 0f;
                rig.headY = 0f;
                rig.headYVel = 0f;
                rig.headRot = 0f;
                rig.headRotVel = 0f;
                rig.eyePop = 0f;
                rig.eyePopVel = 0f;
                rig.typeBounce = 0f;
                rig.typeBounceVel = 0f;
                ResetPawImmediate(rig.leftPaw);
                ResetPawImmediate(rig.rightPaw);
                ApplyMascotVisuals(rig);
            }
        }

        private static void ResetPawImmediate(AuthMascotPaw paw)
        {
            if (paw == null) return;
            paw.progress = 0f;
            paw.progressVel = 0f;
            paw.peekBlend = 0f;
            paw.peekVel = 0f;
            paw.delayTimer = 0f;
            paw.lastGoalPose = AuthMascotPose.IdleGlance;
        }

        private void BindAuthMascotForScreen(ScreenId screen)
        {
            RectTransform container = LayerAt(screen, "auth-footer-art");
            if (container == null)
                return;

            var origImg = container.GetComponent<Image>();
            if (origImg == null || origImg.sprite == null)
                return;

            Sprite squirrelSprite = (avatarPoses != null && avatarPoses.Length > 0 && avatarPoses[0] != null)
                ? avatarPoses[0]
                : origImg.sprite;
            bool usingFullBody = squirrelSprite != origImg.sprite;
            Color squirrelTint = origImg.color;
            origImg.enabled = false;

            Vector2 size = container.sizeDelta;
            if (size.x <= 1f || size.y <= 1f)
                size = new Vector2(224.28f, 111f);

            // Preserve exact original Figma bottom placement so idle screen matches Figma 100%!
            Vector2 bottomAnchor = container.anchorMin;
            Vector2 bottomPos = container.anchoredPosition;
            int bottomSiblingIndex = container.GetSiblingIndex();

            RectTransform screenRoot = Root(screen);
            RectTransform titleLabel = LayerAt(screen, screen == ScreenId.Login ? "3336:11104" : "3324:10464");
            RectTransform cardShadow = LayerAt(screen, "auth-card-shadow");
            RectTransform cardFrame = LayerAt(screen, screen == ScreenId.Login ? "3336:11111" : "3324:10730");

            // Record smooth layout-shift targets when Sóc pops up above the yellow card border during input:
            // Keep header title completely steady, and shift form down cleanly so Sóc + tail sit well BELOW
            // "Đăng nhập" / "Tạo tài khoản" on every phone aspect ratio!
            const float defaultFormDrop = -76f;
            const float cardMascotScale = 0.72f;
            const float cardTuckPx = 7f;

            var layoutShiftItems = new List<(RectTransform rt, float baseY, float shiftY)>();
            var keyboardShiftItems = new List<(RectTransform rt, float baseY)>();

            if (screenRoot != null)
            {
                for (int i = 0; i < screenRoot.childCount; i++)
                {
                    if (screenRoot.GetChild(i) is not RectTransform child || child == container)
                        continue;

                    if (Mathf.Abs(child.anchorMin.y - 0.62f) < 0.05f && Mathf.Abs(child.anchorMax.y - 0.62f) < 0.05f)
                    {
                        layoutShiftItems.Add((child, child.anchoredPosition.y, defaultFormDrop));
                        keyboardShiftItems.Add((child, child.anchoredPosition.y));
                    }
                }
            }

            // Compute exact top-of-card anchor position:
            // Bottom of container (y = 0) tucks 7px behind the yellow rim -> ZERO gap & ZERO title overlap!
            float cardTopAtRest = cardFrame != null
                ? cardFrame.anchoredPosition.y + cardFrame.sizeDelta.y * 0.5f
                : 183.1f;
            float cardCenterX = cardFrame != null ? cardFrame.anchoredPosition.x : 201.0f;
            float faceCenterOffsetX = (0.5f - 0.385f) * size.x * cardMascotScale;
            Vector2 cardMascotPos = new Vector2(
                cardCenterX + faceCenterOffsetX,
                (cardTopAtRest + defaultFormDrop) + size.y * cardMascotScale * 0.5f - cardTuckPx);

            // Clip cleanly at y = 0 (bottom edge of screen at Bottom dock; top outer edge of yellow card at TopCard dock!)
            if (!container.TryGetComponent(out RectMask2D clipMask))
                clipMask = container.gameObject.AddComponent<RectMask2D>();
            clipMask.padding = new Vector4(-140f, 0f, -140f, -140f);

            // Mover groups head, eyes, AND both paws so the entire squirrel dives down & pops up seamlessly inside clipMask!
            var moverGo = new GameObject("SquirrelMover", typeof(RectTransform));
            var mover = moverGo.GetComponent<RectTransform>();
            mover.SetParent(container, false);
            AppScreenLayout.Stretch(mover);

            // BodyRig pivoted at bottom-center of squirrel's FACE (x = 0.385) so head tilts around neck, not tail!
            var bodyGo = new GameObject("SquirrelBodyRig", typeof(RectTransform));
            var bodyRig = bodyGo.GetComponent<RectTransform>();
            bodyRig.SetParent(mover, false);
            bodyRig.anchorMin = new Vector2(0.385f, 0f);
            bodyRig.anchorMax = new Vector2(0.385f, 0f);
            bodyRig.pivot = new Vector2(0.385f, 0f);
            bodyRig.sizeDelta = size;
            bodyRig.anchoredPosition = Vector2.zero;

            var artGo = new GameObject("BaseArtwork", typeof(RectTransform));
            var artRt = artGo.GetComponent<RectTransform>();
            artRt.SetParent(bodyRig, false);
            if (usingFullBody)
            {
                const float artW = 732f * 0.375f; // 274.50
                const float artH = 837f * 0.375f; // 313.875
                AppScreenLayout.Position(artRt, bodyRig, new Rect(-48.325f, -77.8125f, artW, artH));
                artRt.localScale = new Vector3(-1f, 1f, 1f);
            }
            else
            {
                AppScreenLayout.Stretch(artRt);
            }
            var artImg = artGo.AddComponent<Image>();
            artImg.sprite = squirrelSprite;
            artImg.color = squirrelTint;
            artImg.raycastTarget = false;

            // Pixel-measured sclera bounds matching avatar-full-0.png
            Rect leftEyeRect = usingFullBody
                ? new Rect(53.9f - 24.0f, 83.2f - 26.75f, 48.0f, 53.5f)
                : new Rect(52.9f - 22.5f, 82.8f - 24.75f, 45.0f, 49.5f);
            Rect rightEyeRect = usingFullBody
                ? new Rect(119.6f - 24.0f, 83.0f - 27.0f, 48.0f, 54.0f)
                : new Rect(120.0f - 22.6f, 81.4f - 25.1f, 45.2f, 50.2f);
            float eyeTilt = usingFullBody ? 2.5f : 5f;

            AuthMascotEye leftEye = BuildMascotEye(bodyRig, "LeftEye", leftEyeRect, -eyeTilt);
            AuthMascotEye rightEye = BuildMascotEye(bodyRig, "RightEye", rightEyeRect, eyeTilt);

            // Both paws live inside mover (BEHIND Frame 31 when perched at TopCard!)
            // -> ZERO overlap onto the yellow card border or white form face during CoverEyes or Idle!
            AuthMascotPaw leftPaw = BuildMascotPaw(mover, "LeftPaw", isRight: false,
                tuckedPos: new Vector2(34f, -62f),
                coverPos: new Vector2(56.0f, 27.0f),
                peekPos: new Vector2(28f, -19f),
                tuckedAngle: 16f,
                coverAngle: -20f,
                peekAngle: 20f,
                arcOutX: -14f,
                staggerDelay: 0f);

            AuthMascotPaw rightPaw = BuildMascotPaw(mover, "RightPaw", isRight: true,
                tuckedPos: new Vector2(139f, -62f),
                coverPos: new Vector2(117.0f, 27.5f),
                peekPos: new Vector2(145f, -18f),
                tuckedAngle: -16f,
                coverAngle: 20f,
                peekAngle: -20f,
                arcOutX: 14f,
                staggerDelay: 0.045f);

            var rig = new AuthMascotRig
            {
                screen = screen,
                container = container,
                mover = mover,
                bodyRig = bodyRig,
                leftEye = leftEye,
                rightEye = rightEye,
                leftPaw = leftPaw,
                rightPaw = rightPaw,
                screenRoot = screenRoot,
                titleLabel = titleLabel,
                bottomAnchor = bottomAnchor,
                bottomPos = bottomPos,
                bottomSiblingIndex = bottomSiblingIndex,
                cardShadow = cardShadow,
                cardFrame = cardFrame,
                cardBaseY = cardFrame != null ? cardFrame.anchoredPosition.y : (screen == ScreenId.Login ? 14.1f : -39.4f),
                cardMascotPos = cardMascotPos,
                cardMascotScale = cardMascotScale,
                cardTuckPx = cardTuckPx,
                formDropPx = defaultFormDrop,
                layoutShiftItems = layoutShiftItems,
                keyboardShiftItems = keyboardShiftItems
            };

            authMascots[screen] = rig;
            ResetAuthMascot(screen, immediate: true);
        }

        private static float GetTrueBottomMascotY(AuthMascotRig rig)
        {
            if (rig == null || rig.container == null) return 55.5f;
            // view.root.offsetMin.y equals the bottom safe-area inset applied by ArApp.ApplyViewport!
            // Subtracting safeBottom (+4px subpixel seal on notched screens) keeps Sóc 100% flush with the curved phone bottom bezel.
            float safeBottom = rig.screenRoot != null ? Mathf.Max(0f, rig.screenRoot.offsetMin.y) : 0f;
            float bleed = safeBottom > 0.5f ? 4f : 0f;
            return rig.container.sizeDelta.y * 0.5f - safeBottom - bleed;
        }

        private static void PlaceMascotAtBottomDock(AuthMascotRig rig)
        {
            if (rig == null || rig.container == null) return;
            rig.container.anchorMin = rig.container.anchorMax = rig.bottomAnchor;
            rig.container.pivot = new Vector2(0.5f, 0.5f);
            rig.container.localScale = Vector3.one;
            rig.container.anchoredPosition = new Vector2(rig.bottomPos.x, GetTrueBottomMascotY(rig));
            rig.container.SetSiblingIndex(rig.bottomSiblingIndex);
        }

        private static void PlaceMascotAtCardDock(AuthMascotRig rig)
        {
            if (rig == null || rig.container == null) return;
            rig.container.anchorMin = rig.container.anchorMax = new Vector2(0f, 0.62f);
            rig.container.pivot = new Vector2(0.5f, 0.5f);
            rig.container.localScale = Vector3.one * rig.cardMascotScale;
            rig.container.anchoredPosition = new Vector2(rig.cardMascotPos.x, rig.cardMascotPos.y + rig.keyboardLiftY);
            // Strictly BEHIND cardShadow & cardFrame so the yellow border crisply occludes everything below the rim!
            if (rig.cardShadow != null)
                rig.container.SetSiblingIndex(rig.cardShadow.GetSiblingIndex());
        }

        private static AuthMascotEye BuildMascotEye(RectTransform bodyRig, string name, Rect eyeBounds, float tiltDeg)
        {
            UiShape scleraMask = Shape(bodyRig, name, eyeBounds, Color.white, ellipse: true);
            scleraMask.rectTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
            var mask = scleraMask.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            RectTransform maskRt = scleraMask.rectTransform;

            var irisGo = new GameObject("IrisGroup", typeof(RectTransform));
            var irisRt = irisGo.GetComponent<RectTransform>();
            irisRt.SetParent(maskRt, false);
            irisRt.anchorMin = irisRt.anchorMax = new Vector2(0.5f, 0.5f);
            irisRt.pivot = new Vector2(0.5f, 0.5f);
            irisRt.sizeDelta = new Vector2(33f, 35f);
            irisRt.localRotation = Quaternion.Euler(0f, 0f, -tiltDeg);
            Vector2 irisRest = new Vector2(0f, 2.2f);
            irisRt.anchoredPosition = irisRest;

            UiShape irisMain = CreateCenteredEllipse(irisRt, "IrisMain", Vector2.zero, new Vector2(32.5f, 34.5f), SquirrelIrisBrown);
            CreateCenteredEllipse(irisRt, "PupilCore", new Vector2(0f, -0.5f), new Vector2(17.0f, 18.2f), SquirrelPupilDeep);
            CreateCenteredEllipse(irisRt, "GlintBig", new Vector2(-4.4f, 6.2f), new Vector2(9.4f, 8.0f), Color.white);
            CreateCenteredEllipse(irisRt, "GlintSmall", new Vector2(5.6f, -5.2f), new Vector2(3.5f, 3.5f), new Color(1f, 1f, 1f, 0.82f));
            _ = irisMain;

            var lidGo = new GameObject("EyelidUpper", typeof(RectTransform));
            var lidRt = lidGo.GetComponent<RectTransform>();
            lidRt.SetParent(maskRt, false);
            lidRt.anchorMin = lidRt.anchorMax = new Vector2(0.5f, 0.5f);
            lidRt.pivot = new Vector2(0.5f, 0.5f);
            float lidW = eyeBounds.width + 14f;
            float lidH = eyeBounds.height + 12f;
            lidRt.sizeDelta = new Vector2(lidW, lidH);
            lidRt.anchoredPosition = new Vector2(0f, lidH);

            var lidShape = lidGo.AddComponent<UiShape>();
            lidShape.color = SquirrelFurOrange;
            lidShape.radius = 24f;
            lidShape.raycastTarget = false;

            var lashGo = new GameObject("LashLine", typeof(RectTransform));
            var lashRt = lashGo.GetComponent<RectTransform>();
            lashRt.SetParent(lidRt, false);
            lashRt.anchorMin = lashRt.anchorMax = new Vector2(0.5f, 0f);
            lashRt.pivot = new Vector2(0.5f, 0.5f);
            lashRt.sizeDelta = new Vector2(lidW - 6f, 3.2f);
            lashRt.anchoredPosition = new Vector2(0f, 1.5f);
            var lashShape = lashGo.AddComponent<UiShape>();
            lashShape.color = new Color(SquirrelIrisBrown.r / 255f, SquirrelIrisBrown.g / 255f, SquirrelIrisBrown.b / 255f, 0.88f);
            lashShape.radius = 1.6f;
            lashShape.raycastTarget = false;

            return new AuthMascotEye
            {
                irisGroup = irisRt,
                eyelidUpper = lidRt,
                irisRestPos = irisRest,
                eyeHeight = eyeBounds.height
            };
        }

        private static AuthMascotPaw BuildMascotPaw(RectTransform container, string name, bool isRight,
            Vector2 tuckedPos, Vector2 coverPos, Vector2 peekPos,
            float tuckedAngle, float coverAngle, float peekAngle, float arcOutX, float staggerDelay)
        {
            float mirror = isRight ? -1f : 1f;

            var rootGo = new GameObject(name, typeof(RectTransform));
            var root = rootGo.GetComponent<RectTransform>();
            root.SetParent(container, false);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(60f, 64f);
            root.anchoredPosition = tuckedPos;
            root.localRotation = Quaternion.Euler(0f, 0f, tuckedAngle);

            UiShape faceShadow = CreateCenteredEllipse(root, "FaceShadow", new Vector2(mirror * 1.5f, -4.5f),
                new Vector2(54f, 58f), new Color(SquirrelFaceShadow.r, SquirrelFaceShadow.g, SquirrelFaceShadow.b, 0f));

            CreateCenteredRounded(root, "Arm", new Vector2(mirror * -3.5f, -32f),
                new Vector2(40f, 70f), 20f, SquirrelArmAmber, mirror * 8f);
            CreateCenteredEllipse(root, "MittenHand", new Vector2(0f, 3.5f),
                new Vector2(49f, 56f), SquirrelArmAmber, mirror * -4f);

            return new AuthMascotPaw
            {
                root = root,
                faceShadow = faceShadow,
                tuckedPos = tuckedPos,
                coverPos = coverPos,
                peekPos = peekPos,
                tuckedAngle = tuckedAngle,
                coverAngle = coverAngle,
                peekAngle = peekAngle,
                arcOutX = arcOutX,
                staggerDelay = staggerDelay,
                lastGoalPose = AuthMascotPose.IdleGlance
            };
        }

        private static UiShape CreateCenteredEllipse(RectTransform parent, string name, Vector2 pos, Vector2 size,
            Color color, float angleDeg = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            if (!Mathf.Approximately(angleDeg, 0f))
                rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            var shape = go.AddComponent<UiShape>();
            shape.color = color;
            shape.ellipse = true;
            shape.raycastTarget = false;
            return shape;
        }

        private static UiShape CreateCenteredRounded(RectTransform parent, string name, Vector2 pos, Vector2 size,
            float radius, Color color, float angleDeg = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            if (!Mathf.Approximately(angleDeg, 0f))
                rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            var shape = go.AddComponent<UiShape>();
            shape.color = color;
            shape.radius = radius;
            shape.raycastTarget = false;
            return shape;
        }

        private void UpdateAuthMascot()
        {
            if (current != ScreenId.Login && current != ScreenId.Register)
                return;
            if (!authMascots.TryGetValue(current, out var rig) || rig == null)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
            if (dt <= 0f)
                return;

            rig.breathClock += dt;

            // 1. Resolve current auth interaction state cleanly
            AuthMascotPose nextPose = ResolveAuthMascotPose(rig, out InputField trackedField);

            if (nextPose != rig.pose)
            {
                AuthMascotPose prevPose = rig.pose;
                rig.pose = nextPose;

                if (nextPose == AuthMascotPose.PeekPassword && prevPose == AuthMascotPose.CoverEyes)
                {
                    rig.eyePopVel += 5.0f;
                    rig.blinkElapsed = -1f;
                    rig.blinkTimer = 2.5f;
                }
                else if (nextPose == AuthMascotPose.IdleGlance)
                {
                    rig.glanceTimer = 0.55f;
                }
            }

            // 2. Drive the playful Dive-from-Bottom -> Pop-above-Card state machine!
            bool wantTopDock = rig.pose != AuthMascotPose.IdleGlance || (Application.isMobilePlatform && TouchScreenKeyboard.visible);
            UpdateMascotDockTransition(rig, wantTopDock, dt);

            // 3. Typing micro-bounce feedback when user enters digits/characters
            InputField phoneField = rig.screen == ScreenId.Login ? loginPhone : registerPhone;
            int phoneLen = phoneField != null && phoneField.text != null ? phoneField.text.Length : 0;
            if (rig.lastPhoneLen >= 0 && phoneLen != rig.lastPhoneLen && rig.pose == AuthMascotPose.WatchPhone)
                rig.typeBounceVel += 22f;
            rig.lastPhoneLen = phoneLen;

            int passLen = trackedField != null && trackedField.text != null ? trackedField.text.Length : 0;
            if (rig.lastPassLen >= 0 && passLen != rig.lastPassLen &&
                (rig.pose == AuthMascotPose.CoverEyes || rig.pose == AuthMascotPose.PeekPassword))
                rig.typeBounceVel += rig.pose == AuthMascotPose.PeekPassword ? 20f : 12f;
            rig.lastPassLen = passLen;

            // 4. Eye gaze choreography
            UpdateMascotGaze(rig, trackedField, dt);

            // 5. Natural blinking & eyelid cover logic
            UpdateMascotEyelids(rig, dt);

            // 6. Silky curved-arc spring-damped paw animation
            //    Hold paws tucked while diving out of the bottom bush so Sóc smoothly covers eyes as she pops up at the card!
            AuthMascotPose effectivePawPose = rig.dock == AuthMascotDock.DivingFromBottom || rig.dock == AuthMascotDock.RisingAtBottom
                ? AuthMascotPose.IdleGlance
                : rig.pose;
            UpdateMascotPaw(rig.leftPaw, effectivePawPose, dt);
            UpdateMascotPaw(rig.rightPaw, effectivePawPose, dt);

            // 7. Follow-through head tilt, shy duck, eager peek lift, typing bounce & error head-shake
            UpdateMascotHead(rig, dt);

            // 8. Smooth layout shift (Figma idle <-> top-card peek) + mobile keyboard clearance lift
            UpdateAuthLayoutAndKeyboard(rig, trackedField, dt);

            // 9. Apply transforms cleanly
            ApplyMascotVisuals(rig);
        }

        private static void UpdateMascotDockTransition(AuthMascotRig rig, bool wantTopDock, float dt)
        {
            const float diveDur = 0.22f;
            const float riseDur = 0.36f;
            const float bottomDiveDepth = -142f;
            const float cardDiveDepth = -126f;
            const float returnGraceDelay = 0.42f;

            switch (rig.dock)
            {
                case AuthMascotDock.AtBottom:
                    rig.diveOffsetY = 0f;
                    rig.idleReturnTimer = 0f;
                    if (wantTopDock)
                    {
                        rig.dock = AuthMascotDock.DivingFromBottom;
                        rig.dockTimer = 0f;
                    }
                    break;

                case AuthMascotDock.DivingFromBottom:
                    rig.dockTimer += dt;
                    float uDiveB = Mathf.Clamp01(rig.dockTimer / diveDur);
                    // Cute quick anticipation tuck into the bottom bushes!
                    rig.diveOffsetY = bottomDiveDepth * EaseInBackSoft(uDiveB);
                    if (uDiveB >= 1f)
                    {
                        PlaceMascotAtCardDock(rig);
                        rig.dock = AuthMascotDock.RisingAtCard;
                        rig.dockTimer = 0f;
                        rig.diveOffsetY = cardDiveDepth;
                    }
                    break;

                case AuthMascotDock.RisingAtCard:
                    rig.dockTimer += dt;
                    float uRiseC = Mathf.Clamp01(rig.dockTimer / riseDur);
                    // Playful bouncy pop-up right behind the yellow card rim!
                    rig.diveOffsetY = Mathf.LerpUnclamped(cardDiveDepth, 0f, EaseOutBackSoft(uRiseC));
                    if (uRiseC >= 1f)
                    {
                        rig.dock = AuthMascotDock.AtCard;
                        rig.diveOffsetY = 0f;
                        rig.idleReturnTimer = 0f;
                    }
                    break;

                case AuthMascotDock.AtCard:
                    rig.diveOffsetY = 0f;
                    if (wantTopDock)
                    {
                        rig.idleReturnTimer = 0f;
                    }
                    else
                    {
                        // Short grace wait so switching Phone -> Password or clicking Eye Toggle never triggers a dive!
                        rig.idleReturnTimer += dt;
                        if (rig.idleReturnTimer >= returnGraceDelay)
                        {
                            rig.dock = AuthMascotDock.DivingFromCard;
                            rig.dockTimer = 0f;
                        }
                    }
                    break;

                case AuthMascotDock.DivingFromCard:
                    if (wantTopDock)
                    {
                        // User tapped an input again mid-dive -> smoothly pop right back up!
                        float currentRatio = Mathf.Clamp01(rig.diveOffsetY / cardDiveDepth);
                        rig.dock = AuthMascotDock.RisingAtCard;
                        rig.dockTimer = (1f - currentRatio) * riseDur;
                        break;
                    }
                    rig.dockTimer += dt;
                    float uDiveC = Mathf.Clamp01(rig.dockTimer / diveDur);
                    rig.diveOffsetY = cardDiveDepth * (uDiveC * uDiveC);
                    if (uDiveC >= 1f)
                    {
                        PlaceMascotAtBottomDock(rig);
                        rig.dock = AuthMascotDock.RisingAtBottom;
                        rig.dockTimer = 0f;
                        rig.diveOffsetY = bottomDiveDepth;
                    }
                    break;

                case AuthMascotDock.RisingAtBottom:
                    if (wantTopDock)
                    {
                        rig.dock = AuthMascotDock.DivingFromBottom;
                        rig.dockTimer = 0f;
                        break;
                    }
                    rig.dockTimer += dt;
                    float uRiseB = Mathf.Clamp01(rig.dockTimer / riseDur);
                    rig.diveOffsetY = Mathf.LerpUnclamped(bottomDiveDepth, 0f, EaseOutBackSoft(uRiseB));
                    if (uRiseB >= 1f)
                    {
                        rig.dock = AuthMascotDock.AtBottom;
                        rig.diveOffsetY = 0f;
                    }
                    break;
            }
        }

        private void UpdateAuthLayoutAndKeyboard(AuthMascotRig rig, InputField focusedField, float dt)
        {
            // Smoothly open top headroom above the form card when Sóc is popping up / perched at the card,
            // and glide back to exact Figma rest layout when Sóc returns to the bottom bushes!
            float targetLayout = (rig.dock == AuthMascotDock.DivingFromBottom ||
                                  rig.dock == AuthMascotDock.RisingAtCard ||
                                  rig.dock == AuthMascotDock.AtCard) ? 1f : 0f;
            StepSpring(ref rig.layoutBlend, ref rig.layoutBlendVel, targetLayout, 140f, 21f, dt);
            if (Mathf.Abs(rig.layoutBlend - targetLayout) < 0.002f && Mathf.Abs(rig.layoutBlendVel) < 0.01f)
            {
                rig.layoutBlend = targetLayout;
                rig.layoutBlendVel = 0f;
            }

            float targetKbLift = 0f;
            if (Application.isMobilePlatform && TouchScreenKeyboard.visible && focusedField != null)
            {
                float kbPx = TouchScreenKeyboard.area.height;
                if (kbPx <= 1f)
                    kbPx = Screen.height * 0.38f;

                var fieldRt = focusedField.transform as RectTransform;
                if (fieldRt != null && Screen.height > 100)
                {
                    fieldRt.GetWorldCorners(authFieldCorners);
                    float fieldBottomPx = authFieldCorners[0].y;
                    float marginPx = Screen.height * 0.03f;
                    float overlapPx = (kbPx + marginPx) - fieldBottomPx;
                    if (overlapPx > 0f)
                    {
                        float canvasScale = Screen.height / AppScreenLayout.Height;
                        targetKbLift = Mathf.Clamp(overlapPx / Mathf.Max(0.25f, canvasScale), 0f, 62f);
                    }
                }
            }

            StepSpring(ref rig.keyboardLiftY, ref rig.keyboardLiftVel, targetKbLift, 160f, 22f, dt);
            if (Mathf.Abs(rig.keyboardLiftY) < 0.05f && targetKbLift <= 0f)
                rig.keyboardLiftY = 0f;

            ApplyAuthLayoutOffsets(rig);
        }

        private static float ComputeDynamicFormDrop(AuthMascotRig rig)
        {
            float drop = rig.formDropPx;
            if (rig.screenRoot == null || rig.titleLabel == null || rig.cardFrame == null || rig.container == null)
                return drop;

            // Measure live distance between Title bottom edge and resting Card top edge in screenRoot local space!
            float rootH = rig.screenRoot.rect.height;
            if (rootH < 400f) rootH = AppScreenLayout.Height;

            float titleBottomInRoot = rootH * rig.titleLabel.anchorMin.y + rig.titleLabel.anchoredPosition.y - rig.titleLabel.sizeDelta.y * 0.5f;
            float baseCardTopInRoot = rootH * rig.cardFrame.anchorMin.y + rig.cardBaseY + rig.cardFrame.sizeDelta.y * 0.5f;

            // Sóc's highest tail pixel in PeekPassword sits ~82px above the yellow card border at scale 0.72;
            // reserve 94px so there is ALWAYS >= 12px clean sky gap below "Đăng nhập" / "Tạo tài khoản"!
            float requiredMascotClearance = rig.container.sizeDelta.y * rig.cardMascotScale + 14f;
            float maxCardTopInRoot = titleBottomInRoot - requiredMascotClearance;
            float neededDrop = maxCardTopInRoot - baseCardTopInRoot;
            return Mathf.Clamp(Mathf.Min(drop, neededDrop), -114f, -64f);
        }

        private static void ApplyAuthLayoutOffsets(AuthMascotRig rig)
        {
            float dynamicDrop = ComputeDynamicFormDrop(rig);
            if (rig.layoutShiftItems != null)
            {
                for (int i = 0; i < rig.layoutShiftItems.Count; i++)
                {
                    var (rt, baseY, shiftY) = rig.layoutShiftItems[i];
                    if (rt == null) continue;
                    // Form items also receive mobile keyboard lift
                    Vector2 p = rt.anchoredPosition;
                    float wantY = baseY + dynamicDrop * rig.layoutBlend + rig.keyboardLiftY;
                    if (Mathf.Abs(p.y - wantY) > 0.02f)
                    {
                        p.y = wantY;
                        rt.anchoredPosition = p;
                    }
                }
            }

            if (!rig.IsAtTopDock && rig.container != null)
            {
                // Always stay synced with UpdateSafeArea() bottom inset so there is NEVER a bottom gap!
                float wantBottomY = GetTrueBottomMascotY(rig);
                Vector2 mp = rig.container.anchoredPosition;
                if (Mathf.Abs(mp.y - wantBottomY) > 0.02f)
                {
                    mp.y = wantBottomY;
                    rig.container.anchoredPosition = mp;
                }
            }
            else if (rig.IsAtTopDock && rig.container != null && rig.cardFrame != null)
            {
                // Keep TopCard mascot container glued 1:1 to the top edge of the form card during layout & keyboard shifts!
                float cardTop = rig.cardFrame.anchoredPosition.y + rig.cardFrame.sizeDelta.y * 0.5f;
                float wantMascotY = cardTop + rig.container.sizeDelta.y * rig.cardMascotScale * 0.5f - rig.cardTuckPx;
                Vector2 mp = rig.container.anchoredPosition;
                if (Mathf.Abs(mp.y - wantMascotY) > 0.02f)
                {
                    mp.y = wantMascotY;
                    rig.container.anchoredPosition = mp;
                }
            }
        }

        private AuthMascotPose ResolveAuthMascotPose(AuthMascotRig rig, out InputField trackedField)
        {
            InputField phone = rig.screen == ScreenId.Login ? loginPhone : registerPhone;
            InputField pass1 = rig.screen == ScreenId.Login ? loginPassword : registerPassword;
            InputField pass2 = rig.screen == ScreenId.Register ? confirmation : null;

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

            if (phone != null && (phone.isFocused || selected == phone.gameObject))
            {
                rig.activePasswordField = null;
                trackedField = phone;
                return AuthMascotPose.WatchPhone;
            }

            if (pass1 != null && (pass1.isFocused || selected == pass1.gameObject))
            {
                rig.activePasswordField = pass1;
                trackedField = pass1;
                return pass1.inputType == InputField.InputType.Standard
                    ? AuthMascotPose.PeekPassword
                    : AuthMascotPose.CoverEyes;
            }

            if (pass2 != null && (pass2.isFocused || selected == pass2.gameObject))
            {
                rig.activePasswordField = pass2;
                trackedField = pass2;
                return pass2.inputType == InputField.InputType.Standard
                    ? AuthMascotPose.PeekPassword
                    : AuthMascotPose.CoverEyes;
            }

            if (selected != null && rig.activePasswordField != null &&
                passwordToggleButtons.TryGetValue(rig.activePasswordField, out GameObject toggleGo) &&
                selected == toggleGo)
            {
                trackedField = rig.activePasswordField;
                return rig.activePasswordField.inputType == InputField.InputType.Standard
                    ? AuthMascotPose.PeekPassword
                    : AuthMascotPose.CoverEyes;
            }

            if (pass1 != null && pass1.inputType == InputField.InputType.Standard)
            {
                rig.activePasswordField = pass1;
                trackedField = pass1;
                return AuthMascotPose.PeekPassword;
            }
            if (pass2 != null && pass2.inputType == InputField.InputType.Standard)
            {
                rig.activePasswordField = pass2;
                trackedField = pass2;
                return AuthMascotPose.PeekPassword;
            }

            rig.activePasswordField = null;
            trackedField = null;
            return AuthMascotPose.IdleGlance;
        }

        private static float ComputeTextGazeX(string text)
        {
            if (string.IsNullOrEmpty(text))
                return -0.68f;
            float ratio = Mathf.Clamp01(text.Length / 14f);
            return Mathf.Lerp(-0.72f, 0.78f, ratio);
        }

        private void UpdateMascotGaze(AuthMascotRig rig, InputField trackedField, float dt)
        {
            bool atTop = rig.IsAtTopDock;

            switch (rig.pose)
            {
                case AuthMascotPose.IdleGlance:
                    rig.glanceTimer -= dt;
                    if (rig.glanceTimer <= 0f)
                    {
                        rig.glanceIndex = (rig.glanceIndex + 1) % IdleGlanceSteps.Length;
                        var next = IdleGlanceSteps[rig.glanceIndex];
                        rig.targetGazeX = next.gaze.x;
                        rig.targetGazeY = atTop ? -next.gaze.y : next.gaze.y;
                        rig.glanceTimer = next.hold;
                    }
                    break;

                case AuthMascotPose.WatchPhone:
                    rig.targetGazeX = ComputeTextGazeX(trackedField != null ? trackedField.text : "");
                    rig.targetGazeY = (atTop ? -0.68f : 0.72f) + Mathf.Sin(rig.breathClock * 2.1f) * 0.05f;
                    break;

                case AuthMascotPose.CoverEyes:
                    rig.targetGazeX = 0f;
                    rig.targetGazeY = -0.15f;
                    break;

                case AuthMascotPose.PeekPassword:
                    float baseX = ComputeTextGazeX(trackedField != null ? trackedField.text : "");
                    float scanDrift = Mathf.Sin(rig.breathClock * 2.2f) * 0.16f;
                    rig.targetGazeX = Mathf.Clamp(baseX + scanDrift, -0.82f, 0.82f);
                    rig.targetGazeY = (atTop ? -0.78f : 0.82f) + Mathf.Sin(rig.breathClock * 1.7f) * 0.04f;
                    break;
            }

            float gazeRate = rig.pose == AuthMascotPose.IdleGlance ? 8.5f : 14.5f;
            float k = 1f - Mathf.Exp(-gazeRate * dt);
            rig.gazeX = Mathf.Lerp(rig.gazeX, rig.targetGazeX, k);
            rig.gazeY = Mathf.Lerp(rig.gazeY, rig.targetGazeY, k);
        }

        private void UpdateMascotEyelids(AuthMascotRig rig, float dt)
        {
            float targetLid = 0f;

            if (rig.pose == AuthMascotPose.CoverEyes && rig.IsAtTopDock)
            {
                float pawAvg = (rig.leftPaw.progress + rig.rightPaw.progress) * 0.5f;
                targetLid = pawAvg > 0.35f ? 1f : 0f;
                rig.blinkElapsed = -1f;
            }
            else
            {
                if (rig.blinkElapsed < 0f)
                {
                    rig.blinkTimer -= dt;
                    if (rig.blinkTimer <= 0f)
                    {
                        rig.blinkElapsed = 0f;
                        rig.doubleBlinkPending = !rig.doubleBlinkPending && (Mathf.FloorToInt(rig.breathClock * 3f) % 4 == 0);
                    }
                }
                else
                {
                    rig.blinkElapsed += dt;
                    const float closeDur = 0.065f;
                    const float holdDur = 0.025f;
                    const float openDur = 0.115f;
                    const float totalDur = closeDur + holdDur + openDur;

                    if (rig.blinkElapsed < closeDur)
                    {
                        float t = rig.blinkElapsed / closeDur;
                        targetLid = t * t;
                    }
                    else if (rig.blinkElapsed < closeDur + holdDur)
                    {
                        targetLid = 1f;
                    }
                    else if (rig.blinkElapsed < totalDur)
                    {
                        float t = (rig.blinkElapsed - closeDur - holdDur) / openDur;
                        targetLid = 1f - (1f - (1f - t) * (1f - t));
                    }
                    else
                    {
                        rig.blinkElapsed = -1f;
                        targetLid = 0f;
                        if (rig.doubleBlinkPending)
                        {
                            rig.doubleBlinkPending = false;
                            rig.blinkTimer = 0.14f;
                        }
                        else
                        {
                            rig.blinkTimer = 2.7f + Mathf.Abs(Mathf.Sin(rig.breathClock * 1.37f)) * 2.1f;
                        }
                    }
                }
            }

            if (rig.pose == AuthMascotPose.CoverEyes && rig.IsAtTopDock)
            {
                StepSpring(ref rig.lidClosed, ref rig.lidVel, targetLid, 220f, 24f, dt);
            }
            else if (rig.blinkElapsed >= 0f)
            {
                rig.lidClosed = targetLid;
                rig.lidVel = 0f;
            }
            else
            {
                StepSpring(ref rig.lidClosed, ref rig.lidVel, 0f, 260f, 22f, dt);
            }

            rig.lidClosed = Mathf.Clamp01(rig.lidClosed);
        }

        private static void UpdateMascotPaw(AuthMascotPaw paw, AuthMascotPose goalPose, float dt)
        {
            if (paw == null) return;

            if (goalPose != paw.lastGoalPose)
            {
                if (goalPose == AuthMascotPose.CoverEyes || goalPose == AuthMascotPose.PeekPassword)
                    paw.delayTimer = paw.staggerDelay;
                else
                    paw.delayTimer = paw.staggerDelay * 0.5f;
                paw.lastGoalPose = goalPose;
            }

            if (paw.delayTimer > 0f)
            {
                paw.delayTimer -= dt;
                return;
            }

            float targetProgress;
            float targetPeek;
            float stiffness;
            float damping;

            switch (goalPose)
            {
                case AuthMascotPose.CoverEyes:
                    targetProgress = 1f;
                    targetPeek = 0f;
                    stiffness = 215f;
                    damping = 21.5f;
                    break;

                case AuthMascotPose.PeekPassword:
                    targetProgress = 0f;
                    targetPeek = 1f;
                    stiffness = 190f;
                    damping = 20.5f;
                    break;

                default:
                    targetProgress = 0f;
                    targetPeek = 0f;
                    stiffness = 145f;
                    damping = 23f;
                    break;
            }

            StepSpring(ref paw.progress, ref paw.progressVel, targetProgress, stiffness, damping, dt);
            StepSpring(ref paw.peekBlend, ref paw.peekVel, targetPeek, 175f, 21f, dt);
        }

        private static void UpdateMascotHead(AuthMascotRig rig, float dt)
        {
            float breath = Mathf.Sin(rig.breathClock * 2.15f);

            float targetY = breath * 1.1f;
            float targetRot = rig.gazeX * -2.6f;

            switch (rig.pose)
            {
                case AuthMascotPose.WatchPhone:
                    targetY += 1.4f;
                    targetRot = rig.gazeX * -3.0f;
                    break;

                case AuthMascotPose.CoverEyes:
                    targetY = -4.2f + breath * 0.65f;
                    targetRot = -2.8f + Mathf.Sin(rig.breathClock * 1.3f) * 0.8f;
                    break;

                case AuthMascotPose.PeekPassword:
                    targetY = 3.5f + breath * 0.9f;
                    targetRot = 2.6f - rig.gazeX * 2.2f;
                    break;
            }

            if (rig.errorShakeTimer > 0f)
            {
                rig.errorShakeTimer = Mathf.Max(0f, rig.errorShakeTimer - dt);
                float t = rig.errorShakeTimer / 0.40f;
                targetRot += Mathf.Sin(t * Mathf.PI * 5f) * 6.5f * t;
            }

            StepSpring(ref rig.headY, ref rig.headYVel, targetY, 120f, 18f, dt);
            StepSpring(ref rig.headRot, ref rig.headRotVel, targetRot, 115f, 17f, dt);
            StepSpring(ref rig.eyePop, ref rig.eyePopVel, 0f, 260f, 18f, dt);
            StepSpring(ref rig.typeBounce, ref rig.typeBounceVel, 0f, 240f, 19f, dt);
        }

        private static void ApplyMascotVisuals(AuthMascotRig rig)
        {
            if (rig.mover != null)
                rig.mover.anchoredPosition = new Vector2(0f, rig.diveOffsetY);

            if (rig.bodyRig != null)
            {
                float bounceY = Mathf.Clamp(rig.typeBounce, -1.5f, 3.2f);
                rig.bodyRig.anchoredPosition = new Vector2(0f, rig.headY + bounceY);
                rig.bodyRig.localRotation = Quaternion.Euler(0f, 0f, rig.headRot);

                float breathScale = Mathf.Sin(rig.breathClock * 2.15f) * 0.008f;
                float duckSquash = rig.headY < -1f ? Mathf.Clamp(-rig.headY * 0.004f, 0f, 0.018f) : 0f;
                rig.bodyRig.localScale = new Vector3(1f + duckSquash - breathScale * 0.5f,
                    1f - duckSquash + breathScale, 1f);
            }

            ApplyEyeVisual(rig.leftEye, rig.gazeX, rig.gazeY, rig.lidClosed, rig.eyePop);
            ApplyEyeVisual(rig.rightEye, rig.gazeX, rig.gazeY, rig.lidClosed, rig.eyePop);

            ApplyPawVisual(rig.leftPaw);
            ApplyPawVisual(rig.rightPaw);
        }

        private static void ApplyEyeVisual(AuthMascotEye eye, float gazeX, float gazeY, float lidClosed, float eyePop)
        {
            if (eye == null) return;

            if (eye.irisGroup != null)
            {
                eye.irisGroup.anchoredPosition = eye.irisRestPos + new Vector2(gazeX * 7.2f, gazeY * 6.2f);
                float popScale = 1f + Mathf.Clamp(eyePop, -0.05f, 0.14f);
                eye.irisGroup.localScale = new Vector3(popScale, popScale, 1f);
            }

            if (eye.eyelidUpper != null)
            {
                float openY = eye.eyeHeight + 10f;
                float closedY = 2f;
                eye.eyelidUpper.anchoredPosition = new Vector2(0f, Mathf.Lerp(openY, closedY, lidClosed));
            }
        }

        private static void ApplyPawVisual(AuthMascotPaw paw)
        {
            if (paw == null || paw.root == null) return;

            float p = paw.progress;
            float pClamped = Mathf.Clamp01(p);
            float peek = Mathf.Clamp01(paw.peekBlend);

            Vector2 basePos = Vector2.LerpUnclamped(paw.tuckedPos, paw.peekPos, peek);
            float baseAngle = Mathf.LerpUnclamped(paw.tuckedAngle, paw.peekAngle, peek);

            float arc = Mathf.Sin(pClamped * Mathf.PI);
            Vector2 pos = Vector2.LerpUnclamped(basePos, paw.coverPos, p);
            pos.x += paw.arcOutX * arc;
            pos.y += 4.5f * arc;

            float angle = Mathf.LerpUnclamped(baseAngle, paw.coverAngle, p) + (paw.arcOutX < 0f ? 6f : -6f) * arc;

            paw.root.anchoredPosition = pos;
            paw.root.localRotation = Quaternion.Euler(0f, 0f, angle);

            float scale = Mathf.Lerp(0.95f, 1.03f, pClamped);
            paw.root.localScale = new Vector3(scale, scale, 1f);

            if (paw.faceShadow != null)
            {
                float shadowAlpha = SquirrelFaceShadow.a * Mathf.SmoothStep(0.35f, 0.95f, pClamped);
                Color sc = paw.faceShadow.color;
                if (Mathf.Abs(sc.a - shadowAlpha) > 0.004f)
                {
                    sc.a = shadowAlpha;
                    paw.faceShadow.color = sc;
                }
            }
        }

        private static float EaseInBackSoft(float t)
        {
            const float c1 = 1.05f;
            float c3 = c1 + 1f;
            return c3 * t * t * t - c1 * t * t;
        }

        private static float EaseOutBackSoft(float t)
        {
            const float c1 = 1.25f;
            float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private static void StepSpring(ref float value, ref float velocity, float target,
            float stiffness, float damping, float dt)
        {
            float h = dt * 0.5f;
            for (int i = 0; i < 2; i++)
            {
                float force = (target - value) * stiffness - velocity * damping;
                velocity += force * h;
                value += velocity * h;
            }
        }
    }
}
