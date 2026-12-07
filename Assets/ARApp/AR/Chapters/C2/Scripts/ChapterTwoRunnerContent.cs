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
        [Header("C2 Models (exported from Chuong2.blend & ChuCai_ChuSo.blend)")]
        [SerializeField] private GameObject carModelAsset;
        [SerializeField] private GameObject roadModelAsset;
        [SerializeField] private GameObject propsModelAsset;
        [SerializeField] private GameObject lettersModelAsset;
        [SerializeField] private Shader dioramaClipShader;
        [SerializeField] private Shader transparentUnlitShader;

        [Header("Gameplay Tuning")]
        [SerializeField, Min(5)] private int maxThinkingLevel = 10;
        [SerializeField] private float baseSpeed = 4.0f;
        [SerializeField] private float maxSpeed = 5.8f;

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
        }

        private sealed class RoadsideProp
        {
            public Transform Transform;
            public Vector3 BaseScale;
            public Quaternion BaseRotation;
            public float X;
            public float Y;
            public float Z;
            public int UnlockTier; // 0 = always present (verge rocks/stumps), 1 = lvl 3+, 2 = lvl 6+, 3 = lvl 9+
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
        private readonly List<CarWheel> carWheels = new();
        private readonly List<Renderer> carRenderers = new();
        private readonly List<Material> runtimeRoadMaterials = new();
        private readonly List<Material> celMoodMaterials = new();
        private readonly List<Material> carCelMaterials = new();
        private readonly List<RaycastResult> uiRaycastHits = new();

        private readonly List<Transform> letterPrototypes = new();
        private readonly List<char> letterPrototypeChars = new();
        private readonly List<Transform> obstaclePrototypes = new();
        private readonly List<Transform> vergeRockPrototypes = new();
        private readonly List<Transform> vergeStumpPrototypes = new();
        private readonly List<Transform> treePrototypes = new();
        private readonly List<Transform> bushPrototypes = new();

        private Camera activeCamera;
        private Transform worldRoot;
        private Transform roadBeltRoot;
        private Transform carPivot;
        private Transform carTiltRoot;
        private Transform carContactShadow;
        private Transform dynamicRoot;
        private Transform sceneryRoot;
        private Transform sparkleRoot;
        private GameObject prototypePoolRoot;
        private Light keyLight;
        private Material plinthMat;
        private Material pageDropShadowMat;
        private Material contactShadowMat;
        private Texture2D contactShadowTex;
        private Texture2D pageDropShadowTex;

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

        // Bump & celebration feedback
        private float bumpCooldown;
        private float bumpWobbleTimer;
        private float bumpMessageTimer;
        private float celebrationTimer;
        private float celebrationSparkleTimer;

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
        private static readonly int IdGrassTipGrad = Shader.PropertyToID("_GrassTipGrad");
        private static readonly int IdDesaturate = Shader.PropertyToID("_Desaturate");
        private static readonly int IdSmoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int IdFogColor = Shader.PropertyToID("_FogColor");
        private static readonly int IdFogAmount = Shader.PropertyToID("_FogAmount");
        private static readonly int IdUseClip = Shader.PropertyToID("_UseClip");
        private static readonly int IdClipCenter = Shader.PropertyToID("_ClipCenter");
        private static readonly int IdClipRight = Shader.PropertyToID("_ClipRight");
        private static readonly int IdClipForward = Shader.PropertyToID("_ClipForward");
        private static readonly int IdClipHalfSize = Shader.PropertyToID("_ClipHalfSize");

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
                    return "Kéo trái / phải lái xe ăn chữ cái!";
                if (thinkingLevel >= 9)
                    return "Sắp thoát khỏi Vùng Đờ Đẫn rồi!";
                if (thinkingLevel >= 6)
                    return "Khu rừng đang xanh tươi lên rồi kìa!";
                if (thinkingLevel >= 3)
                    return "Cây xanh bắt đầu mọc lên rồi!";
                return "Kéo xe ăn chữ cái để tăng suy nghĩ!";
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
            BuildShadowAndSparkleAssets();
            BuildDioramaPlinth();
            BuildPrototypes();
            BuildScrollingRoadBelt();
            BuildRoadsideForestPool();
            BuildPlayerCar();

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

            // Exact Blender Road_Sun angle (~34° elevation from left-back -> right-front) so tall pine trees
            // cast long, crisp, pointed cerulean-blue silhouettes diagonally across the cream dirt road!
            keyLight = CreateDioramaSpot(
                rig,
                "C2_RoadSun",
                new Vector3(-0.38f, 0.28f, 0.22f),
                new Vector3(0.02f, 0.010f, -0.02f),
                new Color(1.00f, 0.97f, 0.90f),
                intensity: 0.34f,
                range: 2.2f,
                spotAngle: 86f,
                innerAngle: 72f,
                castShadows: true);
            keyLight.shadowStrength = 1.0f; // Cel shader controls exact Blender shadow tint (0.397, 0.565, 0.716)!
            keyLight.shadowBias = 0.0025f;
            keyLight.shadowNormalBias = 0.015f;
            keyLight.shadowNearPlane = 0.08f;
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

            // Soft radial contact shadow under car, rocks/logs, and hovering 3D letters
            contactShadowTex = CreateRadialShadowTexture(64);
            contactShadowMat = CreateTransparentUnlit(unlitShader, contactShadowTex, new Color(0.08f, 0.07f, 0.05f, 0.42f), (int)RenderQueue.Transparent - 5);

            // Soft rectangular ambient shadow under the diorama plinth onto the book page
            pageDropShadowTex = CreateSoftBoxShadowTexture(64);
            pageDropShadowMat = CreateTransparentUnlit(unlitShader, pageDropShadowTex, new Color(0.04f, 0.04f, 0.03f, 0.34f), (int)RenderQueue.Transparent - 12);

            sparkleTexture = CreateSparkleTexture();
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

        private Material CreateGhibliCelMaterial(Material src, bool clipToPage, bool isCar = false)
        {
            Shader celShader = dioramaClipShader ? dioramaClipShader : Shader.Find("ARApp/Chapter2/DioramaClipLit");
            if (!celShader || !src) return src ? new Material(src) : null;

            var m = new Material(celShader) { name = src.name + "_GhibliCel" };
            if (src.HasProperty(IdBaseMap))
                m.SetTexture(IdBaseMap, src.GetTexture(IdBaseMap));

            string n = src.name;
            Color baseCol = src.HasProperty(IdBaseColor) ? src.GetColor(IdBaseColor) : Color.white;
            float topStrength = 0f;
            Color topCol = Color.green;
            float grassTip = 0f;

            // Exact Linear RGB colors from Chuong2.blend converted via .gamma so GPU receives identical Blender tones!
            if (n == "Road_Dirt" || n == "Road_Grass")
                baseCol = Color.white;
            else if (n == "Road_GrassBlade")
            {
                baseCol = Color.white;
                grassTip = 1f; // Exact Blender UV2.y 0.84 -> 1.18 base-to-tip sunlight gradient!
            }
            else if (n == "Road_Bank")
                baseCol = new Color(0.434f, 0.231f, 0.102f).gamma;
            else if (n == "Prop_Rock")
            {
                baseCol = new Color(0.571f, 0.546f, 0.456f).gamma;
                topCol = new Color(0.314f, 0.565f, 0.068f).gamma; // Mossy green cap on rocks!
                topStrength = 1.0f;
            }
            else if (n == "Prop_Bush")
            {
                baseCol = new Color(0.072f, 0.323f, 0.084f).gamma;
                topCol = new Color(0.262f, 0.565f, 0.076f).gamma; // Sunlit bright crown on bushes!
                topStrength = 0.90f;
            }
            else if (n == "Prop_Fern")
                baseCol = new Color(0.050f, 0.283f, 0.080f).gamma;
            else if (n == "Prop_Bark")
                baseCol = new Color(0.270f, 0.058f, 0.030f).gamma;
            else if (n == "Prop_WoodCut")
                baseCol = new Color(0.807f, 0.527f, 0.270f).gamma;
            else if (n == "Prop_FlowerRed")
                baseCol = new Color(0.807f, 0.051f, 0.042f).gamma;
            else if (n == "Flower_White")
                baseCol = new Color(0.956f, 0.939f, 0.855f).gamma;
            else if (n == "Flower_Pink")
                baseCol = new Color(0.905f, 0.644f, 0.045f).gamma;
            else if (n == "Flower_Lilac")
                baseCol = new Color(0.922f, 0.397f, 0.539f).gamma;
            else if (n == "Flower_Center")
                baseCol = new Color(0.888f, 0.397f, 0.042f).gamma;
            else if (n == "Flower_Stem")
                baseCol = new Color(0.112f, 0.323f, 0.040f).gamma;
            else if (n.StartsWith("tripo_", StringComparison.Ordinal) || n == "Xe_Milo_Cel")
                baseCol = Color.white;

            m.SetColor(IdBaseColor, baseCol);
            m.SetColor(IdTopColor, topCol);
            m.SetFloat(IdTopStrength, topStrength);
            m.SetFloat(IdGrassTipGrad, grassTip);
            m.SetFloat(IdUseClip, clipToPage ? 1f : 0f);
            m.SetColor(IdShadowTint, isCar
                ? new Color(0.600f, 0.670f, 0.780f).gamma
                : new Color(0.397f, 0.565f, 0.716f).gamma);
            m.SetColor(IdSunTint, new Color(1.00f, 0.99f, 0.96f));

            runtimeRoadMaterials.Add(m);
            if (isCar) carCelMaterials.Add(m);
            else celMoodMaterials.Add(m);
            return m;
        }

        private void ApplyGhibliCelToHierarchy(GameObject root, Dictionary<string, Material> cache, bool isCar = false)
        {
            foreach (var mr in root.GetComponentsInChildren<Renderer>(true))
            {
                var orig = mr.sharedMaterials;
                var mapped = new Material[orig.Length];
                for (int i = 0; i < orig.Length; i++)
                {
                    var src = orig[i];
                    if (!src) continue;
                    string key = (isCar ? "CAR_" : "PROP_") + src.name;
                    if (!cache.TryGetValue(key, out var cm))
                    {
                        cm = CreateGhibliCelMaterial(src, clipToPage: false, isCar: isCar);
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
                foreach (Transform ch in inst.transform)
                {
                    if (!ch.name.StartsWith("Chu_", StringComparison.Ordinal) || ch.name.Length < 5)
                        continue;
                    letterPrototypes.Add(ch);
                    letterPrototypeChars.Add(ch.name[4]);
                }
            }

            if (propsModelAsset)
            {
                var inst = Instantiate(propsModelAsset, prototypePoolRoot.transform, false);
                var propMatCache = new Dictionary<string, Material>(StringComparer.Ordinal);
                ApplyGhibliCelToHierarchy(inst, propMatCache, isCar: false);
                foreach (Transform ch in inst.transform)
                {
                    string n = ch.name;
                    if (n.Contains("Rock_A") || n.Contains("Rock_B"))
                    {
                        obstaclePrototypes.Add(ch);
                        vergeRockPrototypes.Add(ch);
                    }
                    else if (n.Contains("Stump_B"))
                    {
                        obstaclePrototypes.Add(ch);
                        vergeStumpPrototypes.Add(ch);
                    }
                    else if (n.Contains("Log_B"))
                    {
                        obstaclePrototypes.Add(ch);
                    }
                    else if (n.Contains("Pine"))
                    {
                        treePrototypes.Add(ch);
                    }
                    else if (n.Contains("Bush") || n.Contains("Fern"))
                    {
                        bushPrototypes.Add(ch);
                    }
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
            Vector4 halfSize = new Vector4(ClipHalfMetersX, ClipHalfMetersZ, 0.048f, 0.008f);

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

            // Layer 0 (Always present even in Vùng Đờ Đẫn!): natural verge rocks & weathered stumps
            if (vergeRockPrototypes.Count > 0)
            {
                for (int i = 0; i < 10; i++)
                {
                    var proto = vergeRockPrototypes[i % vergeRockPrototypes.Count];
                    int side = (i % 2 == 0) ? -1 : 1;
                    float x = side * (5.65f + (float)rng.NextDouble() * 1.9f);
                    float z = -PageHalfZ + ((i + 0.3f) / 10f) * span + (float)(rng.NextDouble() * 1.2 - 0.6);
                    var go = Instantiate(proto.gameObject, sceneryRoot, false);
                    go.name = "VergeRock_" + i;
                    float mul = 0.28f + (float)rng.NextDouble() * 0.20f;
                    Quaternion baseRot = proto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                    go.transform.localRotation = baseRot;
                    go.transform.localPosition = new Vector3(x, -0.04f, z);
                    go.transform.localScale = proto.localScale * mul;

                    roadsideProps.Add(new RoadsideProp
                    {
                        Transform = go.transform,
                        BaseScale = proto.localScale * mul,
                        BaseRotation = baseRot,
                        X = x,
                        Y = -0.04f,
                        Z = z,
                        UnlockTier = 0,
                        CurrentGrow = 1f,
                        SwayPhase = 0f,
                        SwayAmplitude = 0f
                    });
                }
            }

            if (vergeStumpPrototypes.Count > 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    var proto = vergeStumpPrototypes[0];
                    int side = (i % 2 == 0) ? 1 : -1;
                    float x = side * (6.2f + (float)rng.NextDouble() * 1.6f);
                    float z = -PageHalfZ + ((i + 0.6f) / 4f) * span;
                    var go = Instantiate(proto.gameObject, sceneryRoot, false);
                    go.name = "VergeStump_" + i;
                    float mul = 0.34f + (float)rng.NextDouble() * 0.14f;
                    Quaternion baseRot = proto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                    go.transform.localRotation = baseRot;
                    go.transform.localPosition = new Vector3(x, -0.04f, z);
                    go.transform.localScale = proto.localScale * mul;

                    roadsideProps.Add(new RoadsideProp
                    {
                        Transform = go.transform,
                        BaseScale = proto.localScale * mul,
                        BaseRotation = baseRot,
                        X = x,
                        Y = -0.04f,
                        Z = z,
                        UnlockTier = 0,
                        CurrentGrow = 1f,
                        SwayPhase = 0f,
                        SwayAmplitude = 0f
                    });
                }
            }

            // Layer 1-3 (Unlock at milestones 3 - 6 - 9): 24 staggered multi-height pine trees forming rich woodland edges
            if (treePrototypes.Count > 0)
            {
                for (int i = 0; i < 24; i++)
                {
                    var proto = treePrototypes[i % treePrototypes.Count];
                    int side = (i % 2 == 0) ? -1 : 1;
                    // Stagger inner & outer rows cleanly inside the 4m grass edge (|X| in [6.65, 8.85])
                    bool outerRow = (i % 4) >= 2;
                    float x = side * (outerRow ? (7.75f + (float)rng.NextDouble() * 1.10f) : (6.65f + (float)rng.NextDouble() * 1.05f));
                    float z = -PageHalfZ + (i / 24f) * span + (float)(rng.NextDouble() * 1.0 - 0.5);
                    var go = Instantiate(proto.gameObject, sceneryRoot, false);
                    go.name = "ForestTree_" + i;
                    float mul = outerRow
                        ? (0.60f + (float)rng.NextDouble() * 0.20f)
                        : (0.46f + (float)rng.NextDouble() * 0.16f);
                    Vector3 baseScale = proto.localScale * mul;
                    float leanX = (float)(rng.NextDouble() * 6.0 - 3.0);
                    float leanY = (float)(rng.NextDouble() * 6.0 - 3.0);
                    Quaternion baseRot = proto.localRotation * Quaternion.Euler(leanX, leanY, (float)rng.NextDouble() * 360f);
                    go.transform.localRotation = baseRot;
                    go.transform.localPosition = new Vector3(x, -0.25f, z);
                    go.transform.localScale = Vector3.zero;

                    int tier = (i % 3) + 1;
                    roadsideProps.Add(new RoadsideProp
                    {
                        Transform = go.transform,
                        BaseScale = baseScale,
                        BaseRotation = baseRot,
                        X = x,
                        Y = -0.25f,
                        Z = z,
                        UnlockTier = tier,
                        CurrentGrow = 0f,
                        SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                        SwayAmplitude = 1.4f + (float)rng.NextDouble() * 1.2f
                    });
                }
            }

            // Layer 1-3 Understory: 24 dense bushes, red-flower bushes & ferns tucked under the pines and along the bank
            if (bushPrototypes.Count > 0)
            {
                for (int i = 0; i < 24; i++)
                {
                    var proto = bushPrototypes[i % bushPrototypes.Count];
                    int side = (i % 2 == 0) ? 1 : -1;
                    float x = side * (5.90f + (float)rng.NextDouble() * 2.55f);
                    float z = -PageHalfZ + ((i + 0.45f) / 24f) * span + (float)(rng.NextDouble() * 0.8 - 0.4);
                    var go = Instantiate(proto.gameObject, sceneryRoot, false);
                    go.name = "ForestBush_" + i;
                    float mul = 0.54f + (float)rng.NextDouble() * 0.30f;
                    Vector3 baseScale = proto.localScale * mul;
                    Quaternion baseRot = proto.localRotation * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
                    go.transform.localRotation = baseRot;
                    go.transform.localPosition = new Vector3(x, -0.04f, z);
                    go.transform.localScale = Vector3.zero;

                    int tier = (i % 3) + 1;
                    roadsideProps.Add(new RoadsideProp
                    {
                        Transform = go.transform,
                        BaseScale = baseScale,
                        BaseRotation = baseRot,
                        X = x,
                        Y = -0.04f,
                        Z = z,
                        UnlockTier = tier,
                        CurrentGrow = 0f,
                        SwayPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                        SwayAmplitude = 2.0f + (float)rng.NextDouble() * 1.5f
                    });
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
            bumpWobbleTimer = 0f;
            bumpMessageTimer = 0f;
            celebrationTimer = 0f;
            celebrationSparkleTimer = 0f;
            patternCounter = 0;

            for (int i = 0; i < roadSegments.Count; i++)
            {
                roadSegments[i].Z = (i - 1) * SegmentLength;
                if (roadSegments[i].Transform)
                    roadSegments[i].Transform.localPosition = new Vector3(0f, 0f, roadSegments[i].Z);
            }

            for (int i = 0; i < roadsideProps.Count; i++)
            {
                var p = roadsideProps[i];
                p.CurrentGrow = p.UnlockTier == 0 ? 1f : 0f;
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

            // Park a friendly initial wave of letters ahead so the scene looks inviting while waiting for first drag
            nextSpawnZ = 6.2f;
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
                    item.Visual.localPosition = new Vector3(0f, 1.65f + bobSin * 0.26f, 0f);
                    item.Visual.localRotation = Quaternion.Euler(0f, 180f + Mathf.Sin(engineBobTime * 0.35f + item.BobPhase) * 16f, 0f);
                }
                if (item.Shadow)
                {
                    float s = 1f - bobSin * 0.12f;
                    item.Shadow.localScale = new Vector3(2.45f * s, 1.95f * s, 1f);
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
            // Wave 1 is pure friendly letters so kids learn dragging immediately!
            bool allowObstacle = patternCounter >= 2 && obstaclePrototypes.Count > 0;

            int lane = UnityEngine.Random.Range(-1, 2);
            float letterX = lane * LaneOffset;

            if (patternCounter % 3 == 1)
            {
                // 2 letters with generous spacing + 1 obstacle in another lane
                SpawnLetter(letterX, nextSpawnZ);
                SpawnLetter(letterX, nextSpawnZ + 4.8f);
                if (allowObstacle)
                {
                    int obsLane = PickOtherLane(lane);
                    SpawnObstacle(obsLane * LaneOffset, nextSpawnZ + 2.4f);
                }
                nextSpawnZ += 11.0f;
            }
            else if (patternCounter % 3 == 2)
            {
                // Relaxed diagonal drag path guiding the child smoothly across the road
                int startLane = UnityEngine.Random.value < 0.5f ? -1 : 1;
                SpawnLetter(startLane * LaneOffset, nextSpawnZ);
                SpawnLetter(0f, nextSpawnZ + 5.2f);
                SpawnLetter(-startLane * LaneOffset, nextSpawnZ + 10.4f);
                if (allowObstacle)
                    SpawnObstacle(-startLane * LaneOffset, nextSpawnZ + 1.6f);
                nextSpawnZ += 15.8f;
            }
            else
            {
                // Single hero letter + clear obstacle in another lane
                SpawnLetter(letterX, nextSpawnZ);
                if (allowObstacle)
                {
                    int obs1 = PickOtherLane(lane);
                    SpawnObstacle(obs1 * LaneOffset, nextSpawnZ + 0.6f);
                    if (thinkingLevel >= 5 && UnityEngine.Random.value < 0.35f)
                    {
                        int obs2 = -lane - obs1;
                        if (obs2 >= -1 && obs2 <= 1 && obs2 != lane && obs2 != obs1)
                            SpawnObstacle(obs2 * LaneOffset, nextSpawnZ + 0.6f);
                    }
                }
                nextSpawnZ += 9.6f;
            }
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

            var shadow = CreateContactShadow(root.transform, "LetterShadow", 2.45f, 1.95f, 0.06f);

            var visualHolder = new GameObject("Visual").transform;
            visualHolder.SetParent(root.transform, false);
            visualHolder.localPosition = new Vector3(0f, 1.65f, 0f);

            var visual = Instantiate(proto.gameObject, visualHolder, false).transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = proto.localRotation;
            visual.localScale = proto.localScale * LetterScale;

            activeLetters.Add(new CollectibleLetter
            {
                Root = root,
                Visual = visualHolder,
                Shadow = shadow,
                Character = ch,
                X = x,
                Z = z,
                BobPhase = z * 0.35f + x * 0.5f
            });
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
            CreateContactShadow(holder.transform, "ObsShadow", isLog ? 3.55f : 2.85f, isLog ? 1.85f : 2.45f, 0.05f);

            var go = Instantiate(proto.gameObject, holder.transform, false);
            float scaleMul = isLog ? 1.05f : 1.25f;
            go.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            go.transform.localRotation = proto.localRotation;
            go.transform.localScale = proto.localScale * scaleMul;

            activeObstacles.Add(new RoadObstacle
            {
                Root = holder,
                X = x,
                Z = z,
                HalfWidth = 1.25f,
                HalfLength = 1.10f,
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
                carPivot.localPosition = new Vector3(carX, 0f, CarZ);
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

                // Tier 0 props (verge rocks & stumps) are always visible; Tiers 1-3 grow/shrink at milestones 3 - 6 - 9!
                float targetGrow = (prop.UnlockTier == 0 || activeTier >= prop.UnlockTier) ? 1f : 0f;
                prop.CurrentGrow = Mathf.MoveTowards(prop.CurrentGrow, targetGrow, dt * 2.6f);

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
            ApplyEnvironmentMood(envVitality);
        }

        private void ApplyEnvironmentMood(float v)
        {
            // Exact Blender Road_Sun + Ghibli Cel Shader mood progression:
            // v = 0 (Vùng Đờ Đẫn): desaturated sleepy overcast grey-blue mist
            // v = 1 (Rừng Xanh): 100% pure Chuong2.blend sunlit Ghibli cel palette with cerulean-blue pine shadows!
            if (keyLight)
            {
                keyLight.color = Color.Lerp(new Color(0.80f, 0.86f, 0.92f), new Color(1.00f, 0.97f, 0.90f), v);
                keyLight.intensity = Mathf.Lerp(0.24f, 0.36f, v);
            }

            if (stageLightActive)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.36f, 0.42f, 0.48f), new Color(0.56f, 0.68f, 0.80f), v);
                RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.30f, 0.33f, 0.36f), new Color(0.50f, 0.54f, 0.46f), v);
                RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.22f, 0.24f, 0.26f), new Color(0.34f, 0.32f, 0.26f), v);
            }

            // Exact Blender Linear Shadow Tint (0.397, 0.565, 0.716) -> .gamma, plus Cel_Haze.001 (0.475, 0.637, 1.0) -> .gamma!
            Color blenderShadow = new Color(0.397f, 0.565f, 0.716f).gamma;
            Color doldrumsShadow = new Color(0.54f, 0.60f, 0.68f);
            Color shadowTint = Color.Lerp(doldrumsShadow, blenderShadow, v);

            Color sunTint = Color.Lerp(new Color(0.84f, 0.88f, 0.92f), new Color(1.00f, 0.99f, 0.96f), v);
            float desat = Mathf.Lerp(0.72f, 0.0f, v);

            Color blenderHaze = new Color(0.475f, 0.637f, 1.00f).gamma;
            Color doldrumsHaze = new Color(0.46f, 0.52f, 0.58f);
            Color mistColor = Color.Lerp(doldrumsHaze, blenderHaze, v);
            float mistStrength = Mathf.Lerp(0.36f, 0.28f, v);

            for (int i = 0; i < celMoodMaterials.Count; i++)
            {
                var m = celMoodMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, shadowTint);
                m.SetColor(IdSunTint, sunTint);
                m.SetFloat(IdDesaturate, desat);
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogAmount, mistStrength);
            }

            // Milo & Chó Đồng Hồ keep Blender's exact vibrant Xe_Milo_Cel shadow tint (0.60, 0.67, 0.78)
            Color carShadow = new Color(0.600f, 0.670f, 0.780f).gamma;
            for (int i = 0; i < carCelMaterials.Count; i++)
            {
                var m = carCelMaterials[i];
                if (!m) continue;
                m.SetColor(IdShadowTint, carShadow);
                m.SetColor(IdSunTint, Color.Lerp(new Color(0.92f, 0.94f, 0.97f), Color.white, v));
                m.SetFloat(IdDesaturate, Mathf.Lerp(0.18f, 0.0f, v));
                m.SetColor(IdFogColor, mistColor);
                m.SetFloat(IdFogAmount, mistStrength * 0.45f);
            }

            if (plinthMat)
                plinthMat.SetColor(IdBaseColor, Color.Lerp(new Color(0.24f, 0.27f, 0.30f), new Color(0.26f, 0.36f, 0.20f), v));
        }

        private void TickRunnerSimulation(float dt)
        {
            // Silky smooth 0 -> baseSpeed acceleration over ~0.85s so launch has zero abrupt snap/jerk!
            launchRamp = Mathf.MoveTowards(launchRamp, 1f, dt * 1.18f);
            float progress = Mathf.Clamp01(thinkingLevel / (float)maxThinkingLevel);
            float targetSpeed = Mathf.Lerp(baseSpeed, maxSpeed, progress * 0.8f) * Mathf.SmoothStep(0f, 1f, launchRamp);
            if (bumpCooldown > 0.6f) targetSpeed *= 0.60f;
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, dt * 6.5f);

            float moveZ = currentSpeed * dt;
            ScrollRoadAndScenery(moveZ);

            // Smooth continuous drag response + playful lean
            float prevX = carX;
            carX = Mathf.SmoothDamp(carX, targetCarX, ref carXVelocity, 0.065f, 65f, dt);
            float lateralSpeed = (carX - prevX) / Mathf.Max(0.0001f, dt);

            engineBobTime += dt * (8.5f + currentSpeed * 0.22f);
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
                bumpShake = Mathf.Sin(bumpWobbleTimer * 44f) * 14f * (bumpWobbleTimer / 0.45f);
            }

            if (carPivot)
                carPivot.localPosition = new Vector3(carX, 0f, CarZ);
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = new Vector3(0f, Mathf.Sin(engineBobTime) * 0.04f + hopY, 0f);
                float yaw = Mathf.Clamp(lateralSpeed * 1.0f, -22f, 22f);
                float roll = Mathf.Clamp(-lateralSpeed * 0.68f, -13f, 13f) + bumpShake;
                carTiltRoot.localRotation = Quaternion.Euler(hopPitch, yaw, roll);
            }
            if (carContactShadow)
            {
                float shadowScale = Mathf.Lerp(1f, 0.82f, Mathf.Clamp01(hopY / 0.5f));
                carContactShadow.localScale = new Vector3(4.15f * shadowScale, 5.85f * shadowScale, 1f);
            }

            wheelSpinAngle += (moveZ / 0.32f) * Mathf.Rad2Deg;
            ApplyWheelRotations(Mathf.Clamp(lateralSpeed * 2.2f, -26f, 26f));

            if (bumpCooldown > 0f)
            {
                bumpCooldown = Mathf.Max(0f, bumpCooldown - dt);
                bool vis = bumpCooldown <= 0f || (Mathf.FloorToInt(bumpCooldown * 14f) % 2 == 0);
                for (int i = 0; i < carRenderers.Count; i++)
                    if (carRenderers[i]) carRenderers[i].enabled = vis;
            }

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
                    item.CollectAnim += dt * 4.8f;
                    float u = Mathf.Clamp01(item.CollectAnim);
                    item.Root.transform.localPosition = new Vector3(item.X, 0f, item.Z);
                    if (item.Visual)
                    {
                        item.Visual.localPosition = new Vector3(0f, 1.35f + u * 2.2f, 0f);
                        item.Visual.localScale = Vector3.one * Mathf.Lerp(1.25f, 0f, u * u);
                    }
                    if (item.Shadow) item.Shadow.localScale = Vector3.one * Mathf.Lerp(1.4f, 0f, u);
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
                    item.Visual.localPosition = new Vector3(0f, bobY, 0f);
                    item.Visual.localRotation = Quaternion.Euler(0f, 180f + swayYaw, 0f);
                }
                if (item.Shadow)
                {
                    float s = 1f - bobSin * 0.12f;
                    item.Shadow.localScale = new Vector3(2.45f * s, 1.95f * s, 1f);
                }

                // Generous, fun child-friendly pickup hitbox matching scaled-up car & 3D letters
                float dx = Mathf.Abs(carX - item.X);
                float dz = Mathf.Abs(item.Z - CarZ);
                if (dx < 2.15f && dz < 2.55f)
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
                    obs.HitAnim += dt * 5f;
                    float u = Mathf.Clamp01(obs.HitAnim);
                    obs.Root.transform.localPosition = new Vector3(obs.X, u * 1.4f, obs.Z);
                    obs.Root.transform.localScale = obs.BaseScale * (1f - u);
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
                    if (dx < obs.HalfWidth + 0.72f && dz < obs.HalfLength + 1.30f)
                    {
                        obs.Hit = true;
                        obs.HitAnim = 0f;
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

            carHopping = true;
            carHopTimer = 0f;
            TryHaptic();

            // Soft luminous star burst when letter is eaten!
            SpawnSparkleBurst(new Vector3(item.X, 1.8f, item.Z), 12, 4.2f);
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

            bumpCooldown = 1.25f;
            bumpWobbleTimer = 0.45f;
            bumpMessageTimer = 1.6f;
            TryHaptic();

            SpawnSparkleBurst(new Vector3(obs.X, 0.9f, obs.Z), 7, 3.0f);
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
            bumpCooldown = 0f;
            bumpMessageTimer = 0f;
            SetDragGuideVisible(false);

            for (int i = 0; i < carRenderers.Count; i++)
                if (carRenderers[i]) carRenderers[i].enabled = true;

            for (int i = 0; i < activeLetters.Count; i++)
                if (activeLetters[i].Root) Destroy(activeLetters[i].Root);
            activeLetters.Clear();
            for (int i = 0; i < activeObstacles.Count; i++)
                if (activeObstacles[i].Root) Destroy(activeObstacles[i].Root);
            activeObstacles.Clear();

            SpawnSparkleBurst(new Vector3(carX, 2.2f, CarZ + 1.5f), 26, 6.0f);
            HintChanged?.Invoke(Hint);
            // Chapter 2 skips the bottom "HOÀN THÀNH!" banner and transitions straight to the
            // sticker reward screen right after Milo zooms happily off the top of the page!
        }

        private void TickCelebration(float dt)
        {
            celebrationTimer += dt;
            float driveSpeed = celebrationTimer < 0.55f ? 4.2f : 13.5f;
            float moveZ = driveSpeed * dt;
            ScrollRoadAndScenery(moveZ);

            carX = Mathf.SmoothDamp(carX, 0f, ref carXVelocity, 0.2f, 25f, dt);

            // Storyboard 3.1: Happy hop ("Yay!") then Milo zooms forward out the top of the page -> auto-claim sticker!
            float carZ = CarZ;
            float carScaleMul = 1f;
            float happyBob = Mathf.Abs(Mathf.Sin(celebrationTimer * 6.5f)) * 0.35f;
            if (celebrationTimer >= 0.55f)
            {
                float u = Mathf.Clamp01((celebrationTimer - 0.55f) / 0.95f);
                float easeIn = u * u;
                carZ = Mathf.Lerp(CarZ, PageHalfZ + 1.5f, easeIn);
                carScaleMul = Mathf.Clamp01((PageHalfZ + 1.5f - carZ) / 3.5f);
            }

            if (carPivot)
            {
                carPivot.localPosition = new Vector3(carX, 0f, carZ);
                carPivot.localScale = Vector3.one * carScaleMul;
            }
            if (carTiltRoot)
            {
                carTiltRoot.localPosition = new Vector3(0f, happyBob, 0f);
                carTiltRoot.localRotation = Quaternion.Euler(celebrationTimer >= 0.55f ? -5f : 0f,
                    Mathf.Sin(celebrationTimer * 3.5f) * 6f, 0f);
            }

            wheelSpinAngle += (moveZ / 0.32f) * Mathf.Rad2Deg;
            ApplyWheelRotations(0f);

            celebrationSparkleTimer += dt;
            if (celebrationSparkleTimer >= 0.28f && carScaleMul > 0.1f)
            {
                celebrationSparkleTimer = 0f;
                Vector3 pos = new Vector3(
                    carX + UnityEngine.Random.Range(-2.5f, 2.5f),
                    UnityEngine.Random.Range(1.0f, 3.2f),
                    Mathf.Min(carZ, PageHalfZ - 1f));
                SpawnSparkleBurst(pos, 6, 3.8f);
            }

            if (state == State.Completed && celebrationTimer >= 1.55f)
                ClaimReward();
        }

        private void SpawnSparkleBurst(Vector3 localPos, int count, float speed)
        {
            if (!quadMesh || sparkleMaterials == null || sparkleMaterials.Length == 0 || !sparkleRoot)
                return;

            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Spark");
                go.transform.SetParent(sparkleRoot, false);
                go.transform.localPosition = localPos;
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sparkleMaterials[UnityEngine.Random.Range(0, sparkleMaterials.Length)];
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) + 0.45f;
                sparkles.Add(new SparkleParticle
                {
                    Transform = go.transform,
                    Velocity = dir.normalized * (speed * UnityEngine.Random.Range(0.55f, 1.25f)),
                    Age = 0f,
                    Lifetime = UnityEngine.Random.Range(0.45f, 0.85f),
                    BaseScale = UnityEngine.Random.Range(0.45f, 0.90f)
                });
            }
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
            if (contactShadowTex) Destroy(contactShadowTex);
            if (pageDropShadowTex) Destroy(pageDropShadowTex);
            if (sparkleMaterials != null)
                foreach (var m in sparkleMaterials)
                    if (m) Destroy(m);
            if (sparkleTexture) Destroy(sparkleTexture);
        }
    }
}
