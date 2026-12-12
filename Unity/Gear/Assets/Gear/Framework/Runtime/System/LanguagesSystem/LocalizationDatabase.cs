using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// locale -> 文本表的运行时索引。纯数据层，不依赖 Resources/引擎初始化，方便测试。
    /// </summary>
    public sealed class LocalizationDatabase
    {
        private readonly Dictionary<string, LocalizationTable> tables =
            new Dictionary<string, LocalizationTable>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<string> Locales => tables.Keys;

        public void SetTable(LocalizationTable table)
        {
            if (table == null) return;
            string locale = NormalizeLocale(table.Locale);
            if (string.IsNullOrEmpty(locale)) return;
            tables[locale] = table;
        }

        public bool HasLocale(string locale)
        {
            if (string.IsNullOrEmpty(locale)) return false;
            return tables.ContainsKey(NormalizeLocale(locale));
        }

        public bool TryGetTable(string locale, out LocalizationTable table)
        {
            table = null;
            if (string.IsNullOrEmpty(locale)) return false;
            return tables.TryGetValue(NormalizeLocale(locale), out table) && table != null;
        }

        public bool HasKey(string locale, string key)
        {
            return TryGetTable(locale, out LocalizationTable table) && table.HasKey(key);
        }

        public bool TryGet(string locale, string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(locale) || string.IsNullOrEmpty(key)) return false;
            if (!tables.TryGetValue(NormalizeLocale(locale), out LocalizationTable table) || table == null)
                return false;
            return table.TryGet(key, out value);
        }

        /// <summary>按 fallback 链依次查找；找不到返回 null。</summary>
        public string Get(string key, IReadOnlyList<string> fallbackChain)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (fallbackChain != null)
            {
                for (int i = 0; i < fallbackChain.Count; i++)
                {
                    if (TryGet(fallbackChain[i], key, out string value)) return value;
                }
            }
            return null;
        }

        /// <summary>格式化；占位符异常时返回原文，避免异常进入 UI 链。</summary>
        public string Format(string key, IReadOnlyList<string> fallbackChain, params object[] args)
        {
            string text = Get(key, fallbackChain);
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (args == null || args.Length == 0) return text;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, text, args);
            }
            catch (FormatException)
            {
                return text;
            }
        }

        public static string NormalizeLocale(string locale)
        {
            if (string.IsNullOrEmpty(locale)) return string.Empty;
            return locale.Trim().Replace('_', '-').ToLowerInvariant();
        }
    }
}
