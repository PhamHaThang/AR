using System;
using RungChuongVang;
using UnityEditor;
using UnityEngine;
using ScreenId = RungChuongVang.ArApp.ScreenId;

[CustomEditor(typeof(ArApp))]
internal sealed class ArAppInspector : Editor
{
    private static readonly (ScreenId Id, string Label)[] Screens =
    {
        (ScreenId.Intro, "Mở đầu"),
        (ScreenId.OnboardingScan, "Giới thiệu quét AR"),
        (ScreenId.OnboardingStory, "Giới thiệu câu chuyện"),
        (ScreenId.OnboardingStickers, "Giới thiệu sticker"),
        (ScreenId.Welcome, "Chào mừng"),
        (ScreenId.Register, "Đăng ký"),
        (ScreenId.Login, "Đăng nhập"),
        (ScreenId.Name, "Nhập tên"),
        (ScreenId.Age, "Chọn tuổi"),
        (ScreenId.Avatar, "Chọn nhân vật"),
        (ScreenId.Home, "Trang chủ"),
        (ScreenId.Scan, "Quét AR"),
        (ScreenId.StickerPrize, "Nhận sticker"),
        (ScreenId.GrandPrize, "Phần thưởng lớn"),
        (ScreenId.Guide, "Hướng dẫn quét AR 1"),
        (ScreenId.GuideNext, "Hướng dẫn quét AR 2"),
        (ScreenId.Books, "Bộ sưu tập sách"),
        (ScreenId.Stickers, "Bộ sưu tập sticker"),
        (ScreenId.Quiz, "Bài kiểm tra"),
        (ScreenId.Profile, "Tài khoản"),
        (ScreenId.EditProfile, "Chỉnh sửa hồ sơ"),
        (ScreenId.Wardrobe, "Tủ trang phục"),
        (ScreenId.Inbox, "Hộp thư"),
        (ScreenId.Settings, "Cài đặt")
    };

    private static readonly string[] Labels = Array.ConvertAll(Screens, screen => screen.Label);
    private const string PendingScreenKey = "ArApp.Inspector.PendingScreen";
    private bool showConfiguration;

    [InitializeOnLoadMethod]
    private static void EnablePreviewOnPlay()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseInt(PendingScreenKey);
                return;
            }
            if (state != PlayModeStateChange.EnteredPlayMode)
                return;

            int id = SessionState.GetInt(PendingScreenKey, -1);
            SessionState.EraseInt(PendingScreenKey);
            if (!Enum.IsDefined(typeof(ScreenId), id))
                return;

            EditorApplication.delayCall += () =>
            {
                var app = FindAnyObjectByType<ArApp>();
                if (app != null && Application.isPlaying)
                    app.PreviewScreenInPlayMode((ScreenId)id);
            };
        };
    }

    [MenuItem("Tools/App/Chọn màn hình")]
    private static void SelectApp()
    {
        var app = FindAnyObjectByType<ArApp>();
        if (app != null)
            Selection.activeGameObject = app.gameObject;
    }

    [MenuItem("Tools/App/Chọn màn hình", true)]
    private static bool CanSelectApp() => FindAnyObjectByType<ArApp>() != null;

    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var app = (ArApp)target;
        SerializedProperty views = serializedObject.FindProperty("views");
        bool configured = views.arraySize == Screens.Length;
        int selected = configured ? SelectedIndex(app, views) : 0;

        EditorGUILayout.LabelField("Xem trước màn hình", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!configured))
        {
            int next = EditorGUILayout.Popup("Màn hình", selected, Labels);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(selected <= 0))
                if (GUILayout.Button("Trước"))
                    next = selected - 1;
            using (new EditorGUI.DisabledScope(selected == Screens.Length - 1))
                if (GUILayout.Button("Tiếp"))
                    next = selected + 1;
            EditorGUILayout.EndHorizontal();

            if (next != selected)
                ShowScreen(app, views, Screens[next].Id);
            if (!EditorApplication.isPlayingOrWillChangePlaymode && next >= 0 && GUILayout.Button("Chạy màn hình này"))
            {
                SessionState.SetInt(PendingScreenKey, (int)Screens[next].Id);
                EditorApplication.EnterPlaymode();
            }
        }

        if (!configured)
            EditorGUILayout.HelpBox("App chưa có đủ màn hình để xem trước.", MessageType.Info);
        else if (!Application.isPlaying)
            EditorGUILayout.HelpBox("Nhấn Play để xem từ màn mở đầu. Chọn “Chạy màn hình này” để thử riêng màn đang chọn.", MessageType.None);

        EditorGUILayout.Space();
        if (GUILayout.Button("Chỉnh giá trị mặc định") && app.Defaults)
            Selection.activeObject = app.Defaults;
        showConfiguration = EditorGUILayout.Foldout(showConfiguration, "Cấu hình app", true);
        if (showConfiguration)
            DrawDefaultInspector();
    }

    private static int SelectedIndex(ArApp app, SerializedProperty views)
    {
        if (Application.isPlaying)
            return Array.FindIndex(Screens, screen => screen.Id == app.CurrentScreen);

        return Array.FindIndex(Screens, screen => Root(views, screen.Id)?.activeSelf == true);
    }

    private static GameObject Root(SerializedProperty views, ScreenId id)
    {
        var view = views.GetArrayElementAtIndex((int)id);
        return (view.FindPropertyRelative("root").objectReferenceValue as RectTransform)?.gameObject;
    }

    internal static void ShowScreen(ArApp app, SerializedProperty views, ScreenId id)
    {
        if (Application.isPlaying)
        {
            app.PreviewScreenInPlayMode(id);
        }
        else
        {
            if (Root(views, id) == null)
                return;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Chọn màn hình app");
            foreach (var screen in Screens)
            {
                GameObject root = Root(views, screen.Id);
                bool visible = screen.Id == id;
                if (root == null || root.activeSelf == visible)
                    continue;

                Undo.RecordObject(root, "Chọn màn hình app");
                root.SetActive(visible);
            }
            Undo.CollapseUndoOperations(group);
        }

        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
}
