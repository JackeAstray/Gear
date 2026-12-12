using Gear.Common;
using Gear.Base;
using Gear.Framework.Runtime.Resources;
using Cysharp.Threading.Tasks;
using R3;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using TMPro;
using UnityEngine;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// 语言系统：按 locale 加载 LocalizationTable，支持 fallback 链、字符串 Key 和旧 int ID 兼容。
    /// </summary>
    [ModuleOrder(50, typeof(Gear.Framework.Runtime.Resources.ResourcesSystem))]
    public class LanguagesSystem : ICustomSystem, ISystemDisposable
    {
        private static readonly Lazy<LanguagesSystem> instance = new(() => new LanguagesSystem());
        public static LanguagesSystem Instance => instance.Value;

        public static LanguagesSystem GetOrInstance()
        {
            return Gear.Framework.Runtime.Modules.TryGet(out LanguagesSystem system) ? system : Instance;
        }

        public bool IsInited { get; private set; }
        private double initProgress;
        public double InitProgress => initProgress;

        /// <summary>旧枚举通知，保留给现有 UI/业务订阅。</summary>
        public ReactiveProperty<Multilingual> CurrentLanguage { get; private set; }
            = new ReactiveProperty<Multilingual>(Multilingual.ZH_CN);

        /// <summary>新 locale 通知；新增语言不再依赖 Multilingual 枚举。</summary>
        public ReactiveProperty<string> CurrentLocale { get; private set; }
            = new ReactiveProperty<string>("zh-CN");

        public string Locale => CurrentLocale != null ? CurrentLocale.Value : "zh-CN";
        public string FallbackLocale { get; set; } = "zh-CN";
        public IReadOnlyCollection<string> SupportedLocales => database.Locales;

        /// <summary>排序后的 locale 列表，供设置面板动态生成下拉选项。</summary>
        public List<string> GetSupportedLocales()
        {
            var result = new List<string>(database.Locales.Count);
            foreach (string locale in database.Locales) result.Add(locale);
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>是否为从右到左语言（ar/he/fa/ur）。</summary>
        public bool IsRtl(string locale = null)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale ?? Locale);
            if (string.IsNullOrEmpty(normalized)) return false;
            string language = normalized.Split('-')[0];
            return language == "ar" || language == "he" || language == "fa" || language == "ur";
        }

        public string GetLocaleDisplayName(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            switch (normalized)
            {
                case "zh-cn": return "中文";
                case "en-us": return "English";
                case "ru-ru": return "Русский";
                case "ja-jp": return "日本語";
            }

            try
            {
                return CultureInfo.GetCultureInfo(normalized).NativeName;
            }
            catch (CultureNotFoundException)
            {
                return normalized;
            }
        }

        public Multilingual multilingual
        {
            get => ToMultilingual(Locale);
            set => SetMultilingual(value);
        }

        private readonly Subject<Unit> onReadySubject = new Subject<Unit>();
        public Observable<Unit> OnReady => onReadySubject;

        private LocalizationDatabase database = new LocalizationDatabase();
        private LanguagesContainer legacyContainer;
        private readonly HashSet<int> missingKeysReported = new HashSet<int>();
        private bool containerEmptyReported;

        public UniTask Init()
        {
            initProgress = 0;
            CurrentLanguage ??= new ReactiveProperty<Multilingual>(Multilingual.ZH_CN);
            CurrentLocale ??= new ReactiveProperty<string>("zh-CN");
            missingKeysReported.Clear();
            containerEmptyReported = false;

            database = new LocalizationDatabase();
            LocalizationTable[] tables = UnityEngine.Resources.LoadAll<LocalizationTable>("Localization");
            for (int i = 0; i < tables.Length; i++)
            {
                if (tables[i] != null) database.SetTable(tables[i]);
            }

            if (database.Locales.Count == 0)
            {
                LoadLegacyContainer();
                BuildLegacyTables();
            }

            string requested = LocalizationDatabase.NormalizeLocale(Locale);
            if (!database.HasLocale(requested))
            {
                string fallback = LocalizationDatabase.NormalizeLocale(FallbackLocale);
                if (database.HasLocale(fallback)) requested = fallback;
                else
                {
                    foreach (string locale in database.Locales)
                    {
                        requested = locale;
                        break;
                    }
                }
            }

            if (database.Locales.Count == 0)
            {
                Log.Error("LanguagesSystem: 没有可用的 LocalizationTable / LanguagesContainer");
            }

            CurrentLocale.Value = requested;
            CurrentLanguage.Value = ToMultilingual(requested);
            initProgress = 100;
            IsInited = true;

            try
            {
                onReadySubject.OnNext(Unit.Default);
            }
            catch (Exception ex)
            {
                Log.Error("LanguagesSystem OnReady 订阅者异常（已隔离）: {0}", ex.Message);
            }

            Log.Debug("LanguagesSystem 初始化完成 locale={0}", requested);
            return UniTask.CompletedTask;
        }

        private void LoadLegacyContainer()
        {
            try
            {
                legacyContainer = Modules.Get<ResourcesSystem>().Load<LanguagesContainer>(
                    "ScriptableObjects/LanguagesContainer");
            }
            catch (Exception ex)
            {
                Log.Warning("LanguagesSystem: 旧 LanguagesContainer 加载失败，忽略: {0}", ex.Message);
            }
        }

        private void BuildLegacyTables()
        {
            if (legacyContainer == null || legacyContainer.configs == null) return;

            BuildLegacyTable("zh-CN", config => config.ZH_CN);
            BuildLegacyTable("en-US", config => config.EN_US);
            BuildLegacyTable("ru-RU", config => config.RU_RU);
            BuildLegacyTable("ja-JP", config => config.JA_JP);
        }

        private void BuildLegacyTable(string locale, Func<LanguagesConfig, string> selector)
        {
            var table = ScriptableObject.CreateInstance<LocalizationTable>();
            table.name = "Legacy_" + locale;
            var entries = new List<LocalizationEntry>();
            for (int i = 0; i < legacyContainer.configs.Count; i++)
            {
                LanguagesConfig config = legacyContainer.configs[i];
                if (config == null) continue;
                entries.Add(new LocalizationEntry
                {
                    key = config.Number.ToString(CultureInfo.InvariantCulture),
                    text = selector(config) ?? string.Empty,
                });
            }
            table.SetEntries(locale, entries);
            database.SetTable(table);
        }

        public void Clear()
        {
            Log.Debug("LanguagesSystem 清除数据");
            CurrentLanguage?.Dispose();
            CurrentLanguage = null;
            CurrentLocale?.Dispose();
            CurrentLocale = null;
            IsInited = false;
            initProgress = 0;
            legacyContainer = null;
            database = new LocalizationDatabase();
        }

        public Multilingual GetMultilingual() => ToMultilingual(Locale);

        public void SetMultilingual(Multilingual language)
        {
            SetLocale(ToLocale(language));
        }

        /// <summary>设置 locale；新增语言只需要新增 LocalizationTable，无需改 enum。</summary>
        public void SetLocale(string locale)
        {
            if (CurrentLocale == null)
            {
                Log.Warning("LanguagesSystem.SetLocale: 系统未初始化，设置被忽略");
                return;
            }

            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (!database.HasLocale(normalized))
            {
                string fallback = LocalizationDatabase.NormalizeLocale(FallbackLocale);
                if (database.HasLocale(fallback)) normalized = fallback;
                else
                    foreach (string available in database.Locales) { normalized = available; break; }
            }

            if (CurrentLocale.Value == normalized) return;
            CurrentLocale.Value = normalized;
            if (CurrentLanguage != null) CurrentLanguage.Value = ToMultilingual(normalized);
        }

        public string GetText(string key)
        {
            string value = database.Get(key, GetFallbackChain());
            return value ?? string.Empty;
        }

        public string GetText(string key, params object[] args)
        {
            return database.Format(key, GetFallbackChain(), args);
        }

        /// <summary>使用 {name} / {name:N0} 命名占位符格式化。</summary>
        public string GetText(string key, IReadOnlyDictionary<string, object> values)
        {
            string text = database.Get(key, GetFallbackChain());
            return string.IsNullOrEmpty(text)
                ? string.Empty
                : LocalizationFormatter.FormatNamed(text, values, LocalizationFormatter.GetCulture(Locale));
        }

        /// <summary>按 CLDR 类别选择 key.one / key.few / key.many / key.other。</summary>
        public string GetPlural(string key, int count, IReadOnlyDictionary<string, object> values = null)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            string category = LocalizationFormatter.PluralCategory(Locale, count);
            List<string> chain = GetFallbackChain();
            string text = null;
            for (int i = 0; i < chain.Count && text == null; i++)
            {
                if (!database.TryGetTable(chain[i], out LocalizationTable table)) continue;
                if (!table.TryGet(key + "." + category, out text))
                {
                    if (!table.TryGet(key + ".other", out text))
                        table.TryGet(key, out text);
                }
            }
            if (string.IsNullOrEmpty(text)) return GetText(key);
            return values != null && values.Count > 0
                ? LocalizationFormatter.FormatNamed(text, values, LocalizationFormatter.GetCulture(Locale))
                : text;
        }

        public string FormatNumber(double value, string format = "N0")
        {
            return LocalizationFormatter.FormatNumber(value, Locale, format);
        }

        public string FormatDate(DateTime value, string format = "d")
        {
            return LocalizationFormatter.FormatDate(value, Locale, format);
        }

        public UniTask<T> LoadAssetAsync<T>(string assetKey, CancellationToken ct = default)
            where T : UnityEngine.Object
        {
            return LocalizationAssetLoader.LoadAsync<T>(assetKey, Locale, ct);
        }

        /// <summary>当前 locale 的字体；缺失时按 fallback 链回退。</summary>
        public TMP_FontAsset GetFont(string locale = null)
        {
            List<string> chain = GetFallbackChain();
            string requested = LocalizationDatabase.NormalizeLocale(locale ?? Locale);
            if (!string.IsNullOrEmpty(requested) && chain.Count > 0 && chain[0] != requested)
                chain.Insert(0, requested);

            for (int i = 0; i < chain.Count; i++)
            {
                if (database.TryGetTable(chain[i], out LocalizationTable table) && table.Font != null)
                    return table.Font;
            }
            return null;
        }

        public string GetTextById(int number)
        {
            string key = number.ToString(CultureInfo.InvariantCulture);
            string value = GetText(key);
            if (string.IsNullOrEmpty(value) && missingKeysReported.Add(number))
            {
                if (database.Locales.Count == 0 && !containerEmptyReported)
                {
                    containerEmptyReported = true;
                    Log.Error("LanguagesContainer / LocalizationTable 为空");
                }
                else
                {
                    Log.Error("未找到语言 Key: {0}", key);
                }
            }
            return value;
        }

        public string GetTextById(int number, params object[] args)
        {
            string text = GetTextById(number);
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (args == null || args.Length == 0) return text;
            try
            {
                return string.Format(CultureInfo.CurrentCulture, text, args);
            }
            catch (FormatException ex)
            {
                Log.Warning("LanguagesSystem.GetTextById({0}) 格式化失败: {1}", number, ex.Message);
                return text;
            }
        }

        private List<string> GetFallbackChain()
        {
            var chain = new List<string>(3);
            string current = LocalizationDatabase.NormalizeLocale(Locale);
            if (!string.IsNullOrEmpty(current)) chain.Add(current);
            string fallback = LocalizationDatabase.NormalizeLocale(FallbackLocale);
            if (!string.IsNullOrEmpty(fallback) && !chain.Contains(fallback)) chain.Add(fallback);
            return chain;
        }

        private static string ToLocale(Multilingual language)
        {
            switch (language)
            {
                case Multilingual.EN_US: return "en-US";
                case Multilingual.RU_RU: return "ru-RU";
                case Multilingual.JA_JP: return "ja-JP";
                default: return "zh-CN";
            }
        }

        private static Multilingual ToMultilingual(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            switch (normalized)
            {
                case "en-us": return Multilingual.EN_US;
                case "ru-ru": return Multilingual.RU_RU;
                case "ja-jp": return Multilingual.JA_JP;
                default: return Multilingual.ZH_CN;
            }
        }
    }
}
