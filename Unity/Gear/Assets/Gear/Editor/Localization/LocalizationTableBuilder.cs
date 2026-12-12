using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using Gear;
using Gear.Framework.Runtime.Languages;

namespace Gear.EditorTools.Localization
{
    /// <summary>把旧的 LanguagesContainer 重建成按 locale 拆分的 LocalizationTable。</summary>
    public static class LocalizationTableBuilder
    {
        [MenuItem("Gear/Localization/Rebuild Tables From LanguagesContainer")]
        public static void RebuildFromLegacyContainer()
        {
            const string folder = "Assets/Gear/Resources/Localization";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Gear/Resources", "Localization");

            var container = AssetDatabase.LoadAssetAtPath<LanguagesContainer>(
                "Assets/Gear/Resources/ScriptableObjects/LanguagesContainer.asset");
            if (container == null)
            {
                Debug.LogError("[Localization] 找不到 LanguagesContainer，跳过表重建");
                return;
            }

            Build(container, "zh-CN", config => config.ZH_CN, folder);
            Build(container, "en-US", config => config.EN_US, folder);
            Build(container, "ru-RU", config => config.RU_RU, folder);
            Build(container, "ja-JP", config => config.JA_JP, folder);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Localization] LocalizationTable 重建完成");
        }

        private static void Build(LanguagesContainer container, string locale,
            Func<LanguagesConfig, string> selector, string folder)
        {
            string path = folder + "/" + locale + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<LocalizationTable>(path);
            var table = existing != null ? existing : ScriptableObject.CreateInstance<LocalizationTable>();
            TMPro.TMP_FontAsset font = existing != null ? existing.Font : null;

            var entries = new List<LocalizationEntry>();
            for (int i = 0; i < container.configs.Count; i++)
            {
                LanguagesConfig config = container.configs[i];
                if (config == null) continue;
                entries.Add(new LocalizationEntry
                {
                    key = config.Number.ToString(CultureInfo.InvariantCulture),
                    text = selector(config) ?? string.Empty,
                });
            }

            table.SetEntries(locale, entries);
            table.SetFont(font);
            if (existing == null) AssetDatabase.CreateAsset(table, path);
            else EditorUtility.SetDirty(table);
        }
    }
}
