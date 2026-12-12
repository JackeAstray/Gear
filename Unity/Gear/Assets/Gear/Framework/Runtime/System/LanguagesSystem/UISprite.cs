using Gear.Common;
using R3;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// UI 多语言图片组件：优先按 assetKey + locale 从 Resources/Localization/Assets 加载，
    /// 旧 sprites 列表保留为迁移兜底。
    /// </summary>
    public class UISprite : MonoBehaviour
    {
        [Serializable]
        public class LanguageSpriteEntry
        {
            [Tooltip("旧版语言")]
            public Multilingual language;
            [Tooltip("该语言对应的图片")]
            public Sprite sprite;
        }

        [SerializeField]
        [Tooltip("各语言的图片映射（旧资源兼容；assetKey 非空时忽略）")]
        private List<LanguageSpriteEntry> sprites = new List<LanguageSpriteEntry>();

        [SerializeField]
        [Tooltip("资源 Key；按 Resources/Localization/Assets/{locale}/{key} 查找")]
        private string assetKey = string.Empty;

        private Image image;
        private IDisposable languageSubscription;
        private IDisposable readySubscription;
        private readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        public string AssetKey => assetKey;

        private void Start()
        {
            image = GetComponent<Image>();
            if (image == null)
            {
                Log.Error("UISprite 组件需要绑定 Image 组件", this);
                return;
            }

            readySubscription = LanguagesSystem.GetOrInstance().OnReady.Subscribe(_ => OnLanguageReady());

            var currentLocale = LanguagesSystem.GetOrInstance().CurrentLocale;
            if (currentLocale != null) BindLanguage(currentLocale);
        }

        public void SetKey(string key)
        {
            assetKey = string.IsNullOrEmpty(key) ? string.Empty : key;
            cache.Clear();
            ApplyLanguage();
        }

        private void OnLanguageReady()
        {
            var currentLocale = LanguagesSystem.GetOrInstance().CurrentLocale;
            if (currentLocale == null) return;
            BindLanguage(currentLocale);
        }

        private void BindLanguage(ReactiveProperty<string> currentLocale)
        {
            languageSubscription?.Dispose();
            languageSubscription = currentLocale.Subscribe(_ => ApplyLanguage());
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            if (image == null) return;
            var system = LanguagesSystem.GetOrInstance();
            if (system == null) return;

            Sprite target = null;
            if (!string.IsNullOrEmpty(assetKey))
            {
                target = LoadForLocale(system.Locale);
                if (target == null)
                    target = LoadForLocale(system.FallbackLocale);
            }

            // 旧 sprites 列表只在没有 assetKey 或新资源缺失时兜底。
            if (target == null && (string.IsNullOrEmpty(assetKey) || sprites.Count > 0))
                target = FindSprite(system.multilingual);

            if (target != null) image.sprite = target;
        }

        private Sprite LoadForLocale(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return null;
            string cacheKey = normalized + "/" + assetKey;
            if (cache.TryGetValue(cacheKey, out Sprite cached)) return cached;

            string path = "Localization/Assets/" + normalized + "/" + assetKey;
            Sprite sprite = UnityEngine.Resources.Load<Sprite>(path);
            cache[cacheKey] = sprite;
            return sprite;
        }

        private Sprite FindSprite(Multilingual language)
        {
            for (int i = 0; i < sprites.Count; i++)
            {
                if (sprites[i].language == language && sprites[i].sprite != null) return sprites[i].sprite;
            }
            for (int i = 0; i < sprites.Count; i++)
            {
                if (sprites[i].language == Multilingual.ZH_CN && sprites[i].sprite != null) return sprites[i].sprite;
            }
            return null;
        }

        private void OnDestroy()
        {
            languageSubscription?.Dispose();
            languageSubscription = null;
            readySubscription?.Dispose();
            readySubscription = null;
            cache.Clear();
        }
    }
}
