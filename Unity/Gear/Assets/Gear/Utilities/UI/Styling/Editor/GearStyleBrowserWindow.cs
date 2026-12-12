using System.Collections.Generic;
using Gear.Utilities.UI.Styling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Gear.EditorTools.Styling
{
    /// <summary>
    /// 样式浏览器：列出工程内所有 GearStylePreset，应用到场景或设为默认（Resources/UITheme/GearStyleDefault）。
    /// </summary>
    public sealed class GearStyleBrowserWindow : EditorWindow
    {
        private const string DefaultFolder = "Assets/Gear/Resources/UITheme";
        private const string DefaultAssetPath = DefaultFolder + "/GearStyleDefault.asset";
        private const string LightAssetPath = DefaultFolder + "/GearStyleLight.asset";

        private readonly List<GearStylePreset> presets = new List<GearStylePreset>();
        private Vector2 scroll;

        [MenuItem("Gear/界面/样式/样式浏览器", false, 22)]
        private static void Open()
        {
            GearStyleBrowserWindow window = GetWindow<GearStyleBrowserWindow>();
            window.titleContent = new GUIContent("Gear 样式");
            window.minSize = new Vector2(460f, 420f);
            window.Show();
        }

        private void OnEnable()
        {
            RefreshPresets();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("刷新", GUILayout.Width(56f))) RefreshPresets();
                if (GUILayout.Button("应用默认预设到场景", GUILayout.Width(160f)))
                {
                    GearStylePreset preset = AssetDatabase.LoadAssetAtPath<GearStylePreset>(DefaultAssetPath);
                    if (preset != null) ApplyToScene(preset);
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("默认：" + (AssetDatabase.LoadAssetAtPath<GearStylePreset>(DefaultAssetPath) != null
                        ? "已配置"
                        : "未配置"),
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.HelpBox(
                "预设是数据；绑定器是使用方。切换默认预设后，GearStyleService.Apply 会同时刷新旧 ImageEx 主题绑定。",
                MessageType.Info);

            scroll = EditorGUILayout.BeginScrollView(scroll);

            if (presets.Count == 0)
            {
                EditorGUILayout.HelpBox("工程里还没有 GearStylePreset。\n在 ImageEx 主题上右键，或用菜单 Gear/界面/样式/从 ImageEx 主题创建预设。",
                    MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            for (int i = 0; i < presets.Count; i++)
                DrawPreset(presets[i]);

            EditorGUILayout.EndScrollView();
        }

        private void DrawPreset(GearStylePreset preset)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.ObjectField(preset, typeof(GearStylePreset), false, GUILayout.Width(220f));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("选中", GUILayout.Width(48f))) Ping(preset);
                    if (GUILayout.Button("应用到场景", GUILayout.Width(90f))) ApplyToScene(preset);
                    if (GUILayout.Button("设为默认", GUILayout.Width(72f))) SetAsDefault(preset);
                    if (GUILayout.Button("设为亮色", GUILayout.Width(72f))) SetAsLight(preset);
                }

                DrawSwatches(preset);
                GUILayout.Label(
                    "颜色 " + preset.Colors.Count + " · 字体 " + preset.Fonts.Count + " · 文字 " + preset.TextStyles.Count +
                    " · 精灵 " + preset.Sprites.Count + " · 渐变 " + preset.Gradients.Count +
                    " · 形状 " + preset.Shapes.Count + " · 音效 " + preset.Audios.Count +
                    (preset.Theme != null ? " · 旧主题 " + preset.Theme.name : string.Empty),
                    EditorStyles.miniLabel);
            }
        }

        private static void DrawSwatches(GearStylePreset preset)
        {
            if (preset.Colors.Count == 0) return;

            using (new EditorGUILayout.HorizontalScope())
            {
                int shown = 0;
                for (int i = 0; i < preset.Colors.Count; i++)
                {
                    GearColorStyle color = preset.Colors[i];
                    if (color == null) continue;
                    if (shown++ >= 12) break;

                    Rect rect = GUILayoutUtility.GetRect(16f, 16f, GUILayout.Width(16f), GUILayout.Height(16f));
                    EditorGUI.DrawRect(rect, color.normal);
                    GUILayout.Label(string.IsNullOrEmpty(color.id) ? "-" : color.id,
                        EditorStyles.miniLabel, GUILayout.Width(58f));
                }
            }
        }

        private static void ApplyToScene(GearStylePreset preset)
        {
            if (preset == null) return;

            GearStyleBinder[] binders = UnityEngine.Object.FindObjectsByType<GearStyleBinder>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < binders.Length; i++)
            {
                Undo.RecordObject(binders[i], "Apply Gear Style");
                binders[i].ApplyStyle(preset, 0f);
                EditorUtility.SetDirty(binders[i]);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[GearStyle] 已应用「" + preset.name + "」到 " + binders.Length + " 个绑定器。");
        }

        private static void SetAsDefault(GearStylePreset preset) => CopyToDefault(preset, DefaultAssetPath);
        private static void SetAsLight(GearStylePreset preset) => CopyToDefault(preset, LightAssetPath);

        private static void CopyToDefault(GearStylePreset preset, string targetPath)
        {
            if (preset == null) return;

            string sourcePath = AssetDatabase.GetAssetPath(preset);
            if (string.IsNullOrEmpty(sourcePath)) return;
            if (sourcePath == targetPath)
            {
                EditorUtility.DisplayDialog("Gear 样式", "这个预设本身就是目标路径。", "好");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GearStylePreset>(targetPath) != null)
            {
                bool replace = EditorUtility.DisplayDialog("Gear 样式",
                    "覆盖 " + targetPath + "？", "覆盖", "取消");
                if (!replace) return;
                AssetDatabase.DeleteAsset(targetPath);
            }

            EnsureFolder(DefaultFolder);
            AssetDatabase.CopyAsset(sourcePath, targetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[GearStyle] 已写入 " + targetPath);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void Ping(GearStylePreset preset)
        {
            Selection.activeObject = preset;
            EditorGUIUtility.PingObject(preset);
        }

        private void RefreshPresets()
        {
            presets.Clear();
            string[] guids = AssetDatabase.FindAssets("t:GearStylePreset");
            for (int i = 0; i < guids.Length; i++)
            {
                GearStylePreset preset = AssetDatabase.LoadAssetAtPath<GearStylePreset>(
                    AssetDatabase.GUIDToAssetPath(guids[i]));
                if (preset != null) presets.Add(preset);
            }

            Repaint();
        }
    }
}
