using UnityEngine;
using UnityEngine.Rendering;

namespace RungChuongVang
{
    /// <summary>
    /// Reusable, camera-aware 3D AR tutorial guide hand controller with refined UX motion:
    /// - Polite entrance dwell delay so newly spawned 3D objects settle before the guide arrives
    /// - True depth-correct alpha fade (_HandAlpha) + soft float-in glide + gentle scale settle (zero harsh pop!)
    /// - Smooth cross-gesture gliding when transitioning between Tap, Drag, and Swipe cues
    /// - Uses the 19-bone 5-finger ARGuideHand3D.fbx with 5 clips:
    ///   Idle_Point, Tap_Loop, Pinch_Grab, Drag_Release, Swipe_Wave.
    /// </summary>
    public sealed class ARGuideHand3D : MonoBehaviour
    {
        public enum Gesture
        {
            Hidden,
            IdlePoint,
            Tap,
            Drag,
            Swipe
        }

        private const string ClipIdlePoint = "Idle_Point";
        private const string ClipTapLoop = "Tap_Loop";
        private const string ClipDragRelease = "Drag_Release";
        private const string ClipSwipeWave = "Swipe_Wave";

        private static readonly int HandAlphaId = Shader.PropertyToID("_HandAlpha");

        [Header("Rig References (auto-bound if left empty)")]
        [SerializeField] private Animator animator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform indexTipBone;

        [Header("Placement & Motion Tuning")]
        [SerializeField, Min(0.05f)] private float baseScale = 1f;
        [SerializeField] private float tapCycleDuration = 2.2f;
        [SerializeField] private float dragCycleDuration = 3.4f;
        [SerializeField] private float swipeSpeed = 1.45f;

        [Header("Smooth UX Entrance / Exit")]
        [SerializeField, Range(0f, 1.5f)] private float appearDelay = 0.45f;
        [SerializeField, Range(0.15f, 1.2f)] private float fadeInDuration = 0.58f;
        [SerializeField, Range(0.10f, 0.8f)] private float fadeOutDuration = 0.28f;
        [SerializeField, Range(0.60f, 1.0f)] private float appearStartScale = 0.86f;
        [SerializeField, Range(0f, 0.08f)] private float appearGlideDistance = 0.030f;

        private Gesture currentGesture = Gesture.Hidden;
        private string activeClip;
        private float visibility;          // Linear 0..1 progress driven by fadeInDuration / fadeOutDuration
        private float pendingAppearTimer;  // Polite UX wait before gliding in from Hidden
        private float gestureClock;
        private Vector3 cachedTipLocalOffset = new(-0.0233f, 0.0371f, 0.1126f);
        private bool initialized;

        private Renderer[] handRenderers;
        private MaterialPropertyBlock propBlock;

        private Camera targetCam;
        private Vector3 worldFrom;
        private Vector3 worldTo;
        private Vector3 worldAxis;
        private float swipeHalfDist;
        private float requestedScale = 1f;
        private Vector3 smoothPos;
        private Quaternion smoothRot = Quaternion.identity;
        private bool hasPose;
        private float lastTapU = -1f;
        private float lastDragU;
        private float lastAppliedAlpha;

        public Gesture CurrentGesture => currentGesture;
        public bool IsVisible => visibility > 0.01f;
        public float CurrentAlpha => lastAppliedAlpha;
        public float TapNormalizedTime => currentGesture == Gesture.Tap && visibility > 0.005f ? lastTapU : -1f;
        public float DragNormalizedTime => currentGesture == Gesture.Drag ? lastDragU : 0f;
        public bool IsShowingDrag => currentGesture == Gesture.Drag && visibility > 0.005f;

        private void Awake()
        {
            EnsureInitialized();
            visibility = 0f;
            pendingAppearTimer = 0f;
            ApplyVisuals(0f, 0f);
            if (visualRoot)
                visualRoot.gameObject.SetActive(false);
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            if (!animator)
                animator = GetComponentInChildren<Animator>(true);
            if (!visualRoot && animator)
                visualRoot = animator.transform;
            if (!visualRoot && transform.childCount > 0)
                visualRoot = transform.GetChild(0);

            if (!indexTipBone && visualRoot)
                indexTipBone = FindChildRecursive(visualRoot, "Index_Tip")
                            ?? FindChildRecursive(visualRoot, "INDEX_UP_TOP_joint");

            propBlock = new MaterialPropertyBlock();

            if (visualRoot)
            {
                handRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < handRenderers.Length; i++)
                {
                    handRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
                    handRenderers[i].receiveShadows = false;
                }

                if (indexTipBone)
                    cachedTipLocalOffset = transform.InverseTransformPoint(indexTipBone.position);
            }

