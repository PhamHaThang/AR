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
            public RectTransform bodyRig;
            public AuthMascotEye leftEye;
            public AuthMascotEye rightEye;
            public AuthMascotPaw leftPaw;
            public AuthMascotPaw rightPaw;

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
        }

        // Exact flat-vector palette sampled from forest-squirrel.png & avatar-full-0.png
        private static readonly Color32 SquirrelFurOrange = new(231, 123, 25, 255);
        private static readonly Color32 SquirrelArmAmber = new(197, 100, 6, 255); // Exact RGB(197,100,6) of Sóc's arms, feet & tail in Figma
        private static readonly Color32 SquirrelIrisBrown = new(151, 76, 54, 255);
        private static readonly Color32 SquirrelPupilDeep = new(102, 46, 30, 255);
        private static readonly Color SquirrelFaceShadow = new(0.58f, 0.28f, 0.03f, 0.20f); // Matches tail inner shadow tone

        private readonly Dictionary<ScreenId, AuthMascotRig> authMascots = new();
        private readonly Dictionary<InputField, GameObject> passwordToggleButtons = new();

        // Gentle, calm glance choreography for idle state (mostly looking ahead with occasional soft glances)
        private static readonly (Vector2 gaze, float hold)[] IdleGlanceSteps =
        {
            (new Vector2(0.0f, 0.14f), 1.6f),    // nhìn thẳng dịu dàng
            (new Vector2(-0.52f, 0.16f), 1.45f), // liếc trái nhẹ
            (new Vector2(0.0f, 0.14f), 2.4f),    // quay lại nhìn thẳng
            (new Vector2(0.54f, 0.16f), 1.45f),  // liếc phải nhẹ
            (new Vector2(0.0f, 0.14f), 2.2f),    // nhìn thẳng tự nhiên
            (new Vector2(0.02f, 0.44f), 1.65f),  // liếc lên nhẹ nhìn ô nhập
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
                // Pop eyes joyfully open as paws sweep down to peek!
                rig.eyePopVel += 5.5f;
                rig.blinkElapsed = -1f;
                rig.blinkTimer = 2.6f;
                rig.targetGazeX = ComputeTextGazeX(field != null ? field.text : "");
                rig.targetGazeY = 0.78f;
            }
            else
            {
                // Keep password context active so toggling eye OFF smoothly sweeps paws back UP!
                rig.targetGazeX = 0f;
                rig.targetGazeY = 0.05f;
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
            rig.glanceTimer = 1.15f; // Look calmly ahead first before the first gentle glance
            rig.targetGazeX = IdleGlanceSteps[0].gaze.x;
            rig.targetGazeY = IdleGlanceSteps[0].gaze.y;
            rig.blinkTimer = 1.9f;
            rig.blinkElapsed = -1f;
            rig.doubleBlinkPending = false;

            if (immediate)
            {
                rig.gazeX = 0f;
                rig.gazeY = 0.12f;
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

            // Clip ONLY the bottom edge (y = 0) so the lower body & resting paws sit seamlessly behind screen edge
            if (!container.TryGetComponent(out RectMask2D clipMask))
                clipMask = container.gameObject.AddComponent<RectMask2D>();
            clipMask.padding = new Vector4(-140f, 0f, -140f, -140f);

            Vector2 size = container.sizeDelta;
            if (size.x <= 1f || size.y <= 1f)
                size = new Vector2(224.28f, 111f);

            // BodyRig pivoted at bottom-center of squirrel's FACE (x = 0.385) so head tilts around neck, not tail!
            var bodyGo = new GameObject("SquirrelBodyRig", typeof(RectTransform));
            var bodyRig = bodyGo.GetComponent<RectTransform>();
            bodyRig.SetParent(container, false);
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
                // Full-body avatar-full-0.png (732x837) scaled 0.375x & mirrored horizontally so tail stays on right,
                // matching forest-squirrel.png's framing 1:1 while seamlessly extending cheeks/chin/body below y = 0
                // -> zero flat cutoff gap when head lifts, bounces, or tilts!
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

            // Pixel-measured sclera bounds matching either full-body avatar-full-0.png or fallback forest-squirrel.png
            // Centered slightly lower (+2.0px) on avatar-full-0 so the lower curve of the baked iris is 100% masked!
            Rect leftEyeRect = usingFullBody
                ? new Rect(53.9f - 24.0f, 83.2f - 26.75f, 48.0f, 53.5f)
                : new Rect(52.9f - 22.5f, 82.8f - 24.75f, 45.0f, 49.5f);
            Rect rightEyeRect = usingFullBody
                ? new Rect(119.6f - 24.0f, 83.0f - 27.0f, 48.0f, 54.0f)
                : new Rect(120.0f - 22.6f, 81.4f - 25.1f, 45.2f, 50.2f);
            float eyeTilt = usingFullBody ? 2.5f : 5f;

            AuthMascotEye leftEye = BuildMascotEye(bodyRig, "LeftEye", leftEyeRect, -eyeTilt);
            AuthMascotEye rightEye = BuildMascotEye(bodyRig, "RightEye", rightEyeRect, eyeTilt);

            // Two smooth flat-vector mitten arms matching Sóc's exact Figma design (avatar-full-0.png / 3635_8344.png)
            // Left Eye bottom-up center: (53.9, 27.8), Right Eye bottom-up center: (119.6, 28.0)
            AuthMascotPaw leftPaw = BuildMascotPaw(container, "LeftPaw", isRight: false,
                tuckedPos: new Vector2(34f, -62f),
                coverPos: new Vector2(56.0f, 27.0f),
                peekPos: new Vector2(28f, -17f),
                tuckedAngle: 16f,
                coverAngle: -20f,
                peekAngle: 20f,
                arcOutX: -14f,
                staggerDelay: 0f);

            AuthMascotPaw rightPaw = BuildMascotPaw(container, "RightPaw", isRight: true,
                tuckedPos: new Vector2(139f, -62f),
                coverPos: new Vector2(117.0f, 27.5f),
                peekPos: new Vector2(145f, -16f),
                tuckedAngle: -16f,
                coverAngle: 20f,
                peekAngle: -20f,
                arcOutX: 14f,
                staggerDelay: 0.045f);

            var rig = new AuthMascotRig
            {
                screen = screen,
                container = container,
                bodyRig = bodyRig,
                leftEye = leftEye,
                rightEye = rightEye,
                leftPaw = leftPaw,
                rightPaw = rightPaw
            };

            authMascots[screen] = rig;
            ResetAuthMascot(screen, immediate: true);
        }

        private static AuthMascotEye BuildMascotEye(RectTransform bodyRig, string name, Rect eyeBounds, float tiltDeg)
        {
            // White sclera ellipse + Mask clips both animated iris AND closing eyelid seamlessly to eye contour
            UiShape scleraMask = Shape(bodyRig, name, eyeBounds, Color.white, ellipse: true);
            scleraMask.rectTransform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
            var mask = scleraMask.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            RectTransform maskRt = scleraMask.rectTransform;

            // Iris group centered inside sclera (unrotated by -tiltDeg so gaze axes stay strictly screen-aligned!)
            var irisGo = new GameObject("IrisGroup", typeof(RectTransform));
            var irisRt = irisGo.GetComponent<RectTransform>();
            irisRt.SetParent(maskRt, false);
            irisRt.anchorMin = irisRt.anchorMax = new Vector2(0.5f, 0.5f);
            irisRt.pivot = new Vector2(0.5f, 0.5f);
            irisRt.sizeDelta = new Vector2(33f, 35f);
            irisRt.localRotation = Quaternion.Euler(0f, 0f, -tiltDeg);
            Vector2 irisRest = new Vector2(0f, 2.2f);
            irisRt.anchoredPosition = irisRest;

            // Main warm-brown iris (slightly smaller than static baked iris for vivid, readable side glances)
            UiShape irisMain = CreateCenteredEllipse(irisRt, "IrisMain", Vector2.zero, new Vector2(32.5f, 34.5f), SquirrelIrisBrown);
            // Soft deep pupil core for storybook expressiveness
            CreateCenteredEllipse(irisRt, "PupilCore", new Vector2(0f, -0.5f), new Vector2(17.0f, 18.2f), SquirrelPupilDeep);
            // Signature large white catchlight (matching original upper-left highlight)
            CreateCenteredEllipse(irisRt, "GlintBig", new Vector2(-4.4f, 6.2f), new Vector2(9.4f, 8.0f), Color.white);
            // Tiny secondary lower-right sparkle for extra charm
            CreateCenteredEllipse(irisRt, "GlintSmall", new Vector2(5.6f, -5.2f), new Vector2(3.5f, 3.5f), new Color(1f, 1f, 1f, 0.82f));
            _ = irisMain;

            // Upper eyelid (same orange fur as forehead + warm brown lash rim), clipped cleanly inside eye Mask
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

            // Curved warm-brown lash line along bottom edge of eyelid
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
            root.anchorMin = root.anchorMax = Vector2.zero; // bottom-left of auth-footer-art
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(60f, 64f);
            root.anchoredPosition = tuckedPos;
            root.localRotation = Quaternion.Euler(0f, 0f, tuckedAngle);

            // 1. Subtle warm contact shadow on face as the flat-vector arm rests over the eye
            UiShape faceShadow = CreateCenteredEllipse(root, "FaceShadow", new Vector2(mirror * 1.5f, -4.5f),
                new Vector2(54f, 58f), new Color(SquirrelFaceShadow.r, SquirrelFaceShadow.g, SquirrelFaceShadow.b, 0f));

            // 2. Smooth flat-vector arm & rounded mitten paw — 100% matching Sóc's Figma silhouette
            //    (solid RGB 197,100,6 with zero outlines, zero split fingers, pure chibi rounded curve!)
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

            // 1. Resolve current auth interaction state cleanly (handles both keyboard focus AND eye toggle clicks!)
            AuthMascotPose nextPose = ResolveAuthMascotPose(rig, out InputField trackedField);

            if (nextPose != rig.pose)
            {
                AuthMascotPose prevPose = rig.pose;
                rig.pose = nextPose;

                if (nextPose == AuthMascotPose.PeekPassword && prevPose == AuthMascotPose.CoverEyes)
                {
                    // Excited little wide-eye pop when opening eyes to peek at password
                    rig.eyePopVel += 5.0f;
                    rig.blinkElapsed = -1f;
                    rig.blinkTimer = 2.5f;
                }
                else if (nextPose == AuthMascotPose.IdleGlance)
                {
                    rig.glanceTimer = 0.55f;
                }
            }

            // 2. Typing micro-bounce feedback when user enters digits/characters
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

            // 3. Eye gaze choreography
            UpdateMascotGaze(rig, trackedField, dt);

            // 4. Natural blinking & eyelid cover logic
            UpdateMascotEyelids(rig, dt);

            // 5. Silky curved-arc spring-damped paw animation (with subtle natural left/right stagger!)
            UpdateMascotPaw(rig.leftPaw, rig.pose, dt);
            UpdateMascotPaw(rig.rightPaw, rig.pose, dt);

            // 6. Follow-through head tilt, shy duck, eager peek lift, typing bounce & error head-shake
            UpdateMascotHead(rig, dt);

            // 7. Apply transforms cleanly (zero GC allocations)
            ApplyMascotVisuals(rig);
        }

        private AuthMascotPose ResolveAuthMascotPose(AuthMascotRig rig, out InputField trackedField)
        {
            InputField phone = rig.screen == ScreenId.Login ? loginPhone : registerPhone;
            InputField pass1 = rig.screen == ScreenId.Login ? loginPassword : registerPassword;
            InputField pass2 = rig.screen == ScreenId.Register ? confirmation : null;

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

            // Direct focus on Phone field -> always watch phone & drop password context
            if (phone != null && (phone.isFocused || selected == phone.gameObject))
            {
                rig.activePasswordField = null;
                trackedField = phone;
                return AuthMascotPose.WatchPhone;
            }

            // Direct focus on Password or Confirmation field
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

            // If user just clicked a PasswordToggle eye button, EventSystem selects the toggle Button!
            if (selected != null && rig.activePasswordField != null &&
                passwordToggleButtons.TryGetValue(rig.activePasswordField, out GameObject toggleGo) &&
                selected == toggleGo)
            {
                trackedField = rig.activePasswordField;
                return rig.activePasswordField.inputType == InputField.InputType.Standard
                    ? AuthMascotPose.PeekPassword
                    : AuthMascotPose.CoverEyes;
            }

            // Also check if ANY password field on this screen currently has Show Password toggled ON:
            // Keep peeking curiously whenever password characters are exposed on screen!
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

            // Otherwise, user deselected inputs -> relax back to cute glancing Idle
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
            switch (rig.pose)
            {
                case AuthMascotPose.IdleGlance:
                    rig.glanceTimer -= dt;
                    if (rig.glanceTimer <= 0f)
                    {
                        rig.glanceIndex = (rig.glanceIndex + 1) % IdleGlanceSteps.Length;
                        var next = IdleGlanceSteps[rig.glanceIndex];
                        rig.targetGazeX = next.gaze.x;
                        rig.targetGazeY = next.gaze.y;
                        rig.glanceTimer = next.hold;
                    }
                    break;

                case AuthMascotPose.WatchPhone:
                    rig.targetGazeX = ComputeTextGazeX(trackedField != null ? trackedField.text : "");
                    rig.targetGazeY = 0.72f + Mathf.Sin(rig.breathClock * 2.1f) * 0.05f;
                    break;

                case AuthMascotPose.CoverEyes:
                    rig.targetGazeX = 0f;
                    rig.targetGazeY = -0.15f;
                    break;

                case AuthMascotPose.PeekPassword:
                    // Curiously looks UP at the revealed password, subtly shifting left-right as if reading it!
                    float baseX = ComputeTextGazeX(trackedField != null ? trackedField.text : "");
                    float scanDrift = Mathf.Sin(rig.breathClock * 2.2f) * 0.16f;
                    rig.targetGazeX = Mathf.Clamp(baseX + scanDrift, -0.82f, 0.82f);
                    rig.targetGazeY = 0.82f + Mathf.Sin(rig.breathClock * 1.7f) * 0.04f;
                    break;
            }

            // Smooth organic eye glide (gentler during calm idle, snappier when tracking input)
            float gazeRate = rig.pose == AuthMascotPose.IdleGlance ? 8.5f : 14.5f;
            float k = 1f - Mathf.Exp(-gazeRate * dt);
            rig.gazeX = Mathf.Lerp(rig.gazeX, rig.targetGazeX, k);
            rig.gazeY = Mathf.Lerp(rig.gazeY, rig.targetGazeY, k);
        }

        private void UpdateMascotEyelids(AuthMascotRig rig, float dt)
        {
            float targetLid = 0f;

            if (rig.pose == AuthMascotPose.CoverEyes)
            {
                // Peacefully close eyes behind the paws once paws are halfway up
                float pawAvg = (rig.leftPaw.progress + rig.rightPaw.progress) * 0.5f;
                targetLid = pawAvg > 0.35f ? 1f : 0f;
                rig.blinkElapsed = -1f;
            }
            else
            {
                // Natural blink schedule when eyes are open (IdleGlance, WatchPhone, PeekPassword)
                if (rig.blinkElapsed < 0f)
                {
                    rig.blinkTimer -= dt;
                    if (rig.blinkTimer <= 0f)
                    {
                        rig.blinkElapsed = 0f;
                        // Occasional cute double-blink every few cycles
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

            if (rig.pose == AuthMascotPose.CoverEyes)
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
                // Smoothly flutter open after paws lower from CoverEyes -> PeekPassword
                StepSpring(ref rig.lidClosed, ref rig.lidVel, 0f, 260f, 22f, dt);
            }

            rig.lidClosed = Mathf.Clamp01(rig.lidClosed);
        }

        private static void UpdateMascotPaw(AuthMascotPaw paw, AuthMascotPose goalPose, float dt)
        {
            if (paw == null) return;

            if (goalPose != paw.lastGoalPose)
            {
                // Stagger slightly between left & right paw when raising or lowering so it feels organic!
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

            // progress: 0 = tucked below screen, 1 = covering eyes
            // peekBlend: 0 = normal tucked<->cover arc, 1 = peek-a-boo resting below cheeks!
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
                    damping = 21.5f; // silky fast sweep with tiny soft cushion settle
                    break;

                case AuthMascotPose.PeekPassword:
                    targetProgress = 0f;
                    targetPeek = 1f;
                    stiffness = 190f;
                    damping = 20.5f; // playful springy peek-a-boo lower!
                    break;

                default:
                    targetProgress = 0f;
                    targetPeek = 0f;
                    stiffness = 145f;
                    damping = 23f; // gentle relaxed tuck down
                    break;
            }

            StepSpring(ref paw.progress, ref paw.progressVel, targetProgress, stiffness, damping, dt);
            StepSpring(ref paw.peekBlend, ref paw.peekVel, targetPeek, 175f, 21f, dt);
        }

        private static void UpdateMascotHead(AuthMascotRig rig, float dt)
        {
            float breath = Mathf.Sin(rig.breathClock * 2.15f);

            float targetY = breath * 1.1f;
            float targetRot = rig.gazeX * -2.6f; // subtle curious tilt toward gaze direction

            switch (rig.pose)
            {
                case AuthMascotPose.WatchPhone:
                    targetY += 1.8f;
                    targetRot = rig.gazeX * -3.0f;
                    break;

                case AuthMascotPose.CoverEyes:
                    // Shyly ducks head down slightly while paws cover eyes
                    targetY = -4.2f + breath * 0.65f;
                    targetRot = -2.8f + Mathf.Sin(rig.breathClock * 1.3f) * 0.8f;
                    break;

                case AuthMascotPose.PeekPassword:
                    // Perks up excitedly to look at the revealed password — full cheeks & smile peek smoothly with zero cutoff!
                    targetY = 9.0f + breath * 1.1f;
                    targetRot = 3.6f - rig.gazeX * 2.4f;
                    break;
            }

            // Cute damped wiggle on validation error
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
            if (rig.bodyRig != null)
            {
                float bounceY = Mathf.Clamp(rig.typeBounce, -1.5f, 3.2f);
                rig.bodyRig.anchoredPosition = new Vector2(0f, rig.headY + bounceY);
                rig.bodyRig.localRotation = Quaternion.Euler(0f, 0f, rig.headRot);

                // Subtle squash-and-stretch breathing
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
                // Lid sweeps cleanly from just above sclera top down over the entire eye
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

            // Base lower position smoothly interpolates between hidden tuckedPos and playful peekPos
            Vector2 basePos = Vector2.LerpUnclamped(paw.tuckedPos, paw.peekPos, peek);
            float baseAngle = Mathf.LerpUnclamped(paw.tuckedAngle, paw.peekAngle, peek);

            // Curved lateral arc as paws swing UP/DOWN so the hand gesture feels fluid, never robotic
            float arc = Mathf.Sin(pClamped * Mathf.PI);
            Vector2 pos = Vector2.LerpUnclamped(basePos, paw.coverPos, p);
            pos.x += paw.arcOutX * arc;
            pos.y += 4.5f * arc;

            float angle = Mathf.LerpUnclamped(baseAngle, paw.coverAngle, p) + (paw.arcOutX < 0f ? 6f : -6f) * arc;

            paw.root.anchoredPosition = pos;
            paw.root.localRotation = Quaternion.Euler(0f, 0f, angle);

            // Subtle depth scale (paws feel slightly closer as they come up onto the face)
            float scale = Mathf.Lerp(0.95f, 1.03f, pClamped);
            paw.root.localScale = new Vector3(scale, scale, 1f);

            // Soft warm face shadow fades in only when paw is near the eyes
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

        private static void StepSpring(ref float value, ref float velocity, float target,
            float stiffness, float damping, float dt)
        {
            // Sub-step twice for rock-solid spring stability even on frame hiccups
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
