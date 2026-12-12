using R3;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>按 locale 切换 VideoClip：Resources/Localization/Assets/{locale}/{assetKey}。</summary>
    [RequireComponent(typeof(VideoPlayer))]
    public sealed class LocalizedVideo : MonoBehaviour
    {
        [SerializeField] private VideoPlayer player;
        [SerializeField] private string assetKey = string.Empty;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private bool restartOnLocaleChange = true;

        private IDisposable languageSubscription;
        private IDisposable readySubscription;
        private readonly Dictionary<string, VideoClip> cache = new Dictionary<string, VideoClip>(StringComparer.Ordinal);

        public string AssetKey => assetKey;

        private void Awake()
        {
            if (player == null) player = GetComponent<VideoPlayer>();
        }

        private void OnEnable()
        {
            if (player == null) player = GetComponent<VideoPlayer>();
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

        private void OnLanguageReady() => Bind(LanguagesSystem.GetOrInstance().CurrentLocale);

        private void Bind(ReactiveProperty<string> locale)
        {
            languageSubscription?.Dispose();
            if (locale == null) return;
            languageSubscription = locale.Subscribe(_ => Apply());
            Apply();
        }

        private void Apply()
        {
            if (player == null || string.IsNullOrEmpty(assetKey)) return;
            var system = LanguagesSystem.GetOrInstance();
            if (system == null) return;

            bool wasPlaying = player.isPlaying;
            VideoClip clip = Load(system.Locale) ?? Load(system.FallbackLocale);
            if (clip == null || player.clip == clip) return;

            player.clip = clip;
            if (wasPlaying && restartOnLocaleChange) player.Play();
            else if (playOnEnable && !player.isPlaying) player.Play();
        }

        private VideoClip Load(string locale)
        {
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return null;
            string cacheKey = normalized + "/" + assetKey;
            if (cache.TryGetValue(cacheKey, out VideoClip cached)) return cached;

            string path = "Localization/Assets/" + normalized + "/" + assetKey;
            VideoClip clip = UnityEngine.Resources.Load<VideoClip>(path);
            cache[cacheKey] = clip;
            return clip;
        }
    }
}