            if (animator)
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        public void ShowTap(Vector3 targetWorldPos, Camera cam, float scale = 1f)
        {
            EnsureInitialized();
            bool wasHidden = currentGesture == Gesture.Hidden;
            bool switching = currentGesture != Gesture.Tap;
            currentGesture = Gesture.Tap;
            targetCam = cam;
            worldFrom = targetWorldPos;
            worldTo = targetWorldPos;
            requestedScale = Mathf.Max(0.1f, scale);

            if (switching)
            {
                BeginGestureTransition(wasHidden, ClipTapLoop, 0.16f, 0.10f);
            }
        }

        public void ShowDrag(Vector3 fromWorldPos, Vector3 toWorldPos, Camera cam, float scale = 1f)
        {
            EnsureInitialized();
            bool wasHidden = currentGesture == Gesture.Hidden;
            bool switching = currentGesture != Gesture.Drag;
            currentGesture = Gesture.Drag;
            targetCam = cam;
            worldFrom = fromWorldPos;
            worldTo = toWorldPos;
            requestedScale = Mathf.Max(0.1f, scale);

            if (switching)
            {
                BeginGestureTransition(wasHidden, ClipDragRelease, 0.16f, 0f);
            }
        }

        public void ShowSwipe(Vector3 centerWorldPos, Vector3 axisWorld, float halfDistance, Camera cam, float scale = 1f)
        {
            EnsureInitialized();
            bool wasHidden = currentGesture == Gesture.Hidden;
            bool switching = currentGesture != Gesture.Swipe;
            currentGesture = Gesture.Swipe;
            targetCam = cam;
            worldFrom = centerWorldPos;
            worldAxis = axisWorld.sqrMagnitude > 0.0001f ? axisWorld.normalized : Vector3.right;
            swipeHalfDist = Mathf.Max(0.02f, halfDistance);
            requestedScale = Mathf.Max(0.1f, scale);

            if (switching)
            {
                BeginGestureTransition(wasHidden, ClipSwipeWave, 0.22f, -1f);
            }
        }

        public void ShowIdlePoint(Vector3 targetWorldPos, Camera cam, float scale = 1f)
        {
            EnsureInitialized();
            bool wasHidden = currentGesture == Gesture.Hidden;
            bool switching = currentGesture != Gesture.IdlePoint;
            currentGesture = Gesture.IdlePoint;
            targetCam = cam;
            worldFrom = targetWorldPos;
            worldTo = targetWorldPos;
            requestedScale = Mathf.Max(0.1f, scale);

            if (switching)
            {
                BeginGestureTransition(wasHidden, ClipIdlePoint, 0.24f, -1f);
            }
        }

        private void BeginGestureTransition(bool wasHidden, string clipName, float fadeTime, float normalizedTime)
        {
            gestureClock = clipName == ClipTapLoop ? tapCycleDuration * 0.10f : 0f;
            if (wasHidden && visibility <= 0.02f)
            {
                // Polite UX breath before smoothly gliding into view!
                pendingAppearTimer = appearDelay;
                hasPose = false;
            }
            else
            {
                // Already visible: glide gracefully into the next gesture with zero snap!
                pendingAppearTimer = 0f;
            }

            PlayClip(clipName, fadeTime, normalizedTime);
        }

        public void Hide()
        {
            currentGesture = Gesture.Hidden;
            pendingAppearTimer = 0f;
        }

        public void HideImmediate()
        {
            EnsureInitialized();
            currentGesture = Gesture.Hidden;
            visibility = 0f;
            pendingAppearTimer = 0f;
            hasPose = false;
            ApplyVisuals(0f, 0f);
            if (visualRoot)
                visualRoot.gameObject.SetActive(false);
        }

        private void PlayClip(string clipName, float fadeTime, float normalizedTime = -1f)
        {
            if (!animator || !animator.runtimeAnimatorController) return;
            if (activeClip == clipName && normalizedTime < 0f) return;
            activeClip = clipName;

            if (pendingAppearTimer > 0f && visibility <= 0.001f)
                return; // Defer activation until dwell delay finishes

            if (visualRoot && !visualRoot.gameObject.activeSelf)
                visualRoot.gameObject.SetActive(true);

            if (normalizedTime >= 0f)
            {
                animator.Play(clipName, 0, normalizedTime);
                animator.Update(0f);
            }
            else
            {
                animator.speed = 1f;
                animator.CrossFadeInFixedTime(clipName, fadeTime, 0);
            }
        }

