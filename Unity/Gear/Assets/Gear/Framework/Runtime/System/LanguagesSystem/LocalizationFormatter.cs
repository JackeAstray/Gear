using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>本地化格式化：命名占位符、复数分类、数字/日期 CultureInfo 格式。</summary>
    public static class LocalizationFormatter
    {
        private static readonly Regex NamedPlaceholder = new Regex(
            @"[{]([A-Za-z_][A-Za-z0-9_]*)(?::([^}]+))?[}]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string FormatNamed(string text, IReadOnlyDictionary<string, object> values, IFormatProvider provider = null)
        {
            if (string.IsNullOrEmpty(text) || values == null || values.Count == 0) return text;
            provider ??= CultureInfo.CurrentCulture;
            return NamedPlaceholder.Replace(text, match =>
            {
                string name = match.Groups[1].Value;
                if (!values.TryGetValue(name, out object value)) return match.Value;
                if (value == null) return string.Empty;
                string format = match.Groups[2].Success ? match.Groups[2].Value : null;
                if (!string.IsNullOrEmpty(format) && value is IFormattable formattable)
                    return formattable.ToString(format, provider);
                return Convert.ToString(value, provider);
            });
        }

        /// <summary>返回 CLDR 风格的复数类别名，供 key.one / key.other 等表项使用。</summary>
        public static string PluralCategory(string locale, int count)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            switch (normalized)
            {
                case "en-us":
                case "en-gb":
                    return count == 1 ? "one" : "other";
                case "ru-ru":
                {
                    long absoluteCount = Math.Abs((long)count);
                    long mod10 = absoluteCount % 10;
                    long mod100 = absoluteCount % 100;
                    if (mod10 == 1 && mod100 != 11) return "one";
                    if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return "few";
                    return "many";
                }
                case "ja-jp":
                case "zh-cn":
                    return "other";
                default:
                    return count == 1 ? "one" : "other";
            }
        }

        public static CultureInfo GetCulture(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return CultureInfo.CurrentCulture;
            try
            {
                return CultureInfo.GetCultureInfo(normalized);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.CurrentCulture;
            }
        }

        public static string FormatNumber(double value, string locale, string format = "N0")
        {
            return value.ToString(format, GetCulture(locale));
        }

        public static string FormatDate(DateTime value, string locale, string format = "d")
        {
            return value.ToString(format, GetCulture(locale));
        }
    }
}
