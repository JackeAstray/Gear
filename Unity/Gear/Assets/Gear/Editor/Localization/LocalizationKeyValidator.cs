using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Gear.Framework.Runtime.Languages;

namespace Gear.EditorTools.Localization
{
    /// <summary>
    /// 扫描 LocalizationTable 与使用 UIText 的 prefab，报告重复/空/缺失 Key。
    /// </summary>
    public static class LocalizationKeyValidator
    {
        [MenuItem("Gear/Localization/Validate Keys")]
        public static void Validate()
        {
            var keysByLocale = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var allKeys = new HashSet<string>(StringComparer.Ordinal);
            int errors = 0;

            string[] tableGuids = AssetDatabase.FindAssets("t:LocalizationTable", new[] { "Assets/Gear/Resources/Localization" });
            for (int i = 0; i < tableGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(tableGuids[i]);
                var table = AssetDatabase.LoadAssetAtPath<LocalizationTable>(path);
                if (table == null) continue;

                string locale = LocalizationDatabase.NormalizeLocale(table.Locale);
                if (!keysByLocale.TryGetValue(locale, out HashSet<string> keys))
                {
                    keys = new HashSet<string>(StringComparer.Ordinal);
                    keysByLocale[locale] = keys;
                }

                for (int j = 0; j < table.Entries.Count; j++)
                {
                    LocalizationEntry entry = table.Entries[j];
                    if (entry == null || string.IsNullOrEmpty(entry.key))
                    {
                        Debug.LogError($"[Localization] {path} 存在空 Key", table);
                        errors++;
                        continue;
                    }
                    if (!keys.Add(entry.key))
                    {
                        Debug.LogError($"[Localization] {path} 重复 Key: {entry.key}", table);
                        errors++;
                    }
                    allKeys.Add(entry.key);
                }
            }

            if (!keysByLocale.ContainsKey("zh-cn"))
            {
                Debug.LogError("[Localization] 缺少 zh-CN 基准表", null);
                errors++;
            }

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Gear" });
            int checkedTexts = 0;
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                var texts = prefab.GetComponentsInChildren<UIText>(true);
                for (int j = 0; j < texts.Length; j++)
                {
                    var serialized = new SerializedObject(texts[j]);
                    string key = serialized.FindProperty("key")?.stringValue;
                    int number = serialized.FindProperty("number")?.intValue ?? 0;
                    if (string.IsNullOrEmpty(key)) key = number.ToString();
                    checkedTexts++;
                    if (!allKeys.Contains(key))
                    {
                        Debug.LogError($"[Localization] {path} 的 UIText Key 不存在: {key}", texts[j]);
                        errors++;
                    }
                }
            }

            Debug.Log($"[Localization] 校验完成：{tableGuids.Length} 张表，{checkedTexts} 个 UIText，错误 {errors} 个。");
        }
    }
}