        private void LateUpdate()
        {
            if (!initialized) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Polite entrance dwell: let newly spawned 3D objects settle before gliding the guide hand in!
            if (currentGesture != Gesture.Hidden && pendingAppearTimer > 0f)
            {
                pendingAppearTimer = Mathf.Max(0f, pendingAppearTimer - dt);
                if (pendingAppearTimer > 0f)
                    return;

                // Start the gesture cleanly as fade-in begins!
                gestureClock = currentGesture == Gesture.Tap ? tapCycleDuration * 0.10f : 0f;
                hasPose = false;
                if (visualRoot && !visualRoot.gameObject.activeSelf)
                    visualRoot.gameObject.SetActive(true);
                if (animator && animator.runtimeAnimatorController && !string.IsNullOrEmpty(activeClip))
                {
                    bool frameLocked = currentGesture == Gesture.Drag || currentGesture == Gesture.Tap;
                    animator.speed = frameLocked ? 0f : 1f;
                    animator.Play(activeClip, 0, currentGesture == Gesture.Tap ? 0.10f : 0f);
                    animator.Update(0f);
                }
            }

            // Smooth linear visibility ramp -> cubic ease-out for silky organic fade-in & quick respectful fade-out
            if (currentGesture != Gesture.Hidden)
            {
                float step = dt / Mathf.Max(0.05f, fadeInDuration);
                visibility = Mathf.MoveTowards(visibility, 1f, step);
            }
            else
            {
                float step = dt / Mathf.Max(0.05f, fadeOutDuration);
                visibility = Mathf.MoveTowards(visibility, 0f, step);
            }

            if (currentGesture == Gesture.Hidden && visibility <= 0.004f)
            {
                visibility = 0f;
                hasPose = false;
                ApplyVisuals(0f, 0f);
                if (visualRoot && visualRoot.gameObject.activeSelf)
                    visualRoot.gameObject.SetActive(false);
                return;
            }

            if (visualRoot && !visualRoot.gameObject.activeSelf)
            {
                visualRoot.gameObject.SetActive(true);
                if (!string.IsNullOrEmpty(activeClip) && animator)
                {
                    animator.Play(activeClip, 0, 0f);
                    animator.Update(0f);
                }
            }

            gestureClock += dt;

            // Smooth cubic ease-out for entrance & gentle ease-in-out for opacity
            float easeVis = EaseOutCubic(visibility);
            float alphaVis = SmoothStep01(visibility);

            Camera cam = targetCam ? targetCam : Camera.main;
            Vector3 desiredTipPos = worldFrom;
            float beatAlpha = 1f;
            float beatScale = 1f;
            float extraPitchDeg = (1f - easeVis) * 8f; // Gentle arrival wrist tilt that settles flat
            float extraRollDeg = (1f - easeVis) * -6f;

            switch (currentGesture)
            {
                case Gesture.Tap:
                {
                    float cycle = Mathf.Max(0.8f, tapCycleDuration);
                    float u = Mathf.Repeat(gestureClock, cycle) / cycle;
                    lastTapU = u;
                    // Frame-lock Tap_Loop 1:1 so fingertip touch ALWAYS occurs at u = 0.50 in perfect sync with ripple rings!
                    if (animator && animator.runtimeAnimatorController)
                    {
                        animator.speed = 0f;
                        animator.Play(ClipTapLoop, 0, u);
                        animator.Update(0f);
                    }
                    desiredTipPos = worldFrom;
                    break;
                }

                case Gesture.IdlePoint:
                    if (animator) animator.speed = 1f;
                    lastTapU = -1f;
                    desiredTipPos = worldFrom;
                    break;

                case Gesture.Drag:
                {
                    float cycle = Mathf.Max(0.8f, dragCycleDuration);
                    float u = Mathf.Repeat(gestureClock, cycle) / cycle;
                    lastDragU = u;

                    // Keep Animator Drag_Release clip frame-locked 1:1 with the 4-beat spatial trajectory!
                    if (animator && animator.runtimeAnimatorController)
                    {
                        animator.speed = 0f;
                        animator.Play(ClipDragRelease, 0, u);
                        animator.Update(0f);
                    }

                    // 4-Beat unhurried lifelike choreography synced 1:1 with 102-frame Drag_Release (3.4s):
                    // Smooth ALPHA dissolve between loops instead of shrinking to a tiny point!
                    Vector3 upVec = cam ? cam.transform.up : Vector3.up;
                    float arcLift = Mathf.Clamp(Vector3.Distance(worldFrom, worldTo) * 0.26f, 0.022f, 0.12f);

                    if (u < 0.22f)
                    {
                        float t = u / 0.22f;
                        float fadeIn = SmoothStep01(u / 0.14f);
                        desiredTipPos = worldFrom + upVec * (arcLift * 0.42f * (1f - t * t));
                        beatAlpha = fadeIn;
                        beatScale = Mathf.Lerp(0.92f, 1f, fadeIn);
                    }
                    else if (u < 0.37f)
                    {
                        desiredTipPos = worldFrom;
                        extraPitchDeg -= 3.5f;
                    }
                    else if (u < 0.72f)
                    {
                        float t = (u - 0.37f) / 0.35f;
                        float ease = t * t * (3f - 2f * t);
                        desiredTipPos = Vector3.Lerp(worldFrom, worldTo, ease) + upVec * (Mathf.Sin(ease * Mathf.PI) * arcLift);
                        extraPitchDeg -= 3.5f;
                        extraRollDeg -= Mathf.Sin(ease * Mathf.PI) * 6.5f;
                    }
                    else if (u < 0.86f)
                    {
                        float t = (u - 0.72f) / 0.14f;
                        desiredTipPos = worldTo + upVec * (arcLift * 0.34f * t);
                        extraPitchDeg += Mathf.Lerp(-3.5f, 5.5f, t);
                    }
                    else
                    {
                        float t = (u - 0.86f) / 0.14f;
                        float fadeOut = 1f - SmoothStep01(t);
                        desiredTipPos = worldTo + upVec * (arcLift * (0.34f + 0.14f * t));
                        beatAlpha = fadeOut;
                        beatScale = Mathf.Lerp(0.92f, 1f, fadeOut);
                    }
                    break;
                }

                case Gesture.Swipe:
                {
                    if (animator) animator.speed = 1f;
                    float sway = Mathf.Sin(gestureClock * swipeSpeed);
                    desiredTipPos = worldFrom + worldAxis * (sway * swipeHalfDist);
                    extraRollDeg -= sway * 10f;
                    break;
                }
            }

            // Gentle float-in offset from lower-right so the hand glides gracefully onto the target instead of popping!
            if (cam && easeVis < 0.999f)
            {
                float glideAmt = (1f - easeVis) * appearGlideDistance * requestedScale;
                Transform ct = cam.transform;
                desiredTipPos += (ct.right * 0.72f - ct.up * 0.56f - ct.forward * 0.30f) * glideAmt;
            }

            Quaternion desiredRot = ComputeCameraFriendlyRotation(cam, extraPitchDeg, extraRollDeg);

            float entranceScale = Mathf.Lerp(appearStartScale, 1f, easeVis);
            float finalScale = baseScale * requestedScale * entranceScale * beatScale;
            float finalAlpha = Mathf.Clamp01(alphaVis * beatAlpha);

            ApplyVisuals(finalScale, finalAlpha);

            // Place the hand root so the index fingertip lands right at desiredTipPos!
            Vector3 worldTipOffset = desiredRot * (cachedTipLocalOffset * finalScale);
            Vector3 desiredRootPos = desiredTipPos - worldTipOffset;

            if (!hasPose)
            {
                smoothPos = desiredRootPos;
                smoothRot = desiredRot;
                hasPose = true;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-14f * dt);
                smoothPos = Vector3.Lerp(smoothPos, desiredRootPos, blend);
                smoothRot = Quaternion.Slerp(smoothRot, desiredRot, blend);
            }

