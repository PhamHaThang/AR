using RungChuongVang;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(AppDefaults))]
internal sealed class AppDefaultsInspector : Editor
{
    internal static AppDefaults ProjectDefaults =>
        AssetDatabase.LoadAssetAtPath<AppDefaults>("Assets/ARApp/AppDefaults.asset");

    private string newPassword = "";

    [MenuItem("Tools/App/Giá trị mặc định")]
    private static void SelectDefaults()
    {
        var app = FindAnyObjectByType<ArApp>();
        Selection.activeObject = app && app.Defaults ? app.Defaults : ProjectDefaults;
        EditorGUIUtility.PingObject(Selection.activeObject);
    }

    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Giá trị hồ sơ dùng khi tạo tài khoản. Cài đặt trên thiết bị ưu tiên lựa chọn đã lưu. Giá và xu thưởng dùng khi mở app.", MessageType.Info);
        DrawDefaultInspector();
        var config = (AppDefaults)target;
        if (!config.HasValidDemoPhone)
            EditorGUILayout.HelpBox("Nhập số điện thoại hợp lệ để tạo tài khoản mẫu.", MessageType.Warning);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Đổi mật khẩu mẫu cho lần khởi tạo mới", EditorStyles.boldLabel);
        newPassword = EditorGUILayout.PasswordField("Mật khẩu mới", newPassword);
        using (new EditorGUI.DisabledScope(newPassword.Length < 6 || newPassword.Length > 64))
        {
            if (GUILayout.Button("Lưu mật khẩu mẫu"))
            {
                Undo.RecordObject(config, "Đổi mật khẩu mẫu");
                config.SetDemoPassword(newPassword);
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssetIfDirty(config);
                newPassword = "";
                GUI.FocusControl(null);
            }
        }
    }
}
