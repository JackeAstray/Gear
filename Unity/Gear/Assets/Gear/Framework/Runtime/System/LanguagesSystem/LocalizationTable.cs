using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gear.Framework.Runtime.Languages
{
    [Serializable]
    public sealed class LocalizationEntry
    {
        public string key;
        [TextArea] public string text;
    }

    /// <summary>
    /// 单语言表。一个 locale 一个资产，新增语言只需要新增表，不需要改 enum/生成类。
    /// </summary>
    [CreateAssetMenu(menuName = "Gear/Localization Table", fileName = "LocalizationTable")]
    public sealed class LocalizationTable : ScriptableObject
    {
        [SerializeField] private string locale = "zh-CN";
        [SerializeField] private List<LocalizationEntry> entries = new List<LocalizationEntry>();
        [SerializeField] private TMP_FontAsset font;

        private Dictionary<string, string> map;

        public string Locale => locale;
        public IReadOnlyList<LocalizationEntry> Entries => entries;
        public TMP_FontAsset Font => font;

        public void SetFont(TMP_FontAsset fontAsset)
        {
            font = fontAsset;
        }

        public void SetEntries(string localeCode, IEnumerable<LocalizationEntry> items)
        {
            locale = LocalizationDatabase.NormalizeLocale(localeCode);
            entries.Clear();
            if (items != null)
            {
                foreach (LocalizationEntry entry in items)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.key)) continue;
                    entries.Add(entry);
                }
            }
            map = null;
        }

        public bool TryGet(string key, out string value)
        {
            EnsureMap();
            return map.TryGetValue(key, out value);
        }

        public bool HasKey(string key)
        {
            EnsureMap();
            return map.ContainsKey(key);
        }

        private void EnsureMap()
        {
            if (map != null) return;
            map = new Dictionary<string, string>(entries.Count, StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                LocalizationEntry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.key)) continue;
                map[entry.key] = entry.text ?? string.Empty;
            }
        }

        private void OnEnable() => map = null;
        private void OnValidate() => map = null;
    }
}
