using R3;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// 按 locale 实例化 prefab：Resources/Localization/Assets/{locale}/{assetKey}。
    /// 缺失时回退 FallbackLocale；旧实例会被销毁再创建。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalizedPrefab : MonoBehaviour
    {
        [SerializeField] private RectTransform container;
        [SerializeField] private string assetKey = string.Empty;
        [SerializeField] private bool instantiateOnEnable = true;

        private IDisposable languageSubscription;
        private IDisposable readySubscription;
        private GameObject current;
        private GameObject currentPrefab;
        private string currentLocale;
        private readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>(StringComparer.Ordinal);

        public string AssetKey => assetKey;
        public GameObject Current => current;

        private void Awake()
        {
            if (container == null) container = transform as RectTransform;
            if (container == null) container = transform.parent as RectTransform;
        }

        private void OnEnable()
        {
            readySubscription = LanguagesSystem.GetOrInstance().OnReady.Subscribe(_ => OnLanguageReady());
            Bind(LanguagesSystem.GetOrInstance().CurrentLocale);
        }

        private void OnDisable()
        {
            languageSubscription?.Dispose();
            languageSubscription = null;
            readySubscription?.Dispose();
            readySubscription = null;
        }

        public void SetKey(string key)
        {
            assetKey = string.IsNullOrEmpty(key) ? string.Empty : key;
            cache.Clear();
            if (isActiveAndEnabled) Apply();
        }

        private void OnLanguageReady()
        {
            Bind(LanguagesSystem.GetOrInstance().CurrentLocale);
        }

        private void Bind(ReactiveProperty<string> locale)
        {
            languageSubscription?.Dispose();
            if (locale == null) return;
            languageSubscription = locale.Subscribe(_ => Apply());
            Apply();
        }

        private void Apply()
        {
            if (string.IsNullOrEmpty(assetKey)) return;
            if (!instantiateOnEnable && current != null) return;

            var system = LanguagesSystem.GetOrInstance();
            if (system == null) return;

            GameObject prefab = Load(system.Locale) ?? Load(system.FallbackLocale);
            if (prefab == null) return;
            if (current != null && currentPrefab == prefab && currentLocale == system.Locale) return;

            if (current != null) Destroy(current);
            current = Instantiate(prefab, container);
            current.name = prefab.name;
            currentPrefab = prefab;
            currentLocale = system.Locale;
        }

        private GameObject Load(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return null;
            string cacheKey = normalized + "/" + assetKey;
            if (cache.TryGetValue(cacheKey, out GameObject cached)) return cached;

            string path = "Localization/Assets/" + normalized + "/" + assetKey;
            GameObject prefab = UnityEngine.Resources.Load<GameObject>(path);
            cache[cacheKey] = prefab;
            return prefab;
        }
    }
}
