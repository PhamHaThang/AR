using System;
using System.IO;
using System.Linq;
using RungChuongVang;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal static class ArAppSceneBuilder
{
    internal const string ScenePath = "Assets/Scenes/App.unity";
    private const string AppPath = "Assets/ARApp";

    [MenuItem("Tools/Rung Chuong Vang/Build scene from Figma layout")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before rebuilding the UI scene.");
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        var data = AssetDatabase.LoadAssetAtPath<TextAsset>($"{AppPath}/Editor/UiLayout.json");
        var defaults = AppDefaultsInspector.ProjectDefaults;
        if (!defaults)
            throw new InvalidOperationException("Thiếu asset AppDefaults của app.");
        var design = JsonUtility.FromJson<ArApp.Design>(data.text);
        var fonts = new[] { "SNPro-Regular", "SNPro-Bold", "SNPro-Medium", "Baloo2-Bold", "Baloo2-ExtraBold" }
            .Select(name => AssetDatabase.LoadAssetAtPath<Font>($"{AppPath}/Fonts/{name}.ttf")).ToArray();
        if (fonts.Any(font => font == null))
            throw new InvalidOperationException("Import the Figma font weights before building the scene.");

        var sprites = design.pages.SelectMany(page => page.rows).Select(layer => layer.asset)
            .Concat(design.bookCovers)
            .Concat(design.avatarPoses)
            .Append(design.openEye)
            .Append(design.backPressed)
            .Append(design.backDisabled)
            .Append(design.scanPressed)
            .Where(name => !string.IsNullOrEmpty(name)).Distinct()
            .ToDictionary(name => name, FindSprite);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        // Re-fetch ScriptableObject after NewScene, which can unload unreferenced assets.
        defaults = AppDefaultsInspector.ProjectDefaults;
        if (!defaults)
            throw new InvalidOperationException("Thiếu asset AppDefaults của app.");

        var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camera.tag = "MainCamera";
        var clear = camera.GetComponent<Camera>();
        clear.clearFlags = CameraClearFlags.SolidColor;
        clear.backgroundColor = new Color32(43, 56, 32, 255);
        clear.cullingMask = 0;
        new GameObject("Directional Light", typeof(Light)).GetComponent<Light>().type = LightType.Directional;

        var canvas = new GameObject("UI", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(ArApp));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(402, 874);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        RectTransform safe = Container(canvas.transform, "Safe Area", Vector2.zero, Vector2.one, Vector2.zero);
        RectTransform viewport = Container(safe, "Portrait Viewport", new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), scaler.referenceResolution);
        viewport.gameObject.AddComponent<RectMask2D>();
        canvas.GetComponent<ArApp>().BuildLayout(design, safe, viewport, fonts[0], fonts[1], fonts[2],
            fonts[3], fonts[4], name => sprites[name], defaults);

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException($"Unable to save {ScenePath}.");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
            .Concat(EditorBuildSettings.scenes.Where(item => item.path != ScenePath)).ToArray();
        Selection.activeGameObject = canvas;
    }

    private static RectTransform Container(Transform parent, string name, Vector2 min, Vector2 max, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    private static Sprite FindSprite(string name)
    {
        string path = $"{AppPath}/Art/{name}.png";
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null && File.Exists(path))
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        if (sprite == null)
            throw new InvalidOperationException($"Missing UI illustration {path}.");
        return sprite;
    }
}

internal sealed class ArAppArtImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/ARApp/Art/", StringComparison.Ordinal))
            return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        bool fullScreenBackground = assetPath == "Assets/ARApp/Art/forest.png" ||
            assetPath == "Assets/ARApp/Art/3174_3793.png";
        importer.maxTextureSize = fullScreenBackground ? 4096 : 2048;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
    }
}
