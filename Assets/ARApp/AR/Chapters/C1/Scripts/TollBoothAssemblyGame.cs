using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RungChuongVang
{
    /// <summary>
    /// AR Room-Decor assembly game for Chapter 1's Toll Booth (TramThuPhi).
    /// Starts with P0_De, translucent ghost slots, and a 3D AR box in front of the booth.
    /// Tapping the box flips the lid open and launches all 7 3D parts out into gentle floating positions.
    /// Players can freely drag floating parts anywhere in 3D, snap them onto matching ghost slots,
    /// pull/detach already-placed parts back out, and dropped unplaced parts smoothly fly back to float.
    /// </summary>
    internal sealed class TollBoothAssemblyGame
    {
        internal enum PartState
        {
            InsideBox,
            JumpingOut,
            Floating,
            Dragging,
            SnappingIn,
            Placed,
            ReturningToFloat
        }

        private sealed class PartRuntime
        {
            public int Index;
            public bool IsPlaced;
            public PartState State;
            public Transform Pivot;
            public BoxCollider Collider;
            public GameObject GhostRoot;
            public Material GhostMaterial;

            // Target assembled pose in boothRoot local space
            public Vector3 TargetLocalPos;
            public Quaternion TargetLocalRot;
            public Vector3 MeshSizeLocal;
            public float VisualRadius;

            // Floating pose in boothRoot local space (picked randomly from smart zones, updated freely on drop)
            public Vector3 FloatAnchorLocal;
            public float FloatScale;
            public float FloatBaseYaw;
            public float BobPhase;

            // Animation timers & lerp endpoints
            public float AnimTimer;
            public float AnimDelay;
            public Vector3 AnimStartPos;
            public Quaternion AnimStartRot;
            public Vector3 AnimStartScale;
        }

        private sealed class Sparkle
        {
            public Transform Transform;
            public Vector3 Velocity;
            public float Age;
            public float Lifetime;
            public float BaseScale;
        }

        private sealed class SnapRing
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public Color BaseColor;
            public float StartScale;
            public float EndScale;
            public float Age;
            public float Duration;
        }

        private struct PartSpec
        {
            public string Id;
            public string[] MeshNames;
            public float FloatScale;
            public float FloatBaseYaw;
        }

        // Balanced, airy candidate zones around the toll booth in AR_Content space (+X=Left, -X=Right, +Y=Back, -Y=Front, +Z=Up).
        // Pieces randomly pick free zones with gentle organic jitter so every playthrough feels fresh and never overlaps.
        private static readonly Vector3[] CandidateFloatZones =
        {
            new( 0.44f,  0.22f, 0.56f), // Upper-left
            new(-0.44f,  0.22f, 0.56f), // Upper-right
            new( 0.46f, -0.02f, 0.36f), // Mid-left
            new(-0.46f, -0.02f, 0.36f), // Mid-right
            new( 0.38f, -0.24f, 0.18f), // Lower-left
            new(-0.38f, -0.24f, 0.19f), // Lower-right
            new( 0.00f, -0.40f, 0.24f), // Front-center
            new( 0.40f,  0.08f, 0.64f), // High-outer-left
            new(-0.40f,  0.08f, 0.64f)  // High-outer-right
        };

        private static readonly PartSpec[] Specs =
        {
            new() { Id = "TuongSau", MeshNames = new[] { "P1_TuongSau" }, FloatScale = 0.40f, FloatBaseYaw = -35f },
            new() { Id = "TuongTrai", MeshNames = new[] { "P2_TuongTrai" }, FloatScale = 0.40f, FloatBaseYaw = 50f },
            new() { Id = "TuongPhai", MeshNames = new[] { "P3_TuongPhai" }, FloatScale = 0.40f, FloatBaseYaw = -50f },
            new() { Id = "TuongTruoc", MeshNames = new[] { "P4_TuongTruoc", "P4_TuongTruoc.001", "P4_TuongTruoc.002" }, FloatScale = 0.40f, FloatBaseYaw = 20f },
            new() { Id = "Mai", MeshNames = new[] { "P5_Mai" }, FloatScale = 0.38f, FloatBaseYaw = 0f },
            new() { Id = "ThanhChan", MeshNames = new[] { "P2_TuongTrai.001" }, FloatScale = 0.40f, FloatBaseYaw = 15f },
            new() { Id = "BienSTOP", MeshNames = new[] { "P7_BienSTOP" }, FloatScale = 0.68f, FloatBaseYaw = 55f }
        };

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int HandAlphaId = Shader.PropertyToID("_HandAlpha");
        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        private static readonly int SpecStrengthId = Shader.PropertyToID("_SpecStrength");

        private static readonly Color IdleGhostBase = new(0.84f, 0.96f, 0.78f, 0.10f);
        private static readonly Color IdleGhostRim = new(1.00f, 0.98f, 0.86f, 0.36f);
        private static readonly Color HintGhostBase = new(1.00f, 0.90f, 0.52f, 0.22f);
        private static readonly Color HintGhostRim = new(1.00f, 0.97f, 0.72f, 0.78f);
        private static readonly Color DimGhostBase = new(0.75f, 0.82f, 0.75f, 0.06f);
        private static readonly Color DimGhostRim = new(0.90f, 0.92f, 0.88f, 0.20f);
        private static readonly Color MatchGhostBase = new(1.00f, 0.87f, 0.44f, 0.34f);
        private static readonly Color MatchGhostRim = new(1.00f, 0.96f, 0.66f, 0.94f);
        private static readonly Color ReadyGhostBase = new(0.52f, 0.92f, 0.26f, 0.48f);
        private static readonly Color ReadyGhostRim = new(0.86f, 1.00f, 0.65f, 1.00f);

        private const float JumpOutDuration = 0.56f;
        private const float SnapDuration = 0.28f;
        private const float SettleDuration = 0.24f;
        private const float BounceDuration = 0.55f;

        private readonly List<PartRuntime> parts = new();
        private readonly List<int> boxDrawOrder = new();
        private readonly List<Sparkle> sparkles = new();
        private readonly List<SnapRing> snapRings = new();
        private readonly List<Material> boxMaterials = new();
        private readonly List<Renderer> boxRenderers = new();
        private readonly List<Material> dragPreviewMaterials = new();
        private GameObject dragPreviewRoot;
        private Renderer[] dragPreviewRenderers;
        private MaterialPropertyBlock dragPreviewProps;
        private int dragPreviewPartIndex = -1;
        private float dragPreviewAlpha;
        private MaterialPropertyBlock snapRingProps;

        private Transform contentRoot;
        private Transform boothRoot;
        private Vector3 boothRestScale;
        private Quaternion boothRestLocalRot;
        private Camera arCamera;
        private Material ghostTemplate;
        private Texture2D sparkleTexture;
        private Texture2D snapRingTexture;
        private Material snapRingMaterial;
        private Material[] sparkleMaterials;
        private Mesh quadMesh;
        private Transform sparkleContainer;

        // 3D AR Cardboard Box docked at the bottom-center of the phone screen (Room Decor style)
        private GameObject arBoxRoot;
        private Transform arBoxVisual;
        private Transform[] arBoxFlaps;
        private BoxCollider arBoxCollider;
        private bool boxOpened;
        private float boxOpenAnim;
        private float boxPulseTimer;
        private float boxBounceTimer;
        private bool boxBouncing;

        // Active 3D drag & tutorial coaching state
        private int dragIndex = -1;
        private bool dragInSnapZone;
        private float snapZonePopTimer;
        private float boothRecoilTimer;
        private float tutorialIdleTimer;
        private float dropReCoachCooldown;
        private bool isActivelyRotatingBooth;
        private Vector2 dragScreenPos;
        private Vector2 prevDragScreenPos;
        private Vector2 dragVelocity;

        // Admire & celebration state
        private bool admiring;
        private float bounceTimer;
        private bool bouncingBooth;
        private float ambientSparkleTimer;
        private float admireYaw;
        private float admireYawVelocity;
        private float admireZoom = 1f;
        private float admireTargetZoom = 1f;
        private bool resettingAdmirePose;

        private const float MinAdmireZoom = 0.72f;
        private const float MaxAdmireZoom = 1.45f;

        internal int PlacedCount { get; private set; }
        internal int ReleasedCount { get; private set; }
        internal int RemainingInBox => Mathf.Max(0, parts.Count - ReleasedCount);
        internal int TotalCount => parts.Count;
        internal bool IsActive { get; private set; }
        internal bool IsDragging => dragIndex >= 0;
        internal bool IsDragInSnapZone => dragIndex >= 0 && dragInSnapZone;
        internal bool IsRotatingBooth => isActivelyRotatingBooth || (!admiring && Mathf.Abs(admireYawVelocity) > 12f);

        internal event Action<int> PartReleased;
        internal event Action<int> PartPlaced;
        internal event Action<int> PartDetached;
        internal event Action DragStateChanged;
        internal event Action AssemblyCompleted;

        internal void Initialize(Transform content, Transform booth, Camera camera,
            Material ghostMaterialAsset, GameObject customBoxPrefab, Shader transparentShaderAsset = null)
        {
            contentRoot = content;
            boothRoot = booth;
            boothRestScale = booth.localScale;
            boothRestLocalRot = booth.localRotation;
            arCamera = camera;
            // Build an explicit white-vertex-color quad so C2TransparentUnlit (which multiplies vertex color)
            // renders crisp bright colorful star sparkles on every GPU (D3D11, Metal, Vulkan, GLES)!
            quadMesh = CreateColorQuadMesh();

            Shader ghostShader = ghostMaterialAsset ? ghostMaterialAsset.shader : Shader.Find("ARApp/Chapter1/Booth Ghost Slot");
            if (ghostShader)
            {
                ghostTemplate = ghostMaterialAsset ? new Material(ghostMaterialAsset) : new Material(ghostShader);
            }
            else
            {
                var fallback = Shader.Find("Universal Render Pipeline/Unlit");
                ghostTemplate = new Material(fallback);
                ghostTemplate.SetFloat("_Surface", 1f);
                ghostTemplate.SetColor(BaseColorId, IdleGhostBase);
            }

            var unlitShader = transparentShaderAsset
                ? transparentShaderAsset
                : (Shader.Find("ARApp/Chapter2/TransparentUnlit") ?? Shader.Find("Universal Render Pipeline/Unlit"));
            if (unlitShader)
            {
                bool isDedicatedTransparent = unlitShader.name == "ARApp/Chapter2/TransparentUnlit";
                sparkleTexture = CreateSparkleStarTexture();
                snapRingTexture = CreateSnapRingTexture();
                snapRingProps = new MaterialPropertyBlock();

                snapRingMaterial = new Material(unlitShader);
                if (!isDedicatedTransparent)
                {
                    snapRingMaterial.SetFloat("_Surface", 1f);
                    snapRingMaterial.SetFloat("_Blend", 0f);
                    snapRingMaterial.SetFloat("_Cull", 0f);
                    snapRingMaterial.SetFloat("_ZWrite", 0f);
                    snapRingMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    snapRingMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    snapRingMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                snapRingMaterial.SetTexture(BaseMapId, snapRingTexture);
                snapRingMaterial.SetColor(BaseColorId, Color.white);
                snapRingMaterial.renderQueue = (int)RenderQueue.Transparent + 16;

                Color[] palette =
                {
                    new Color32(255, 214, 111, 255),
                    new Color32(172, 209, 88, 255),
                    new Color32(255, 168, 186, 255),
                    new Color32(255, 248, 224, 255)
                };
                sparkleMaterials = new Material[palette.Length];
                for (int i = 0; i < palette.Length; i++)
                {
                    var mat = new Material(unlitShader);
                    if (!isDedicatedTransparent)
                    {
                        mat.SetFloat("_Surface", 1f);
                        mat.SetFloat("_Blend", 0f);
                        mat.SetFloat("_Cull", 0f);
                        mat.SetFloat("_ZWrite", 0f);
                        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    }
                    mat.SetTexture(BaseMapId, sparkleTexture);
                    mat.SetColor(BaseColorId, palette[i]);
                    mat.renderQueue = (int)RenderQueue.Transparent + 20;
                    sparkleMaterials[i] = mat;
                }
            }

            sparkleContainer = new GameObject("Sparkles").transform;
            sparkleContainer.SetParent(boothRoot, false);

            BuildArBox(customBoxPrefab);
            BuildParts();
        }

        private void BuildArBox(GameObject customBoxPrefab)
        {
            boxRenderers.Clear();
            // Parent under C1_6_Milo (inside Stage) so losing AR tracking hides the box automatically.
            Transform stageRoot = contentRoot.parent && contentRoot.parent.parent
                ? contentRoot.parent.parent.parent ?? contentRoot.parent.parent
                : contentRoot;
            arBoxRoot = new GameObject("HopManhGhep_AR");
            arBoxRoot.transform.SetParent(stageRoot, false);

            arBoxVisual = new GameObject("Visual").transform;
            arBoxVisual.SetParent(arBoxRoot.transform, false);

            if (customBoxPrefab)
            {
                var custom = UnityEngine.Object.Instantiate(customBoxPrefab, arBoxVisual, false);
                custom.name = customBoxPrefab.name;
                arBoxFlaps = Array.Empty<Transform>();
            }
            else
            {
                BuildPlaceholderCardboardBox(arBoxVisual);
            }
            boxRenderers.AddRange(arBoxVisual.GetComponentsInChildren<Renderer>(true));

            // Generous tap collider centered on the sleek unit-sized Y-up box so thumb taps never miss.
            arBoxCollider = arBoxRoot.AddComponent<BoxCollider>();
            arBoxCollider.center = new Vector3(0f, 0.38f, 0f);
            arBoxCollider.size = new Vector3(1.75f, 1.45f, 1.75f);

            arBoxRoot.SetActive(false);
        }

        private void BuildPlaceholderCardboardBox(Transform parent)
        {
            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material MakeMat(Color color, float smoothness = 0.16f, float emitBoost = 0.24f)
            {
                var m = new Material(litShader);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
                else m.color = color;
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                if (m.HasProperty("_EmissionColor") && emitBoost > 0f)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", color * emitBoost);
                }
                boxMaterials.Add(m);
                return m;
            }

            // Warm stylized cardboard palette matching the reference Room Decor moving box.
            var kraftLight = MakeMat(new Color32(236, 194, 138, 255), 0.14f, 0.28f);
            var kraftMid = MakeMat(new Color32(208, 152, 95, 255), 0.14f, 0.24f);
            var kraftDark = MakeMat(new Color32(174, 118, 66, 255), 0.14f, 0.20f);
            var innerShadow = MakeMat(new Color32(142, 94, 52, 255), 0.10f, 0.16f);
            var tapeMat = MakeMat(new Color32(248, 229, 191, 255), 0.30f, 0.26f);
            var stickerMat = MakeMat(new Color32(252, 245, 232, 255), 0.15f, 0.28f);
            var redStripe = MakeMat(new Color32(215, 78, 64, 255), 0.20f, 0.24f);

            // Built in standard Unity Y-up (+Y is up, unit width ~1.0, height ~0.68) so it scales cleanly to any phone.
            const float w = 1.0f;
            const float d = 1.0f;
            const float h = 0.68f;
            const float wall = 0.055f;

            // Hollow open-top cardboard box body
            AddCube(parent, "BoxBottom", new Vector3(0f, wall * 0.5f, 0f), new Vector3(w, wall, d), kraftDark);
            AddCube(parent, "BoxInnerFloor", new Vector3(0f, wall + 0.01f, 0f), new Vector3(w - wall * 2.1f, 0.015f, d - wall * 2.1f), innerShadow);
            AddCube(parent, "WallFront", new Vector3(0f, h * 0.5f, -(d - wall) * 0.5f), new Vector3(w, h, wall), kraftMid);
            AddCube(parent, "WallBack", new Vector3(0f, h * 0.5f, (d - wall) * 0.5f), new Vector3(w, h, wall), kraftDark);
            AddCube(parent, "WallLeft", new Vector3(-(w - wall) * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f), kraftLight);
            AddCube(parent, "WallRight", new Vector3((w - wall) * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f), kraftDark);

            // Cute shipping label & tape details like the reference cardboard box
            AddCube(parent, "ShippingLabel", new Vector3(-0.24f, h * 0.34f, -d * 0.5f - 0.008f), new Vector3(0.26f, 0.19f, 0.016f), stickerMat);
            AddCube(parent, "LabelStripe", new Vector3(-0.24f, h * 0.38f, -d * 0.5f - 0.012f), new Vector3(0.20f, 0.04f, 0.014f), redStripe);
            AddCube(parent, "SideLabel", new Vector3(w * 0.5f + 0.008f, h * 0.30f, -0.22f), new Vector3(0.016f, 0.16f, 0.24f), stickerMat);
            AddCube(parent, "SideRedBar", new Vector3(w * 0.5f + 0.012f, h * 0.33f, -0.22f), new Vector3(0.014f, 0.035f, 0.18f), redStripe);
            AddCube(parent, "CenterTape", new Vector3(0f, h * 0.80f, -d * 0.5f - 0.006f), new Vector3(0.14f, 0.20f, 0.012f), tapeMat);

            // 4 hinged cardboard top flaps (Front, Back, Left, Right) that flare open outward like the reference!
            arBoxFlaps = new Transform[4];
            const float flapLen = 0.48f;
            const float flapThick = 0.042f;

            // 0: Front (-Z edge), opens outward (+X rotation)
            arBoxFlaps[0] = CreateFlap(parent, "FlapFront",
                new Vector3(0f, h, -d * 0.5f),
                new Vector3(0f, flapThick * 0.5f, flapLen * 0.5f),
                new Vector3(w - 0.02f, flapThick, flapLen), kraftLight);

            // 1: Back (+Z edge), opens outward (-X rotation)
            arBoxFlaps[1] = CreateFlap(parent, "FlapBack",
                new Vector3(0f, h, d * 0.5f),
                new Vector3(0f, flapThick * 0.5f, -flapLen * 0.5f),
                new Vector3(w - 0.02f, flapThick, flapLen), kraftLight);

            // 2: Left (-X edge), opens outward (-Z rotation)
            arBoxFlaps[2] = CreateFlap(parent, "FlapLeft",
                new Vector3(-w * 0.5f, h, 0f),
                new Vector3(flapLen * 0.5f, flapThick * 0.5f, 0f),
                new Vector3(flapLen, flapThick, d - 0.02f), kraftLight);

            // 3: Right (+X edge), opens outward (+Z rotation)
            arBoxFlaps[3] = CreateFlap(parent, "FlapRight",
                new Vector3(w * 0.5f, h, 0f),
                new Vector3(-flapLen * 0.5f, flapThick * 0.5f, 0f),
                new Vector3(flapLen, flapThick, d - 0.02f), kraftLight);
        }

        private static Transform CreateFlap(Transform parent, string name, Vector3 hingePos,
            Vector3 meshOffset, Vector3 meshSize, Material mat)
        {
            var hinge = new GameObject(name + "_Hinge").transform;
            hinge.SetParent(parent, false);
            hinge.localPosition = hingePos;
            hinge.localRotation = Quaternion.identity;
            AddCube(hinge, name, meshOffset, meshSize, mat);
            return hinge;
        }

        private Vector3 GetBoxSpawnLocalInBooth()
        {
            if (!arBoxRoot || !boothRoot) return Vector3.zero;
            Vector3 spawnWorld = arBoxRoot.transform.TransformPoint(new Vector3(0f, 0.65f, 0f));
            return boothRoot.InverseTransformPoint(spawnWorld);
        }

        internal void UpdateBoxDocking() => PositionBoxAtPhoneBottom();

        private void PositionBoxAtPhoneBottom()
        {
            if (!arBoxRoot || !arCamera) return;

            float depth = Mathf.Max(arCamera.nearClipPlane * 14f, 0.28f);
            float frustumH = 2f * depth * Mathf.Tan(arCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float frustumW = frustumH * Mathf.Max(0.35f, arCamera.aspect);

            float safeBottom = Screen.height > 0 ? Screen.safeArea.yMin / Screen.height : 0f;
            float viewportY = Mathf.Clamp(safeBottom + 0.090f, 0.085f, 0.19f);

            Ray ray = arCamera.ViewportPointToRay(new Vector3(0.5f, viewportY, 0f));
            Vector3 worldPos = ray.GetPoint(depth);

            // Compact isometric 3/4 cardboard box cleanly proportioned at the bottom-center of the screen.
            Quaternion worldRot = arCamera.transform.rotation * Quaternion.Euler(-34f, 0f, 0f) * Quaternion.Euler(0f, 45f, 0f);
            float boxSize = Mathf.Min(frustumW * 0.145f, frustumH * 0.088f);

            arBoxRoot.transform.SetPositionAndRotation(worldPos, worldRot);
            arBoxRoot.transform.localScale = Vector3.one * boxSize;
        }

        private static GameObject AddCube(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        private void BuildParts()
        {
            parts.Clear();

            for (int i = 0; i < Specs.Length; i++)
            {
                var spec = Specs[i];
                var meshes = new List<Transform>();
                foreach (var meshName in spec.MeshNames)
                {
                    var found = boothRoot.Find(meshName);
                    if (found) meshes.Add(found);
                    else Debug.LogWarning($"[TollBoothAssembly] Missing mesh '{meshName}' under TramThuPhi.");
                }
                if (meshes.Count == 0) continue;

                // Compute combined geometric bounds in boothRoot local space so each part drags & floats around its visual center.
                bool hasBounds = false;
                Bounds combined = default;
                foreach (var tf in meshes)
                {
                    var mf = tf.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh) continue;
                    Bounds b = mf.sharedMesh.bounds;
                    Matrix4x4 m = Matrix4x4.TRS(tf.localPosition, tf.localRotation, tf.localScale);
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = new Vector3(
                            (c & 1) == 0 ? b.min.x : b.max.x,
                            (c & 2) == 0 ? b.min.y : b.max.y,
                            (c & 4) == 0 ? b.min.z : b.max.z);
                        Vector3 p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds) { combined = new Bounds(p, Vector3.zero); hasBounds = true; }
                        else combined.Encapsulate(p);
                    }
                }

                Vector3 centerLocal = hasBounds ? combined.center : meshes[0].localPosition;
                Vector3 sizeLocal = hasBounds ? combined.size : Vector3.one * 0.1f;
                float radius = hasBounds ? Mathf.Max(0.05f, combined.extents.magnitude) : 0.08f;

                var pivot = new GameObject("Part_" + spec.Id).transform;
                pivot.SetParent(boothRoot, false);
                pivot.localPosition = centerLocal;
                pivot.localRotation = Quaternion.identity;
                pivot.localScale = Vector3.one;

                // Collider dynamically resizes between generous floating grab-box and tight placed bounds.
                var col = pivot.gameObject.AddComponent<BoxCollider>();
                col.center = Vector3.zero;
                col.size = sizeLocal;

                var ghostRoot = new GameObject("Ghost_" + spec.Id);
                ghostRoot.transform.SetParent(boothRoot, false);
                ghostRoot.transform.localPosition = centerLocal;
                ghostRoot.transform.localRotation = Quaternion.identity;
                ghostRoot.transform.localScale = Vector3.one;

                var ghostMat = new Material(ghostTemplate);
                ApplyGhostStyle(ghostMat, IdleGhostBase, IdleGhostRim, 2.2f);

                foreach (var tf in meshes)
                {
                    Vector3 oldPos = tf.localPosition;
                    Quaternion oldRot = tf.localRotation;
                    Vector3 oldScale = tf.localScale;
                    tf.SetParent(pivot, false);
                    tf.localPosition = oldPos - centerLocal;
                    tf.localRotation = oldRot;
                    tf.localScale = oldScale;

                    var mf = tf.GetComponent<MeshFilter>();
                    if (mf && mf.sharedMesh)
                    {
                        var ghostPiece = new GameObject(tf.name + "_Ghost");
                        ghostPiece.transform.SetParent(ghostRoot.transform, false);
                        ghostPiece.transform.localPosition = tf.localPosition;
                        ghostPiece.transform.localRotation = tf.localRotation;
                        ghostPiece.transform.localScale = tf.localScale;
                        ghostPiece.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                        var gr = ghostPiece.AddComponent<MeshRenderer>();
                        int subCount = Mathf.Max(1, mf.sharedMesh.subMeshCount);
                        var ghostMats = new Material[subCount];
                        for (int s = 0; s < subCount; s++) ghostMats[s] = ghostMat;
                        gr.sharedMaterials = ghostMats;
                        gr.shadowCastingMode = ShadowCastingMode.Off;
                        gr.receiveShadows = false;
                    }
                }

                parts.Add(new PartRuntime
                {
                    Index = parts.Count,
                    IsPlaced = false,
                    State = PartState.InsideBox,
                    Pivot = pivot,
                    Collider = col,
                    GhostRoot = ghostRoot,
                    GhostMaterial = ghostMat,
                    TargetLocalPos = centerLocal,
                    TargetLocalRot = Quaternion.identity,
                    MeshSizeLocal = sizeLocal,
                    VisualRadius = radius,
                    FloatAnchorLocal = centerLocal,
                    FloatScale = spec.FloatScale,
                    FloatBaseYaw = spec.FloatBaseYaw,
                    BobPhase = i * 1.15f
                });
            }
        }

        internal void StartGame()
        {
            IsActive = true;
            PlacedCount = 0;
            ReleasedCount = 0;
            dragIndex = -1;
            dragInSnapZone = false;
            snapZonePopTimer = 0f;
            boothRecoilTimer = 0f;
            tutorialIdleTimer = 0f;
            dropReCoachCooldown = 0f;
            isActivelyRotatingBooth = false;
            boxOpened = false;
            boxOpenAnim = 0f;
            boxPulseTimer = 0f;
            boxBouncing = false;
            DestroyDragPreview();

            admiring = false;
            bouncingBooth = false;
            bounceTimer = 0f;
            ambientSparkleTimer = 0f;
            admireYaw = 0f;
            admireYawVelocity = 0f;
            admireZoom = 1f;
            admireTargetZoom = 1f;
            resettingAdmirePose = false;

            boothRoot.localScale = boothRestScale;
            boothRoot.localRotation = boothRestLocalRot;

            if (arBoxRoot)
            {
                arBoxRoot.SetActive(true);
                arBoxCollider.enabled = true;
                PositionBoxAtPhoneBottom();
                if (arBoxVisual)
                {
                    arBoxVisual.localScale = Vector3.one;
                    arBoxVisual.localRotation = Quaternion.identity;
                }
                ApplyBoxFlapAngle(0f);
            }

            // Shuffle draw order while ALWAYS guaranteeing the iconic front wall (TuongTruoc) comes out FIRST
            // so young kids get the largest, clearest, front-facing piece for their guided first snap!
            boxDrawOrder.Clear();
            int heroFirstIndex = -1;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].Pivot && parts[i].Pivot.name == "Part_TuongTruoc")
                    heroFirstIndex = i;
                else
                    boxDrawOrder.Add(i);
            }
            for (int i = boxDrawOrder.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (boxDrawOrder[i], boxDrawOrder[j]) = (boxDrawOrder[j], boxDrawOrder[i]);
            }
            if (heroFirstIndex >= 0)
                boxDrawOrder.Insert(0, heroFirstIndex);

            Vector3 spawnLocal = GetBoxSpawnLocalInBooth();
            foreach (var part in parts)
            {
                part.IsPlaced = false;
                part.State = PartState.InsideBox;
                part.FloatAnchorLocal = spawnLocal;
                part.Pivot.localPosition = spawnLocal;
                part.Pivot.localRotation = Quaternion.identity;
                part.Pivot.localScale = Vector3.one * 0.12f;
                part.Pivot.gameObject.SetActive(false);
                part.Collider.enabled = false;
                part.GhostRoot.SetActive(true);
                ApplyGhostStyle(part.GhostMaterial, IdleGhostBase, IdleGhostRim, 2.2f);
            }
        }

        /// <summary>
        /// Checks whether a ray or screen tap hits the 3D AR box (including open flaps &amp; thumb tolerance).
        /// </summary>
        internal bool RaycastBox(Ray ray, Vector2 screenPos)
        {
            if (!IsActive || admiring || !arBoxRoot || !arBoxRoot.activeInHierarchy || !arBoxCollider || !arBoxCollider.enabled)
                return false;

            if (arBoxCollider.Raycast(ray, out _, 15f))
                return true;

            if (arCamera)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                bool hasProjected = false;

                for (int i = 0; i < boxRenderers.Count; i++)
                {
                    var r = boxRenderers[i];
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    AccumulateScreenBounds(r.bounds, ref minX, ref maxX, ref minY, ref maxY, ref hasProjected);
                }
                if (!hasProjected)
                    AccumulateScreenBounds(arBoxCollider.bounds, ref minX, ref maxX, ref minY, ref maxY, ref hasProjected);

                if (hasProjected)
                {
                    float minScreen = Mathf.Max(200f, Mathf.Min(arCamera.pixelWidth, arCamera.pixelHeight));
                    float pad = Mathf.Max(34f, minScreen * 0.045f);
                    if (screenPos.x >= minX - pad && screenPos.x <= maxX + pad &&
                        screenPos.y >= minY - pad && screenPos.y <= maxY + pad)
                        return true;
                }
            }
            return false;
        }

        private void AccumulateScreenBounds(Bounds b, ref float minX, ref float maxX, ref float minY, ref float maxY, ref bool any)
        {
            Vector3 c = b.center;
            Vector3 e = b.extents;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        Vector3 sp = arCamera.WorldToScreenPoint(new Vector3(c.x + e.x * ix, c.y + e.y * iy, c.z + e.z * iz));
                        if (sp.z <= 0.01f) continue;
                        any = true;
                        if (sp.x < minX) minX = sp.x;
                        if (sp.x > maxX) maxX = sp.x;
                        if (sp.y < minY) minY = sp.y;
                        if (sp.y > maxY) maxY = sp.y;
                    }
        }

        /// <summary>
        /// Opens the 3D AR box (on first tap) and pops out ONE next piece from inside the box!
        /// </summary>
        internal void TapBox()
        {
            if (!IsActive || admiring) return;

            isActivelyRotatingBooth = false;
            admireYawVelocity = 0f;
            boxBouncing = true;
            boxBounceTimer = 0f;
            tutorialIdleTimer = 0f;
            dropReCoachCooldown = 0f;
            TryHaptic();
            ArAudioManager.Instance?.PlayC1BoxPop();

            bool firstOpen = !boxOpened;
            if (firstOpen)
            {
                boxOpened = true;
                boxOpenAnim = 0f;
            }

            // Pop out the next single piece from our shuffled box draw order into a smart random spot!
            int nextIndex = -1;
            for (int i = 0; i < boxDrawOrder.Count; i++)
            {
                int candidate = boxDrawOrder[i];
                if (parts[candidate].State == PartState.InsideBox)
                {
                    nextIndex = candidate;
                    break;
                }
            }

            PositionBoxAtPhoneBottom();
            Vector3 spawnLocal = GetBoxSpawnLocalInBooth();

            if (nextIndex >= 0)
            {
                var part = parts[nextIndex];
                // For the very first guided tutorial piece (TuongTruoc), place it in the wide-open front-right space
                // facing the child so the colorful wall & curved drag arc to its golden front slot are crystal-clear!
                if (firstOpen && PlacedCount == 0 && contentRoot && boothRoot)
                {
                    part.FloatAnchorLocal = ClampFreeFloatingPosition(
                        boothRoot.InverseTransformPoint(contentRoot.TransformPoint(new Vector3(-0.32f, -0.34f, 0.24f))));
                    part.FloatBaseYaw = -55f;
                }
                else
                {
                    part.FloatAnchorLocal = PickReasonableRandomFloatSpot(nextIndex);
                }
                part.State = PartState.JumpingOut;
                part.AnimDelay = firstOpen ? 0.08f : 0f;
                part.AnimTimer = 0f;
                part.AnimStartPos = spawnLocal;
                part.AnimStartRot = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-45f, 45f));
                part.AnimStartScale = Vector3.one * 0.14f;
                part.Pivot.localPosition = part.AnimStartPos;
                part.Pivot.localRotation = part.AnimStartRot;
                part.Pivot.localScale = part.AnimStartScale;
                part.Pivot.gameObject.SetActive(true);
                // Use the visible size while leaving the box; expand the hit area once floating.
                ApplyPartColliderSize(part, forFloating: false);
                part.Collider.enabled = true;
                ReleasedCount++;

                // Delicate, dainty twinkle right over the small box flaps (never oversized!).
                SpawnSparkles(spawnLocal + Vector3.forward * 0.015f, count: 6, spread: 0.035f, sizeScale: 0.42f, speedScale: 0.45f);
                RefreshGhostHighlights();
                PartReleased?.Invoke(nextIndex);
            }
            else
            {
                SpawnSparkles(spawnLocal + Vector3.forward * 0.015f, count: 4, spread: 0.025f, sizeScale: 0.36f, speedScale: 0.40f);
            }
        }

        private Vector3 PickReasonableRandomFloatSpot(int ignoreIndex)
        {
            // Shuffle candidate zones and pick one with clean spacing from all currently floating pieces.
            int count = CandidateFloatZones.Length;
            int[] order = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;
            for (int i = count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }

            Vector3 bestLocal = boothRoot.InverseTransformPoint(contentRoot.TransformPoint(CandidateFloatZones[order[0]]));
            float bestClearance = -1f;

            for (int k = 0; k < count; k++)
            {
                Vector3 baseContent = CandidateFloatZones[order[k]];
                Vector3 jitteredContent = baseContent + new Vector3(
                    UnityEngine.Random.Range(-0.045f, 0.045f),
                    UnityEngine.Random.Range(-0.04f, 0.04f),
                    UnityEngine.Random.Range(-0.035f, 0.035f));

                Vector3 candBooth = ClampFreeFloatingPosition(boothRoot.InverseTransformPoint(contentRoot.TransformPoint(jitteredContent)));
                float minDist = float.MaxValue;
                for (int p = 0; p < parts.Count; p++)
                {
                    if (p == ignoreIndex) continue;
                    var other = parts[p];
                    if (other.State != PartState.Floating && other.State != PartState.JumpingOut &&
                        other.State != PartState.ReturningToFloat) continue;
                    float d = Vector3.Distance(candBooth, other.FloatAnchorLocal);
                    if (d < minDist) minDist = d;
                }

                // Immediately accept any spot with generous separation (~7cm+ apart in world space).
                if (minDist >= 0.145f)
                    return candBooth;

                if (minDist > bestClearance)
                {
                    bestClearance = minDist;
                    bestLocal = candBooth;
                }
            }
            return bestLocal;
        }

        private static bool CanGrabLoosePart(PartRuntime part) =>
            part.State == PartState.Floating || part.State == PartState.ReturningToFloat ||
            (part.State == PartState.JumpingOut && part.AnimTimer > 0f);

        // The scanner updates the page pose in LateUpdate, after the last physics step.
        // Sync once per press, before testing either the pieces or the box.
        internal void PreparePointerDown()
        {
            if (arBoxRoot && arBoxRoot.activeInHierarchy)
                PositionBoxAtPhoneBottom();
            Physics.SyncTransforms();
        }

        internal int RaycastPart(Ray ray, Vector2 screenPos, out bool hitPlacedPart)
        {
            hitPlacedPart = false;
            if (!IsActive || admiring || !boxOpened) return -1;

            // Loose pieces take priority over the booth, even while flying out of the box.
            int bestFloating = -1;
            float bestFloatingDist = float.MaxValue;
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (!part.Collider || !part.Collider.enabled) continue;
                if (!CanGrabLoosePart(part)) continue;

                if (part.Collider.Raycast(ray, out RaycastHit hit, 15f) && hit.distance < bestFloatingDist)
                {
                    bestFloatingDist = hit.distance;
                    bestFloating = i;
                }
            }
            if (bestFloating >= 0)
                return bestFloating;

            // Pass 2: Forgiving screen-space proximity check on Floating pieces (for thin edges / small fingers).
            if (arCamera)
            {
                float minScreen = Mathf.Max(1f, Mathf.Min(arCamera.pixelWidth, arCamera.pixelHeight));
                float maxScreenRadius = minScreen * 0.075f;
                float bestScreenDist = maxScreenRadius;
                for (int i = 0; i < parts.Count; i++)
                {
                    var part = parts[i];
                    if (!CanGrabLoosePart(part)) continue;
                    Vector3 sp = arCamera.WorldToScreenPoint(part.Pivot.position);
                    if (sp.z <= 0f) continue;
                    float d = Vector2.Distance(screenPos, new Vector2(sp.x, sp.y));
                    if (d < bestScreenDist)
                    {
                        bestScreenDist = d;
                        bestFloating = i;
                    }
                }
                if (bestFloating >= 0)
                    return bestFloating;
            }

            // Pass 3: Only check Placed pieces (for pull-to-detach) when no Floating piece was targeted.
            int bestPlaced = -1;
            float bestPlacedDist = float.MaxValue;
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (!part.Collider || !part.Collider.enabled || part.State != PartState.Placed) continue;
                if (part.Collider.Raycast(ray, out RaycastHit hit, 15f) && hit.distance < bestPlacedDist)
                {
                    bestPlacedDist = hit.distance;
                    bestPlaced = i;
                }
            }

            if (bestPlaced >= 0)
            {
                hitPlacedPart = true;
                return bestPlaced;
            }
            return -1;
        }

        private static void ApplyPartColliderSize(PartRuntime part, bool forFloating)
        {
            if (!part.Collider) return;
            if (forFloating)
            {
                // Compensate for FloatScale so small floating pieces keep a generous, easy-to-grab hitbox.
                float inv = 1f / Mathf.Max(0.25f, part.FloatScale);
                part.Collider.size = new Vector3(
                    Mathf.Max(0.11f, part.MeshSizeLocal.x + 0.03f) * inv,
                    Mathf.Max(0.11f, part.MeshSizeLocal.y + 0.03f) * inv,
                    Mathf.Max(0.11f, part.MeshSizeLocal.z + 0.03f) * inv);
            }
            else
            {
                // Tight bounds when placed on the booth so neighboring slots/pieces are never obstructed.
                part.Collider.size = new Vector3(
                    Mathf.Max(0.045f, part.MeshSizeLocal.x),
                    Mathf.Max(0.045f, part.MeshSizeLocal.y),
                    Mathf.Max(0.045f, part.MeshSizeLocal.z));
            }
        }

        /// <summary>
        /// Begins dragging a Floating or Placed part in 3D space.
        /// If the part was already Placed, detaches it and re-shows its ghost slot!
        /// </summary>
        internal void BeginDrag(int index, Vector2 screenPos)
        {
            if (!IsActive || admiring || index < 0 || index >= parts.Count) return;
            var part = parts[index];
            if (!CanGrabLoosePart(part) && part.State != PartState.Placed) return;

            if (dragIndex >= 0 && dragIndex != index)
                CancelDrag();

            isActivelyRotatingBooth = false;
            admireYawVelocity = 0f;
            bool wasPlaced = part.IsPlaced;
            if (wasPlaced)
            {
                part.IsPlaced = false;
                PlacedCount = Mathf.Max(0, PlacedCount - 1);
                part.GhostRoot.SetActive(true);
                TryHaptic();
                ArAudioManager.Instance?.PlayC1PieceDetach();
                PartDetached?.Invoke(index);
            }
            else
            {
                ArAudioManager.Instance?.PlayC1PieceGrab();
            }

            dragIndex = index;
            part.State = PartState.Dragging;
            dragScreenPos = prevDragScreenPos = screenPos;
            dragVelocity = Vector2.zero;
            tutorialIdleTimer = 0f;
            dropReCoachCooldown = 0f;

            // Keep current world position on frame 0 so picking up feels rock-solid (no snap jump!).
            ComputeDraggedLocalPosition(part, screenPos, out bool inSnap);
            dragInSnapZone = !wasPlaced && inSnap;
            if (dragInSnapZone) snapZonePopTimer = 0.16f;
            RefreshGhostHighlights();
            DragStateChanged?.Invoke();
        }

        internal void UpdateDrag(Vector2 screenPos)
        {
            if (dragIndex < 0) return;
            dragScreenPos = screenPos;
        }

        internal bool EndDrag(Vector2 screenPos)
        {
            if (dragIndex < 0) return false;
            int index = dragIndex;
            var part = parts[index];
            dragScreenPos = screenPos;

            ComputeDraggedLocalPosition(part, screenPos, out bool inSnap);
            dragIndex = -1;
            dragInSnapZone = false;

            if (inSnap)
            {
                PlacePart(part);
                RefreshGhostHighlights();
                return true;
            }

            // Free placement: settle and float right where the player dropped the piece (clamped safely above the page)!
            SettleAtDroppedPosition(part, part.Pivot.localPosition);
            dropReCoachCooldown = 0.85f;
            tutorialIdleTimer = 0f;
            RefreshGhostHighlights();
            DragStateChanged?.Invoke();
            return false;
        }

        internal void CancelDrag()
        {
            if (dragIndex < 0) return;
            var part = parts[dragIndex];
            dragIndex = -1;
            dragInSnapZone = false;

            SettleAtDroppedPosition(part, part.Pivot.localPosition);
            RefreshGhostHighlights();
            DragStateChanged?.Invoke();
        }

        private void SettleAtDroppedPosition(PartRuntime part, Vector3 droppedBoothLocal)
        {
            // Keep the dropped piece safely within comfortable reach above the AR page so it never sinks or gets lost.
            Vector3 safeLocal = ClampFreeFloatingPosition(droppedBoothLocal);
            part.FloatAnchorLocal = safeLocal;
            part.State = PartState.ReturningToFloat;
            part.AnimTimer = 0f;
            part.AnimStartPos = part.Pivot.localPosition;
            part.AnimStartRot = part.Pivot.localRotation;
            part.AnimStartScale = part.Pivot.localScale;
            ApplyPartColliderSize(part, forFloating: true);
            part.Collider.enabled = true;
        }

        private Vector3 ClampFreeFloatingPosition(Vector3 boothLocal)
        {
            // In boothRoot local space (Blender Z-up, scale ~2.315 inside AR_Content 0.21):
            // keep X/Y within a comfortable radius around the booth and Z cleanly above the book surface.
            Vector2 xy = new Vector2(boothLocal.x, boothLocal.y);
            const float maxXY = 0.42f;
            if (xy.magnitude > maxXY)
                xy = xy.normalized * maxXY;
            float z = Mathf.Clamp(boothLocal.z, 0.07f, 0.48f);
            return new Vector3(xy.x, xy.y, z);
        }

        internal void CelebrateTap()
        {
            if (!admiring) return;
            bouncingBooth = true;
            bounceTimer = 0f;
            SpawnSparkles(new Vector3(0f, 0f, 0.16f), 14, 0.18f);
            TryHaptic();
            ArAudioManager.Instance?.PlayC1MiloTap();
        }

        internal void SetBoothRotating(bool active)
        {
            isActivelyRotatingBooth = active;
            if (active)
                tutorialIdleTimer = 0f;
        }

        internal void RotateDuringAssembly(float deltaYawDeg, float dt)
        {
            if (!IsActive || admiring || !boothRoot) return;
            isActivelyRotatingBooth = true;
            tutorialIdleTimer = 0f;
            ApplyAssemblyBoothYawDelta(deltaYawDeg);
            if (dt > 0.0001f)
                admireYawVelocity = Mathf.Lerp(admireYawVelocity, deltaYawDeg / dt, 0.55f);
        }

        private void ApplyAssemblyBoothYawDelta(float deltaYawDeg)
        {
            if (!boothRoot || Mathf.Abs(deltaYawDeg) < 0.0001f) return;

            // Preserve world-space positions of any unplaced floating pieces so they stay comfortably
            // right in front of the player while the translucent ghost booth & placed pieces spin 360°!
            int count = parts.Count;
            Vector3[] savedAnchors = new Vector3[count];
            Vector3[] savedAnimStarts = new Vector3[count];
            bool[] preservePart = new bool[count];

            for (int i = 0; i < count; i++)
            {
                var p = parts[i];
                if (p.State == PartState.Floating || p.State == PartState.ReturningToFloat || p.State == PartState.JumpingOut)
                {
                    preservePart[i] = true;
                    savedAnchors[i] = boothRoot.TransformPoint(p.FloatAnchorLocal);
                    savedAnimStarts[i] = boothRoot.TransformPoint(p.AnimStartPos);
                }
            }

            admireYaw = Mathf.Repeat(admireYaw + deltaYawDeg + 180f, 360f) - 180f;
            Quaternion spin = Quaternion.AngleAxis(-admireYaw, Vector3.forward);
            boothRoot.localRotation = spin * boothRestLocalRot;

            for (int i = 0; i < count; i++)
            {
                if (!preservePart[i]) continue;
                var p = parts[i];
                p.FloatAnchorLocal = boothRoot.InverseTransformPoint(savedAnchors[i]);
                if (p.State == PartState.ReturningToFloat || p.State == PartState.JumpingOut)
                    p.AnimStartPos = boothRoot.InverseTransformPoint(savedAnimStarts[i]);
                // Counter-rotate local float yaw so the floating piece keeps facing the player naturally!
                p.FloatBaseYaw = Mathf.Repeat(p.FloatBaseYaw + deltaYawDeg + 180f, 360f) - 180f;
            }
        }

        internal void RotateAdmire(float deltaYawDeg, float dt)
        {
            if (!admiring) return;
            resettingAdmirePose = false;
            admireYaw = Mathf.Repeat(admireYaw + deltaYawDeg + 180f, 360f) - 180f;
            if (dt > 0.0001f)
                admireYawVelocity = Mathf.Lerp(admireYawVelocity, deltaYawDeg / dt, 0.55f);
            ApplyAdmireTransform();
        }

        internal void ZoomAdmireByFactor(float factor)
        {
            if (!admiring || factor <= 0f) return;
            resettingAdmirePose = false;
            admireTargetZoom = Mathf.Clamp(admireTargetZoom * factor, MinAdmireZoom, MaxAdmireZoom);
        }

        internal void ResetAdmireView()
        {
            if (!admiring) return;
            admireYawVelocity = 0f;
            admireTargetZoom = 1f;
            resettingAdmirePose = true;
            CelebrateTap();
        }

        private void ApplyAdmireTransform(float popScale = 1f)
        {
            if (!boothRoot) return;
            Quaternion spin = Quaternion.AngleAxis(-admireYaw, Vector3.forward);
            boothRoot.localRotation = spin * boothRestLocalRot;
            boothRoot.localScale = boothRestScale * (admireZoom * popScale);
        }

        internal void Tick(float dt)
        {
            dt = Mathf.Min(dt, 0.05f);
            float time = Time.unscaledTime;

            TickArBox(dt);

            if (dropReCoachCooldown > 0f)
                dropReCoachCooldown = Mathf.Max(0f, dropReCoachCooldown - dt);
            if (!admiring && dragIndex < 0 && !isActivelyRotatingBooth)
                tutorialIdleTimer += dt;
            else
                tutorialIdleTimer = 0f;

            // Smooth turntable inertia when the player spins the translucent ghost booth during assembly!
            if (!admiring && !isActivelyRotatingBooth && Mathf.Abs(admireYawVelocity) > 0.5f)
            {
                ApplyAssemblyBoothYawDelta(admireYawVelocity * dt);
                admireYawVelocity *= Mathf.Exp(-7.5f * dt);
                if (Mathf.Abs(admireYawVelocity) <= 0.5f)
                    admireYawVelocity = 0f;
            }

            // 1. Update active dragged part
            if (dragIndex >= 0 && arCamera)
            {
                var part = parts[dragIndex];
                Vector2 rawVel = dt > 0.0001f ? (dragScreenPos - prevDragScreenPos) / dt : Vector2.zero;
                dragVelocity = Vector2.Lerp(dragVelocity, rawVel, 1f - Mathf.Exp(-14f * dt));
                prevDragScreenPos = dragScreenPos;

                Vector3 desiredLocal = ComputeDraggedLocalPosition(part, dragScreenPos, out bool inSnap);
                if (inSnap != dragInSnapZone)
                {
                    dragInSnapZone = inSnap;
                    if (inSnap)
                    {
                        snapZonePopTimer = 0.18f;
                        TryHaptic();
                        ArAudioManager.Instance?.PlayC1SnapZone();
                    }
                    RefreshGhostHighlights();
                    DragStateChanged?.Invoke();
                }

                float blend = 1f - Mathf.Exp(-24f * dt);
                part.Pivot.localPosition = Vector3.Lerp(part.Pivot.localPosition, desiredLocal, blend);

                Quaternion desiredRot = part.TargetLocalRot;
                if (!inSnap)
                {
                    float swayX = Mathf.Clamp(dragVelocity.y * 0.005f, -9f, 9f);
                    float swayY = Mathf.Clamp(-dragVelocity.x * 0.007f, -12f, 12f);
                    desiredRot = part.TargetLocalRot * Quaternion.Euler(swayX, swayY, 0f);
                }
                part.Pivot.localRotation = Quaternion.Slerp(part.Pivot.localRotation, desiredRot, blend);

                float snapPop = 0f;
                if (snapZonePopTimer > 0f)
                {
                    snapZonePopTimer = Mathf.Max(0f, snapZonePopTimer - dt);
                    snapPop = Mathf.Sin((snapZonePopTimer / 0.18f) * Mathf.PI) * 0.06f;
                }
                Vector3 desiredScale = Vector3.one * ((inSnap ? 1.03f : 1.04f) + snapPop);
                part.Pivot.localScale = Vector3.Lerp(part.Pivot.localScale, desiredScale, blend);
            }

            // 2. Update all non-dragged parts (JumpingOut, Floating, SnappingIn, ReturningToFloat)
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                switch (part.State)
                {
                    case PartState.JumpingOut:
                    {
                        if (part.AnimDelay > 0f)
                        {
                            part.AnimDelay -= dt;
                            break;
                        }
                        part.AnimTimer += dt;
                        float u = Mathf.Clamp01(part.AnimTimer / JumpOutDuration);
                        float ease = 1f - Mathf.Pow(1f - u, 3f);

                        // Parabolic jump arc shooting up out of the open box lid!
                        Vector3 targetPos = GetFloatingBobPosition(part, time);
                        Vector3 arcPos = Vector3.Lerp(part.AnimStartPos, targetPos, ease);
                        arcPos.z += Mathf.Sin(u * Mathf.PI) * 0.24f;
                        part.Pivot.localPosition = arcPos;

                        Quaternion targetRot = GetFloatingRotation(part, time);
                        part.Pivot.localRotation = Quaternion.Slerp(part.AnimStartRot, targetRot, ease);

                        float popScale = part.FloatScale * (1f + Mathf.Sin(u * Mathf.PI) * 0.18f);
                        part.Pivot.localScale = Vector3.Lerp(part.AnimStartScale, Vector3.one * popScale, ease);

                        if (u >= 1f)
                        {
                            part.State = PartState.Floating;
                            part.Pivot.localScale = Vector3.one * part.FloatScale;
                            ApplyPartColliderSize(part, forFloating: true);
                            part.Collider.enabled = true;
                        }
                        break;
                    }
                    case PartState.Floating:
                    {
                        part.Pivot.localPosition = GetFloatingBobPosition(part, time);
                        part.Pivot.localRotation = GetFloatingRotation(part, time);
                        // Gentle inviting heartbeat scale pulse on the first tutorial piece until the child snaps it!
                        float invitePulse = (PlacedCount == 0 && dragIndex < 0)
                            ? (1f + Mathf.Sin(time * 4.2f) * 0.055f)
                            : 1f;
                        part.Pivot.localScale = Vector3.Lerp(part.Pivot.localScale, Vector3.one * (part.FloatScale * invitePulse), 1f - Mathf.Exp(-14f * dt));
                        break;
                    }
                    case PartState.ReturningToFloat:
                    {
                        part.AnimTimer += dt;
                        float u = Mathf.Clamp01(part.AnimTimer / SettleDuration);
                        float ease = 1f - Mathf.Pow(1f - u, 3f);

                        Vector3 targetPos = GetFloatingBobPosition(part, time);
                        Vector3 pos = Vector3.Lerp(part.AnimStartPos, targetPos, ease);
                        part.Pivot.localPosition = pos;
                        part.Pivot.localRotation = Quaternion.Slerp(part.AnimStartRot, GetFloatingRotation(part, time), ease);
                        part.Pivot.localScale = Vector3.Lerp(part.AnimStartScale, Vector3.one * part.FloatScale, ease);

                        if (u >= 1f)
                        {
                            part.State = PartState.Floating;
                            part.Collider.enabled = true;
                        }
                        break;
                    }
                    case PartState.SnappingIn:
                    {
                        part.AnimTimer += dt;
                        float u = Mathf.Clamp01(part.AnimTimer / SnapDuration);
                        float posEase = 1f - Mathf.Pow(1f - u, 3f);
                        part.Pivot.localPosition = Vector3.Lerp(part.AnimStartPos, part.TargetLocalPos, posEase);
                        part.Pivot.localRotation = Quaternion.Slerp(part.AnimStartRot, part.TargetLocalRot, posEase);

                        float bounce = 1f + Mathf.Sin(u * Mathf.PI * 2.2f) * (1f - u) * 0.16f;
                        part.Pivot.localScale = Vector3.Lerp(part.AnimStartScale, Vector3.one, posEase) * bounce;

                        if (u >= 1f)
                        {
                            part.State = PartState.Placed;
                            part.Pivot.localPosition = part.TargetLocalPos;
                            part.Pivot.localRotation = part.TargetLocalRot;
                            part.Pivot.localScale = Vector3.one;
                        }
                        break;
                    }
                }
            }

            // 3. Update sparkles & expanding 3D snap halo rings
            TickSparkles(dt);
            TickSnapRings(dt);

            // Subtle tactile squash-stretch booth micro-recoil on each piece snap (feels like a real wooden toy!)
            if (!admiring && boothRecoilTimer > 0f && boothRoot)
            {
                boothRecoilTimer = Mathf.Max(0f, boothRecoilTimer - dt);
                float u = 1f - (boothRecoilTimer / 0.24f);
                float wave = Mathf.Sin(u * Mathf.PI * 1.5f) * (1f - u);
                float sx = 1f + wave * 0.042f;
                float sy = 1f + wave * 0.042f;
                float sz = 1f - wave * 0.045f;
                boothRoot.localScale = new Vector3(boothRestScale.x * sx, boothRestScale.y * sy, boothRestScale.z * sz);
                if (boothRecoilTimer <= 0f)
                    boothRoot.localScale = boothRestScale;
            }

            // 4. Admire mode inertia, zoom, bounce & ambient sparkles
            float pop = 1f;
            if (bouncingBooth)
            {
                bounceTimer += dt;
                float u = Mathf.Clamp01(bounceTimer / BounceDuration);
                pop = 1f + Mathf.Sin(u * Mathf.PI * 2f) * (1f - u) * 0.08f;
                if (u >= 1f)
                {
                    bouncingBooth = false;
                    pop = 1f;
                }
            }

            if (admiring)
            {
                if (resettingAdmirePose)
                {
                    float resetBlend = 1f - Mathf.Exp(-10f * dt);
                    admireYaw = Mathf.LerpAngle(admireYaw, 0f, resetBlend);
                    if (Mathf.Abs(Mathf.DeltaAngle(admireYaw, 0f)) < 0.25f)
                    {
                        admireYaw = 0f;
                        resettingAdmirePose = false;
                    }
                }
                else if (Mathf.Abs(admireYawVelocity) > 0.5f)
                {
                    admireYaw = Mathf.Repeat(admireYaw + admireYawVelocity * dt + 180f, 360f) - 180f;
                    admireYawVelocity *= Mathf.Exp(-6.5f * dt);
                }

                float zoomBlend = 1f - Mathf.Exp(-16f * dt);
                admireZoom = Mathf.Lerp(admireZoom, admireTargetZoom, zoomBlend);
                ApplyAdmireTransform(pop);

                ambientSparkleTimer += dt;
                if (ambientSparkleTimer >= 1.6f)
                {
                    ambientSparkleTimer = 0f;
                    SpawnSparkles(new Vector3(0f, 0f, 0.18f), 4, 0.16f);
                }
            }
        }

        private void ApplyBoxFlapAngle(float openAmount)
        {
            if (arBoxFlaps == null || arBoxFlaps.Length < 4) return;
            // Flare all 4 flaps cleanly UP and OUTWARD ~135 degrees (like an open Room Decor moving box!).
            float angle = Mathf.Lerp(0f, 135f, openAmount);
            if (arBoxFlaps[0]) arBoxFlaps[0].localRotation = Quaternion.Euler(-angle, 0f, 0f);
            if (arBoxFlaps[1]) arBoxFlaps[1].localRotation = Quaternion.Euler(angle, 0f, 0f);
            if (arBoxFlaps[2]) arBoxFlaps[2].localRotation = Quaternion.Euler(0f, 0f, angle);
            if (arBoxFlaps[3]) arBoxFlaps[3].localRotation = Quaternion.Euler(0f, 0f, -angle);
        }

        private void TickArBox(float dt)
        {
            if (!arBoxRoot || !arBoxRoot.activeSelf) return;

            // Keep the 3D cardboard box docked at the bottom-center of the phone screen every frame.
            PositionBoxAtPhoneBottom();

            // Smoothly flare all 4 flaps open once tapped.
            if (boxOpened && boxOpenAnim < 1f)
            {
                boxOpenAnim = Mathf.Min(1f, boxOpenAnim + dt * 3.0f);
                float u = boxOpenAnim;
                float backEase = 1f - Mathf.Pow(1f - u, 3f) + Mathf.Sin(u * Mathf.PI) * 0.10f;
                ApplyBoxFlapAngle(backEase);
            }

            if (boxBouncing)
            {
                boxBounceTimer += dt;
                float u = Mathf.Clamp01(boxBounceTimer / 0.26f);
                // Crisp, subtle toy-like bounce instead of an overly exaggerated stretch.
                float s = 1f + Mathf.Sin(u * Mathf.PI) * (1f - u * 0.4f) * 0.075f;
                if (arBoxVisual)
                {
                    arBoxVisual.localScale = new Vector3(s, 2f - s, s);
                    arBoxVisual.localRotation = Quaternion.identity;
                }
                if (u >= 1f)
                {
                    boxBouncing = false;
                    if (arBoxVisual) arBoxVisual.localScale = Vector3.one;
                }
                return;
            }

            if (RemainingInBox > 0)
            {
                // Gentle inviting breath/hop while pieces remain inside the box!
                boxPulseTimer += dt;
                float cycle = Mathf.Repeat(boxPulseTimer, boxOpened ? 2.6f : 2.0f);
                float hop = cycle < 0.42f ? Mathf.Sin((cycle / 0.42f) * Mathf.PI) : 0f;
                float strength = boxOpened ? 0.40f : 0.68f;
                float stretchY = 1f + hop * 0.06f * strength;
                float squashXZ = 1f - hop * 0.03f * strength;
                if (arBoxVisual)
                {
                    arBoxVisual.localScale = new Vector3(squashXZ, stretchY, squashXZ);
                    arBoxVisual.localRotation = Quaternion.Euler(0f, Mathf.Sin(cycle * 18f) * hop * 3.5f * strength, 0f);
                }
            }
            else if (arBoxVisual)
            {
                arBoxVisual.localScale = Vector3.one;
                arBoxVisual.localRotation = Quaternion.identity;
            }
        }

        private static Vector3 GetFloatingBobPosition(PartRuntime part, float time)
        {
            float bobZ = Mathf.Sin(time * 2.0f + part.BobPhase) * 0.011f;
            float swayX = Mathf.Cos(time * 1.25f + part.BobPhase) * 0.004f;
            return part.FloatAnchorLocal + new Vector3(swayX, 0f, bobZ);
        }

        private static Quaternion GetFloatingRotation(PartRuntime part, float time)
        {
            // Gentle playful sway facing nicely toward the player so every piece is recognizable at a glance.
            float yaw = part.FloatBaseYaw + Mathf.Sin(time * 0.85f + part.BobPhase) * 14f;
            float tilt = Mathf.Sin(time * 1.4f + part.BobPhase) * 5f;
            return part.TargetLocalRot * Quaternion.Euler(tilt, 0f, yaw);
        }

        private Vector3 ComputeDraggedLocalPosition(PartRuntime part, Vector2 screenPos, out bool inSnapZone)
        {
            inSnapZone = false;
            if (!arCamera) return part.TargetLocalPos;

            Vector3 slotWorld = boothRoot.TransformPoint(part.TargetLocalPos);
            Vector3 slotScreen = arCamera.WorldToScreenPoint(slotWorld);

            Plane dragPlane = new Plane(-arCamera.transform.forward, slotWorld);
            Ray ray = arCamera.ScreenPointToRay(screenPos);
            Vector3 hitWorld = slotWorld;
            if (dragPlane.Raycast(ray, out float enter) && enter > 0.01f)
                hitWorld = ray.GetPoint(enter);

            Vector3 rawLocal = boothRoot.InverseTransformPoint(hitWorld);
            // Generous free-movement radius so the player can drag pieces freely anywhere around the AR page!
            Vector3 offset = rawLocal - part.TargetLocalPos;
            const float maxOffset = 0.85f;
            if (offset.magnitude > maxOffset)
                rawLocal = part.TargetLocalPos + offset.normalized * maxOffset;

            float minScreen = Mathf.Max(1f, Mathf.Min(arCamera.pixelWidth, arCamera.pixelHeight));
            float screenDist = slotScreen.z > 0f
                ? Vector2.Distance(screenPos, new Vector2(slotScreen.x, slotScreen.y)) / minScreen
                : 99f;
            float localDist = Vector3.Distance(rawLocal, part.TargetLocalPos);

            // Kid-friendly generous magnetic snap zone so small fingers succeed joyfully!
            inSnapZone = screenDist < 0.16f || localDist < Mathf.Max(0.115f, part.VisualRadius * 0.95f);
            if (inSnapZone)
                return part.TargetLocalPos;

            return rawLocal + Vector3.forward * 0.025f;
        }

        private void PlacePart(PartRuntime part)
        {
            part.IsPlaced = true;
            PlacedCount++;
            part.State = PartState.SnappingIn;
            part.AnimTimer = 0f;
            part.AnimStartPos = part.Pivot.localPosition;
            part.AnimStartRot = part.Pivot.localRotation;
            part.AnimStartScale = part.Pivot.localScale;
            part.GhostRoot.SetActive(false);
            part.Pivot.gameObject.SetActive(true);
            ApplyPartColliderSize(part, forFloating: false);
            part.Collider.enabled = true;

            tutorialIdleTimer = 0f;
            dropReCoachCooldown = 0f;

            // Restore the original crisp colorful star sparkle burst on every piece snap!
            SpawnSparkles(part.TargetLocalPos, 10, part.VisualRadius * 0.7f);
            TryHaptic();
            ArAudioManager.Instance?.PlayC1PieceSnap(PlacedCount, parts.Count);
            PartPlaced?.Invoke(part.Index);

            if (PlacedCount >= parts.Count)
            {
                admiring = true;
                bouncingBooth = true;
                bounceTimer = 0f;
                boothRecoilTimer = 0f;
                ambientSparkleTimer = 0f;
                if (arBoxRoot) arBoxRoot.SetActive(false);
                SpawnSparkles(new Vector3(0f, 0f, 0.16f), 22, 0.20f);
                AssemblyCompleted?.Invoke();
            }
        }

        private void RefreshGhostHighlights()
        {
            // Kid-friendly auto-hint: if only ONE unplaced piece is currently out of the box and not being dragged,
            // softly shimmer its matching slot in warm gold so kids immediately spot where it goes!
            int soloFloatingIndex = -1;
            if (dragIndex < 0)
            {
                int activeCount = 0;
                for (int i = 0; i < parts.Count; i++)
                {
                    var st = parts[i].State;
                    if (st == PartState.Floating || st == PartState.JumpingOut || st == PartState.ReturningToFloat)
                    {
                        activeCount++;
                        soloFloatingIndex = i;
                    }
                }
                if (activeCount != 1) soloFloatingIndex = -1;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.IsPlaced || !part.GhostMaterial) continue;

                if (dragIndex < 0)
                {
                    if (i == soloFloatingIndex)
                        ApplyGhostStyle(part.GhostMaterial, HintGhostBase, HintGhostRim, 4.2f);
                    else if (PlacedCount == 0 && soloFloatingIndex >= 0)
                        // Spotlight the very first piece's target slot by softly dimming other slots!
                        ApplyGhostStyle(part.GhostMaterial, DimGhostBase, DimGhostRim, 1.4f);
                    else
                        ApplyGhostStyle(part.GhostMaterial, IdleGhostBase, IdleGhostRim, 2.0f);
                }
                else if (i == dragIndex)
                {
                    if (dragInSnapZone)
                        ApplyGhostStyle(part.GhostMaterial, ReadyGhostBase, ReadyGhostRim, 7.0f);
                    else
                        ApplyGhostStyle(part.GhostMaterial, MatchGhostBase, MatchGhostRim, 4.5f);
                }
                else
                {
                    ApplyGhostStyle(part.GhostMaterial, DimGhostBase, DimGhostRim, 1.5f);
                }
            }
        }

        private static void ApplyGhostStyle(Material mat, Color baseColor, Color rimColor, float pulseSpeed)
        {
            if (!mat) return;
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty(RimColorId)) mat.SetColor(RimColorId, rimColor);
            if (mat.HasProperty(PulseSpeedId)) mat.SetFloat(PulseSpeedId, pulseSpeed);
        }

        private void SpawnSparkles(Vector3 localCenter, int count, float spread, float sizeScale = 1f, float speedScale = 1f)
        {
            if (sparkleMaterials == null || sparkleMaterials.Length == 0 || !quadMesh || !sparkleContainer) return;

            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Sparkle");
                go.transform.SetParent(sparkleContainer, false);
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.z = Mathf.Abs(dir.z) * 0.85f + 0.25f;
                dir.Normalize();

                go.transform.localPosition = localCenter + dir * (spread * UnityEngine.Random.Range(0.15f, 0.45f));
                float size = UnityEngine.Random.Range(0.022f, 0.038f) * sizeScale;
                go.transform.localScale = Vector3.zero;
                go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sparkleMaterials[i % sparkleMaterials.Length];
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                sparkles.Add(new Sparkle
                {
                    Transform = go.transform,
                    Velocity = dir * (UnityEngine.Random.Range(0.18f, 0.38f) * speedScale),
                    Age = 0f,
                    Lifetime = UnityEngine.Random.Range(0.36f, 0.58f),
                    BaseScale = size
                });
            }
        }

        private void TickSparkles(float dt)
        {
            if (sparkles.Count == 0) return;
            Quaternion faceCam = arCamera ? arCamera.transform.rotation : Quaternion.identity;

            for (int i = sparkles.Count - 1; i >= 0; i--)
            {
                var s = sparkles[i];
                s.Age += dt;
                if (s.Age >= s.Lifetime || !s.Transform)
                {
                    if (s.Transform) UnityEngine.Object.Destroy(s.Transform.gameObject);
                    sparkles.RemoveAt(i);
                    continue;
                }

                float u = s.Age / s.Lifetime;
                s.Transform.localPosition += s.Velocity * dt;
                s.Velocity *= Mathf.Exp(-3.5f * dt);
                s.Transform.rotation = faceCam * Quaternion.Euler(0f, 0f, u * 135f);
                float scale = s.BaseScale * Mathf.Sin(u * Mathf.PI);
                s.Transform.localScale = Vector3.one * scale;
            }
        }

        internal void UpdateDragGhostPreview(bool active, float dragU, float handAlpha, Camera cam)
        {
            if (!IsActive || admiring || dragIndex >= 0 || !boothRoot)
                active = false;

            int targetPartIdx = -1;
            if (active)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i].State == PartState.Floating)
                    {
                        targetPartIdx = i;
                        break;
                    }
                }
                if (targetPartIdx < 0 || dropReCoachCooldown > 0f || (PlacedCount > 0 && tutorialIdleTimer < 6.5f))
                    active = false;
            }

            if (!active || targetPartIdx < 0)
            {
                if (dragPreviewRoot && dragPreviewRoot.activeSelf)
                {
                    dragPreviewAlpha = Mathf.MoveTowards(dragPreviewAlpha, 0f, Time.unscaledDeltaTime * 3.8f);
                    ApplyDragPreviewAlpha(dragPreviewAlpha);
                    if (dragPreviewAlpha <= 0.004f)
                    {
                        dragPreviewAlpha = 0f;
                        dragPreviewRoot.SetActive(false);
                    }
                }
                return;
            }

            EnsureDragPreviewForPart(targetPartIdx);
            if (!dragPreviewRoot) return;

            var part = parts[targetPartIdx];
            float u = Mathf.Clamp01(dragU);

            // Sync translucent ghost piece 1:1 with the 3D hand's 4-beat Drag_Release choreography:
            // 0.00..0.22: hidden while open hand hovers above real piece ->
            // 0.22..0.37: fades in softly right on the real piece as hand pinches down ->
            // 0.37..0.72: glides smoothly along the 3D arc, morphing scale & rotation into the target booth slot ->
            // 0.72..0.86: nestles cleanly into the golden ghost slot as hand releases ->
            // 0.86..1.00: dissolves cleanly to 0 together with the hand
            Vector3 fromW = part.Pivot.position;
            Quaternion fromRot = part.Pivot.rotation;
            Vector3 fromScale = part.Pivot.localScale;

            Vector3 toW = boothRoot.TransformPoint(part.TargetLocalPos);
            Quaternion toRot = boothRoot.rotation * part.TargetLocalRot;
            Vector3 toScale = Vector3.one;

            Vector3 upVec = cam ? cam.transform.up : Vector3.up;
            float arcLift = Mathf.Clamp(Vector3.Distance(fromW, toW) * 0.26f, 0.022f, 0.12f);

            const float maxGhostAlpha = 0.56f;
            float targetAlpha;
            Vector3 posW;
            Quaternion rotW;
            Vector3 localScale;

            if (u < 0.20f)
            {
                targetAlpha = 0f;
                posW = fromW;
                rotW = fromRot;
                localScale = fromScale;
            }
            else if (u < 0.37f)
            {
                float t = Mathf.Clamp01((u - 0.20f) / 0.15f);
                float ease = t * t * (3f - 2f * t);
                targetAlpha = maxGhostAlpha * ease;
                posW = fromW;
                rotW = fromRot;
                localScale = Vector3.Lerp(fromScale, fromScale * 1.04f, ease);
            }
            else if (u < 0.72f)
            {
                float t = (u - 0.37f) / 0.35f;
                float ease = t * t * (3f - 2f * t);
                targetAlpha = maxGhostAlpha;
                posW = Vector3.Lerp(fromW, toW, ease) + upVec * (Mathf.Sin(ease * Mathf.PI) * arcLift);
                rotW = Quaternion.Slerp(fromRot, toRot, ease);
                localScale = Vector3.Lerp(fromScale * 1.04f, toScale, ease);
            }
            else if (u < 0.86f)
            {
                float t = (u - 0.72f) / 0.14f;
                // Gentle settle pulse right inside the golden target slot as hand opens to let go!
                float settle = 1f + Mathf.Sin(t * Mathf.PI) * 0.025f;
                targetAlpha = maxGhostAlpha * Mathf.Lerp(1f, 0.82f, t);
                posW = toW;
                rotW = toRot;
                localScale = toScale * settle;
            }
            else
            {
                float t = (u - 0.86f) / 0.14f;
                float fadeOut = 1f - (t * t * (3f - 2f * t));
                targetAlpha = maxGhostAlpha * 0.82f * fadeOut;
                posW = toW;
                rotW = toRot;
                localScale = toScale;
            }

            float finalAlpha = targetAlpha * Mathf.Clamp01(handAlpha);
            dragPreviewAlpha = finalAlpha;

            if (finalAlpha <= 0.004f)
            {
                if (dragPreviewRoot.activeSelf)
                    dragPreviewRoot.SetActive(false);
                return;
            }

            if (!dragPreviewRoot.activeSelf)
                dragPreviewRoot.SetActive(true);

            dragPreviewRoot.transform.SetPositionAndRotation(posW, rotW);
            dragPreviewRoot.transform.localScale = localScale;
            ApplyDragPreviewAlpha(finalAlpha);
        }

        private void EnsureDragPreviewForPart(int partIndex)
        {
            if (dragPreviewPartIndex == partIndex && dragPreviewRoot)
                return;

            DestroyDragPreview();
            if (partIndex < 0 || partIndex >= parts.Count || !boothRoot)
                return;

            var part = parts[partIndex];
            dragPreviewPartIndex = partIndex;
            dragPreviewRoot = new GameObject("DragGuidePreview_" + partIndex);
            dragPreviewRoot.transform.SetParent(boothRoot, false);
            dragPreviewRoot.SetActive(false);

            Shader fadeShader = Shader.Find("RungChuongVang/ARGuideHandFade");
            var renderers = new List<Renderer>();
            var srcFilters = part.Pivot.GetComponentsInChildren<MeshFilter>(true);

            for (int i = 0; i < srcFilters.Length; i++)
            {
                var srcMf = srcFilters[i];
                if (!srcMf || !srcMf.sharedMesh) continue;

                var srcMr = srcMf.GetComponent<MeshRenderer>();
                var clone = new GameObject(srcMf.name + "_DragGhost");
                clone.transform.SetParent(dragPreviewRoot.transform, false);
                clone.transform.localPosition = srcMf.transform.localPosition;
                clone.transform.localRotation = srcMf.transform.localRotation;
                clone.transform.localScale = srcMf.transform.localScale;
                clone.AddComponent<MeshFilter>().sharedMesh = srcMf.sharedMesh;

                var mr = clone.AddComponent<MeshRenderer>();
                int subCount = Mathf.Max(1, srcMf.sharedMesh.subMeshCount);
                var mats = new Material[subCount];
                Material[] srcMats = srcMr ? srcMr.sharedMaterials : null;

                for (int s = 0; s < subCount; s++)
                {
                    Color tint = new Color(1f, 0.94f, 0.80f, 1f);
                    if (srcMats != null && s < srcMats.Length && srcMats[s])
                    {
                        Material sm = srcMats[s];
                        if (sm.HasProperty(BaseColorId))
                            tint = Color.Lerp(sm.GetColor(BaseColorId), Color.white, 0.28f);
                        else if (sm.HasProperty("_Color"))
                            tint = Color.Lerp(sm.GetColor("_Color"), Color.white, 0.28f);
                    }

                    Material m;
                    if (fadeShader)
                    {
                        m = new Material(fadeShader);
                        m.renderQueue = (int)RenderQueue.Transparent + 12; // Cleanly behind 3D Guide Hand (+15)
                        m.SetColor(BaseColorId, new Color(tint.r, tint.g, tint.b, 1f));
                        m.SetColor(ShadowColorId, Color.Lerp(tint, new Color(0.62f, 0.68f, 0.82f, 1f), 0.36f));
                        m.SetColor(RimColorId, new Color(1.0f, 0.97f, 0.84f, 1f));
                        m.SetFloat(RimStrengthId, 0.52f);
                        m.SetFloat(SpecStrengthId, 0.20f);
                        m.SetFloat(HandAlphaId, 0f);
                    }
                    else
                    {
                        m = new Material(ghostTemplate);
                        ApplyGhostStyle(m, new Color(tint.r, tint.g, tint.b, 0.42f), new Color(1f, 0.97f, 0.86f, 0.85f), 2.0f);
                    }
                    dragPreviewMaterials.Add(m);
                    mats[s] = m;
                }

                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                renderers.Add(mr);
            }

            dragPreviewRenderers = renderers.ToArray();
            dragPreviewProps ??= new MaterialPropertyBlock();
        }

        private void ApplyDragPreviewAlpha(float alpha)
        {
            if (dragPreviewRenderers == null || dragPreviewProps == null) return;
            for (int i = 0; i < dragPreviewRenderers.Length; i++)
            {
                var r = dragPreviewRenderers[i];
                if (!r) continue;
                r.GetPropertyBlock(dragPreviewProps);
                dragPreviewProps.SetFloat(HandAlphaId, alpha);
                r.SetPropertyBlock(dragPreviewProps);
            }
        }

        private void DestroyDragPreview()
        {
            if (dragPreviewRoot)
            {
                UnityEngine.Object.Destroy(dragPreviewRoot);
                dragPreviewRoot = null;
            }
            for (int i = 0; i < dragPreviewMaterials.Count; i++)
            {
                if (dragPreviewMaterials[i])
                    UnityEngine.Object.Destroy(dragPreviewMaterials[i]);
            }
            dragPreviewMaterials.Clear();
            dragPreviewRenderers = null;
            dragPreviewPartIndex = -1;
            dragPreviewAlpha = 0f;
        }

        internal bool TryGet3DGuideTarget(out AssemblyCueKind cue, out Vector3 fromWorld, out Vector3 toWorld)
        {
            cue = AssemblyCueKind.None;
            fromWorld = Vector3.zero;
            toWorld = Vector3.zero;

            if (!IsActive || admiring || !arCamera || dragIndex >= 0 || IsRotatingBooth)
                return false;

            bool boxVisible = arBoxRoot && arBoxRoot.activeInHierarchy && RemainingInBox > 0;
            int readyFloatingIdx = -1;
            int anyActiveFloating = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var st = parts[i].State;
                if (st == PartState.Floating || st == PartState.ReturningToFloat || st == PartState.JumpingOut)
                {
                    anyActiveFloating++;
                    if (st == PartState.Floating && readyFloatingIdx < 0)
                        readyFloatingIdx = i;
                }
            }

            bool shouldCoachBox = (ReleasedCount == 0 && boxVisible)
                || (boxVisible && anyActiveFloating == 0 && PlacedCount > 0 && tutorialIdleTimer >= 6.5f);
            if (shouldCoachBox)
            {
                cue = AssemblyCueKind.TapTarget;
                fromWorld = arBoxRoot.transform.TransformPoint(new Vector3(0f, 0.36f, 0f));
                toWorld = fromWorld;
                return true;
            }

            bool shouldCoachDrag = readyFloatingIdx >= 0 && dropReCoachCooldown <= 0f
                && (PlacedCount == 0 || tutorialIdleTimer >= 6.5f);
            if (shouldCoachDrag && boothRoot)
            {
                var part = parts[readyFloatingIdx];
                cue = AssemblyCueKind.DragPieceToSlot;
                fromWorld = part.Pivot.position;
                toWorld = boothRoot.TransformPoint(part.TargetLocalPos);
                return true;
            }

            return false;
        }

        internal void FillGuideState(ref AssemblyGuideState guide)
        {
            guide.PlacedCount = PlacedCount;
            guide.TotalCount = TotalCount;
            guide.InSnapZone = dragIndex >= 0 && dragInSnapZone;
            guide.ShowProgressBar = IsActive;

            if (!IsActive || admiring || !arCamera || IsRotatingBooth)
            {
                guide.CueKind = AssemblyCueKind.None;
                return;
            }

            bool boxVisible = arBoxRoot && arBoxRoot.activeInHierarchy && RemainingInBox > 0;

            // Count floating/in-air unplaced pieces and locate the primary piece to coach
            int readyFloatingIdx = -1;
            int anyActiveFloating = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var st = parts[i].State;
                if (st == PartState.Floating || st == PartState.ReturningToFloat || st == PartState.JumpingOut)
                {
                    anyActiveFloating++;
                    if (st == PartState.Floating && readyFloatingIdx < 0)
                        readyFloatingIdx = i;
                }
            }

            // Case 1: Actively dragging a piece -> ONLY show 2D guide during the 1st-piece tutorial (PlacedCount == 0)!
            // Once the child has snapped 1 piece, the 3D glowing ghost slot itself gives clean feedback with zero 2D clutter.
            if (dragIndex >= 0)
            {
                if (PlacedCount == 0)
                {
                    var dragged = parts[dragIndex];
                    if (TryProjectWorldToViewport(dragged.Pivot.position, out Vector2 srcVp) &&
                        TryProjectWorldToViewport(boothRoot.TransformPoint(dragged.TargetLocalPos), out Vector2 dstVp))
                    {
                        guide.CueKind = AssemblyCueKind.DragPieceToSlot;
                        guide.SourceViewport = srcVp;
                        guide.TargetViewport = dstVp;
                        guide.ShowHand = false;
                        return;
                    }
                }
                guide.CueKind = AssemblyCueKind.None;
                return;
            }

            // Case 2: Box hasn't been tapped yet (or child paused >6.5s with no floating pieces left) -> show Tap Box hand cue!
            bool shouldCoachBox = (ReleasedCount == 0 && boxVisible)
                || (boxVisible && anyActiveFloating == 0 && PlacedCount > 0 && tutorialIdleTimer >= 6.5f);
            if (shouldCoachBox && TryProjectWorldToViewport(arBoxRoot.transform.TransformPoint(new Vector3(0f, 0.34f, 0f)), out Vector2 boxVp))
            {
                guide.CueKind = AssemblyCueKind.TapTarget;
                guide.SourceViewport = boxVp;
                guide.TargetViewport = boxVp;
                guide.ShowHand = true;
                return;
            }

            // Case 3: First piece is floating (immediate tutorial!) OR child paused >6.5s with a floating piece -> show 4-beat Drag Hand!
            bool shouldCoachDrag = readyFloatingIdx >= 0 && dropReCoachCooldown <= 0f
                && (PlacedCount == 0 || tutorialIdleTimer >= 6.5f);
            if (shouldCoachDrag)
            {
                var part = parts[readyFloatingIdx];
                if (TryProjectWorldToViewport(part.Pivot.position, out Vector2 srcVp) &&
                    TryProjectWorldToViewport(boothRoot.TransformPoint(part.TargetLocalPos), out Vector2 dstVp))
                {
                    guide.CueKind = AssemblyCueKind.DragPieceToSlot;
                    guide.SourceViewport = srcVp;
                    guide.TargetViewport = dstVp;
                    guide.ShowHand = true;
                    return;
                }
            }

            guide.CueKind = AssemblyCueKind.None;
        }

        private bool TryProjectWorldToViewport(Vector3 worldPos, out Vector2 vp)
        {
            vp = Vector2.zero;
            if (!arCamera) return false;
            Vector3 p = arCamera.WorldToViewportPoint(worldPos);
            if (p.z <= 0.01f) return false;
            vp = new Vector2(Mathf.Clamp(p.x, 0.04f, 0.96f), Mathf.Clamp(p.y, 0.04f, 0.96f));
            return true;
        }

        private void SpawnSnapRing(Vector3 localPos, float startScale, float endScale, float duration, Color color)
        {
            if (!snapRingMaterial || !quadMesh || !sparkleContainer) return;
            var go = new GameObject("SnapRing");
            go.transform.SetParent(sparkleContainer, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * startScale;
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = snapRingMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            snapRingProps ??= new MaterialPropertyBlock();
            snapRingProps.SetColor(BaseColorId, color);
            mr.SetPropertyBlock(snapRingProps);

            snapRings.Add(new SnapRing
            {
                Transform = go.transform,
                Renderer = mr,
                BaseColor = color,
                StartScale = startScale,
                EndScale = endScale,
                Age = 0f,
                Duration = Mathf.Max(0.1f, duration)
            });
        }

        private void TickSnapRings(float dt)
        {
            if (snapRings.Count == 0) return;
            Quaternion faceCam = arCamera ? arCamera.transform.rotation : Quaternion.identity;
            for (int i = snapRings.Count - 1; i >= 0; i--)
            {
                var r = snapRings[i];
                r.Age += dt;
                if (r.Age >= r.Duration || !r.Transform)
                {
                    if (r.Transform) UnityEngine.Object.Destroy(r.Transform.gameObject);
                    snapRings.RemoveAt(i);
                    continue;
                }
                float u = r.Age / r.Duration;
                float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
                float sc = Mathf.Lerp(r.StartScale, r.EndScale, easeOut);
                r.Transform.rotation = faceCam * Quaternion.Euler(0f, 0f, u * 90f);
                r.Transform.localScale = Vector3.one * sc;
                if (r.Renderer)
                {
                    Color c = r.BaseColor;
                    c.a = r.BaseColor.a * (1f - u * u);
                    snapRingProps ??= new MaterialPropertyBlock();
                    snapRingProps.SetColor(BaseColorId, c);
                    r.Renderer.SetPropertyBlock(snapRingProps);
                }
            }
        }

        private static Texture2D CreateSnapRingTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.76f) / 0.105f, 2f));
                    float glow = Mathf.Exp(-r * r * 3.2f) * 0.22f;
                    float a = Mathf.Clamp01(ring + glow) * Mathf.SmoothStep(1f, 0.90f, r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Mesh CreateColorQuadMesh()
        {
            var mesh = new Mesh { name = "C1SparkleQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.colors = new[]
            {
                Color.white,
                Color.white,
                Color.white,
                Color.white
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D CreateSparkleStarTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float core = Mathf.Clamp01(1f - r * 1.45f);
                    float star = Mathf.Clamp01(1f - (Mathf.Sqrt(Mathf.Abs(nx)) + Mathf.Sqrt(Mathf.Abs(ny))) * 0.92f);
                    float a = Mathf.Clamp01(Mathf.Max(core * core, star));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static void TryHaptic()
        {
            if (Application.isMobilePlatform && PlayerPrefs.GetInt("RungChuongVang.Settings.Rung", 1) == 1)
                Handheld.Vibrate();
        }

        internal void Dispose()
        {
            CancelDrag();
            DestroyDragPreview();
            for (int i = 0; i < sparkles.Count; i++)
                if (sparkles[i].Transform) UnityEngine.Object.Destroy(sparkles[i].Transform.gameObject);
            sparkles.Clear();

            for (int i = 0; i < snapRings.Count; i++)
                if (snapRings[i].Transform) UnityEngine.Object.Destroy(snapRings[i].Transform.gameObject);
            snapRings.Clear();

            for (int i = 0; i < parts.Count; i++)
                if (parts[i].GhostMaterial) UnityEngine.Object.Destroy(parts[i].GhostMaterial);
            parts.Clear();

            for (int i = 0; i < boxMaterials.Count; i++)
                if (boxMaterials[i]) UnityEngine.Object.Destroy(boxMaterials[i]);
            boxMaterials.Clear();

            if (ghostTemplate) UnityEngine.Object.Destroy(ghostTemplate);
            if (sparkleMaterials != null)
            {
                for (int i = 0; i < sparkleMaterials.Length; i++)
                    if (sparkleMaterials[i]) UnityEngine.Object.Destroy(sparkleMaterials[i]);
                sparkleMaterials = null;
            }
            if (sparkleTexture) UnityEngine.Object.Destroy(sparkleTexture);
            if (snapRingMaterial) UnityEngine.Object.Destroy(snapRingMaterial);
            if (snapRingTexture) UnityEngine.Object.Destroy(snapRingTexture);
            if (quadMesh) UnityEngine.Object.Destroy(quadMesh);
            ghostTemplate = null;
            sparkleTexture = null;
            snapRingMaterial = null;
            snapRingTexture = null;
            quadMesh = null;
        }
    }
}
