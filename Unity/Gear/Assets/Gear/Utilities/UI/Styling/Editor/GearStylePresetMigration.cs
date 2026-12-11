using System.IO;
using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Styling;
using UnityEditor;
using UnityEngine;

namespace Gear.EditorTools.Styling
{
    /// <summary>
    /// 迁移工具：把一个旧 ImageEx 主题资产包装成 GearStylePreset（只引用，不复制数据）。
    /// </summary>
    public static class GearStylePresetMigration
    {
        [MenuItem("Gear/UI 样式/从 ImageEx 主题创建预设", false, 23)]
        private static void CreateFromSelectedTheme()
        {
            ImageExThemeAsset theme = Selection.activeObject as ImageExThemeAsset;
            if (theme == null)
            {
                EditorUtility.DisplayDialog("Gear 样式",
                    "请先在 Project 窗口选中一个 ImageExThemeAsset。", "好");
                return;
            }

            string sourcePath = AssetDatabase.GetAssetPath(theme);
            if (string.IsNullOrEmpty(sourcePath)) return;

            string folder = Path.GetDirectoryName(sourcePath);
            if (string.IsNullOrEmpty(folder)) folder = "Assets";
            folder = folder.Replace('\\', '/');

            string assetPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/GearStylePreset.asset");

            GearStylePreset preset = ScriptableObject.CreateInstance<GearStylePreset>();
            preset.EditorSetTheme(theme);
            AssetDatabase.CreateAsset(preset, assetPath);
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = preset;
            EditorGUIUtility.PingObject(preset);
            Debug.Log("[GearStyle] 已从主题「" + theme.name + "」创建预设：" + assetPath);
        }
    }
}
