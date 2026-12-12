using Gear.Common;
using R3;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// 按 locale 替换 AudioClip：Resources/Localization/Assets/{locale}/{assetKey}。
    /// 缺失时回退 FallbackLocale。
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class LocalizedAudio : MonoBehaviour
    {
        [SerializeField] private AudioSource source;
        [SerializeField] private string assetKey = string.Empty;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private bool restartOnLocaleChange = true;

        private IDisposable languageSubscription;
        private IDisposable readySubscription;
        private readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);

        public string AssetKey => assetKey;

        private void Awake()
        {
            if (source == null) source = GetComponent<AudioSource>();
        }

        private void OnEnable()
        {
            if (source == null) source = GetComponent<AudioSource>();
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
            if (source == null || string.IsNullOrEmpty(assetKey)) return;
            var system = LanguagesSystem.GetOrInstance();
            if (system == null) return;

            bool wasPlaying = source.isPlaying;
            AudioClip clip = Load(system.Locale) ?? Load(system.FallbackLocale);
            if (clip == null || source.clip == clip) return;

            source.clip = clip;
            if (wasPlaying && restartOnLocaleChange) source.Play();
            else if (playOnEnable && !source.isPlaying) source.Play();
        }

        private AudioClip Load(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return null;
            string cacheKey = normalized + "/" + assetKey;
            if (cache.TryGetValue(cacheKey, out AudioClip cached)) return cached;

            string path = "Localization/Assets/" + normalized + "/" + assetKey;
            AudioClip clip = UnityEngine.Resources.Load<AudioClip>(path);
            cache[cacheKey] = clip;
            return clip;
        }
    }
}
