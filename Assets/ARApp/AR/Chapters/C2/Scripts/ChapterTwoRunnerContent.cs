using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace RungChuongVang
{
    /// <summary>
    /// Chapter 2 AR interactive miniature diorama right on top of the 22x27 cm printed book page:
    /// Milo & Chó Đồng Hồ drive through Vùng Đờ Đẫn (The Doldrums).
    /// Three seamless 3D road segments physically scroll beneath the car (clipped cleanly to the
    /// book page with real URP shadows & horizon mist), framed by a grounded earthen plinth and a
    /// 3-point miniature lighting rig. Kids drag left/right to eat 3D letters (+1) and avoid rocks,
    /// logs, and stumps (-1); milestones 3, 6, and 9 transform the dreary misty road into a sunlit forest.
    /// </summary>
    public sealed class ChapterTwoRunnerContent : BookPageContent, IThinkingMeterPage
    {
        [Header("C2 Models (exported from Chuong2.blend, Chuong2_CayXoan.blend & ChuCai_ChuSo.blend)")]
        [SerializeField] private GameObject carModelAsset;
        [SerializeField] private GameObject roadModelAsset;
        [SerializeField] private GameObject propsModelAsset;
        [SerializeField] private GameObject doldrumsTreesAsset;
        [SerializeField] private GameObject lettersModelAsset;
        [SerializeField] private Texture2D pineGhibliDiffuse;
        [SerializeField] private Shader dioramaClipShader;
        [SerializeField] private Shader transparentUnlitShader;
        [SerializeField] private VolumeProfile postProcessProfile;

        [Header("Gameplay Tuning")]
        [SerializeField, Min(5)] private int maxThinkingLevel = 10;
        [SerializeField] private float baseSpeed = 3.8f;
        [SerializeField] private float maxSpeed = 7.0f;

        // Trimmed road mesh is 19.0m wide (11m dirt road + 4m grass edges) x 20.0m long per segment.
        // Scaled to fill the 0.22m x 0.27m AR book page with a generous playable road (~58% width):
        // Width: 19.0 * 1.01 * 0.0114 = 0.219m; Clip length: 2 * 0.1335 = 0.267m flush on 0.27m page!
        private const float WorldScale = 0.0114f;
        private const float SegmentLength = 20.0f;
        private const int SegmentCount = 3;          // 3 x 20 = 60 units belt, always spans [-11.7, +11.7]
        private const float PageHalfZ = 11.55f;      // Spawn at +11.55, despawn at -11.55 (cleanly inside page!)
        private const float ClipHalfMetersX = 0.1090f;
        private const float ClipHalfMetersZ = 0.1335f;
        private const float PlinthHeightMeters = 0.0086f; // Clears Road_Grass bottom (-0.65 * 0.0114 = -7.4mm) with zero overlap!
        private const float CarZ = -7.1f;            // Car rides near the reader's bottom edge of the page
        private const float RoadHalfLimitX = 3.85f;  // Dirt road is [-5.5, +5.5]; keeps bigger car cleanly on dirt
        private const float LaneOffset = 3.25f;      // 3 roomy lanes at -3.25, 0, +3.25 inside 11m dirt road
        private const float CarScale = 3.65f;        // ~2.45m wide (~22% of road width, matching Chuong2.blend!)
        private const float LetterScale = 2.80f;     // Bold, super readable 3D letters for kids

        private enum State { WaitingToStart, Running, Completed, Claimed }

        private sealed class RoadSegment
        {
            public Transform Transform;
            public float Z;
        }

        private sealed class CollectibleLetter
        {
            public GameObject Root;
            public Transform Visual;
            public Transform Shadow;
            public Transform AuraRing;
            public Transform BodyHalo;
            public Transform OrbitPivot;
            public ParticleSystem SparkleVfx;
            public char Character;
            public float X;
            public float Z;
            public float BobPhase;
            public bool Collected;
            public float CollectAnim;
        }

        private sealed class RoadObstacle
        {
            public GameObject Root;
            public float X;
            public float Z;
            public float HalfWidth;
            public float HalfLength;
            public Vector3 BaseScale;
            public bool Hit;
            public float HitAnim;
            public float KnockDir;
        }

        private sealed class RoadsideProp
        {
            public Transform Transform;
            public Vector3 BaseScale;
            public Quaternion BaseRotation;
            public float X;
            public float Y;
            public float Z;
            public int UnlockTier;    // 0 = always present, 1 = lvl 3+, 2 = lvl 6+, 3 = lvl 9+
            public int RetractAtTier; // 0 = never retracts; 1 = Doldrums props retracting at lvl 3+
            public float Stage1Scale; // >0 => unified forest scales smoothly 0.72 -> 0.88 -> 1.0 across tiers 1/2/3!
            public float CurrentGrow;
            public float SwayPhase;
            public float SwayAmplitude;
        }

        private sealed class SparkleParticle
        {
            public Transform Transform;
            public Vector3 Velocity;
            public float Age;
            public float Lifetime;
            public float BaseScale;
        }

        private sealed class EffectRing
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public Color BaseColor;
            public float StartScale;
            public float EndScale;
            public float Age;
            public float Duration;
            public float SpinSpeed;
        }

        /// <summary>
        /// Automatically disables the scene's global Directional Light and manages Trilight ambient
        /// while the Chapter 2 diorama stage is active, restoring everything cleanly when hidden.
        /// </summary>
        private sealed class StageLightScope : MonoBehaviour
        {
            public Action<bool> OnActiveChanged;
            private Light sceneSun;
            private bool sunWasEnabled;
            private AmbientMode prevMode;
            private Color prevAmbient;
            private Color prevSky;
            private Color prevEquator;
            private Color prevGround;
            private float prevReflections;
            private bool captured;

            private void OnEnable()
            {
                prevMode = RenderSettings.ambientMode;
                prevAmbient = RenderSettings.ambientLight;
                prevSky = RenderSettings.ambientSkyColor;
                prevEquator = RenderSettings.ambientEquatorColor;
                prevGround = RenderSettings.ambientGroundColor;
                prevReflections = RenderSettings.reflectionIntensity;
                sceneSun = RenderSettings.sun;
                if (sceneSun)
                {
                    sunWasEnabled = sceneSun.enabled;
                    sceneSun.enabled = false;
                }
                RenderSettings.reflectionIntensity = 0.15f;
                captured = true;
                OnActiveChanged?.Invoke(true);
            }

            private void OnDisable()
            {
                if (!captured) return;
                captured = false;
                RenderSettings.ambientMode = prevMode;
                RenderSettings.ambientLight = prevAmbient;
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEquator;
                RenderSettings.ambientGroundColor = prevGround;
                RenderSettings.reflectionIntensity = prevReflections;
                if (sceneSun) sceneSun.enabled = sunWasEnabled;
                OnActiveChanged?.Invoke(false);
            }
        }

        private sealed class CarWheel
        {
            public Transform Transform;
            public Quaternion BaseRotation;
            public float SpinSign;
            public bool IsFront;
        }

        private readonly List<RoadSegment> roadSegments = new();
        private readonly List<CollectibleLetter> activeLetters = new();
        private readonly List<RoadObstacle> activeObstacles = new();
        private readonly List<RoadsideProp> roadsideProps = new();
        private readonly List<SparkleParticle> sparkles = new();
        private readonly List<EffectRing> effectRings = new();
        private MaterialPropertyBlock ringPropBlock;
        private readonly List<CarWheel> carWheels = new();
        private readonly List<Renderer> carRenderers = new();
        private readonly List<Material> runtimeRoadMaterials = new();
        private readonly List<Material> celMoodMaterials = new();
        private readonly List<Material> roadDirtMaterials = new();
        private readonly List<Material> floraMaterials = new();
        private readonly List<Material> doldrumsTreeMaterials = new();
        private readonly List<Material> letterCelMaterials = new();
        private readonly List<Material> obstacleCelMaterials = new();
        private readonly List<Material> carCelMaterials = new();
        private readonly List<RaycastResult> uiRaycastHits = new();

        private readonly List<Transform> letterPrototypes = new();
        private readonly List<char> letterPrototypeChars = new();
        private readonly List<Transform> obstaclePrototypes = new();
        private readonly List<Transform> vergeRockPrototypes = new();
        private readonly List<Transform> vergeStumpPrototypes = new();
        private readonly List<Transform> doldrumsTreePrototypes = new();
        private readonly List<float> doldrumsTreeLeanDegs = new();
        private readonly List<float> doldrumsTreeNormScales = new();
        private readonly List<Transform> treePrototypes = new();
        private readonly List<float> treeNormScales = new();
        private readonly List<Transform> flowerBushPrototypes = new();
        private readonly List<Transform> fernBigLeafPrototypes = new();
        private readonly List<Transform> bushPrototypes = new();
        private readonly List<float> bushNormScales = new();

        private Camera activeCamera;
        private Transform worldRoot;
        private Transform roadBeltRoot;
        private Transform carPivot;
        private Transform carTiltRoot;
        private Transform carContactShadow;
        private Transform carDizzyPivot;
        private Transform dynamicRoot;
        private Transform sceneryRoot;
        private Transform sparkleRoot;
        private GameObject prototypePoolRoot;
        private Light keyLight;
        private Material plinthMat;
        private Material pageDropShadowMat;
        private Material contactShadowMat;
        private Material letterShadowMat;
        private Material letterAuraRingMat;
        private Material letterBodyHaloMat;
        private Material letterOrbitStarMat;
        private Material vfxStarMat;
        private Material vfxDustMat;
        private Material vfxOrbMat;
        private Material vfxConfettiMat;
        private Material vfxRingMat;
        private Texture2D contactShadowTex;
        private Texture2D letterAuraRingTex;
        private Texture2D letterBodyHaloTex;
        private Texture2D pageDropShadowTex;
        private Texture2D vfxOrbTex;
        private Texture2D vfxConfettiTex;

        private ParticleSystem carDustVfx;
        private ParticleSystem burstVfx;
        private ParticleSystem glowMoteVfx;
        private ParticleSystem confettiVfx;

        private Mesh quadMesh;
        private Texture2D sparkleTexture;
        private Material[] sparkleMaterials;

        private State state = State.WaitingToStart;
        private float startMoveAccum;
        private float launchRamp;
        private int thinkingLevel;
        private bool showDragGuide;
        private float envVitality;       // Smoothly interpolated 0..1 across tiers 0 / 3 / 6 / 9
        private bool stageLightActive;

        // Smooth continuous drag steering
        private float carX;
        private float targetCarX;
        private float carXVelocity;
        private float carHopTimer;
        private bool carHopping;
        private float currentSpeed;
        private float wheelSpinAngle;
        private float engineBobTime;
        private float breezeTime;
        private float nextSpawnZ;
        private int patternCounter;
        private int lastSafeLane;
        private bool prevWasDoubleGate;

        // Bump, dizzy stun & celebration feedback
        private float bumpCooldown;
        private float bumpStunTimer;
        private float bumpWobbleTimer;
        private float bumpMessageTimer;
        private float collectLightPulse;
        private float bumpLightFlash;
        private float milestoneBoostTimer;
        private float celebrationTimer;
        private float celebrationSparkleTimer;
        private int celebrationStage;
        private const float BumpStunDuration = 0.78f;
        private const float BumpRecoilDuration = 0.24f;

        // Pointer drag state
        private bool dragging;
        private int activeTouchId = -1;
        private Vector2 prevPointerPos;

        private static readonly int IdBaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int IdBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int IdShadowTint = Shader.PropertyToID("_ShadowTint");
        private static readonly int IdSunTint = Shader.PropertyToID("_SunTint");
        private static readonly int IdTopColor = Shader.PropertyToID("_TopColor");
        private static readonly int IdTopStrength = Shader.PropertyToID("_TopStrength");
        private static readonly int IdTopSoftness = Shader.PropertyToID("_TopSoftness");
        private static readonly int IdGrassTipGrad = Shader.PropertyToID("_GrassTipGrad");
        private static readonly int IdAmbientFloor = Shader.PropertyToID("_AmbientFloor");
        private static readonly int IdCelSoftness = Shader.PropertyToID("_CelSoftness");
        private static readonly int IdDesaturate = Shader.PropertyToID("_Desaturate");
        private static readonly int IdDoldrumsTint = Shader.PropertyToID("_DoldrumsTint");
        private static readonly int IdFloraHide = Shader.PropertyToID("_FloraHide");
        private static readonly int IdSmoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int IdFogColor = Shader.PropertyToID("_FogColor");
        private static readonly int IdFogNear = Shader.PropertyToID("_FogNear");
        private static readonly int IdFogAmount = Shader.PropertyToID("_FogAmount");
        private static readonly int IdRimColor = Shader.PropertyToID("_RimColor");
        private static readonly int IdRimStrength = Shader.PropertyToID("_RimStrength");
        private static readonly int IdRimPower = Shader.PropertyToID("_RimPower");
        private static readonly int IdUseClip = Shader.PropertyToID("_UseClip");
        private static readonly int IdClipCenter = Shader.PropertyToID("_ClipCenter");
        private static readonly int IdClipRight = Shader.PropertyToID("_ClipRight");
        private static readonly int IdClipForward = Shader.PropertyToID("_ClipForward");
        private static readonly int IdClipHalfSize = Shader.PropertyToID("_ClipHalfSize");
        private static readonly int IdCull = Shader.PropertyToID("_Cull");

        public event Action<string> HintChanged;
        public event Action<bool> RewardReadyChanged;
        public event Action<int, int> ThinkingChanged;
        public event Action<bool> DragGuideChanged;

        public int ThinkingLevel => thinkingLevel;
        public int MaxThinkingLevel => maxThinkingLevel;
        public bool ShowDragGuide => showDragGuide;
        public bool IsRewardReady => state == State.Completed;
        public string RewardCaption => "Milo đã thoát khỏi Vùng Đờ Đẫn!";

        public string Hint
        {
            get
            {
                if (state == State.WaitingToStart)
                    return "Kéo trái / phải để bắt đầu lái xe!";
                if (state == State.Completed || state == State.Claimed)
                    return "Yay! Milo thoát khỏi Vùng Đờ Đẫn rồi!";
                if (bumpMessageTimer > 0f)
                    return "Ôi! Tránh đá và khúc gỗ nhé!";
                if (thinkingLevel == 0)
                    return "Kéo trái / phải lái xe ăn chữ J và các số!";
                if (thinkingLevel >= 9)
                    return "Sắp thoát khỏi Vùng Đờ Đẫn rồi!";
                if (thinkingLevel >= 6)
                    return "Khu rừng đang xanh tươi lên rồi kìa!";
                if (thinkingLevel >= 3)
                    return "Cây xanh bắt đầu mọc lên rồi!";
                return "Kéo xe ăn chữ J và các số để tăng suy nghĩ!";
            }
        }

        internal override void Prepare(Camera camera)
        {
            activeCamera = camera;

            var stageGo = new GameObject("Chapter2_Highway_Stage");
            Stage = stageGo.transform;
            Stage.SetParent(transform, false);
            Stage.gameObject.SetActive(false);

            var lightScope = stageGo.AddComponent<StageLightScope>();
            lightScope.OnActiveChanged = active =>
            {
                stageLightActive = active;
                if (active)
                {
                    UpdateClipBounds();
                    ApplyEnvironmentMood(envVitality);
                }
            };

            worldRoot = new GameObject("World").transform;
            worldRoot.SetParent(Stage, false);
            worldRoot.localPosition = new Vector3(0f, PlinthHeightMeters, 0f);
            worldRoot.localRotation = Quaternion.identity;
            worldRoot.localScale = Vector3.one * WorldScale;

            roadBeltRoot = new GameObject("RoadBelt").transform;
            roadBeltRoot.SetParent(worldRoot, false);
            sceneryRoot = new GameObject("Scenery").transform;
            sceneryRoot.SetParent(worldRoot, false);
            dynamicRoot = new GameObject("Dynamic").transform;
            dynamicRoot.SetParent(worldRoot, false);
            sparkleRoot = new GameObject("Sparkles").transform;
            sparkleRoot.SetParent(worldRoot, false);

            BuildLighting();
            BuildPostProcessingVolume();
            BuildShadowAndSparkleAssets();
            BuildDioramaPlinth();
            BuildPrototypes();
            BuildScrollingRoadBelt();
            BuildRoadsideForestPool();
            BuildPlayerCar();
            BuildNativeParticleVfx();

            if (!EnhancedTouchSupport.enabled)
                EnhancedTouchSupport.Enable();

            ResetRun();
        }

        internal override void FramePreview(Camera camera, Renderer page)
        {
            // Match the exact real-world AR reader angle & distance (53° pitch over the 22x27 cm book page)
            // just like BookPageScanner.FrameFromReader so Editor simulation matches physical scanning 1:1.
            BookPageScanner.FrameFromReader(camera, page);
        }

        public void OnTrackingLost()
        {
            dragging = false;
            activeTouchId = -1;
            ArAudioManager.Instance?.StopArLoops();
        }

        public void ClaimReward()
        {
            if (state != State.Completed) return;
            state = State.Claimed;
            RewardReadyChanged?.Invoke(false);
            CompleteMission();
        }

        private void BuildLighting()
        {
            var rig = new GameObject("C2_MiniatureLights").transform;
            rig.SetParent(Stage, false);

            // Exact Blender Road_Sun vector (rot 52°, 0°, 215° -> elevation 38.0°, To-Sun = (+0.452, +0.616, -0.646))!
            // Tight 46° spot frustum at 0.62m distance packs 2048px shadow texels tightly onto the 22x27 cm book page!
            keyLight = CreateDioramaSpot(
                rig,
                "C2_RoadSun",
                new Vector3(0.280f, 0.382f, -0.400f),
                new Vector3(0.0f, 0.008f, 0.0f),
                new Color(1.00f, 0.97f, 0.90f),
                intensity: 0.36f,
                range: 1.6f,
                spotAngle: 46f,
                innerAngle: 38f,
                castShadows: true);
            keyLight.shadowStrength = 1.0f;
            keyLight.shadowBias = 0.0015f;
            keyLight.shadowNormalBias = 0.012f;
            keyLight.shadowNearPlane = 0.14f;
        }

        private void BuildPostProcessingVolume()
        {
            if (!postProcessProfile || !Stage) return;
            var volGo = new GameObject("C2_PostProcessVolume");
            volGo.transform.SetParent(Stage, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = postProcessProfile;
        }

        private void BuildNativeParticleVfx()
        {
            if (!worldRoot || !vfxStarMat || !vfxDustMat) return;

            // 1) Playful Cartoon Tire Dust Puffs trailing behind Milo's rear wheels while driving!
            if (carPivot)
            {
                var dustGo = new GameObject("C2_CarDustVFX");
                dustGo.transform.SetParent(carPivot, false);
                dustGo.transform.localPosition = new Vector3(0f, 0.35f, -1.70f);
                carDustVfx = dustGo.AddComponent<ParticleSystem>();
                var dMain = carDustVfx.main;
                dMain.loop = true;
                dMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
                dMain.customSimulationSpace = worldRoot;
                dMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
                dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.56f);
                dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
                dMain.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
                dMain.maxParticles = 28;
                dMain.startColor = new Color(0.75f, 0.80f, 0.78f, 0.48f);
                var dEmit = carDustVfx.emission;
                dEmit.rateOverTime = 0f;
                var dShape = carDustVfx.shape;
                dShape.shapeType = ParticleSystemShapeType.Box;
                dShape.scale = new Vector3(1.6f, 0.25f, 0.25f);
                var dVel = carDustVfx.velocityOverLifetime;
                dVel.enabled = true;
                dVel.space = ParticleSystemSimulationSpace.Local;
                dVel.x = new ParticleSystem.MinMaxCurve(0f);
                dVel.y = new ParticleSystem.MinMaxCurve(1.1f);
                dVel.z = new ParticleSystem.MinMaxCurve(-2.4f);
                var dSize = carDustVfx.sizeOverLifetime;
                dSize.enabled = true;
                dSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.45f));
                var dCol = carDustVfx.colorOverLifetime;
                dCol.enabled = true;
                var dustGrad = new Gradient();
                dustGrad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) });
                dCol.color = dustGrad;
                var dRend = dustGo.GetComponent<ParticleSystemRenderer>();
                dRend.sharedMaterial = vfxDustMat;
                dRend.shadowCastingMode = ShadowCastingMode.Off;
                dRend.receiveShadows = false;
            }

            // 2) Pooled Native HDR Star Burst VFX for letter pickups (+1), milestones & victory!
            // ZERO gravity + gentle upward float + velocity drag + playful 2D spin so sparkles shimmer cleanly inside the page!
            var burstGo = new GameObject("C2_BurstVFX");
            burstGo.transform.SetParent(worldRoot, false);
            burstVfx = burstGo.AddComponent<ParticleSystem>();
            var bMain = burstVfx.main;
            bMain.loop = false;
            bMain.playOnAwake = false;
            bMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
            bMain.customSimulationSpace = worldRoot;
            bMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
            bMain.startLifetime = new ParticleSystem.MinMaxCurve(0.46f, 0.78f);
            bMain.startSpeed = new ParticleSystem.MinMaxCurve(4.2f, 7.8f);
            bMain.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.92f);
            bMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            bMain.gravityModifier = 0f;
            bMain.maxParticles = 140;
            var starGrad = new Gradient();
            starGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.45f, 1.18f, 0.30f), 0f),
                    new GradientColorKey(new Color(1.45f, 1.40f, 0.95f), 0.38f),
                    new GradientColorKey(new Color(0.60f, 1.38f, 1.48f), 0.72f),
                    new GradientColorKey(new Color(1.42f, 0.78f, 1.05f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            bMain.startColor = new ParticleSystem.MinMaxGradient(starGrad) { mode = ParticleSystemGradientMode.RandomColor };
            var bEmit = burstVfx.emission;
            bEmit.rateOverTime = 0f;
            var bShape = burstVfx.shape;
            bShape.shapeType = ParticleSystemShapeType.Hemisphere;
            bShape.radius = 0.85f;
            var bVel = burstVfx.velocityOverLifetime;
            bVel.enabled = true;
            bVel.space = ParticleSystemSimulationSpace.Local;
            bVel.x = new ParticleSystem.MinMaxCurve(0f);
            bVel.y = new ParticleSystem.MinMaxCurve(2.2f);
            bVel.z = new ParticleSystem.MinMaxCurve(0f);
            var bLimit = burstVfx.limitVelocityOverLifetime;
            bLimit.enabled = true;
            bLimit.limit = 1.65f;
            bLimit.dampen = 0.16f;
            var bRot = burstVfx.rotationOverLifetime;
            bRot.enabled = true;
            bRot.z = new ParticleSystem.MinMaxCurve(-3.8f, 3.8f);
            var bSize = burstVfx.sizeOverLifetime;
            bSize.enabled = true;
            var popCurve = new AnimationCurve(
                new Keyframe(0f, 0.15f),
                new Keyframe(0.18f, 1.20f),
                new Keyframe(0.55f, 0.85f),
                new Keyframe(1f, 0f));
            bSize.size = new ParticleSystem.MinMaxCurve(1f, popCurve);
            var bCol = burstVfx.colorOverLifetime;
            bCol.enabled = true;
            var burstFade = new Gradient();
            burstFade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.68f), new GradientAlphaKey(0f, 1f) });
            bCol.color = burstFade;
            var bRend = burstGo.GetComponent<ParticleSystemRenderer>();
            bRend.sharedMaterial = vfxStarMat;
            bRend.shadowCastingMode = ShadowCastingMode.Off;
            bRend.receiveShadows = false;

            // 3) Soft Rising Studio Ghibli Light Orbs (dreamy warm golden/aqua bokeh motes on every pickup & celebration!)
            if (vfxOrbMat)
            {
                var orbGo = new GameObject("C2_GlowMoteVFX");
                orbGo.transform.SetParent(worldRoot, false);
                glowMoteVfx = orbGo.AddComponent<ParticleSystem>();
                var oMain = glowMoteVfx.main;
                oMain.loop = false;
                oMain.playOnAwake = false;
                oMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
                oMain.customSimulationSpace = worldRoot;
                oMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
                oMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.82f);
                oMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.4f);
                oMain.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
                oMain.gravityModifier = 0f;
                oMain.maxParticles = 96;
                oMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.38f, 1.14f, 0.45f, 0.85f),
                    new Color(0.68f, 1.32f, 1.38f, 0.80f));
                var oEmit = glowMoteVfx.emission;
                oEmit.rateOverTime = 0f;
                var oShape = glowMoteVfx.shape;
                oShape.shapeType = ParticleSystemShapeType.Sphere;
                oShape.radius = 0.75f;
                var oVel = glowMoteVfx.velocityOverLifetime;
                oVel.enabled = true;
                oVel.space = ParticleSystemSimulationSpace.Local;
                oVel.x = new ParticleSystem.MinMaxCurve(0f);
                oVel.y = new ParticleSystem.MinMaxCurve(2.4f);
                oVel.z = new ParticleSystem.MinMaxCurve(0f);
                var oLimit = glowMoteVfx.limitVelocityOverLifetime;
                oLimit.enabled = true;
                oLimit.limit = 0.65f;
                oLimit.dampen = 0.30f;
                var oSize = glowMoteVfx.sizeOverLifetime;
                oSize.enabled = true;
                oSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.2f), new Keyframe(0.25f, 1.0f), new Keyframe(1f, 0f)));
                var oCol = glowMoteVfx.colorOverLifetime;
                oCol.enabled = true;
                oCol.color = burstFade;
                var oRend = orbGo.GetComponent<ParticleSystemRenderer>();
                oRend.sharedMaterial = vfxOrbMat;
                oRend.shadowCastingMode = ShadowCastingMode.Off;
                oRend.receiveShadows = false;
            }

            // 4) Festive Tumbling Storybook Confetti Petals (milestones 3-6-9 & grand 10/10 victory celebration!)
            if (vfxConfettiMat)
            {
                var confGo = new GameObject("C2_ConfettiVFX");
                confGo.transform.SetParent(worldRoot, false);
                confettiVfx = confGo.AddComponent<ParticleSystem>();
                var cMain = confettiVfx.main;
                cMain.loop = false;
                cMain.playOnAwake = false;
                cMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
                cMain.customSimulationSpace = worldRoot;
                cMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
                cMain.startLifetime = new ParticleSystem.MinMaxCurve(0.90f, 1.50f);
                cMain.startSpeed = new ParticleSystem.MinMaxCurve(5.2f, 9.6f);
                cMain.startSize = new ParticleSystem.MinMaxCurve(0.36f, 0.66f);
                cMain.startRotation3D = true;
                cMain.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                cMain.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                cMain.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                cMain.gravityModifier = 0f;
                cMain.maxParticles = 180;
                var confGrad = new Gradient();
                confGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.00f, 0.82f, 0.24f), 0.00f),
                        new GradientColorKey(new Color(1.00f, 0.42f, 0.54f), 0.22f),
                        new GradientColorKey(new Color(0.32f, 0.78f, 1.00f), 0.45f),
                        new GradientColorKey(new Color(0.36f, 0.86f, 0.56f), 0.68f),
                        new GradientColorKey(new Color(0.75f, 0.52f, 1.00f), 0.85f),
                        new GradientColorKey(new Color(1.00f, 0.97f, 0.86f), 1.00f)
                    },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                cMain.startColor = new ParticleSystem.MinMaxGradient(confGrad) { mode = ParticleSystemGradientMode.RandomColor };
                var cEmit = confettiVfx.emission;
                cEmit.rateOverTime = 0f;
                var cShape = confettiVfx.shape;
                cShape.shapeType = ParticleSystemShapeType.Cone;
                cShape.angle = 68f;
                cShape.radius = 1.05f;
                cShape.rotation = new Vector3(-90f, 0f, 0f);
                var cVel = confettiVfx.velocityOverLifetime;
                cVel.enabled = true;
                cVel.space = ParticleSystemSimulationSpace.Local;
                cVel.x = new ParticleSystem.MinMaxCurve(0f);
                cVel.y = new ParticleSystem.MinMaxCurve(1.4f);
                cVel.z = new ParticleSystem.MinMaxCurve(0f);
                var cLimit = confettiVfx.limitVelocityOverLifetime;
                cLimit.enabled = true;
                cLimit.limit = 2.35f;
                cLimit.dampen = 0.16f;
                var cNoise = confettiVfx.noise;
                cNoise.enabled = true;
                cNoise.strength = 1.45f;
                cNoise.frequency = 1.8f;
                cNoise.scrollSpeed = 0.9f;
                var cRot = confettiVfx.rotationOverLifetime;
                cRot.enabled = true;
                cRot.separateAxes = true;
                cRot.x = new ParticleSystem.MinMaxCurve(-5.5f, 5.5f);
                cRot.y = new ParticleSystem.MinMaxCurve(-5.5f, 5.5f);
                cRot.z = new ParticleSystem.MinMaxCurve(-4.5f, 4.5f);
                var cSize = confettiVfx.sizeOverLifetime;
                cSize.enabled = true;
                cSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.35f), new Keyframe(0.15f, 1.0f), new Keyframe(0.75f, 0.95f), new Keyframe(1f, 0f)));
                var cCol = confettiVfx.colorOverLifetime;
                cCol.enabled = true;
                var confFade = new Gradient();
                confFade.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.72f), new GradientAlphaKey(0f, 1f) });
                cCol.color = confFade;
                var cRend = confGo.GetComponent<ParticleSystemRenderer>();
                cRend.sharedMaterial = vfxConfettiMat;
                cRend.shadowCastingMode = ShadowCastingMode.Off;
                cRend.receiveShadows = false;
            }
        }

        private ParticleSystem AttachLetterSparkleVfx(Transform parent)
        {
            if (!vfxStarMat) return null;
            var go = new GameObject("Letter_SparkleVFX");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.60f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.34f, 0.64f);
            main.maxParticles = 12;
            main.startColor = Color.Lerp(
                new Color(0.78f, 1.25f, 1.38f, 0.92f),
                new Color(1.38f, 1.12f, 0.42f, 0.95f),
                envVitality);
            var emit = ps.emission;
            emit.rateOverTime = 6f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.15f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0f)));
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = vfxStarMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            return ps;
        }

        private static Light CreateDioramaSpot(
            Transform parent,
            string lightName,
            Vector3 localPosition,
            Vector3 lookTarget,
            Color color,
            float intensity,
            float range,
            float spotAngle,
            float innerAngle,
            bool castShadows)
        {
            var go = new GameObject(lightName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.LookRotation((lookTarget - localPosition).normalized, Vector3.up);

            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = spotAngle;
            light.innerSpotAngle = innerAngle;
            light.shadows = castShadows ? LightShadows.Soft : LightShadows.None;

            var urpLight = light.GetUniversalAdditionalLightData();
            urpLight.usePipelineSettings = false;
            return light;
        }

        private void BuildShadowAndSparkleAssets()
        {
            quadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            // Dedicated always-transparent URP shader wired on prefab so Android/iOS builds NEVER strip
            // transparent variants or fall back to opaque black rectangles!
            Shader unlitShader = transparentUnlitShader
                ? transparentUnlitShader
                : Shader.Find("ARApp/Chapter2/TransparentUnlit");
            if (!unlitShader) return;

            // Soft radial contact shadow under car & obstacles, plus crisper grounding shadow under floating 3D letters
            contactShadowTex = CreateRadialShadowTexture(64);
            contactShadowMat = CreateTransparentUnlit(unlitShader, contactShadowTex, new Color(0.08f, 0.07f, 0.05f, 0.42f), (int)RenderQueue.Transparent - 5);
            letterShadowMat = CreateTransparentUnlit(unlitShader, contactShadowTex, new Color(0.10f, 0.11f, 0.16f, 0.56f), (int)RenderQueue.Transparent - 4);

            // Luminous magic pickup aura ring beneath each collectible + soft surrounding halo framing the 3D letter body!
            letterAuraRingTex = CreateAuraRingTexture(64);
            letterAuraRingMat = CreateTransparentUnlit(unlitShader, letterAuraRingTex, new Color(1.00f, 0.86f, 0.36f, 0.85f), (int)RenderQueue.Transparent - 2);
            letterBodyHaloTex = CreateLetterBodyHaloTexture(64);
            letterBodyHaloMat = CreateTransparentUnlit(unlitShader, letterBodyHaloTex, new Color(0.58f, 1.05f, 1.20f, 0.52f), (int)RenderQueue.Transparent - 1);

            // Soft rectangular ambient shadow under the diorama plinth onto the book page
            pageDropShadowTex = CreateSoftBoxShadowTexture(64);
            pageDropShadowMat = CreateTransparentUnlit(unlitShader, pageDropShadowTex, new Color(0.04f, 0.04f, 0.03f, 0.34f), (int)RenderQueue.Transparent - 12);

            sparkleTexture = CreateSparkleTexture();
            vfxOrbTex = CreateSoftOrbTexture(32);
            vfxConfettiTex = CreateConfettiPetalTexture(32);
            letterOrbitStarMat = CreateTransparentUnlit(unlitShader, sparkleTexture, new Color(1.35f, 1.25f, 0.70f, 0.98f), (int)RenderQueue.Transparent + 18);
            vfxStarMat = CreateTransparentUnlit(unlitShader, sparkleTexture, Color.white, (int)RenderQueue.Transparent + 22);
            vfxOrbMat = CreateTransparentUnlit(unlitShader, vfxOrbTex, Color.white, (int)RenderQueue.Transparent + 20);
            vfxConfettiMat = CreateTransparentUnlit(unlitShader, vfxConfettiTex, Color.white, (int)RenderQueue.Transparent + 24);
            vfxRingMat = CreateTransparentUnlit(unlitShader, letterAuraRingTex, Color.white, (int)RenderQueue.Transparent + 12);
            vfxDustMat = CreateTransparentUnlit(unlitShader, contactShadowTex, Color.white, (int)RenderQueue.Transparent - 1);
            ringPropBlock = new MaterialPropertyBlock();
            Color[] palette =
            {
                new Color32(255, 214, 111, 255),
                new Color32(172, 209, 88, 255),
                new Color32(255, 134, 174, 255),
                new Color32(107, 200, 255, 255),
                new Color32(255, 248, 224, 255)
            };
            sparkleMaterials = new Material[palette.Length];
            for (int i = 0; i < palette.Length; i++)
                sparkleMaterials[i] = CreateTransparentUnlit(unlitShader, sparkleTexture, palette[i], (int)RenderQueue.Transparent + 25);
        }

        private static Material CreateTransparentUnlit(Shader shader, Texture2D tex, Color color, int queue)
        {
            var mat = new Material(shader);
            mat.SetTexture(IdBaseMap, tex);
            mat.SetColor(IdBaseColor, color);
            mat.renderQueue = queue;
            return mat;
        }

        private static Texture2D CreateRadialShadowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(r));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateSoftBoxShadowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = Mathf.Abs((y / (float)(size - 1)) * 2f - 1f);
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs((x / (float)(size - 1)) * 2f - 1f);
                    // Rounded-rectangle SDF for silky soft drop shadow under the miniature diorama
                    float qx = Mathf.Max(0f, nx - 0.68f);
                    float qy = Mathf.Max(0f, ny - 0.68f);
                    float dist = Mathf.Sqrt(qx * qx + qy * qy) / 0.32f;
                    float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(dist));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateAuraRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    // Crisp luminous outer ring + soft inner glow halo + subtle 4-point star sparkle notches
                    float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.095f, 2f));
                    float innerGlow = Mathf.Clamp01(1f - r / 0.76f) * 0.24f;
                    float angle = Mathf.Atan2(v, u);
                    float dash = 0.78f + 0.22f * Mathf.Cos(angle * 4f);
                    float a = Mathf.Clamp01(outerRing * dash + innerGlow) * Mathf.SmoothStep(1.0f, 0.90f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateLetterBodyHaloTexture(int size)
        {
            // Silky dreamy radial glow + whisper-soft outer aura ring surrounding the 3D letter body
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float softGlow = Mathf.Exp(-r * r * 3.8f) * 0.62f;
                    float delicateRing = Mathf.Exp(-Mathf.Pow((r - 0.68f) / 0.11f, 2f)) * 0.42f;
                    float angle = Mathf.Atan2(v, u);
                    float shimmer = 0.86f + 0.14f * Mathf.Cos(angle * 6f);
                    float a = Mathf.Clamp01(softGlow + delicateRing * shimmer) * Mathf.SmoothStep(1.0f, 0.82f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateSparkleTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float star = Mathf.Pow(Mathf.Abs(u), 0.55f) + Mathf.Pow(Mathf.Abs(v), 0.55f);
                    float a = Mathf.Clamp01(1f - star * 0.88f) + Mathf.Clamp01(1f - r * 1.9f) * 0.55f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateSoftOrbTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Exp(-r * r * 6.5f);
                    float halo = Mathf.Exp(-r * r * 2.2f) * 0.55f;
                    float a = Mathf.Clamp01(core + halo) * Mathf.SmoothStep(1f, 0.85f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateConfettiPetalTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Soft rounded ribbon-petal silhouette (taller than wide, crisp antialiased edge)
                    float u = Mathf.Abs((x - half) / half) / 0.52f;
                    float v = Mathf.Abs((y - half) / half) / 0.86f;
                    float d = Mathf.Pow(u, 2.4f) + Mathf.Pow(v, 2.4f);
                    float a = Mathf.SmoothStep(1.05f, 0.72f, d);
                    float sheen = 0.88f + 0.12f * (1f - v);
                    pixels[y * size + x] = new Color(sheen, sheen, sheen, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void BuildDioramaPlinth()
        {
            // Thin grounding base strictly UNDERNEATH Road_Grass's lowest surface (0.0086 - 0.0074 = 0.0012m)
            // so the bright painted grass meadow shines 100% unobstructed under all grass blades & wildflowers!
            const float plinthH = 0.0010f;
            var plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "Diorama_EarthPlinth";
            plinth.transform.SetParent(Stage, false);
            plinth.transform.localPosition = new Vector3(0f, plinthH * 0.5f, 0f);
            plinth.transform.localScale = new Vector3(ClipHalfMetersX * 2f - 0.0008f, plinthH, ClipHalfMetersZ * 2f - 0.0008f);
            var col = plinth.GetComponent<Collider>();
            if (col) Destroy(col);

            Shader plinthShader = dioramaClipShader ? dioramaClipShader : Shader.Find("ARApp/Chapter2/DioramaClipLit");
            if (plinthShader)
            {
                plinthMat = new Material(plinthShader);
                plinthMat.SetColor(IdBaseColor, new Color(0.28f, 0.22f, 0.16f, 1f));
                plinthMat.SetFloat(IdUseClip, 0f);
                plinthMat.SetFloat(IdFogAmount, 0f);
                var mr = plinth.GetComponent<MeshRenderer>();
                if (mr)
                {
                    mr.sharedMaterial = plinthMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                }
            }

            // Soft ambient drop shadow right on the book page under the diorama plinth
            if (quadMesh && pageDropShadowMat)
            {
                var drop = new GameObject("Diorama_PageDropShadow");
                drop.transform.SetParent(Stage, false);
                drop.transform.localPosition = new Vector3(0.003f, 0.0003f, -0.002f);
                drop.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                drop.transform.localScale = new Vector3(ClipHalfMetersX * 2f + 0.018f, ClipHalfMetersZ * 2f + 0.018f, 1f);
                drop.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                var mr = drop.AddComponent<MeshRenderer>();
                mr.sharedMaterial = pageDropShadowMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        private Transform CreateContactShadow(Transform parent, string name, float width, float length, float y)
        {
            if (!quadMesh || !contactShadowMat) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(width, length, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = contactShadowMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private Material CreateGhibliCelMaterial(Material src, bool clipToPage, bool isCar = false, bool isDoldrumsTree = false, bool isLetter = false, bool isObstacle = false)
        {
            Shader celShader = dioramaClipShader ? dioramaClipShader : Shader.Find("ARApp/Chapter2/DioramaClipLit");
            if (!celShader || !src) return src ? new Material(src) : null;

            var m = new Material(celShader) { name = src.name + "_GhibliCel" };
            if (src.HasProperty(IdBaseMap))
                m.SetTexture(IdBaseMap, src.GetTexture(IdBaseMap));

            string n = src.name;
            Color baseCol = src.HasProperty(IdBaseColor) ? src.GetColor(IdBaseColor) : Color.white;
            // Default Doldrums (Enchanted Twilight) misty slate-olive tint
            Color doldrumsTint = new Color(0.26f, 0.32f, 0.25f).gamma;
            float topStrength = 0f;
            float topSoftness = 0f;
            Color topCol = Color.green;
            float grassTip = 0f;
            float ambientFloor = isCar ? 0.26f : 0.12f;
            float celSoftness = 0.30f;
            Color rimColor = new Color(1.00f, 0.96f, 0.84f);
            float rimStrength = 0f;
            float rimPower = 2.8f;
            bool isRoadDirt = false;
            bool isFlora = false;
            bool doubleSided = false;

            if (isObstacle)
            {
                // Natural Studio Ghibli roadside obstacles (boulders, stumps, fallen logs, overgrown bushes & red flower clumps)
                // Harmonized with both forest banks — clearly grounded with dark contact shadow vs glowing floating letters!
                if (n == "Prop_Rock")
                {
                    baseCol = new Color(0.36f, 0.34f, 0.30f).gamma;
                    topCol = new Color(0.26f, 0.42f, 0.12f).gamma;
                    topStrength = 0.72f;
                    doldrumsTint = new Color(0.24f, 0.29f, 0.31f).gamma;
                }
                else if (n == "Prop_Bark")
                {
                    baseCol = new Color(0.26f, 0.11f, 0.045f).gamma;
                    doldrumsTint = new Color(0.20f, 0.22f, 0.24f).gamma;
                }
                else if (n == "Prop_WoodCut")
                {
                    baseCol = new Color(0.86f, 0.62f, 0.34f).gamma;
                    doldrumsTint = new Color(0.28f, 0.30f, 0.26f).gamma;
                }
                else if (n == "Prop_Bush")
                {
                    baseCol = new Color(0.068f, 0.315f, 0.085f).gamma;
                    topCol = new Color(0.265f, 0.560f, 0.088f).gamma;
                    topStrength = 0.88f;
                    doldrumsTint = new Color(0.17f, 0.25f, 0.15f).gamma;
                }
                else if (n == "Prop_FlowerRed")
                {
                    baseCol = new Color(0.86f, 0.08f, 0.07f).gamma;
                    doldrumsTint = new Color(0.28f, 0.26f, 0.34f).gamma;
                }
                else
                {
                    baseCol = new Color(0.30f, 0.26f, 0.22f).gamma;
                }
                ambientFloor = 0.13f;
                celSoftness = 0.26f;
                rimColor = new Color(0.90f, 0.88f, 0.74f);
                rimStrength = 0.16f;
                rimPower = 3.3f;
            }
            else if (isLetter)
            {
                // Rich jewel-toned storybook letter palette: high saturation & deep contrast so letters pop unmistakably
                // on BOTH Map 1's twilight slate road AND Map 2's bright sunlit cream road!
                if (n == "Toon_Vang") baseCol = new Color(0.96f, 0.64f, 0.05f);
                else if (n == "Toon_DaoCam") baseCol = new Color(0.95f, 0.38f, 0.12f);
                else if (n == "Toon_Hong") baseCol = new Color(0.90f, 0.22f, 0.48f);
                else if (n == "Toon_SanHo") baseCol = new Color(0.88f, 0.20f, 0.24f);
                else if (n == "Toon_XanhTroi") baseCol = new Color(0.14f, 0.52f, 0.94f);
                else if (n == "Toon_BacHa") baseCol = new Color(0.10f, 0.68f, 0.48f);
                else if (n == "Toon_Tim") baseCol = new Color(0.46f, 0.28f, 0.90f);
                else
                {
                    Color.RGBToHSV(baseCol, out float h, out float s, out float vCol);
                    baseCol = Color.HSVToRGB(h, Mathf.Clamp01(Mathf.Max(0.75f, s * 1.55f)), Mathf.Clamp(vCol * 0.88f, 0.65f, 0.88f));
                }
                ambientFloor = 0.22f;
                celSoftness = 0.32f;
                // Crisp subtle dark storybook ink-rim (updated dynamically in ApplyEnvironmentMood) gives 3D readability on bright roads!
                rimColor = new Color(0.32f, 0.26f, 0.42f);
                rimStrength = -0.42f;
                rimPower = 2.6f;
            }
            else if (isDoldrumsTree || n.StartsWith("CayXoan", StringComparison.Ordinal))
            {
                if (n.Contains("Canopy") || n.Contains("Leaf") || n.Contains("Moss"))
                {
                    // Lush moody Studio Ghibli twilight sage-teal canopy puffs with soft olive top highlight
                    baseCol = new Color(0.13f, 0.24f, 0.19f).gamma;
                    topCol = new Color(0.26f, 0.41f, 0.24f).gamma;
                    topStrength = 0.68f;
                    topSoftness = 0.62f;
                    ambientFloor = 0.18f;
                    celSoftness = 0.30f;
                    rimColor = new Color(0.68f, 0.90f, 0.92f);
                    rimStrength = 0.24f;
                    rimPower = 3.1f;
                }
                else
                {
                    // Rich dark twilight espresso-indigo gnarled bark: pops crisply against the misty olive floor!
                    baseCol = new Color(0.15f, 0.13f, 0.19f).gamma;
                    topCol = new Color(0.20f, 0.29f, 0.16f).gamma;
                    topStrength = 0.24f;
                    topSoftness = 0.78f;
                    ambientFloor = 0.14f;
                    celSoftness = 0.28f;
                    rimColor = new Color(0.62f, 0.84f, 0.95f);
                    rimStrength = 0.24f;
                    rimPower = 3.2f;
                }
            }
            else if (n == "Road_Dirt")
            {
                baseCol = Color.white;
                // Atmospheric twilight slate-sage road in Map 1: clean contrast vs darker moss sides and jewel letters
                doldrumsTint = new Color(0.37f, 0.42f, 0.41f).gamma;
                ambientFloor = 0f;
                isRoadDirt = true;
            }
            else if (n == "Road_Grass")
            {
                baseCol = Color.white;
                // Rich twilight forest moss on both sides in Map 1
                doldrumsTint = new Color(0.17f, 0.25f, 0.13f).gamma;
                ambientFloor = 0f;
            }
            else if (n == "Road_GrassBlade")
            {
                baseCol = Color.white;
                grassTip = 1f; // Sunlit UV2 tip gradient in Map 2
                // Keep 3D grass blades visible at 0/10 in moody twilight olive-sage so Map 1 banks feel lush & grounded!
                doldrumsTint = new Color(0.21f, 0.30f, 0.14f).gamma;
                ambientFloor = 0.08f;
                isFlora = false;
                doubleSided = true;
            }
            else if (n == "Road_Bank")
            {
                baseCol = new Color(0.434f, 0.231f, 0.102f).gamma;
                doldrumsTint = new Color(0.12f, 0.16f, 0.09f).gamma;
                ambientFloor = 0f;
            }
            else if (n == "Prop_Rock")
            {
                baseCol = new Color(0.55f, 0.53f, 0.45f).gamma;
                topCol = new Color(0.314f, 0.565f, 0.068f).gamma;
                topStrength = 1.0f;
                doldrumsTint = new Color(0.26f, 0.31f, 0.32f).gamma;
                ambientFloor = 0.10f;
                celSoftness = 0.24f;
                rimColor = new Color(0.78f, 0.88f, 0.96f);
                rimStrength = 0.20f;
                rimPower = 3.4f;
            }
            else if (n == "Prop_Bush")
            {
                baseCol = new Color(0.072f, 0.335f, 0.088f).gamma;
                topCol = new Color(0.290f, 0.600f, 0.085f).gamma;
                topStrength = 0.92f;
                doldrumsTint = new Color(0.18f, 0.25f, 0.14f).gamma;
                ambientFloor = 0.18f;
                rimColor = new Color(0.95f, 0.96f, 0.62f);
                rimStrength = 0.24f;
                rimPower = 2.8f;
            }
            else if (n == "Prop_Fern")
            {
                baseCol = new Color(0.055f, 0.305f, 0.086f).gamma;
                doldrumsTint = new Color(0.18f, 0.25f, 0.14f).gamma;
                ambientFloor = 0.16f;
                rimColor = new Color(0.88f, 0.96f, 0.58f);
                rimStrength = 0.20f;
                doubleSided = true;
            }
            else if (n == "Prop_BigLeaf")
            {
                // Exact Chuong2.blend Prop_BigLeaf linear RGB (0.027, 0.195, 0.098) -> .gamma!
                baseCol = new Color(0.027f, 0.195f, 0.098f).gamma;
                topCol = new Color(0.110f, 0.340f, 0.115f).gamma;
                topStrength = 0.55f;
                doldrumsTint = new Color(0.14f, 0.22f, 0.14f).gamma;
                ambientFloor = 0.16f;
                rimColor = new Color(0.82f, 0.96f, 0.62f);
                rimStrength = 0.18f;
                doubleSided = true;
            }
            else if (n == "Prop_Bark")
            {
                baseCol = new Color(0.295f, 0.072f, 0.036f).gamma;
                doldrumsTint = new Color(0.20f, 0.23f, 0.24f).gamma;
                ambientFloor = 0.14f;
                rimColor = new Color(1.00f, 0.84f, 0.58f);
                rimStrength = 0.18f;
                rimPower = 3.2f;
            }
            else if (n == "Prop_WoodCut")
            {
                baseCol = new Color(0.82f, 0.55f, 0.28f).gamma;
                doldrumsTint = new Color(0.26f, 0.29f, 0.24f).gamma;
                ambientFloor = 0.16f;
                rimColor = new Color(1.00f, 0.90f, 0.72f);
                rimStrength = 0.20f;
            }
            else if (n == "Prop_FlowerRed")
            {
                baseCol = new Color(0.85f, 0.06f, 0.05f).gamma;
                doldrumsTint = new Color(0.26f, 0.27f, 0.33f).gamma;
            }
            else if (n == "Flower_White")
            {
                baseCol = new Color(0.98f, 0.96f, 0.88f).gamma;
                doldrumsTint = new Color(0.24f, 0.30f, 0.22f).gamma;
                isFlora = false;
            }
            else if (n == "Flower_Pink")
            {
                baseCol = new Color(0.95f, 0.66f, 0.06f).gamma;
                doldrumsTint = new Color(0.24f, 0.30f, 0.20f).gamma;
                isFlora = false;
            }
            else if (n == "Flower_Lilac")
            {
                baseCol = new Color(0.95f, 0.42f, 0.58f).gamma;
                doldrumsTint = new Color(0.25f, 0.28f, 0.26f).gamma;
                isFlora = false;
            }
            else if (n == "Flower_Center")
            {
                baseCol = new Color(0.92f, 0.42f, 0.05f).gamma;
                doldrumsTint = new Color(0.22f, 0.28f, 0.18f).gamma;
                isFlora = false;
            }
            else if (n == "Flower_Stem")
            {
                baseCol = new Color(0.12f, 0.34f, 0.05f).gamma;
                doldrumsTint = new Color(0.18f, 0.26f, 0.14f).gamma;
                isFlora = false;
            }
            else if (n.StartsWith("tripo_", StringComparison.Ordinal) || n == "Xe_Milo_Cel")
            {
                baseCol = Color.white;
                // Swap raw orange-trunk Tripo Pine texture with our baked exact Blender Ghibli chocolate-brown + emerald texture!
                if (!isCar && n.StartsWith("tripo_6f547559", StringComparison.Ordinal) && pineGhibliDiffuse)
                {
                    m.SetTexture(IdBaseMap, pineGhibliDiffuse);
                    doldrumsTint = new Color(0.25f, 0.38f, 0.35f).gamma;
                    ambientFloor = 0.16f;
                    celSoftness = 0.30f;
                    rimColor = new Color(0.95f, 0.96f, 0.68f);
                    rimStrength = 0.20f;
                    rimPower = 2.9f;
                    doubleSided = true;
                }
                else
                {
                    doldrumsTint = new Color(0.82f, 0.86f, 0.88f).gamma;
                    ambientFloor = 0.28f;
                    celSoftness = 0.34f;
                    rimColor = new Color(1.00f, 0.96f, 0.82f);
                    rimStrength = 0.30f;
                    rimPower = 2.9f;
                }
            }
            else if (n.Contains("Pine") || n.Contains("Leaf") || n.Contains("Foliage"))
            {
                rimColor = new Color(0.98f, 0.95f, 0.62f);
                rimStrength = 0.26f;
                rimPower = 2.7f;
            }

            m.SetColor(IdBaseColor, baseCol);
            m.SetColor(IdDoldrumsTint, doldrumsTint);
            m.SetFloat(IdFloraHide, isFlora ? 1f : 0f);
            m.SetColor(IdTopColor, topCol);
            m.SetFloat(IdTopStrength, topStrength);
            m.SetFloat(IdTopSoftness, topSoftness);
            m.SetFloat(IdGrassTipGrad, grassTip);
            m.SetFloat(IdAmbientFloor, ambientFloor);
            m.SetFloat(IdCelSoftness, celSoftness);
            m.SetColor(IdRimColor, rimColor);
            m.SetFloat(IdRimStrength, rimStrength);
            m.SetFloat(IdRimPower, rimPower);
            m.SetFloat(IdUseClip, clipToPage ? 1f : 0f);
            m.SetFloat(IdCull, doubleSided ? (float)CullMode.Off : (float)CullMode.Back);
            m.SetColor(IdShadowTint, isLetter
                ? new Color(0.68f, 0.72f, 0.86f)
                : isCar
                    ? new Color(0.600f, 0.670f, 0.780f).gamma
                    : new Color(0.360f, 0.550f, 0.760f).gamma);
            m.SetColor(IdSunTint, new Color(1.02f, 1.00f, 0.94f));

            runtimeRoadMaterials.Add(m);
            if (isCar) carCelMaterials.Add(m);
            else if (isObstacle) obstacleCelMaterials.Add(m);
            else if (isLetter) letterCelMaterials.Add(m);
            else if (isDoldrumsTree) doldrumsTreeMaterials.Add(m);
            else if (isRoadDirt) roadDirtMaterials.Add(m);
            else celMoodMaterials.Add(m);
            if (isFlora) floraMaterials.Add(m);
            return m;
        }

        private void ApplyGhibliCelToHierarchy(GameObject root, Dictionary<string, Material> cache, bool isCar = false, bool isDoldrumsTree = false, bool isLetter = false, bool isObstacle = false)
        {
            foreach (var mr in root.GetComponentsInChildren<Renderer>(true))
            {
                var orig = mr.sharedMaterials;
                var mapped = new Material[orig.Length];
                for (int i = 0; i < orig.Length; i++)
                {
                    var src = orig[i];
                    if (!src) continue;
                    string key = (isCar ? "CAR_" : isObstacle ? "OBS_" : isLetter ? "LET_" : isDoldrumsTree ? "DOLDRUMS_" : "PROP_") + src.name;
                    if (!cache.TryGetValue(key, out var cm))
                    {
                        cm = CreateGhibliCelMaterial(src, clipToPage: false, isCar: isCar, isDoldrumsTree: isDoldrumsTree, isLetter: isLetter, isObstacle: isObstacle);
                        cache[key] = cm;
                    }
                    mapped[i] = cm;
                }
                mr.sharedMaterials = mapped;
            }
        }

        private void BuildPrototypes()
        {
            prototypePoolRoot = new GameObject("Prototypes");
            prototypePoolRoot.transform.SetParent(worldRoot, false);
            prototypePoolRoot.SetActive(false);

            if (lettersModelAsset)
            {
                var inst = Instantiate(lettersModelAsset, prototypePoolRoot.transform, false);
                var letterMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
                ApplyGhibliCelToHierarchy(inst, letterMatCache, isCar: false, isDoldrumsTree: false, isLetter: true);
                Transform jProto = null;
                foreach (Transform ch in inst.transform)
                {
                    // Storyboard rule: ONLY collect letter 'J' and digits '0'..'9'!
                    if (ch.name == "Chu_J")
                    {
                        jProto = ch;
                        letterPrototypes.Add(ch);
                        letterPrototypeChars.Add('J');
                    }
                    else if (ch.name.StartsWith("So_", StringComparison.Ordinal) && ch.name.Length >= 4)
                    {
                        letterPrototypes.Add(ch);
                        letterPrototypeChars.Add(ch.name[3]);
                    }
                }
                // Give signature letter 'J' extra weight (~25% spawn share alongside digits 0-9) so kids see J often!
                if (jProto != null)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        letterPrototypes.Add(jProto);
                        letterPrototypeChars.Add('J');
                    }
                }
            }

            if (propsModelAsset)
            {
                var inst = Instantiate(propsModelAsset, prototypePoolRoot.transform, false);
                var propMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
                ApplyGhibliCelToHierarchy(inst, propMatCache, isCar: false);

                // Road obstacles drawn directly from the cohesive roadside forest props (boulders, stumps, fallen logs, overgrown bushes & flower clumps)!
                var obsInst = Instantiate(propsModelAsset, prototypePoolRoot.transform, false);
                obsInst.name = "RoadObstaclePrototypes";
                var obsMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
                ApplyGhibliCelToHierarchy(obsInst, obsMatCache, isObstacle: true);
                foreach (Transform ch in obsInst.transform)
                {
                    string n = ch.name;
                    if (n.Contains("Rock_A") || n.Contains("Rock_B") || n.Contains("Rock_C") || n.Contains("Rock_E")
                        || n.Contains("Stump_A") || n.Contains("Stump_B")
                        || n.Contains("Log_A") || n.Contains("Log_B")
                        || n.Contains("Bush_A") || n.Contains("Bush_B") || n.Contains("FlowerBush"))
                    {
                        obstaclePrototypes.Add(ch);
                    }
                }

                foreach (Transform ch in inst.transform)
                {
                    string n = ch.name;
                    if (n.Contains("Rock_A") || n.Contains("Rock_B") || n.Contains("Rock_C") || n.Contains("Rock_E"))
                    {
                        vergeRockPrototypes.Add(ch);
                    }
                    else if (n.Contains("Stump_B") || n.Contains("Stump_A"))
                    {
                        vergeStumpPrototypes.Add(ch);
                    }
                    else if (n.Contains("Pine"))
                    {
                        treePrototypes.Add(ch);
                        var mf = ch.GetComponent<MeshFilter>();
                        float w = mf && mf.sharedMesh
                            ? Mathf.Max(mf.sharedMesh.bounds.size.x * ch.localScale.x, mf.sharedMesh.bounds.size.y * ch.localScale.y)
                            : 4.5f;
                        // Match Chuong2.blend grand cathedral pine proportions (~4.2m wide, 12-16m tall!) casting long pointed shadows across the road!
                        treeNormScales.Add(4.20f / Mathf.Max(1.0f, w));
                    }
                    else if (n.Contains("FlowerBush"))
                    {
                        flowerBushPrototypes.Add(ch);
                    }
                    else if (n.Contains("Fern") || n.Contains("BigLeaf"))
                    {
                        fernBigLeafPrototypes.Add(ch);
                    }
                    else if (n.Contains("Bush"))
                    {
                        bushPrototypes.Add(ch);
                        var mf = ch.GetComponent<MeshFilter>();
                        float w = mf && mf.sharedMesh
                            ? Mathf.Max(mf.sharedMesh.bounds.size.x * ch.localScale.x, mf.sharedMesh.bounds.size.y * ch.localScale.y)
                            : 2.2f;
                        bushNormScales.Add(2.75f / Mathf.Max(0.5f, w));
                    }
                }
            }

            if (doldrumsTreesAsset)
            {
                var inst = Instantiate(doldrumsTreesAsset, prototypePoolRoot.transform, false);
                var doldrumsMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
                ApplyGhibliCelToHierarchy(inst, doldrumsMatCache, isCar: false, isDoldrumsTree: true);
                foreach (Transform ch in inst.transform)
                {
                    var mf = ch.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh) continue;
                    // Use all 5 sculpted Studio Ghibli CayXoan trees (gnarled trunks + spiral limbs + scalloped sage canopies)
                    var b = mf.sharedMesh.bounds;
                    float w = Mathf.Max(b.size.x * ch.localScale.x, b.size.y * ch.localScale.y);
                    float normScale = 4.65f / Mathf.Max(1.0f, w);
                    doldrumsTreePrototypes.Add(ch);
                    doldrumsTreeLeanDegs.Add(0f);
                    doldrumsTreeNormScales.Add(normScale);
                }
            }
        }

        private void BuildScrollingRoadBelt()
        {
            roadSegments.Clear();
            if (!roadModelAsset) return;

            var roadSource = Instantiate(roadModelAsset, prototypePoolRoot.transform, false);
            Transform segA = roadSource.transform.Find("Road_Straight_Mesh");
            Transform segB = roadSource.transform.Find("Road_Straight_B_Mesh") ?? segA;
            if (!segA) return;

            // Map every unique road material BY NAME into our exact Blender Ghibli Cel clipped shader!
            var clippedByName = new Dictionary<string, Material>(StringComparer.Ordinal);
            Transform[] templates = segB != segA ? new[] { segA, segB } : new[] { segA };
            for (int t = 0; t < templates.Length; t++)
            {
                var tmr = templates[t].GetComponent<MeshRenderer>();
                if (!tmr) continue;
                var srcMats = tmr.sharedMaterials;
                for (int i = 0; i < srcMats.Length; i++)
                {
                    var src = srcMats[i];
                    if (!src || clippedByName.ContainsKey(src.name)) continue;
                    clippedByName[src.name] = CreateGhibliCelMaterial(src, clipToPage: true, isCar: false);
                }
            }

            // Spawn 3 seamless 20m-long 3D road segments so every grass blade, flower, bank, and dirt grain physically scrolls!
            for (int i = 0; i < SegmentCount; i++)
            {
                Transform proto = (i % 2 == 0) ? segA : segB;
                var segGo = Instantiate(proto.gameObject, roadBeltRoot, false);
                segGo.name = "RoadSegment_" + i;
                float z = (i - 1) * SegmentLength; // -20, 0, +20
                segGo.transform.localPosition = new Vector3(0f, 0f, z);
                // Keep 1:1 natural mesh proportions (no stretching grass blades!)
                segGo.transform.localScale = new Vector3(1.01f, 1.0f, 1.0f);

                var mr = segGo.GetComponent<MeshRenderer>();
                if (mr)
                {
                    var orig = mr.sharedMaterials;
                    var mapped = new Material[orig.Length];
                    for (int s = 0; s < orig.Length; s++)
                        mapped[s] = (orig[s] && clippedByName.TryGetValue(orig[s].name, out var cm)) ? cm : orig[s];
                    mr.sharedMaterials = mapped;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                }

                roadSegments.Add(new RoadSegment { Transform = segGo.transform, Z = z });
            }

            UpdateClipBounds();
        }

        private void UpdateClipBounds()
        {
            if (!worldRoot || runtimeRoadMaterials.Count == 0) return;
            Vector4 center = worldRoot.position;
            Vector4 right = worldRoot.right;
            Vector4 forward = worldRoot.forward;
            float farFade = Mathf.Lerp(0.110f, 0.048f, envVitality);
            Vector4 halfSize = new Vector4(ClipHalfMetersX, ClipHalfMetersZ, farFade, 0.008f);

            for (int i = 0; i < runtimeRoadMaterials.Count; i++)
            {
                var m = runtimeRoadMaterials[i];
                if (!m) continue;
                m.SetVector(IdClipCenter, center);
                m.SetVector(IdClipRight, right);
                m.SetVector(IdClipForward, forward);
                m.SetVector(IdClipHalfSize, halfSize);
            }
        }

        private void BuildRoadsideForestPool()
        {
            roadsideProps.Clear();
            var rng = new System.Random(202604);
            const float span = PageHalfZ * 2f;

            // Full Cohesive Chuong2.blend Studio Ghibli Forest Across ALL Milestones (0/10 -> 3/10 -> 6/10 -> 9/10):
            //   - Uses the exact rich 9/10 Ghibli Pine + Bush + FlowerBush + Fern/BigLeaf + Mossy Boulder composition
            //     from frame 1, transforming smoothly in lighting, color palette, shadow warmth, and atmosphere across tiers!
            const int treePerSide = 6;
            float treeStep = span / treePerSide; // ~3.85m (exact Chuong2.blend Showcase_Trees density!)

            for (int sideIdx = 0; sideIdx < 2; sideIdx++)
            {
                int side = (sideIdx == 0) ? -1 : 1;
                float sidePhase = (sideIdx == 0) ? 0.0f : (treeStep * 0.48f);

                for (int s = 0; s < treePerSide; s++)
                {
                    float z = -PageHalfZ + ((s * treeStep + sidePhase + (float)(rng.NextDouble() * 0.45 - 0.225)) % span);
                    if (z < -PageHalfZ) z += span;
                    float treeX = side * (8.10f + (float)rng.NextDouble() * 0.55f);

                    // A) Grand Blender-Scale Ghibli Pines (6/side, full height across all levels — mood transforms via lighting & palette!)
                    if (treePrototypes.Count > 0)
                    {
                        int pIdx = (s + sideIdx * 2) % treePrototypes.Count;
                        var proto = treePrototypes[pIdx];
                        float normScale = treeNormScales[pIdx];

                        var go = Instantiate(proto.gameObject, sceneryRoot, false);
                        go.name = "Pine_" + (side < 0 ? "L" : "R") + "_" + s;
                        float mul = normScale * (0.90f + (float)rng.NextDouble() * 0.24f);
                        Vector3 baseScale = proto.localScale * mul;
                        float leanX = (float)(rng.NextDouble() * 2.5 - 1.25);
                        float leanY = (float)(rng.NextDouble() * 2.5 - 1.25);
                        Quaternion baseRot = proto.localRotation * Quaternion.Euler(leanX, leanY, (float)rng.NextDouble() * 360f);
                        go.transform.localRotation = baseRot;
                        go.transform.localPosition = new Vector3(treeX, -0.20f, z);
                        go.transform.localScale = baseScale;

                        roadsideProps.Add(new RoadsideProp
                        {
                            Transform = go.transform,
                            BaseScale = baseScale,
                            BaseRotation = baseRot,
                            X = treeX,
                            Y = -0.20f,
                            Z = z,
                            UnlockTier = 0,
                            RetractAtTier = 0,
                            Stage1Scale = 0f,
                            CurrentGrow = 1f,
                            SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                            SwayAmplitude = 0.95f + (float)rng.NextDouble() * 0.55f
                        });
                    }

                    // C) Forest-Floor Understory Bushes (present in BOTH Map 1 twilight moss & Map 2 sunlit emerald!)
                    if (bushPrototypes.Count > 0)
                    {
                        int bIdx = (s + sideIdx) % bushPrototypes.Count;
                        var bProto = bushPrototypes[bIdx];
                        float bNorm = bushNormScales[bIdx];
                        float bx = side * (7.45f + (float)rng.NextDouble() * 0.90f);
                        float bz = z + (s % 2 == 0 ? 1.55f : -1.55f);
                        if (bz > PageHalfZ) bz -= span;
                        if (bz < -PageHalfZ) bz += span;
                        var bGo = Instantiate(bProto.gameObject, sceneryRoot, false);
                        bGo.name = "UnderBush_" + (side < 0 ? "L" : "R") + "_" + s;
                        Vector3 bScale = bProto.localScale * (bNorm * (0.88f + (float)rng.NextDouble() * 0.26f));
                        Quaternion bRot = bProto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                        bGo.transform.localRotation = bRot;
                        bGo.transform.localPosition = new Vector3(bx, -0.05f, bz);
                        bGo.transform.localScale = bScale;

                        roadsideProps.Add(new RoadsideProp
                        {
                            Transform = bGo.transform,
                            BaseScale = bScale,
                            BaseRotation = bRot,
                            X = bx,
                            Y = -0.05f,
                            Z = bz,
                            UnlockTier = 0,
                            RetractAtTier = 0,
                            Stage1Scale = 0f,
                            CurrentGrow = 1f,
                            SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                            SwayAmplitude = 1.1f
                        });
                    }

                    // D) CURB EDGE ACCENTS (|X| in [6.10, 6.80]) — Exact Chuong2.blend Show_edge_* & Chuong2_CayXoan.blend rhythm!
                    float edgeZ = z + treeStep * 0.50f;
                    if (edgeZ > PageHalfZ) edgeZ -= span;

                    if (s % 2 == 0 && vergeRockPrototypes.Count > 0)
                    {
                        // Big mossy curb boulder (~1.9-2.5m wide, exactly like Show_edge_rock_* in both .blend files!)
                        var rProto = vergeRockPrototypes[(s + sideIdx) % vergeRockPrototypes.Count];
                        var rMf = rProto.GetComponent<MeshFilter>();
                        float rw = rMf && rMf.sharedMesh ? Mathf.Max(rMf.sharedMesh.bounds.size.x, rMf.sharedMesh.bounds.size.y) : 2.0f;
                        float rTarget = 1.95f + (float)rng.NextDouble() * 0.55f;
                        float rMul = rTarget / Mathf.Max(0.5f, rw);
                        float rx = side * (6.25f + (float)rng.NextDouble() * 0.45f);

                        var rGo = Instantiate(rProto.gameObject, sceneryRoot, false);
                        rGo.name = "CurbRock_" + (side < 0 ? "L" : "R") + "_" + s;
                        Quaternion rRot = rProto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                        rGo.transform.localRotation = rRot;
                        rGo.transform.localPosition = new Vector3(rx, -0.05f, edgeZ);
                        rGo.transform.localScale = rProto.localScale * rMul;

                        roadsideProps.Add(new RoadsideProp
                        {
                            Transform = rGo.transform,
                            BaseScale = rProto.localScale * rMul,
                            BaseRotation = rRot,
                            X = rx,
                            Y = -0.05f,
                            Z = edgeZ,
                            UnlockTier = 0,
                            RetractAtTier = 0,
                            Stage1Scale = 0f,
                            CurrentGrow = 1f,
                            SwayPhase = 0f,
                            SwayAmplitude = 0f
                        });
                    }
                    else if (flowerBushPrototypes.Count > 0)
                    {
                        // Iconic paired flower bush clusters along the grass curb (muted twilight buds at 0/10 -> bright crimson blossoms at 9/10!)
                        var fbProto = flowerBushPrototypes[0];
                        for (int c = 0; c < 2; c++)
                        {
                            float fx = side * (6.35f + (c == 0 ? 0.0f : 0.32f) + (float)rng.NextDouble() * 0.25f);
                            float fz = edgeZ + (c == 0 ? -0.65f : 0.72f);
                            if (fz > PageHalfZ) fz -= span;
                            if (fz < -PageHalfZ) fz += span;
                            float fMul = (c == 0 ? 1.10f : 0.86f) + (float)rng.NextDouble() * 0.16f;
                            var fGo = Instantiate(fbProto.gameObject, sceneryRoot, false);
                            fGo.name = "CurbFlowerBush_" + (side < 0 ? "L" : "R") + "_" + s + "_" + c;
                            Quaternion fRot = fbProto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                            fGo.transform.localRotation = fRot;
                            fGo.transform.localPosition = new Vector3(fx, -0.04f, fz);
                            fGo.transform.localScale = fbProto.localScale * fMul;

                            roadsideProps.Add(new RoadsideProp
                            {
                                Transform = fGo.transform,
                                BaseScale = fbProto.localScale * fMul,
                                BaseRotation = fRot,
                                X = fx,
                                Y = -0.04f,
                                Z = fz,
                                UnlockTier = 0,
                                RetractAtTier = 0,
                                Stage1Scale = 0f,
                                CurrentGrow = 1f,
                                SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                                SwayAmplitude = 1.25f
                            });
                        }
                    }

                    // E) Lush Ferns & Giant BigLeaf plants tucked between pines & curb (exact Show_edge_fern_* & Show_bigleaf_*)
                    if (fernBigLeafPrototypes.Count > 0)
                    {
                        var flProto = fernBigLeafPrototypes[(s + sideIdx) % fernBigLeafPrototypes.Count];
                        var flMf = flProto.GetComponent<MeshFilter>();
                        float flW = flMf && flMf.sharedMesh ? Mathf.Max(flMf.sharedMesh.bounds.size.x, flMf.sharedMesh.bounds.size.y) : 2.2f;
                        float flTarget = 2.35f + (float)rng.NextDouble() * 0.75f;
                        float flMul = flTarget / Mathf.Max(0.5f, flW);
                        float flX = side * (6.65f + (float)rng.NextDouble() * 0.65f);
                        float flZ = z + (s % 2 == 0 ? -0.95f : 0.95f);
                        if (flZ > PageHalfZ) flZ -= span;
                        if (flZ < -PageHalfZ) flZ += span;

                        var flGo = Instantiate(flProto.gameObject, sceneryRoot, false);
                        flGo.name = "CurbFernLeaf_" + (side < 0 ? "L" : "R") + "_" + s;
                        Quaternion flRot = flProto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                        flGo.transform.localRotation = flRot;
                        flGo.transform.localPosition = new Vector3(flX, -0.03f, flZ);
                        flGo.transform.localScale = flProto.localScale * flMul;

                        roadsideProps.Add(new RoadsideProp
                        {
                            Transform = flGo.transform,
                            BaseScale = flProto.localScale * flMul,
                            BaseRotation = flRot,
                            X = flX,
                            Y = -0.03f,
                            Z = flZ,
                            UnlockTier = 0,
                            RetractAtTier = 0,
                            Stage1Scale = 0f,
                            CurrentGrow = 1f,
                            SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                            SwayAmplitude = 1.5f
                        });
                    }
                }
            }
        }

        private void BuildPlayerCar()
        {
            carPivot = new GameObject("CarPivot").transform;
            carPivot.SetParent(worldRoot, false);
            carPivot.localPosition = new Vector3(0f, 0f, CarZ);

            // Soft grounded contact shadow right on the dirt road beneath Milo's car
            carContactShadow = CreateContactShadow(carPivot, "Car_ContactShadow", 4.15f, 5.85f, 0.06f);

            carTiltRoot = new GameObject("CarTilt").transform;
            carTiltRoot.SetParent(carPivot, false);

            // Cute dizzy stars orbiting right above Milo's head ONLY during obstacle hit-stun ("choáng choáng")!
            if (quadMesh && letterOrbitStarMat)
            {
                carDizzyPivot = new GameObject("Car_DizzyStars").transform;
                carDizzyPivot.SetParent(carPivot, false);
                carDizzyPivot.localPosition = new Vector3(0f, 3.05f, 0f);
                CreateOrbitStar(carDizzyPivot, "DizzyA", new Vector3(1.10f, 0.12f, 0f), 0.72f);
                CreateOrbitStar(carDizzyPivot, "DizzyB", new Vector3(-0.55f, -0.08f, 0.95f), 0.62f);
                CreateOrbitStar(carDizzyPivot, "DizzyC", new Vector3(-0.55f, 0.08f, -0.95f), 0.62f);
                carDizzyPivot.gameObject.SetActive(false);
            }

            if (!carModelAsset) return;

            var carObj = Instantiate(carModelAsset, carTiltRoot, false);
            carObj.name = "Xe_Milo_Instance";
            carObj.transform.localPosition = Vector3.zero;
            carObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            carObj.transform.localScale = Vector3.one * CarScale;

            // Apply exact Blender Xe_Milo_Cel Ghibli lighting shader onto Milo & Chó Đồng Hồ!
            var carMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
            ApplyGhibliCelToHierarchy(carObj, carMatCache, isCar: true);

            var anim = carObj.GetComponent<Animation>();
            if (anim)
            {
                anim.wrapMode = WrapMode.Loop;
                anim.Play();
            }

            carWheels.Clear();
            carRenderers.Clear();
            foreach (var r in carObj.GetComponentsInChildren<Renderer>(true))
                carRenderers.Add(r);
            foreach (var tf in carObj.GetComponentsInChildren<Transform>(true))
            {
                if (!tf.name.Contains("Xe_Banh_")) continue;
                // Right wheels (*Phai) have local +Z pointing right (+X) and local -X pointing forward (+Z) -> +spin rolls forward.
                // Left wheels (*Trai) have local +Z pointing left (-X) and local +X pointing forward (+Z) -> -spin rolls forward.
                bool isLeft = tf.name.Contains("Trai");
                bool isFront = tf.name.Contains("Truoc");
                carWheels.Add(new CarWheel
                {
                    Transform = tf,
                    BaseRotation = tf.localRotation,
                    SpinSign = isLeft ? -1f : 1f,
                    IsFront = isFront
                });
            }
        }

        private void ApplyWheelRotations(float steerAngle)
        {
            for (int i = 0; i < carWheels.Count; i++)
            {
                var w = carWheels[i];
                if (!w.Transform) continue;
                Quaternion spin = Quaternion.AngleAxis(w.SpinSign * wheelSpinAngle, Vector3.forward);
                if (w.IsFront && Mathf.Abs(steerAngle) > 0.01f)
                    w.Transform.localRotation = w.BaseRotation * Quaternion.AngleAxis(steerAngle, Vector3.up) * spin;
                else
                    w.Transform.localRotation = w.BaseRotation * spin;
            }
        }

        private void ResetRun()
        {
            ClearDynamicObjects();
            state = State.WaitingToStart;
            startMoveAccum = 0f;
            launchRamp = 0f;
            thinkingLevel = 0;
            envVitality = 0f;
            showDragGuide = true;
            carX = 0f;
            targetCarX = 0f;
            carXVelocity = 0f;
            carHopping = false;
            carHopTimer = 0f;
            currentSpeed = 0f;
            bumpCooldown = 0f;
            bumpStunTimer = 0f;
            bumpWobbleTimer = 0f;
            bumpMessageTimer = 0f;
            collectLightPulse = 0f;
            bumpLightFlash = 0f;
            milestoneBoostTimer = 0f;
            if (carDizzyPivot) carDizzyPivot.gameObject.SetActive(false);
            celebrationTimer = 0f;
            celebrationSparkleTimer = 0f;
            patternCounter = 0;
            lastSafeLane = 0;
            prevWasDoubleGate = false;

            for (int i = 0; i < roadSegments.Count; i++)
            {
                roadSegments[i].Z = (i - 1) * SegmentLength;
                if (roadSegments[i].Transform)
                    roadSegments[i].Transform.localPosition = new Vector3(0f, 0f, roadSegments[i].Z);
            }

            for (int i = 0; i < roadsideProps.Count; i++)
            {
                var p = roadsideProps[i];
                p.CurrentGrow = (p.RetractAtTier > 0 || p.UnlockTier == 0) ? 1f : 0f;
                if (p.Transform)
                {
                    float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(p.Z)) / 2.2f);
                    p.Transform.localScale = p.BaseScale * (p.CurrentGrow * edgeMask);
                }
            }

            if (carPivot)
            {
                carPivot.localPosition = new Vector3(0f, 0f, CarZ);
                carPivot.localScale = Vector3.one;
            }
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = Vector3.zero;
                carTiltRoot.localRotation = Quaternion.identity;
            }
            wheelSpinAngle = 0f;
            ApplyWheelRotations(0f);

            ApplyEnvironmentMood(0f);

            // Park an inviting initial stretch ahead showing both collectibles and obstacles while waiting for first drag
            nextSpawnZ = 4.8f;
            while (nextSpawnZ < PageHalfZ)
                SpawnNextPattern();
            PositionStationaryDynamicObjects();

            HintChanged?.Invoke(Hint);
            ThinkingChanged?.Invoke(0, 0);
            DragGuideChanged?.Invoke(true);
            RewardReadyChanged?.Invoke(false);
        }

        private void PositionStationaryDynamicObjects()
        {
            for (int i = 0; i < activeLetters.Count; i++)
            {
                var item = activeLetters[i];
                if (!item.Root) continue;
                float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(item.Z)) / 1.9f);
                float bobSin = Mathf.Sin(engineBobTime * 0.45f + item.BobPhase);
                item.Root.transform.localPosition = new Vector3(item.X, 0f, item.Z);
                item.Root.transform.localScale = Vector3.one * edgeMask;
                if (item.Visual)
                {
                    float pulse = 1f + Mathf.Sin(engineBobTime * 0.55f + item.BobPhase) * 0.045f;
                    item.Visual.localPosition = new Vector3(0f, 1.55f + bobSin * 0.24f, 0f);
                    // Tilt gently toward the 53-deg AR reader camera so 'J' and digits 0-9 read crystal-clear head-on!
                    item.Visual.localRotation = Quaternion.Euler(-38f, 180f + Mathf.Sin(engineBobTime * 0.35f + item.BobPhase) * 14f, 0f);
                    item.Visual.localScale = Vector3.one * pulse;
                }
                if (item.Shadow)
                {
                    float s = 1f - bobSin * 0.12f;
                    item.Shadow.localScale = new Vector3(2.85f * s, 2.25f * s, 1f);
                }
                if (item.AuraRing)
                {
                    float ringPulse = 1f + Mathf.Sin(breezeTime * 3.4f + item.BobPhase) * 0.08f;
                    item.AuraRing.localRotation = Quaternion.Euler(90f, breezeTime * 55f + item.BobPhase * 30f, 0f);
                    item.AuraRing.localScale = new Vector3(3.35f * ringPulse, 3.35f * ringPulse, 1f);
                }
                if (item.BodyHalo && item.Visual)
                {
                    float haloPulse = 1f + Mathf.Sin(breezeTime * 2.8f + item.BobPhase) * 0.08f;
                    item.BodyHalo.localScale = Vector3.one * (3.75f * haloPulse);
                    if (activeCamera)
                    {
                        // Float just behind the opaque 3D letter along view ray so the soft glow frames the silhouette cleanly!
                        item.BodyHalo.position = item.Visual.position + activeCamera.transform.forward * 0.011f;
                        item.BodyHalo.rotation = activeCamera.transform.rotation * Quaternion.Euler(0f, 0f, breezeTime * 28f + item.BobPhase * 25f);
                    }
                    else
                    {
                        item.BodyHalo.localPosition = new Vector3(0f, 1.55f + bobSin * 0.24f, 0.35f);
                    }
                }
                if (item.OrbitPivot)
                {
                    item.OrbitPivot.localPosition = new Vector3(0f, 1.65f + bobSin * 0.24f, 0f);
                    item.OrbitPivot.localRotation = Quaternion.Euler(14f, breezeTime * 105f + item.BobPhase * 40f, 0f);
                    if (activeCamera)
                    {
                        for (int c = 0; c < item.OrbitPivot.childCount; c++)
                            item.OrbitPivot.GetChild(c).rotation = activeCamera.transform.rotation;
                    }
                }
            }
            for (int i = 0; i < activeObstacles.Count; i++)
            {
                var obs = activeObstacles[i];
                if (!obs.Root) continue;
                float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(obs.Z)) / 1.9f);
                obs.Root.transform.localPosition = new Vector3(obs.X, 0f, obs.Z);
                obs.Root.transform.localScale = obs.BaseScale * edgeMask;
            }
        }

        private void ClearDynamicObjects()
        {
            for (int i = 0; i < activeLetters.Count; i++)
                if (activeLetters[i].Root) Destroy(activeLetters[i].Root);
            activeLetters.Clear();

            for (int i = 0; i < activeObstacles.Count; i++)
                if (activeObstacles[i].Root) Destroy(activeObstacles[i].Root);
            activeObstacles.Clear();

            for (int i = 0; i < sparkles.Count; i++)
                if (sparkles[i].Transform) Destroy(sparkles[i].Transform.gameObject);
            sparkles.Clear();

            for (int i = 0; i < effectRings.Count; i++)
                if (effectRings[i].Transform) Destroy(effectRings[i].Transform.gameObject);
            effectRings.Clear();
        }

        private void SetDragGuideVisible(bool show)
        {
            if (showDragGuide == show) return;
            showDragGuide = show;
            DragGuideChanged?.Invoke(show);
        }

        private void SpawnNextPattern()
        {
            patternCounter++;
            // Kids-Friendly Alternating-Beat Spawner (Guaranteed ZERO Crowded Traps!):
            //   - Strictly alternates: Beat A (1 clear glowing letter) -> Beat B (1 spacious dodge beat) -> Beat A -> ...
            //   - Hard minimum obstacle-to-obstacle gap: 12.8u (Stage 0) -> 11.4u (Stage 1) -> 10.4u (Stage 2) -> 9.6u (Stage 3)!
            //   - Hard minimum letter-to-obstacle gap:   >= 5.0u..6.4u (more than 1.2–1.5 full car lengths of calm steering time!)
            //   - Obstacles NEVER block the lane you just grabbed a letter in, and double gates NEVER appear back-to-back!
            int stage = thinkingLevel >= 9 ? 3 : thinkingLevel >= 6 ? 2 : thinkingLevel >= 3 ? 1 : 0;
            bool hasObstacles = obstaclePrototypes.Count > 0;
            float letterToObsGap = stage == 0 ? 6.4f : stage == 1 ? 5.8f : stage == 2 ? 5.4f : 5.0f;
            float obsToLetterGap = stage == 0 ? 6.4f : stage == 1 ? 5.6f : stage == 2 ? 5.0f : 4.6f;
            float doubleGateChance = stage == 0 ? 0.0f : stage == 1 ? 0.16f : stage == 2 ? 0.32f : 0.42f;

            // Odd beats (1, 3, 5, ...): Spawn 1 clear, inviting collectible letter/number in an easily reachable lane!
            if (patternCounter % 2 == 1)
            {
                int letterLane = patternCounter == 1
                    ? (UnityEngine.Random.value < 0.5f ? -1 : 1)
                    : PickReachableLane(lastSafeLane);
                lastSafeLane = letterLane;
                SpawnLetter(letterLane * LaneOffset, nextSpawnZ);
                nextSpawnZ += letterToObsGap;
                return;
            }

            // Even beats (2, 4, 6, ...): Spawn a clean, well-spaced dodge obstacle (leaving lastSafeLane OPEN or shifting by at most 1 lane!)
            if (hasObstacles)
            {
                int openLane = stage <= 1 ? lastSafeLane : PickReachableLane(lastSafeLane);
                lastSafeLane = openLane;

                bool spawnDouble = !prevWasDoubleGate && UnityEngine.Random.value < doubleGateChance;
                if (spawnDouble)
                {
                    prevWasDoubleGate = true;
                    for (int lane = -1; lane <= 1; lane++)
                    {
                        if (lane != openLane)
                            SpawnObstacle(lane * LaneOffset, nextSpawnZ);
                    }
                    // Give kids an extra generous breathing cushion right after a 2-obstacle gate!
                    nextSpawnZ += obsToLetterGap + 1.2f;
                    return;
                }

                prevWasDoubleGate = false;
                // Prefer spawning the single obstacle in a clearly separated lane (2 lanes away if possible in Stage 0!)
                int obsLane = stage == 0 ? PickFarthestLane(openLane) : PickOtherLane(openLane);
                SpawnObstacle(obsLane * LaneOffset, nextSpawnZ);
            }
            nextSpawnZ += obsToLetterGap;
        }

        private static int PickFarthestLane(int fromLane)
        {
            if (fromLane <= -1) return 1;
            if (fromLane >= 1) return -1;
            return UnityEngine.Random.value < 0.5f ? -1 : 1;
        }

        private static int PickReachableLane(int fromLane)
        {
            if (fromLane <= -1) return UnityEngine.Random.value < 0.45f ? -1 : 0;
            if (fromLane >= 1) return UnityEngine.Random.value < 0.45f ? 1 : 0;
            return UnityEngine.Random.Range(-1, 2);
        }

        private static int PickOtherLane(int exclude)
        {
            int[] opts = exclude == -1 ? new[] { 0, 1 } : exclude == 0 ? new[] { -1, 1 } : new[] { -1, 0 };
            return opts[UnityEngine.Random.Range(0, opts.Length)];
        }

        private void SpawnLetter(float x, float z)
        {
            if (letterPrototypes.Count == 0) return;
            int idx = UnityEngine.Random.Range(0, letterPrototypes.Count);
            Transform proto = letterPrototypes[idx];
            char ch = letterPrototypeChars[idx];

            var root = new GameObject("Letter_" + ch);
            root.transform.SetParent(dynamicRoot, false);
            root.transform.localPosition = new Vector3(x, 0f, z);
            root.transform.localScale = Vector3.zero;

            // Grounded contact shadow + rotating ground aura ring + soft surrounding halo framing the 3D letter body!
            var shadow = CreateQuadVisual(root.transform, "LetterShadow", letterShadowMat ? letterShadowMat : contactShadowMat, 2.85f, 2.25f, 0.06f);
            var auraRing = CreateQuadVisual(root.transform, "LetterAuraRing", letterAuraRingMat, 3.35f, 3.35f, 0.09f);
            var bodyHalo = CreateQuadVisual(root.transform, "LetterBodyHalo", letterBodyHaloMat, 3.75f, 3.75f, 1.65f);

            var visualHolder = new GameObject("Visual").transform;
            visualHolder.SetParent(root.transform, false);
            visualHolder.localPosition = new Vector3(0f, 1.65f, 0f);

            var visual = Instantiate(proto.gameObject, visualHolder, false).transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = proto.localRotation;
            visual.localScale = proto.localScale * LetterScale;
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }

            // Three dainty twinkling stars gently orbiting the floating 3D letter!
            Transform orbitPivot = null;
            if (quadMesh && letterOrbitStarMat)
            {
                orbitPivot = new GameObject("OrbitSparkles").transform;
                orbitPivot.SetParent(root.transform, false);
                orbitPivot.localPosition = new Vector3(0f, 1.70f, 0f);
                CreateOrbitStar(orbitPivot, "StarA", new Vector3(1.55f, 0.35f, 0f), 0.72f);
                CreateOrbitStar(orbitPivot, "StarB", new Vector3(-1.35f, -0.32f, 0.75f), 0.54f);
                CreateOrbitStar(orbitPivot, "StarC", new Vector3(-0.35f, 0.45f, -1.45f), 0.48f);
            }
            var sparkleVfx = AttachLetterSparkleVfx(root.transform);

            activeLetters.Add(new CollectibleLetter
            {
                Root = root,
                Visual = visualHolder,
                Shadow = shadow,
                AuraRing = auraRing,
                BodyHalo = bodyHalo,
                OrbitPivot = orbitPivot,
                SparkleVfx = sparkleVfx,
                Character = ch,
                X = x,
                Z = z,
                BobPhase = z * 0.35f + x * 0.5f
            });
        }

        private Transform CreateQuadVisual(Transform parent, string name, Material mat, float width, float length, float y)
        {
            if (!quadMesh || !mat) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(width, length, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private void CreateOrbitStar(Transform parent, string name, Vector3 localPos, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = letterOrbitStarMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void SpawnObstacle(float x, float z)
        {
            if (obstaclePrototypes.Count == 0) return;
            Transform proto = obstaclePrototypes[UnityEngine.Random.Range(0, obstaclePrototypes.Count)];

            var holder = new GameObject("Obs_" + proto.name);
            holder.transform.SetParent(dynamicRoot, false);
            holder.transform.localPosition = new Vector3(x, 0f, z);
            holder.transform.localScale = Vector3.zero;

            bool isLog = proto.name.Contains("Log");
            bool isBush = proto.name.Contains("Bush");
            bool isStump = proto.name.Contains("Stump");

            // Clean grounded contact shadow ONLY (natural Studio Ghibli roadside hazards spilling onto the path!)
            CreateQuadVisual(holder.transform, "ObsShadow", letterShadowMat ? letterShadowMat : contactShadowMat,
                isLog ? 3.85f : isBush ? 3.35f : 3.15f, isLog ? 1.85f : 2.85f, 0.05f);

            var go = Instantiate(proto.gameObject, holder.transform, false);
            // Normalize any roadside prop (Rock_A/B/C/E, Stump_A/B, Log_A/B, Bush_A/B, FlowerBush_A) to a crisp, fair lane-sized obstacle!
            var mf = proto.GetComponent<MeshFilter>();
            float rawW = mf && mf.sharedMesh
                ? Mathf.Max(mf.sharedMesh.bounds.size.x * proto.localScale.x, mf.sharedMesh.bounds.size.y * proto.localScale.y)
                : 2.0f;
            float targetW = isLog ? 2.75f : isBush ? 2.45f : isStump ? 2.15f : 2.25f;
            float norm = targetW / Mathf.Max(0.45f, rawW);
            float heightBoost = isBush ? 1.12f : isLog ? 1.20f : 1.30f;
            go.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            go.transform.localRotation = isLog
                ? proto.localRotation
                : proto.localRotation * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            go.transform.localScale = new Vector3(
                proto.localScale.x * norm,
                proto.localScale.y * norm,
                proto.localScale.z * norm * heightBoost);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }

            activeObstacles.Add(new RoadObstacle
            {
                Root = holder,
                X = x,
                Z = z,
                HalfWidth = isLog ? 1.20f : 1.00f,
                HalfLength = isLog ? 0.70f : 0.82f,
                BaseScale = Vector3.one
            });
        }

        internal override void Tick()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0f) return;

            breezeTime += dt;
            UpdateClipBounds();

            if (state == State.WaitingToStart)
            {
                TickDragSteeringInput(dt);
                TickWaitingToStart(dt);
            }
            else if (state == State.Running)
            {
                TickDragSteeringInput(dt);
                TickRunnerSimulation(dt);
            }
            else
            {
                TickCelebration(dt);
            }

            TickEnvironmentTransformation(dt);
            TickSparkles(dt);
        }

        private void TickWaitingToStart(float dt)
        {
            // Car responds smoothly to player's test steering, while the road & letters wait patiently until player moves!
            float prevX = carX;
            carX = Mathf.SmoothDamp(carX, targetCarX, ref carXVelocity, 0.065f, 65f, dt);
            float moved = Mathf.Abs(carX - prevX);
            startMoveAccum += moved;

            engineBobTime += dt * 6.5f;
            float lateralSpeed = (carX - prevX) / Mathf.Max(0.0001f, dt);
            if (carPivot)
            {
                carPivot.localPosition = new Vector3(carX, 0f, CarZ);
                carPivot.localScale = Vector3.one;
            }
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = new Vector3(0f, Mathf.Sin(engineBobTime) * 0.035f, 0f);
                float yaw = Mathf.Clamp(lateralSpeed * 1.0f, -22f, 22f);
                float roll = Mathf.Clamp(-lateralSpeed * 0.68f, -13f, 13f);
                carTiltRoot.localRotation = Quaternion.Euler(0f, yaw, roll);
            }
            ApplyWheelRotations(Mathf.Clamp(lateralSpeed * 2.2f, -26f, 26f));

            // Keep parked letters gently bobbing & roadside verge props swaying softly with zero snap on launch
            ScrollRoadAndScenery(0f);
            PositionStationaryDynamicObjects();
            if (carDustVfx)
            {
                var em = carDustVfx.emission;
                em.rateOverTime = 0f;
            }
            ArAudioManager.Instance?.SetArEngineLoop(false);

            // Start the run smoothly as soon as the player tries dragging / steering left or right!
            if (startMoveAccum >= 0.28f || Mathf.Abs(carX) >= 0.28f)
            {
                state = State.Running;
                launchRamp = 0f;
                currentSpeed = 0f;
                HintChanged?.Invoke(Hint);
            }
        }

        private void TickDragSteeringInput(float dt)
        {
            // 1) Smooth keyboard steering in Unity Editor
            var kb = Keyboard.current;
            if (kb != null)
            {
                float axis = 0f;
                if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) axis -= 1f;
                if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) axis += 1f;
                if (Mathf.Abs(axis) > 0.01f)
                    targetCarX = Mathf.Clamp(targetCarX + axis * 15f * dt, -RoadHalfLimitX, RoadHalfLimitX);
            }

            // 2) Bulletproof continuous touch / mouse / pointer drag steering across the road!
            bool began = false, moved = false, ended = false;
            Vector2 pos = Vector2.zero;

            if (Touch.activeTouches.Count > 0)
            {
                if (activeTouchId < 0)
                {
                    var t0 = Touch.activeTouches[0];
                    if (t0.phase != UnityEngine.InputSystem.TouchPhase.Ended &&
                        t0.phase != UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        activeTouchId = t0.touchId;
                        began = true;
                        pos = t0.screenPosition;
                    }
                }
                else
                {
                    bool found = false;
                    foreach (var t in Touch.activeTouches)
                    {
                        if (t.touchId != activeTouchId) continue;
                        found = true;
                        pos = t.screenPosition;
                        if (t.phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                            t.phase == UnityEngine.InputSystem.TouchPhase.Stationary ||
                            t.phase == UnityEngine.InputSystem.TouchPhase.Began)
                            moved = true;
                        else if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                                 t.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                        {
                            ended = true;
                            activeTouchId = -1;
                        }
                        break;
                    }
                    if (!found) { ended = true; activeTouchId = -1; }
                }
            }
            else
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    pos = mouse.position.ReadValue();
                    if (mouse.leftButton.isPressed)
                    {
                        if (!dragging) began = true;
                        else moved = true;
                    }
                    else if (dragging)
                    {
                        ended = true;
                    }
                }
                else if (Pointer.current != null)
                {
                    var ptr = Pointer.current;
                    pos = ptr.position.ReadValue();
                    if (ptr.press.isPressed)
                    {
                        if (!dragging) began = true;
                        else moved = true;
                    }
                    else if (dragging)
                    {
                        ended = true;
                    }
                }
            }

            if (began)
            {
                if (IsScreenPosOverUI(pos))
                {
                    activeTouchId = -1;
                    return;
                }
                dragging = true;
                prevPointerPos = pos;
            }
            else if (moved && dragging)
            {
                float maxStep = Mathf.Max(60f, Screen.width * 0.18f);
                float dxPixels = Mathf.Clamp(pos.x - prevPointerPos.x, -maxStep, maxStep);
                prevPointerPos = pos;
                // Map ~56% of screen width drag to the full road width — effortless one-thumb drag!
                float screenSpan = Mathf.Max(220f, Screen.width * 0.56f);
                float worldDelta = (dxPixels / screenSpan) * (RoadHalfLimitX * 2f);
                targetCarX = Mathf.Clamp(targetCarX + worldDelta, -RoadHalfLimitX, RoadHalfLimitX);
            }
            else if (ended)
            {
                dragging = false;
                activeTouchId = -1;
            }
        }

        private void ScrollRoadAndScenery(float moveZ)
        {
            // Physically scroll the 3 seamless 3D road segments (every grass blade, flower & dirt pebble moves 1:1!)
            const float beltLength = SegmentLength * SegmentCount; // 60.0 units
            const float wrapMinZ = -SegmentLength * 1.5f;          // -30.0 units
            for (int i = 0; i < roadSegments.Count; i++)
            {
                var seg = roadSegments[i];
                seg.Z -= moveZ;
                if (seg.Z < wrapMinZ)
                    seg.Z += beltLength;
                if (seg.Transform)
                    seg.Transform.localPosition = new Vector3(0f, 0f, seg.Z);
            }

            // Scroll pooled roadside verge rocks, stumps, pine trees & bushes with organic breeze sway!
            int activeTier = thinkingLevel >= 9 ? 3 : thinkingLevel >= 6 ? 2 : thinkingLevel >= 3 ? 1 : 0;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float span = PageHalfZ * 2f;

            for (int i = 0; i < roadsideProps.Count; i++)
            {
                var prop = roadsideProps[i];
                if (!prop.Transform) continue;

                prop.Z -= moveZ;
                if (prop.Z < -PageHalfZ)
                    prop.Z += span;

                // Stage 0: Pure CayXoan + twilight moss mounds;
                // Stage 1 -> 2 -> 3: Unified lush Pine woodland grows smoothly 72% -> 88% -> 100% height!
                float targetGrow;
                if (prop.RetractAtTier > 0)
                {
                    targetGrow = activeTier < prop.RetractAtTier ? 1f : 0f;
                }
                else if (prop.UnlockTier == 0)
                {
                    targetGrow = 1f;
                }
                else if (activeTier < prop.UnlockTier)
                {
                    targetGrow = 0f;
                }
                else if (prop.Stage1Scale > 0.01f)
                {
                    targetGrow = activeTier >= 3 ? 1f
                        : activeTier == 2 ? Mathf.Lerp(prop.Stage1Scale, 1f, 0.56f)
                        : prop.Stage1Scale;
                }
                else
                {
                    targetGrow = 1f;
                }
                // Retract slightly faster than sprout so biome handoff at milestone 3 never collides!
                float growRate = targetGrow < prop.CurrentGrow ? 4.2f : 2.3f;
                prop.CurrentGrow = Mathf.MoveTowards(prop.CurrentGrow, targetGrow, dt * growRate);

                // Smoothly scale in at far page edge and scale out at near page edge so props never clip abruptly!
                float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(prop.Z)) / 2.2f);
                float growEase = prop.CurrentGrow * prop.CurrentGrow * (3f - 2f * prop.CurrentGrow);
                float finalScale = edgeMask * growEase;

                prop.Transform.localPosition = new Vector3(prop.X, prop.Y, prop.Z);
                prop.Transform.localScale = prop.BaseScale * finalScale;

                if (prop.SwayAmplitude > 0.01f && finalScale > 0.05f)
                {
                    float sway = Mathf.Sin(breezeTime * 2.1f + prop.SwayPhase) * prop.SwayAmplitude;
                    prop.Transform.localRotation = prop.BaseRotation * Quaternion.Euler(sway, sway * 0.45f, 0f);
                }
            }
        }

        private void TickEnvironmentTransformation(float dt)
        {
            // Target vitality smoothly follows milestones 0 (0%) -> 3 (36%) -> 6 (68%) -> 9+ (100%)
            float targetVitality = thinkingLevel >= 9 ? 1f
                : thinkingLevel >= 6 ? 0.68f
                : thinkingLevel >= 3 ? 0.36f
                : 0f;
            envVitality = Mathf.MoveTowards(envVitality, targetVitality, dt * 1.15f);
            ArAudioManager.Instance?.SetChapterTwoForestBlend(envVitality);
            if (collectLightPulse > 0f)
                collectLightPulse = Mathf.Max(0f, collectLightPulse - dt * 2.1f);
            if (bumpLightFlash > 0f)
                bumpLightFlash = Mathf.Max(0f, bumpLightFlash - dt * 3.0f);
            ApplyEnvironmentMood(envVitality);
        }

        private void ApplyEnvironmentMood(float v)
        {
            // UX & AR Game-Feel Optimized Lighting Arc:
            // v = 0 (Enchanted Twilight Doldrums): rich velvety moss sides, clearer cool sage road for figure-ground UX,
            //       dreamy indigo-violet shadows, moonlit teal rim on Cay Xoan, translucent horizon mist (zero chalky washout!).
            // v = 1 (Golden-Hour Studio Ghibli Forest): warm honey sunlight, lush emerald meadow & blooming wildflowers,
            //       crisp cerulean-sky pine shadows, golden crown rims, soft pastel sky horizon haze!
            float pulse = collectLightPulse * collectLightPulse;
            float hit = bumpLightFlash * bumpLightFlash;

            if (keyLight)
            {
                Color twilightSun = new Color(0.76f, 0.87f, 0.93f);
                Color goldenSun = new Color(1.00f, 0.96f, 0.85f);
                Color sunCol = Color.Lerp(twilightSun, goldenSun, v);
                if (pulse > 0.001f)
                    sunCol = Color.Lerp(sunCol, new Color(1.00f, 0.94f, 0.72f), pulse * 0.45f);
                keyLight.color = sunCol;
                keyLight.intensity = Mathf.Lerp(0.32f, 0.42f, v) + pulse * 0.09f;
            }

            if (stageLightActive)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.40f, 0.50f, 0.56f), new Color(0.58f, 0.72f, 0.86f), v);
                RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.28f, 0.34f, 0.30f), new Color(0.54f, 0.58f, 0.46f), v);
                RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.20f, 0.21f, 0.28f), new Color(0.36f, 0.34f, 0.26f), v);
            }

            // Painterly shadows: rich indigo-lavender on twilight moss/trees, airy slate-blue on road -> crisp azure-cerulean in Map 2
            Color doldrumsShadow = new Color(0.340f, 0.305f, 0.520f).gamma;
            Color doldrumsRoadShadow = new Color(0.460f, 0.560f, 0.640f).gamma;
            Color sunnyShadow = new Color(0.360f, 0.550f, 0.760f).gamma;
            Color shadowTint = Color.Lerp(doldrumsShadow, sunnyShadow, v);
            Color roadShadowTint = Color.Lerp(doldrumsRoadShadow, sunnyShadow, v);

            // Warm sunlit glow swells slightly when collecting a letter or crossing a milestone!
            Color sunTint = Color.Lerp(new Color(0.95f, 0.99f, 1.00f), new Color(1.04f, 1.00f, 0.92f), v);
            if (pulse > 0.001f)
                sunTint = Color.Lerp(sunTint, new Color(1.12f, 1.06f, 0.92f), pulse * 0.50f);
            if (hit > 0.001f)
                sunTint = Color.Lerp(sunTint, new Color(1.05f, 0.86f, 0.86f), hit * 0.40f);

            float desat = Mathf.Lerp(1.0f, 0.0f, v);

            // Balanced, atmospheric zone-matched haze (quadratic perspective curve pow(depthT, 1.85)):
            // Map 1 (Vùng Đờ Đẫn): crisp foreground (0.02) -> tasteful twilight mist near horizon (0.34)
            // Map 2 (Rừng Xanh): crystal foreground (0.00) -> dreamy sunlit sky-blue horizon haze (0.24)
            Color doldrumsHaze = new Color(0.450f, 0.575f, 0.635f).gamma;
            Color sunnyHaze = new Color(0.510f, 0.710f, 1.000f).gamma;
            Color mistColor = Color.Lerp(doldrumsHaze, sunnyHaze, v);
            float mistNear = Mathf.Lerp(0.02f, 0.00f, v);
            float mistFar = Mathf.Lerp(0.34f, 0.24f, v);

            for (int i = 0; i < celMoodMaterials.Count; i++)
            {
                var m = celMoodMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, shadowTint);
                m.SetColor(IdSunTint, sunTint);
                m.SetFloat(IdDesaturate, desat);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, mistNear);
                m.SetFloat(IdFogAmount, mistFar);
            }

            // Smoothly hide 3D grass blades & wildflowers underground at v=0 -> bloom up across milestones 3 - 6 - 9!
            float floraHide = Mathf.Clamp01(1f - Mathf.SmoothStep(0.08f, 0.85f, v));
            for (int i = 0; i < floraMaterials.Count; i++)
            {
                var m = floraMaterials[i];
                if (!m) continue;
                m.SetFloat(IdFloraHide, floraHide);
            }

            // Playable Road: clean shadows & balanced horizon mist
            for (int i = 0; i < roadDirtMaterials.Count; i++)
            {
                var m = roadDirtMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, roadShadowTint);
                m.SetColor(IdSunTint, sunTint);
                m.SetFloat(IdDesaturate, desat);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, mistNear * 0.5f);
                m.SetFloat(IdFogAmount, mistFar * 0.90f);
            }

            // Sculptural Twilight Cay Xoan trees: crisp up close, soft atmospheric fade at horizon
            for (int i = 0; i < doldrumsTreeMaterials.Count; i++)
            {
                var m = doldrumsTreeMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, shadowTint);
                m.SetColor(IdSunTint, sunTint);
                m.SetFloat(IdDesaturate, 0f);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, mistNear * 0.6f);
                m.SetFloat(IdFogAmount, mistFar * 0.95f);
            }

            // Jewel-Toned 3D Letters:
            //   - Map 1 (v=0): subtly absorbs cool twilight atmosphere + rich indigo-violet shadow + gentle mist
            //   - Map 2 (v=1): rich saturated jewel colors + crisp dark-ink Fresnel silhouette rim so they POP against the bright cream road!
            Color letterShadow = Color.Lerp(new Color(0.42f, 0.45f, 0.66f), new Color(0.52f, 0.55f, 0.72f), v);
            Color letterSunTint = Color.Lerp(new Color(0.86f, 0.93f, 0.98f), new Color(1.02f, 0.99f, 0.94f), v);
            Color letterRimCol = Color.Lerp(new Color(0.55f, 0.68f, 0.85f), new Color(0.32f, 0.24f, 0.38f), v);
            float letterRimStr = Mathf.Lerp(-0.22f, -0.58f, v);
            for (int i = 0; i < letterCelMaterials.Count; i++)
            {
                var m = letterCelMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, letterShadow);
                m.SetColor(IdSunTint, letterSunTint);
                m.SetFloat(IdDesaturate, Mathf.Lerp(0.14f, 0.0f, v));
                m.SetColor(IdRimColor, letterRimCol);
                m.SetFloat(IdRimStrength, letterRimStr);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, 0f);
                m.SetFloat(IdFogAmount, Mathf.Lerp(0.18f, 0.08f, v));
            }

            // Grounded letter contact shadow + ground aura ring + soft surrounding body halo + orbiting stars + rising sparkles!
            if (letterShadowMat)
                letterShadowMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.08f, 0.09f, 0.16f, 0.62f), new Color(0.14f, 0.16f, 0.24f, 0.56f), v));
            if (letterAuraRingMat)
                letterAuraRingMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.55f, 1.18f, 1.38f, 0.90f), new Color(1.38f, 0.90f, 0.18f, 0.95f), v));
            if (letterBodyHaloMat)
                letterBodyHaloMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.62f, 1.12f, 1.28f, 0.50f), new Color(1.12f, 0.78f, 0.18f, 0.52f), v));
            if (letterOrbitStarMat)
                letterOrbitStarMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.95f, 1.30f, 1.42f, 0.98f), new Color(1.42f, 1.20f, 0.38f, 1.00f), v));
            Color vfxTint = Color.Lerp(new Color(0.78f, 1.25f, 1.38f, 0.92f), new Color(1.38f, 1.12f, 0.42f, 0.95f), v);
            for (int i = 0; i < activeLetters.Count; i++)
            {
                if (activeLetters[i].SparkleVfx)
                {
                    var sm = activeLetters[i].SparkleVfx.main;
                    sm.startColor = vfxTint;
                }
            }

            // Roadside forest obstacles harmonize seamlessly with both 0/10 twilight & 9/10 sunlit lighting!
            Color obsShadow = Color.Lerp(new Color(0.32f, 0.30f, 0.48f), new Color(0.36f, 0.48f, 0.64f), v);
            for (int i = 0; i < obstacleCelMaterials.Count; i++)
            {
                var m = obstacleCelMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, obsShadow);
                m.SetColor(IdSunTint, Color.Lerp(new Color(0.92f, 0.96f, 0.97f), new Color(1.03f, 0.99f, 0.91f), v));
                m.SetFloat(IdDesaturate, Mathf.Lerp(0.76f, 0.0f, v));
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, 0f);
                m.SetFloat(IdFogAmount, Mathf.Lerp(0.22f, 0.12f, v));
            }

            if (carDustVfx)
            {
                var dMain = carDustVfx.main;
                dMain.startColor = Color.Lerp(
                    new Color(0.66f, 0.74f, 0.74f, 0.45f),
                    new Color(0.96f, 0.92f, 0.78f, 0.52f),
                    v);
            }

            // Hero Car (Milo & Chó Đồng Hồ): crisp warm rim highlight + golden celebration flash on pickup (natural subtle warm tint on bump!)
            Color carShadow = new Color(0.600f, 0.670f, 0.780f).gamma;
            Color carRim = new Color(1.00f, 0.96f, 0.80f);
            float carRimStr = 0.30f + pulse * 0.42f;
            for (int i = 0; i < carCelMaterials.Count; i++)
            {
                var m = carCelMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, carShadow);
                m.SetColor(IdSunTint, Color.Lerp(new Color(0.98f, 1.00f, 1.00f), new Color(1.04f, 1.02f, 0.98f), v));
                m.SetFloat(IdDesaturate, 0f);
                m.SetColor(IdRimColor, carRim);
                m.SetFloat(IdRimStrength, carRimStr);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogNear, 0f);
                m.SetFloat(IdFogAmount, mistFar * 0.16f);
            }

            if (plinthMat)
                plinthMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.17f, 0.22f, 0.21f), new Color(0.26f, 0.38f, 0.19f), v));
        }

        private void TickRunnerSimulation(float dt)
        {
            // Progressive UX-optimized 4-stage speed ladder matching the story ("Escaping The Doldrums"):
            //   Stage 0 (0..2/10): 3.8..4.1 (lively warm-up, super readable for kids)
            //   Stage 1 (3..5/10): 4.8..5.2 (breezy momentum as light breaks through)
            //   Stage 2 (6..8/10): 5.9..6.3 (fun fast forest cruise)
            //   Stage 3 (9/10):    7.0      (exciting final sprint, still wide & fair!)
            int stage = thinkingLevel >= 9 ? 3 : thinkingLevel >= 6 ? 2 : thinkingLevel >= 3 ? 1 : 0;
            float speedFrac = stage == 0 ? Mathf.Lerp(0.00f, 0.095f, thinkingLevel / 2f)
                : stage == 1 ? Mathf.Lerp(0.312f, 0.438f, (thinkingLevel - 3) / 2f)
                : stage == 2 ? Mathf.Lerp(0.656f, 0.781f, (thinkingLevel - 6) / 2f)
                : 1.00f;
            float stageSpeed = Mathf.Lerp(baseSpeed, maxSpeed, speedFrac);

            float boostPitch = 0f;
            if (milestoneBoostTimer > 0f)
            {
                milestoneBoostTimer = Mathf.Max(0f, milestoneBoostTimer - dt);
                float bu = Mathf.Sin((milestoneBoostTimer / 0.45f) * Mathf.PI);
                stageSpeed += bu * 0.60f;
                boostPitch = -bu * 3.8f;
            }

            float carRecoilZ = 0f;
            float stunHopY = 0f;
            float stunPitch = 0f;
            float stunYaw = 0f;
            float stunRoll = 0f;
            float crunch = 0f;
            float moveZ;

            if (bumpStunTimer > 0f)
            {
                // Natural Physical Collision Sequence (ONLY the car bounces back on the braked road — world never slides backward!):
                //   Phase 1 (0..0.24s): soft bumper crunch + car bounces smoothly backward (-0.75) as road brakes to a stop
                //   Phase 2 (0.24..0.78s): natural damped dizzy sway with orbiting stars -> glides smoothly back to CarZ & resumes!
                bumpStunTimer = Mathf.Max(0f, bumpStunTimer - dt);
                float elapsed = BumpStunDuration - bumpStunTimer;
                if (elapsed < BumpRecoilDuration)
                {
                    float u = elapsed / BumpRecoilDuration;
                    float outCubic = 1f - (1f - u) * (1f - u) * (1f - u);
                    crunch = Mathf.Sin(Mathf.Clamp01(u * 2.2f) * Mathf.PI);
                    carRecoilZ = -outCubic * 0.78f;
                    stunHopY = Mathf.Sin(u * Mathf.PI) * 0.26f;
                    stunPitch = Mathf.Sin(u * Mathf.PI) * 9.5f;
                    currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, dt * 28f);
                }
                else
                {
                    float u = (elapsed - BumpRecoilDuration) / Mathf.Max(0.01f, BumpStunDuration - BumpRecoilDuration);
                    float smoothReturn = u * u * (3f - 2f * u);
                    carRecoilZ = Mathf.Lerp(-0.78f, 0f, smoothReturn);
                    float damp = Mathf.Exp(-u * 2.4f) * (1f - u);
                    stunRoll = Mathf.Sin(elapsed * 22f) * 12f * damp;
                    stunYaw = Mathf.Cos(elapsed * 15f) * 8f * damp;
                    currentSpeed = 0f;
                }
                moveZ = currentSpeed * dt;

                if (carDizzyPivot)
                {
                    if (!carDizzyPivot.gameObject.activeSelf) carDizzyPivot.gameObject.SetActive(true);
                    float starAlphaScale = bumpStunTimer < 0.14f ? (bumpStunTimer / 0.14f) : 1f;
                    carDizzyPivot.localScale = Vector3.one * starAlphaScale;
                    carDizzyPivot.localRotation = Quaternion.Euler(10f, elapsed * 310f, 0f);
                    if (activeCamera)
                    {
                        for (int c = 0; c < carDizzyPivot.childCount; c++)
                            carDizzyPivot.GetChild(c).rotation = activeCamera.transform.rotation;
                    }
                }
                if (bumpStunTimer <= 0f)
                {
                    launchRamp = 0.05f; // Natural smooth throttle-up right after waking from dizzy pause!
                    if (carDizzyPivot)
                    {
                        carDizzyPivot.localScale = Vector3.one;
                        carDizzyPivot.gameObject.SetActive(false);
                    }
                }
            }
            else
            {
                // Silky smooth 0 -> stageSpeed acceleration on launch & gentle throttle step-up across milestones (zero jolt!)
                launchRamp = Mathf.MoveTowards(launchRamp, 1f, dt * 1.65f);
                float targetSpeed = stageSpeed * Mathf.SmoothStep(0f, 1f, launchRamp);
                float accelRate = launchRamp < 0.99f ? 9.5f : 3.6f;
                currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, dt * accelRate);
                moveZ = currentSpeed * dt;
            }

            ScrollRoadAndScenery(moveZ);
            if (carDustVfx)
            {
                var em = carDustVfx.emission;
                em.rateOverTime = (bumpStunTimer <= 0f && currentSpeed > 0.6f)
                    ? Mathf.Lerp(6f, 16f, Mathf.Clamp01(currentSpeed / maxSpeed))
                    : 0f;
            }
            ArAudioManager.Instance?.SetArEngineLoop(true, Mathf.Clamp01(currentSpeed / Mathf.Max(0.1f, maxSpeed)), bumpStunTimer > 0f);

            // Speed-adaptive continuous drag response: steady at Stage 0 -> extra snappy & crisp at Stage 3!
            float prevX = carX;
            float baseSmooth = Mathf.Lerp(0.060f, 0.044f, stage / 3f);
            float steerSmooth = bumpStunTimer > 0f ? 0.18f : baseSmooth;
            carX = Mathf.SmoothDamp(carX, targetCarX, ref carXVelocity, steerSmooth, 74f, dt);
            float lateralSpeed = (carX - prevX) / Mathf.Max(0.0001f, dt);

            engineBobTime += dt * (8.5f + Mathf.Abs(currentSpeed) * 0.22f);
            float hopY = 0f;
            float hopPitch = 0f;
            if (carHopping)
            {
                carHopTimer += dt;
                float u = Mathf.Clamp01(carHopTimer / 0.24f);
                hopY = Mathf.Sin(u * Mathf.PI) * 0.50f;
                hopPitch = -Mathf.Sin(u * Mathf.PI) * 6f;
                if (u >= 1f) carHopping = false;
            }

            float bumpShake = 0f;
            if (bumpWobbleTimer > 0f)
            {
                bumpWobbleTimer = Mathf.Max(0f, bumpWobbleTimer - dt);
                float w = bumpWobbleTimer / 0.35f;
                bumpShake = Mathf.Sin(bumpWobbleTimer * 36f) * 6.5f * w * w;
            }

            if (carPivot)
            {
                carPivot.localPosition = new Vector3(carX, 0f, CarZ + carRecoilZ);
                // Natural squash-and-stretch on letter hop OR brief front-bumper crunch on obstacle impact!
                float hopPulse = Mathf.Clamp01(hopY / 0.50f);
                float sx = 1f - hopPulse * 0.05f + crunch * 0.09f;
                float sy = 1f + hopPulse * 0.10f + crunch * 0.06f;
                float sz = 1f - hopPulse * 0.04f - crunch * 0.12f;
                carPivot.localScale = new Vector3(sx, sy, sz);
            }
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = new Vector3(0f, Mathf.Sin(engineBobTime) * 0.04f + hopY + stunHopY, 0f);
                float yaw = Mathf.Clamp(lateralSpeed * 1.0f, -22f, 22f) + stunYaw;
                float roll = Mathf.Clamp(-lateralSpeed * 0.68f, -13f, 13f) + bumpShake + stunRoll;
                carTiltRoot.localRotation = Quaternion.Euler(hopPitch + stunPitch + boostPitch, yaw, roll);
            }
            if (carContactShadow)
            {
                float shadowScale = Mathf.Lerp(1f, 0.82f, Mathf.Clamp01((hopY + stunHopY) / 0.5f));
                carContactShadow.localScale = new Vector3(4.15f * shadowScale, 5.85f * shadowScale, 1f);
            }

            wheelSpinAngle += (moveZ / 0.32f) * Mathf.Rad2Deg;
            ApplyWheelRotations(Mathf.Clamp(lateralSpeed * 2.2f, -26f, 26f));

            // Keep car solidly visible during post-bump protection (no harsh dated blinking-invisible flicker!)
            if (bumpCooldown > 0f)
                bumpCooldown = Mathf.Max(0f, bumpCooldown - dt);

            if (bumpMessageTimer > 0f)
            {
                bumpMessageTimer -= dt;
                if (bumpMessageTimer <= 0f)
                    HintChanged?.Invoke(Hint);
            }

            nextSpawnZ -= moveZ;
            while (nextSpawnZ < PageHalfZ)
                SpawnNextPattern();

            // Update & collect 3D letters (safe loop even if FinishRun clears the list!)
            for (int i = activeLetters.Count - 1; i >= 0; i--)
            {
                if (i >= activeLetters.Count) continue;
                var item = activeLetters[i];
                if (!item.Root) { activeLetters.RemoveAt(i); continue; }

                item.Z -= moveZ;
                if (item.Collected)
                {
                    item.CollectAnim += dt * 3.1f;
                    float u = Mathf.Clamp01(item.CollectAnim);
                    item.Root.transform.localPosition = new Vector3(item.X, 0f, item.Z);
                    if (item.Visual)
                    {
                        // Snappy 3-beat elastic pop -> joyful celebratory twirl -> soar into light!
                        float rise = 1.65f + (1f - (1f - u) * (1f - u)) * 3.1f;
                        float popScale = u < 0.28f
                            ? Mathf.Lerp(1.0f, 1.38f, Mathf.Sin((u / 0.28f) * Mathf.PI * 0.5f))
                            : Mathf.Lerp(1.38f, 0f, Mathf.Pow((u - 0.28f) / 0.72f, 1.55f));
                        item.Visual.localPosition = new Vector3(0f, rise, 0f);
                        item.Visual.localRotation = Quaternion.Euler(-38f * (1f - u * 0.5f), 180f + u * u * 360f, 0f);
                        item.Visual.localScale = Vector3.one * popScale;
                    }
                    if (item.Shadow) item.Shadow.localScale = Vector3.one * Mathf.Lerp(2.4f, 0f, Mathf.Clamp01(u * 1.6f));
                    if (item.AuraRing) item.AuraRing.localScale = Vector3.one * Mathf.Lerp(3.5f, 6.2f, u) * (1f - u);
                    if (item.BodyHalo) item.BodyHalo.localScale = Vector3.one * Mathf.Lerp(4.0f, 7.0f, u) * (1f - u);
                    if (item.OrbitPivot)
                    {
                        item.OrbitPivot.localPosition = new Vector3(0f, 1.75f + u * 2.4f, 0f);
                        item.OrbitPivot.localRotation = Quaternion.Euler(14f, breezeTime * 420f, 0f);
                        item.OrbitPivot.localScale = Vector3.one * Mathf.Lerp(1.25f, 0f, u);
                    }
                    if (u >= 1f)
                    {
                        Destroy(item.Root);
                        activeLetters.RemoveAt(i);
                    }
                    continue;
                }

                float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(item.Z)) / 1.9f);
                float bobSin = Mathf.Sin(engineBobTime * 0.45f + item.BobPhase);
                float bobY = 1.65f + bobSin * 0.26f;
                float swayYaw = Mathf.Sin(engineBobTime * 0.35f + item.BobPhase) * 16f;
                item.Root.transform.localPosition = new Vector3(item.X, 0f, item.Z);
                item.Root.transform.localScale = Vector3.one * edgeMask;
                if (item.Visual)
                {
                    float pulse = 1f + Mathf.Sin(engineBobTime * 0.55f + item.BobPhase) * 0.045f;
                    item.Visual.localPosition = new Vector3(0f, bobY - 0.10f, 0f);
                    item.Visual.localRotation = Quaternion.Euler(-38f, 180f + swayYaw, 0f);
                    item.Visual.localScale = Vector3.one * pulse;
                }
                if (item.Shadow)
                {
                    float s = 1f - bobSin * 0.12f;
                    item.Shadow.localScale = new Vector3(2.85f * s, 2.25f * s, 1f);
                }
                if (item.AuraRing)
                {
                    float ringPulse = 1f + Mathf.Sin(breezeTime * 3.4f + item.BobPhase) * 0.08f;
                    item.AuraRing.localRotation = Quaternion.Euler(90f, breezeTime * 55f + item.BobPhase * 30f, 0f);
                    item.AuraRing.localScale = new Vector3(3.35f * ringPulse, 3.35f * ringPulse, 1f);
                }
                if (item.BodyHalo && item.Visual)
                {
                    float haloPulse = 1f + Mathf.Sin(breezeTime * 2.8f + item.BobPhase) * 0.08f;
                    item.BodyHalo.localScale = Vector3.one * (3.75f * haloPulse);
                    if (activeCamera)
                    {
                        item.BodyHalo.position = item.Visual.position + activeCamera.transform.forward * 0.011f;
                        item.BodyHalo.rotation = activeCamera.transform.rotation * Quaternion.Euler(0f, 0f, breezeTime * 28f + item.BobPhase * 25f);
                    }
                    else
                    {
                        item.BodyHalo.localPosition = new Vector3(0f, bobY - 0.05f, 0.35f);
                    }
                }
                if (item.OrbitPivot)
                {
                    item.OrbitPivot.localPosition = new Vector3(0f, bobY + 0.05f, 0f);
                    item.OrbitPivot.localRotation = Quaternion.Euler(14f, breezeTime * 105f + item.BobPhase * 40f, 0f);
                    if (activeCamera)
                    {
                        for (int c = 0; c < item.OrbitPivot.childCount; c++)
                            item.OrbitPivot.GetChild(c).rotation = activeCamera.transform.rotation;
                    }
                }

                // Generous, smooth pickup hitbox so collecting letters feels joyful & forgiving!
                float dx = Mathf.Abs(carX - item.X);
                float dz = Mathf.Abs(item.Z - CarZ);
                if (dx < 2.25f && dz < 2.45f)
                {
                    CollectLetter(item);
                    if (state != State.Running)
                        return; // FinishRun cleared lists; exit cleanly without out-of-range access!
                    continue;
                }

                if (item.Z < -PageHalfZ)
                {
                    Destroy(item.Root);
                    activeLetters.RemoveAt(i);
                }
            }

            // Update & check obstacles (-1 Thinking Bar on hit)
            for (int i = activeObstacles.Count - 1; i >= 0; i--)
            {
                if (i >= activeObstacles.Count) continue;
                var obs = activeObstacles[i];
                if (!obs.Root) { activeObstacles.RemoveAt(i); continue; }

                obs.Z -= moveZ;
                if (obs.Hit)
                {
                    // Natural physical knock-aside tumble off the road (never floats straight up like a balloon!)
                    obs.HitAnim += dt * 2.6f;
                    float u = Mathf.Clamp01(obs.HitAnim);
                    float pushX = obs.KnockDir * Mathf.Lerp(0f, 3.4f, 1f - (1f - u) * (1f - u));
                    float pushZ = Mathf.Lerp(0f, 1.8f, 1f - (1f - u) * (1f - u));
                    float bounceY = Mathf.Sin(u * Mathf.PI) * 0.72f;
                    float fadeScale = u < 0.65f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.65f) / 0.35f);
                    obs.Root.transform.localPosition = new Vector3(obs.X + pushX, bounceY, obs.Z + pushZ);
                    obs.Root.transform.localRotation = Quaternion.Euler(u * 65f, u * 40f * obs.KnockDir, -u * 95f * obs.KnockDir);
                    obs.Root.transform.localScale = obs.BaseScale * fadeScale;
                    if (u >= 1f)
                    {
                        Destroy(obs.Root);
                        activeObstacles.RemoveAt(i);
                    }
                    continue;
                }

                float edgeMask = Mathf.Clamp01((PageHalfZ - Mathf.Abs(obs.Z)) / 1.9f);
                obs.Root.transform.localPosition = new Vector3(obs.X, 0f, obs.Z);
                obs.Root.transform.localScale = obs.BaseScale * edgeMask;

                if (bumpCooldown <= 0f)
                {
                    float dx = Mathf.Abs(carX - obs.X);
                    float dz = Mathf.Abs(obs.Z - CarZ);
                    if (dx < obs.HalfWidth + 0.34f && dz < obs.HalfLength + 0.72f)
                    {
                        obs.Hit = true;
                        obs.HitAnim = 0f;
                        obs.KnockDir = obs.X >= carX ? 1f : -1f;
                        OnObstacleHit(obs);
                        continue;
                    }
                }

                if (obs.Z < -PageHalfZ)
                {
                    Destroy(obs.Root);
                    activeObstacles.RemoveAt(i);
                }
            }
        }

        private void CollectLetter(CollectibleLetter item)
        {
            item.Collected = true;
            item.CollectAnim = 0f;
            int prev = thinkingLevel;
            thinkingLevel = Mathf.Min(maxThinkingLevel, thinkingLevel + 1);

            if (thinkingLevel > 0)
                SetDragGuideVisible(false);
            ArAudioManager.Instance?.PlayC2WinBell();

            carHopping = true;
            carHopTimer = 0f;
            bool hitMilestone = (thinkingLevel == 3 || thinkingLevel == 6 || thinkingLevel == 9) && thinkingLevel > prev;
            collectLightPulse = hitMilestone ? 1.0f : 0.52f;
            if (hitMilestone)
                milestoneBoostTimer = 0.45f;
            TryHaptic();
            ArAudioManager.Instance?.PlayC2LetterCollect(thinkingLevel / (float)Mathf.Max(1, maxThinkingLevel));
            if (hitMilestone)
                ArAudioManager.Instance?.PlayC2Milestone();

            // Layered joyful pickup VFX: expanding magic shockwave ring + HDR spinning stars + dreamy bokeh light orbs!
            Vector3 eatPos = new Vector3(item.X, 1.85f, item.Z);
            Color ringCol = Color.Lerp(
                new Color(0.58f, 1.25f, 1.42f, 0.92f),
                new Color(1.42f, 1.02f, 0.24f, 0.95f),
                envVitality);
            SpawnEffectRing(new Vector3(item.X, 0.14f, item.Z), 2.1f, 6.4f, 0.38f, ringCol, 140f);
            SpawnSparkleBurst(eatPos, hitMilestone ? 18 : 11, hitMilestone ? 5.2f : 4.2f);
            SpawnGlowMotes(eatPos, hitMilestone ? 14 : 9);

            // Extra milestone breakthrough fanfare at 3 / 6 / 9: wide golden sunburst ring + mini confetti pop!
            if (hitMilestone)
            {
                Vector3 carPos = new Vector3(carX, 1.7f, CarZ);
                SpawnEffectRing(new Vector3(carX, 0.16f, CarZ + 0.5f), 2.4f, 7.6f, 0.52f, new Color(1.45f, 1.18f, 0.30f, 0.92f), -90f);
                SpawnConfettiBurst(carPos + new Vector3(0f, 0.5f, 0.8f), 16);
                SpawnSparkleBurst(carPos, 14, 4.8f);
            }
            ThinkingChanged?.Invoke(thinkingLevel, thinkingLevel - prev);

            if (thinkingLevel >= maxThinkingLevel)
            {
                FinishRun();
            }
            else
            {
                HintChanged?.Invoke(Hint);
            }
        }

        private void OnObstacleHit(RoadObstacle obs)
        {
            int prev = thinkingLevel;
            thinkingLevel = Mathf.Max(0, thinkingLevel - 1);

            // Natural recoil + brief dizzy pause ("choáng choáng") -> smooth resume!
            bumpStunTimer = BumpStunDuration;
            bumpCooldown = 1.65f;
            bumpWobbleTimer = 0.35f;
            bumpMessageTimer = 1.6f;
            bumpLightFlash = 0.55f;
            TryHaptic();
            ArAudioManager.Instance?.PlayC2ObstacleHit();

            // Clean neutral dust puff on impact (never happy collectible sparkles!)
            if (carDustVfx)
                carDustVfx.Emit(10);
            ThinkingChanged?.Invoke(thinkingLevel, thinkingLevel - prev);

            // Spec Rule 2 & 5: If bar returns to 0, re-show the drag hand guide!
            if (thinkingLevel == 0)
                SetDragGuideVisible(true);

            HintChanged?.Invoke(Hint);
        }

        private void FinishRun()
        {
            state = State.Completed;
            celebrationTimer = 0f;
            celebrationSparkleTimer = 0f;
            celebrationStage = 0;
            bumpCooldown = 0f;
            bumpStunTimer = 0f;
            bumpMessageTimer = 0f;
            collectLightPulse = 1.25f;
            if (carDizzyPivot) carDizzyPivot.gameObject.SetActive(false);
            SetDragGuideVisible(false);
            ArAudioManager.Instance?.PlayC2WinBell();

            for (int i = 0; i < carRenderers.Count; i++)
                if (carRenderers[i]) carRenderers[i].enabled = true;

            for (int i = 0; i < activeLetters.Count; i++)
                if (activeLetters[i].Root) Destroy(activeLetters[i].Root);
            activeLetters.Clear();
            for (int i = 0; i < activeObstacles.Count; i++)
            {
                if (activeObstacles[i].Root)
                {
                    // Dissolve remaining obstacles cleanly into harmless sparkles!
                    SpawnGlowMotes(new Vector3(activeObstacles[i].X, 1.1f, activeObstacles[i].Z), 4);
                    Destroy(activeObstacles[i].Root);
                }
            }
            activeObstacles.Clear();

            // Grand Victory Fanfare Opening Burst right around Milo (kept cleanly inside page bounds)!
            Vector3 heroPos = new Vector3(carX, 2.0f, CarZ + 1.0f);
            SpawnEffectRing(new Vector3(carX, 0.16f, CarZ + 0.6f), 2.4f, 8.2f, 0.58f, new Color(1.48f, 1.18f, 0.26f, 0.94f), 110f);
            SpawnSparkleBurst(heroPos, 24, 6.0f);
            SpawnGlowMotes(heroPos, 16);
            SpawnConfettiBurst(heroPos + new Vector3(0f, 0.5f, 0.6f), 34);
            HintChanged?.Invoke(Hint);
            // Chapter 2 skips the bottom "HOÀN THÀNH!" banner and transitions straight to the
            // sticker reward screen right after Milo's celebratory hop & star-trail turbo zoom!
        }

        private void TickCelebration(float dt)
        {
            celebrationTimer += dt;
            const float cheerDuration = 0.78f;
            const float launchDuration = 1.25f;

            float driveSpeed = celebrationTimer < cheerDuration ? 3.8f : Mathf.Lerp(5.0f, 16.5f, Mathf.Clamp01((celebrationTimer - cheerDuration) / 0.55f));
            float moveZ = driveSpeed * dt;
            ScrollRoadAndScenery(moveZ);

            carX = Mathf.SmoothDamp(carX, 0f, ref carXVelocity, 0.16f, 30f, dt);

            // Staged twin side firework bursts + radiant rings framing the road during the joyful victory cheer!
            if (celebrationStage == 0 && celebrationTimer >= 0.22f)
            {
                celebrationStage = 1;
                Vector3 leftBurst = new Vector3(-2.6f, 2.4f, CarZ + 4.8f);
                SpawnEffectRing(new Vector3(-2.6f, 0.15f, CarZ + 4.8f), 1.5f, 6.4f, 0.46f, new Color(0.55f, 1.32f, 1.48f, 0.90f), -130f);
                SpawnSparkleBurst(leftBurst, 16, 5.2f);
                SpawnConfettiBurst(leftBurst, 22);
            }
            else if (celebrationStage == 1 && celebrationTimer >= 0.46f)
            {
                celebrationStage = 2;
                Vector3 rightBurst = new Vector3(2.6f, 2.4f, CarZ + 6.4f);
                SpawnEffectRing(new Vector3(2.6f, 0.15f, CarZ + 6.4f), 1.5f, 6.4f, 0.46f, new Color(1.45f, 0.68f, 0.92f, 0.90f), 130f);
                SpawnSparkleBurst(rightBurst, 16, 5.2f);
                SpawnConfettiBurst(rightBurst, 22);
            }
            else if (celebrationStage == 2 && celebrationTimer >= cheerDuration)
            {
                celebrationStage = 3;
                // Turbo Launch Shockwave Ring + Golden Boost Burst!
                collectLightPulse = 0.95f;
                SpawnEffectRing(new Vector3(carX, 0.16f, CarZ + 0.4f), 2.2f, 7.8f, 0.48f, new Color(1.48f, 1.24f, 0.34f, 0.94f), 160f);
                SpawnSparkleBurst(new Vector3(carX, 1.5f, CarZ - 0.5f), 20, 5.5f);
                SpawnGlowMotes(new Vector3(carX, 1.4f, CarZ - 0.5f), 14);
            }

            // Phase 1 (0..0.78s): Two bouncy celebratory hops ("Yay!") with playful squash-stretch & wiggle!
            // Phase 2 (0.78..2.03s): Heroic nose-up turbo launch off the top of the page streaming a glittering star & confetti trail!
            float carZ = CarZ;
            float carScaleMul = 1f;
            float happyBob = 0f;
            float sx = 1f, sy = 1f, sz = 1f;
            float pitch = 0f;
            float yaw = 0f;
            float roll = 0f;

            if (celebrationTimer < cheerDuration)
            {
                float hopWave = Mathf.Abs(Mathf.Sin((celebrationTimer / cheerDuration) * Mathf.PI * 2f));
                happyBob = hopWave * 0.62f;
                sx = 1f - hopWave * 0.06f;
                sy = 1f + hopWave * 0.12f;
                sz = 1f - hopWave * 0.05f;
                pitch = -hopWave * 7.5f;
                yaw = Mathf.Sin(celebrationTimer * 12f) * 8.5f;
                roll = Mathf.Cos(celebrationTimer * 12f) * 5.5f;
            }
            else
            {
                float u = Mathf.Clamp01((celebrationTimer - cheerDuration) / launchDuration);
                float easeIn = u * u * (1.25f - 0.25f * u);
                carZ = Mathf.Lerp(CarZ, PageHalfZ + 1.8f, easeIn);
                carScaleMul = Mathf.Clamp01((PageHalfZ + 1.8f - carZ) / 3.4f);
                happyBob = Mathf.Abs(Mathf.Sin(celebrationTimer * 9f)) * 0.22f;
                pitch = Mathf.Lerp(-10.5f, -3.5f, u);
                sx = 0.94f;
                sy = 1.04f;
                sz = 1.08f;
            }

            if (carPivot)
            {
                carPivot.localPosition = new Vector3(carX, 0f, carZ);
                carPivot.localScale = new Vector3(sx, sy, sz) * carScaleMul;
            }
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = new Vector3(0f, happyBob, 0f);
                carTiltRoot.localRotation = Quaternion.Euler(pitch, yaw, roll);
            }

            wheelSpinAngle += (moveZ / 0.32f) * Mathf.Rad2Deg;
            ApplyWheelRotations(0f);

            // Continuous glittering star, bokeh & confetti trail streaming behind Milo during launch!
            celebrationSparkleTimer += dt;
            float trailInterval = celebrationTimer < cheerDuration ? 0.18f : 0.085f;
            if (celebrationSparkleTimer >= trailInterval && carScaleMul > 0.12f)
            {
                celebrationSparkleTimer = 0f;
                float clampedZ = Mathf.Clamp(carZ - 1.35f, -PageHalfZ + 1.2f, PageHalfZ - 1.0f);
                Vector3 trailPos = new Vector3(
                    carX + UnityEngine.Random.Range(-1.45f, 1.45f),
                    UnityEngine.Random.Range(1.1f, 2.5f),
                    clampedZ);
                SpawnSparkleBurst(trailPos, 7, 4.2f);
                SpawnGlowMotes(trailPos, 5);
                if (celebrationTimer >= cheerDuration)
                    SpawnConfettiBurst(trailPos, 6);
            }

            if (state == State.Completed && celebrationTimer >= cheerDuration + launchDuration + 0.05f)
                ClaimReward();
        }

        private void SpawnSparkleBurst(Vector3 localPos, int count, float speed)
        {
            if (burstVfx)
            {
                burstVfx.transform.localPosition = new Vector3(localPos.x, Mathf.Max(1.1f, localPos.y), localPos.z);
                burstVfx.Emit(count);
            }
        }

        private void SpawnGlowMotes(Vector3 localPos, int count)
        {
            if (glowMoteVfx)
            {
                glowMoteVfx.transform.localPosition = new Vector3(localPos.x, Mathf.Max(1.0f, localPos.y), localPos.z);
                glowMoteVfx.Emit(count);
            }
        }

        private void SpawnConfettiBurst(Vector3 localPos, int count)
        {
            if (confettiVfx)
            {
                confettiVfx.transform.localPosition = new Vector3(localPos.x, Mathf.Max(1.2f, localPos.y), localPos.z);
                confettiVfx.Emit(count);
            }
        }

        private void SpawnEffectRing(Vector3 localPos, float startScale, float endScale, float duration, Color color, float spinSpeed)
        {
            if (!quadMesh || !vfxRingMat || !sparkleRoot) return;
            var go = new GameObject("EffectRing");
            go.transform.SetParent(sparkleRoot, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(90f, UnityEngine.Random.Range(0f, 360f), 0f);
            go.transform.localScale = new Vector3(startScale, startScale, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = vfxRingMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ringPropBlock ??= new MaterialPropertyBlock();
            ringPropBlock.SetColor(IdBaseColor, color);
            mr.SetPropertyBlock(ringPropBlock);

            effectRings.Add(new EffectRing
            {
                Transform = go.transform,
                Renderer = mr,
                BaseColor = color,
                StartScale = startScale,
                EndScale = endScale,
                Age = 0f,
                Duration = Mathf.Max(0.1f, duration),
                SpinSpeed = spinSpeed
            });
        }

        private void TickSparkles(float dt)
        {
            for (int i = sparkles.Count - 1; i >= 0; i--)
            {
                var sp = sparkles[i];
                sp.Age += dt;
                if (sp.Age >= sp.Lifetime || !sp.Transform)
                {
                    if (sp.Transform) Destroy(sp.Transform.gameObject);
                    sparkles.RemoveAt(i);
                    continue;
                }
                sp.Velocity.y -= 7.5f * dt;
                sp.Transform.localPosition += sp.Velocity * dt;
                if (activeCamera)
                    sp.Transform.rotation = activeCamera.transform.rotation;
                float u = sp.Age / sp.Lifetime;
                float s = sp.BaseScale * (u < 0.2f ? u / 0.2f : 1f - (u - 0.2f) / 0.8f);
                sp.Transform.localScale = Vector3.one * Mathf.Max(0.01f, s);
            }

            // Animate expanding magic pickup & victory sunburst ripple rings!
            for (int i = effectRings.Count - 1; i >= 0; i--)
            {
                var r = effectRings[i];
                r.Age += dt;
                if (r.Age >= r.Duration || !r.Transform)
                {
                    if (r.Transform) Destroy(r.Transform.gameObject);
                    effectRings.RemoveAt(i);
                    continue;
                }
                float u = r.Age / r.Duration;
                float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
                float scale = Mathf.Lerp(r.StartScale, r.EndScale, easeOut);
                r.Transform.localScale = new Vector3(scale, scale, 1f);
                r.Transform.Rotate(0f, 0f, r.SpinSpeed * dt, Space.Self);
                if (r.Renderer)
                {
                    float alpha = r.BaseColor.a * (1f - u * u);
                    Color c = r.BaseColor;
                    c.a = alpha;
                    ringPropBlock ??= new MaterialPropertyBlock();
                    ringPropBlock.SetColor(IdBaseColor, c);
                    r.Renderer.SetPropertyBlock(ringPropBlock);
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

        private static void TryHaptic()
        {
            if (Application.isMobilePlatform && PlayerPrefs.GetInt("RungChuongVang.Settings.Phản hồi chạm", 1) == 1)
                Handheld.Vibrate();
        }

        private void OnDestroy()
        {
            ClearDynamicObjects();
            for (int i = 0; i < runtimeRoadMaterials.Count; i++)
                if (runtimeRoadMaterials[i]) Destroy(runtimeRoadMaterials[i]);
            runtimeRoadMaterials.Clear();
            if (plinthMat) Destroy(plinthMat);
            if (pageDropShadowMat) Destroy(pageDropShadowMat);
            if (contactShadowMat) Destroy(contactShadowMat);
            if (letterShadowMat) Destroy(letterShadowMat);
            if (letterAuraRingMat) Destroy(letterAuraRingMat);
            if (letterBodyHaloMat) Destroy(letterBodyHaloMat);
            if (letterOrbitStarMat) Destroy(letterOrbitStarMat);
            if (vfxStarMat) Destroy(vfxStarMat);
            if (vfxOrbMat) Destroy(vfxOrbMat);
            if (vfxConfettiMat) Destroy(vfxConfettiMat);
            if (vfxRingMat) Destroy(vfxRingMat);
            if (vfxDustMat) Destroy(vfxDustMat);
            if (contactShadowTex) Destroy(contactShadowTex);
            if (letterAuraRingTex) Destroy(letterAuraRingTex);
            if (letterBodyHaloTex) Destroy(letterBodyHaloTex);
            if (pageDropShadowTex) Destroy(pageDropShadowTex);
            if (vfxOrbTex) Destroy(vfxOrbTex);
            if (vfxConfettiTex) Destroy(vfxConfettiTex);
            if (sparkleMaterials != null)
                foreach (var m in sparkleMaterials)
                    if (m) Destroy(m);
            if (sparkleTexture) Destroy(sparkleTexture);
        }
    }
}
