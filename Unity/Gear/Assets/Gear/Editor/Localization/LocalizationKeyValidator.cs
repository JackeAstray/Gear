using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Gear.Framework.Runtime.Languages;

namespace Gear.EditorTools.Localization
{
    /// <summary>
    /// 扫描 LocalizationTable、prefab 和 scene，报告重复/空/缺失 Key，以及 UISprite 资源 Key。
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

            int checkedTexts = 0;
            int checkedSprites = 0;
            int checkedAudios = 0;
            int checkedPrefabs = 0;

            if (keysByLocale.TryGetValue("zh-cn", out HashSet<string> baseKeys))
            {
                foreach (var pair in keysByLocale)
                {
                    int missing = 0;
                    foreach (string key in baseKeys)
                        if (!pair.Value.Contains(key)) missing++;
                    Debug.Log($"[Localization] coverage {pair.Key}: {baseKeys.Count - missing}/{baseKeys.Count}, missing {missing}");
                }
            }

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Gear" });
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                Scan(path, prefab, allKeys, keysByLocale, ref checkedTexts, ref checkedSprites,
                    ref checkedAudios, ref checkedPrefabs, ref errors);
            }

            string[] sceneGuids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Gear" });
            int checkedScenes = 0;
            for (int i = 0; i < sceneGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(sceneGuids[i]);
                Scene scene = SceneManager.GetSceneByPath(path);
                bool opened = false;
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    opened = true;
                }

                if (scene.IsValid() && scene.isLoaded)
                {
                    checkedScenes++;
                    GameObject[] roots = scene.GetRootGameObjects();
                    for (int j = 0; j < roots.Length; j++)
                        Scan(path, roots[j], allKeys, keysByLocale, ref checkedTexts, ref checkedSprites,
                        ref checkedAudios, ref checkedPrefabs, ref errors);
                }

                if (opened) EditorSceneManager.CloseScene(scene, true);
            }

            Debug.Log($"[Localization] 校验完成：{tableGuids.Length} 张表，{checkedScenes} 个场景，{checkedTexts} 个 UIText，{checkedSprites} 个 UISprite，{checkedAudios} 个 LocalizedAudio，{checkedPrefabs} 个 LocalizedPrefab，错误 {errors} 个。");
        }

        private static void Scan(string path, GameObject root, HashSet<string> allKeys,
            Dictionary<string, HashSet<string>> keysByLocale, ref int checkedTexts, ref int checkedSprites,
            ref int checkedAudios, ref int checkedPrefabs, ref int errors)
        {
            var texts = root.GetComponentsInChildren<UIText>(true);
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

            var sprites = root.GetComponentsInChildren<UISprite>(true);
            for (int j = 0; j < sprites.Length; j++)
            {
                var serialized = new SerializedObject(sprites[j]);
                string assetKey = serialized.FindProperty("assetKey")?.stringValue;
                if (string.IsNullOrEmpty(assetKey)) continue;
                checkedSprites++;

                bool found = false;
                foreach (string locale in keysByLocale.Keys)
                {
                    string resourcePath = "Localization/Assets/" + locale + "/" + assetKey;
                    if (UnityEngine.Resources.Load<Sprite>(resourcePath) != null)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    Debug.LogWarning($"[Localization] {path} 的 UISprite 资源 Key 未找到: {assetKey}", sprites[j]);
                }
            }

            var audios = root.GetComponentsInChildren<LocalizedAudio>(true);
            for (int j = 0; j < audios.Length; j++)
            {
                var serialized = new SerializedObject(audios[j]);
                string assetKey = serialized.FindProperty("assetKey")?.stringValue;
                if (string.IsNullOrEmpty(assetKey)) continue;
                checkedAudios++;
                if (!HasResource(keysByLocale, assetKey, typeof(AudioClip)))
                    Debug.LogWarning($"[Localization] {path} 的 LocalizedAudio Key 未找到: {assetKey}", audios[j]);
            }

            var localizedPrefabs = root.GetComponentsInChildren<LocalizedPrefab>(true);
            for (int j = 0; j < localizedPrefabs.Length; j++)
            {
                var serialized = new SerializedObject(localizedPrefabs[j]);
                string assetKey = serialized.FindProperty("assetKey")?.stringValue;
                if (string.IsNullOrEmpty(assetKey)) continue;
                checkedPrefabs++;
                if (!HasResource(keysByLocale, assetKey, typeof(GameObject)))
                    Debug.LogWarning($"[Localization] {path} 的 LocalizedPrefab Key 未找到: {assetKey}", localizedPrefabs[j]);
            }
        }

        private static bool HasResource(Dictionary<string, HashSet<string>> locales, string assetKey, Type type)
        {
            foreach (string locale in locales.Keys)
            {
                string resourcePath = "Localization/Assets/" + locale + "/" + assetKey;
                if (type == typeof(AudioClip))
                {
                    if (UnityEngine.Resources.Load<AudioClip>(resourcePath) != null) return true;
                }
                else if (UnityEngine.Resources.Load<GameObject>(resourcePath) != null) return true;
            }
            return false;
        }
    }
}
