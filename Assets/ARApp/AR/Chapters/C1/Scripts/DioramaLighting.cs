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
        private AmbientMode previousMode;
        private Color previousAmbient;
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
        }

        internal void ShowBooth()
        {
            showingBooth = true;
            foreach (var lamp in GetComponentsInChildren<Light>(true))
                lamp.enabled = false;
            foreach (var mesh in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mesh.name.StartsWith("Ray_", System.StringComparison.Ordinal) ||
                    mesh.name.StartsWith("Dust_", System.StringComparison.Ordinal))
                    mesh.gameObject.SetActive(false);
            }
            pageReceiver.enabled = false;
            ApplyAmbientLight();
        }

        private void OnEnable()
        {
            previousMode = RenderSettings.ambientMode;
            previousAmbient = RenderSettings.ambientLight;
            previousReflections = RenderSettings.reflectionIntensity;
            sceneSun = RenderSettings.sun;
            if (sceneSun)
            {
                sunWasEnabled = sceneSun.enabled;
                sceneSun.enabled = false;
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            ApplyAmbientLight();
            RenderSettings.reflectionIntensity = 0;
        }

        private void ApplyAmbientLight()
        {
            // The booth uses neutral ambient light. Milo uses the Blender world color.
            RenderSettings.ambientLight = showingBooth
                ? new Color(.82f, .82f, .82f)
                : new Color(.55f * .35f, .52f * .35f, .50f * .35f).gamma;
        }

        private void OnDisable()
        {
            RenderSettings.ambientLight = previousAmbient;
            RenderSettings.ambientMode = previousMode;
            RenderSettings.reflectionIntensity = previousReflections;
            if (sceneSun) sceneSun.enabled = sunWasEnabled;
        }
    }
}
