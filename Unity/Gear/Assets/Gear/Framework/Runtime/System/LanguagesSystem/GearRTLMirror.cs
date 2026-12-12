using R3;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// 可选的 RTL 布局镜像：镜像 RectTransform 的 X scale，并把 TMP 文本再翻回来，
    /// 避免只设置 TMP isRightToLeftText 时仍然保留 LTR 布局。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("UI/Gear/RTL Mirror")]
    public sealed class GearRTLMirror : MonoBehaviour
    {
        [SerializeField] private RectTransform root;
        [SerializeField] private bool mirrorText = true;

        private IDisposable languageSubscription;
        private IDisposable readySubscription;
        private Vector3 originalScale;
        private bool hasOriginalScale;
        private bool mirrored;
        private readonly Dictionary<RectTransform, Vector3> textScales = new Dictionary<RectTransform, Vector3>();

        private void Awake()
        {
            if (root == null) root = transform as RectTransform;
            CaptureScale();
        }

        private void OnEnable()
        {
            var system = LanguagesSystem.GetOrInstance();
            readySubscription = system.OnReady.Subscribe(_ => Apply());
            if (system.CurrentLocale != null)
                languageSubscription = system.CurrentLocale.Subscribe(_ => Apply());
            Apply();
        }

        private void OnDisable()
        {
            languageSubscription?.Dispose();
            languageSubscription = null;
            readySubscription?.Dispose();
            readySubscription = null;
            SetMirrored(false);
        }

        private void CaptureScale()
        {
            if (hasOriginalScale || root == null) return;
            originalScale = root.localScale;
            hasOriginalScale = true;
        }

        private void Apply()
        {
            if (root == null) return;
            CaptureScale();
            bool rtl = LanguagesSystem.GetOrInstance().IsRtl();
            if (rtl == mirrored) return;
            SetMirrored(rtl);
        }

        private void SetMirrored(bool value)
        {
            if (root == null) return;
            mirrored = value;

            if (value)
            {
                root.localScale = new Vector3(-Mathf.Abs(originalScale.x), originalScale.y, originalScale.z);
                if (!mirrorText) return;

                var texts = root.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    RectTransform rect = texts[i].rectTransform;
                    if (!textScales.ContainsKey(rect)) textScales[rect] = rect.localScale;
                    Vector3 scale = textScales[rect];
                    rect.localScale = new Vector3(-Mathf.Abs(scale.x), scale.y, scale.z);
                }
            }
            else
            {
                root.localScale = originalScale;
                foreach (var pair in textScales)
                {
                    if (pair.Key != null) pair.Key.localScale = pair.Value;
                }
                textScales.Clear();
            }
        }
    }
}
