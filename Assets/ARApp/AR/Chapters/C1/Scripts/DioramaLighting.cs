using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RungChuongVang
{
    public sealed class DioramaLighting : MonoBehaviour
    {
        [SerializeField] private Material pageShadows;

        private Light sceneSun;
        private bool sunWasEnabled;
        private bool showingBooth;
        private MeshRenderer pageReceiver;
        private GameObject boothLightRig;

        private AmbientMode previousMode;
        private Color previousAmbient;
        private Color previousSky;
        private Color previousEquator;
        private Color previousGround;
        private float previousReflections;

        private void Awake()
        {
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            foreach (var mesh in GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.name.StartsWith("Dust_", System.StringComparison.Ordinal)) continue;
                mesh.sharedMesh = quad;
                var dust = mesh.GetComponent<MeshRenderer>();
                dust.shadowCastingMode = ShadowCastingMode.Off;
                dust.receiveShadows = false;
                dust.localBounds = new Bounds(Vector3.zero, Vector3.one * 16);
            }

            foreach (var lamp in GetComponentsInChildren<Light>(true))
                lamp.GetUniversalAdditionalLightData().usePipelineSettings = false;

            var page = new GameObject("Bóng trên trang", typeof(MeshFilter), typeof(MeshRenderer));
            page.transform.SetParent(transform, false);
            page.transform.localPosition = Vector3.up * .0006f;
            page.transform.localRotation = Quaternion.Euler(90, 0, 0);
            page.transform.localScale = new Vector3(BookPageContent.PageWidth, BookPageContent.PageHeight, 1);
            page.GetComponent<MeshFilter>().sharedMesh = quad;
            pageReceiver = page.GetComponent<MeshRenderer>();
            pageReceiver.sharedMaterial = pageShadows;
            pageReceiver.shadowCastingMode = ShadowCastingMode.Off;

            // Pre-build the booth light rig inactive so ShowBooth() causes zero mid-wipe allocation hitch.
            EnsureBoothLights();
            boothLightRig.SetActive(false);
        }

        internal void ShowBooth()
        {
            showingBooth = true;
            foreach (var lamp in GetComponentsInChildren<Light>(true))
            {
                if (boothLightRig && lamp.transform.IsChildOf(boothLightRig.transform)) continue;
                lamp.enabled = false;
            }
            foreach (var mesh in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mesh.name.StartsWith("Ray_", System.StringComparison.Ordinal) ||
                    mesh.name.StartsWith("Dust_", System.StringComparison.Ordinal))
                    mesh.gameObject.SetActive(false);
            }

            EnsureBoothLights();
            boothLightRig.SetActive(true);
            pageReceiver.enabled = true;
            ApplyAmbientLight();
        }

        private void EnsureBoothLights()
        {
            if (boothLightRig) return;

            boothLightRig = new GameObject("Booth_Lighting");
            boothLightRig.transform.SetParent(transform, false);

            Vector3 boothFocus = new Vector3(0f, 0.065f, 0f);

            // 1. Warm daylight Key Light (front-left elevated) casting crisp soft shadows onto booth & book page.
            var key = CreateBoothSpot(
                "Booth_KeyLight",
                new Vector3(-0.24f, 0.42f, -0.22f),
                boothFocus,
                new Color(1.00f, 0.96f, 0.89f),
                intensity: 0.36f,
                range: 1.8f,
                spotAngle: 100f,
                innerAngle: 58f,
                castShadows: true);
            key.shadowStrength = 0.62f;
            key.shadowBias = 0.008f;
            key.shadowNormalBias = 0.04f;
            key.shadowNearPlane = 0.08f;

            // 2. Soft cool sky Fill Light (front-right) to keep shadow faces vibrant and readable.
            CreateBoothSpot(
                "Booth_FillLight",
                new Vector3(0.30f, 0.25f, -0.20f),
                boothFocus,
                new Color(0.84f, 0.91f, 1.00f),
                intensity: 0.14f,
                range: 1.8f,
                spotAngle: 120f,
                innerAngle: 70f,
                castShadows: false);

            // 3. Warm Rim / Back Kick Light to separate roof edges, tape sheen, and STOP sign silhouette.
            CreateBoothSpot(
                "Booth_RimLight",
                new Vector3(0.16f, 0.34f, 0.28f),
                new Vector3(0f, 0.085f, 0f),
                new Color(1.00f, 0.89f, 0.74f),
                intensity: 0.19f,
                range: 1.8f,
                spotAngle: 115f,
                innerAngle: 65f,
                castShadows: false);
        }

        private Light CreateBoothSpot(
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
            go.transform.SetParent(boothLightRig.transform, false);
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

        private void OnEnable()
        {
            previousMode = RenderSettings.ambientMode;
            previousAmbient = RenderSettings.ambientLight;
            previousSky = RenderSettings.ambientSkyColor;
            previousEquator = RenderSettings.ambientEquatorColor;
            previousGround = RenderSettings.ambientGroundColor;
            previousReflections = RenderSettings.reflectionIntensity;
            sceneSun = RenderSettings.sun;
            if (sceneSun)
            {
                sunWasEnabled = sceneSun.enabled;
                sceneSun.enabled = false;
            }
            ApplyAmbientLight();
            RenderSettings.reflectionIntensity = 0;
        }

        private void ApplyAmbientLight()
        {
            if (showingBooth)
            {
                // Soft trilight studio bounce so the 3-point rig carves clear 3D shading without dark shadows.
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.56f, 0.58f, 0.62f);
                RenderSettings.ambientEquatorColor = new Color(0.45f, 0.42f, 0.39f);
                RenderSettings.ambientGroundColor = new Color(0.36f, 0.30f, 0.25f);
            }
            else
            {
                // Milo uses the Blender world color.
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.55f * .35f, .52f * .35f, .50f * .35f).gamma;
            }
        }

        private void OnDisable()
        {
            RenderSettings.ambientMode = previousMode;
            RenderSettings.ambientLight = previousAmbient;
            RenderSettings.ambientSkyColor = previousSky;
            RenderSettings.ambientEquatorColor = previousEquator;
            RenderSettings.ambientGroundColor = previousGround;
            RenderSettings.reflectionIntensity = previousReflections;
            if (sceneSun) sceneSun.enabled = sunWasEnabled;
        }
    }
}