            transform.SetPositionAndRotation(smoothPos, smoothRot);
        }

        private static Quaternion ComputeCameraFriendlyRotation(Camera cam, float extraPitchDeg, float extraRollDeg)
        {
            if (!cam)
                return Quaternion.Euler(26f + extraPitchDeg, -28f, extraRollDeg);

            Transform ct = cam.transform;
            Vector3 handForward = (ct.forward * 0.44f - ct.right * 0.56f + ct.up * 0.44f).normalized;
            Vector3 handUp = (ct.up * 0.62f - ct.forward * 0.72f + ct.right * 0.24f).normalized;

            Quaternion baseRot = Quaternion.LookRotation(handForward, handUp);
            if (!Mathf.Approximately(extraPitchDeg, 0f) || !Mathf.Approximately(extraRollDeg, 0f))
                baseRot *= Quaternion.Euler(extraPitchDeg, 0f, extraRollDeg);
            return baseRot;
        }

        private void ApplyVisuals(float scale, float alpha)
        {
            lastAppliedAlpha = alpha;
            if (visualRoot)
                visualRoot.localScale = Vector3.one * Mathf.Max(0.0001f, scale);

            if (handRenderers != null && propBlock != null)
            {
                for (int i = 0; i < handRenderers.Length; i++)
                {
                    if (!handRenderers[i]) continue;
                    handRenderers[i].GetPropertyBlock(propBlock);
                    propBlock.SetFloat(HandAlphaId, alpha);
                    handRenderers[i].SetPropertyBlock(propBlock);
                }
            }
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        private static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (!root) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), targetName);
                if (found) return found;
            }
            return null;
        }
    }
}
