using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Interaction;
using Gear.Utilities.UI.Styling;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Tests
{
    /// <summary>
    /// 样式预设 / 服务 / 绑定器的纯数据与组件用例。
    /// </summary>
    public sealed class GearStyleTests
    {
        private GearStylePreset preset;
        private GearStylePreset original;

        [SetUp]
        public void SetUp()
        {
            original = GearStyleService.Current;
            preset = ScriptableObject.CreateInstance<GearStylePreset>();
        }

        [TearDown]
        public void TearDown()
        {
            if (preset != null) Object.DestroyImmediate(preset);
            if (original != null) GearStyleService.Apply(original, 0f);
        }

        private sealed class RecordingHandler : IGearStyleHandler
        {
            public int Calls;
            public GearStylePreset Preset;
            public float Seconds;

            public void ApplyStyle(GearStylePreset stylePreset, float transitionSeconds)
            {
                Calls++;
                Preset = stylePreset;
                Seconds = transitionSeconds;
            }
        }

        [Test]
        public void Preset_ColorUsesOwnThenLegacyTheme()
        {
            ImageExThemeAsset theme = ScriptableObject.CreateInstance<ImageExThemeAsset>();
            try
            {
                theme.EditorSetColor("Text", Color.red);
                preset.EditorSetTheme(theme);
                preset.EditorSetColor("Primary", Color.green);

                Assert.IsTrue(preset.TryGetColor("Primary", out Color own), "自身颜色应优先");
                Assert.AreEqual(Color.green, own);

                Assert.IsTrue(preset.TryGetColor("Text", out Color fallback), "未命中的 ID 应回退旧主题");
                Assert.AreEqual(Color.red, fallback);

                Assert.IsFalse(preset.TryGetColor("Missing", out _));
            }
            finally
            {
                Object.DestroyImmediate(theme);
            }
        }

        [Test]
        public void Preset_AudioLookupByID()
        {
            preset.EditorAddAudio(new GearAudioStyle { id = "Click", volume = 0.5f });

            Assert.IsTrue(preset.TryGetAudio("Click", out GearAudioStyle audio));
            Assert.AreEqual(0.5f, audio.volume, 0.0001f);
            Assert.IsFalse(preset.TryGetAudio("Missing", out _), "不存在的 ID 应返回 false");
        }

        [Test]
        public void Service_BroadcastsToRegisteredHandlersAndStopsAfterUnregister()
        {
            RecordingHandler handler = new RecordingHandler();
            int before = GearStyleService.HandlerCount;

            GearStyleService.Register(handler);
            Assert.AreEqual(before + 1, GearStyleService.HandlerCount);

            GearStyleService.Apply(preset, 0.3f);
            Assert.AreEqual(1, handler.Calls);
            Assert.AreSame(preset, handler.Preset);
            Assert.AreEqual(0.3f, handler.Seconds, 0.0001f);

            GearStyleService.Unregister(handler);
            GearStyleService.Apply(preset, 0.3f);
            Assert.AreEqual(1, handler.Calls, "注销后不应再收到广播");
            Assert.AreEqual(before, GearStyleService.HandlerCount);
        }

        [Test]
        public void Binder_AppliesColorByID()
        {
            preset.EditorSetColor("Primary", Color.red);

            GameObject go = new GameObject("StyleBinder", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(GearStyleBinder));
            try
            {
                Image image = go.GetComponent<Image>();
                GearStyleBinder binder = go.GetComponent<GearStyleBinder>();

                binder.Configure(preset, image, "Primary");

                Assert.AreEqual(Color.red, image.color);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Binder_StateColorUsesHighlightedMapping()
        {
            preset.EditorAddColor(new GearColorStyle
            {
                id = "Primary",
                normal = Color.white,
                useStateColors = true,
                highlighted = Color.yellow,
            });

            GameObject go = new GameObject("StyleBinderState", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(GearInteractive), typeof(GearStyleBinder));
            try
            {
                Image image = go.GetComponent<Image>();
                GearStyleBinder binder = go.GetComponent<GearStyleBinder>();

                binder.Configure(preset, image, "Primary");
                binder.ApplyState(GearInteractionState.Highlighted);

                Assert.AreEqual(Color.yellow, image.color);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Binder_AppliesTextStyle()
        {
            preset.EditorAddTextStyle(new GearTextStyle
            {
                id = "Body",
                applySize = true,
                size = 30f,
            });

            GameObject go = new GameObject("StyleBinderText", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            try
            {
                TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
                text.fontSize = 10f;

                GearStyleBinder binder = go.AddComponent<GearStyleBinder>();
                binder.ConfigureText(preset, text, null, "Body");

                Assert.AreEqual(30f, text.fontSize);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Preset_RebuildLookupsAfterRuntimeAdd()
        {
            preset.EditorAddColor(new GearColorStyle { id = "Primary", normal = Color.black });
            Assert.IsTrue(preset.TryGetColor("Primary", out Color first));
            Assert.AreEqual(Color.black, first);

            preset.EditorSetColor("Primary", Color.cyan);
            Assert.IsTrue(preset.TryGetColor("Primary", out Color second));
            Assert.AreEqual(Color.cyan, second);
        }
    }
}
