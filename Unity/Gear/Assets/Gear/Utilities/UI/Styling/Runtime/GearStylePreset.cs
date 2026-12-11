using System;
using System.Collections.Generic;
using Gear.Utilities.UI.ImageExtensions;
using TMPro;
using UnityEngine;

namespace Gear.Utilities.UI.Styling
{
    /// <summary>
    /// 一套颜色样式；可选开启五态映射。未开启或未填写的状态回退到 <see cref="normal"/>。
    /// </summary>
    [Serializable]
    public sealed class GearColorStyle
    {
        public string id = "Primary";
        public Color normal = Color.white;

        [Tooltip("开启后按 Disabled/Normal/Highlighted/Pressed/Selected 取色")]
        public bool useStateColors;

        public Color highlighted = Color.white;
        public Color pressed = new Color(0.92f, 0.92f, 0.92f, 1f);
        public Color selected = Color.white;
        public Color disabled = new Color(0.6f, 0.6f, 0.6f, 0.45f);
    }

    /// <summary>字体条目：按 ID 绑定 TMP 字体。</summary>
    [Serializable]
    public sealed class GearFontStyle
    {
        public string id = "Regular";
        public TMP_FontAsset font;
    }

    /// <summary>文字样式条目；每个字段都有 apply 开关，避免样式误覆盖组件自己的设置。</summary>
    [Serializable]
    public sealed class GearTextStyle
    {
        public string id = "Body";
        public bool applySize;
        public float size = 24f;
        public bool applyAlignment;
        public TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft;
        public bool applySpacing;
        public float characterSpacing;
        public float lineSpacing;
        public bool applyFontStyle;
        public FontStyles fontStyle = FontStyles.Normal;
    }

    /// <summary>精灵条目：按 ID 绑定 Image 精灵。</summary>
    [Serializable]
    public sealed class GearSpriteStyle
    {
        public string id = "Icon";
        public Sprite sprite;
    }

    /// <summary>渐变条目：按 ID 绑定 ImageEx 渐变。</summary>
    [Serializable]
    public sealed class GearGradientStyle
    {
        public string id = "Accent";
        public Gradient gradient = new Gradient();
    }

    /// <summary>
    /// 形状样式条目：按 ID 绑定 ImageEx 的填充/描边/内外阴影/辉光。
    /// 每个字段都有 apply 开关，只覆盖明确声明的部分。
    /// </summary>
    [Serializable]
    public sealed class GearShapeStyle
    {
        public string id = "Card";

        public bool applyFill;
        public Color fill = Color.white;

        public bool applyOutline;
        public Color outlineColor = Color.white;
        public float outlineWidth = 1f;

        public bool applyInnerShadow;
        public Color innerShadowColor = new Color(0f, 0f, 0f, 0.5f);
        public float innerShadowWidth = 4f;
        public float innerShadowSoftness = 1f;

        public bool applyOuterShadow;
        public Color shadowColor = new Color(0f, 0f, 0f, 0.5f);
        public float shadowBlur = 1f;
        public float shadowScale = 1f;

        public bool applyGlow;
        public Color glowColor = Color.white;
        public float glowWidth = 0f;
        public float glowIntensity = 0f;
    }

    /// <summary>音效条目：按 ID 绑定 UI 点击/悬停音效。</summary>
    [Serializable]
    public sealed class GearAudioStyle
    {
        public string id = "Click";
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
    }

    /// <summary>
    /// Gear 全局样式预设：七类条目按字符串 ID 查询；可引用旧 <see cref="ImageExThemeAsset"/> 作为
    /// 颜色/字体/精灵/渐变来源，迁移期两套资产可以共存。
    /// <para>
    /// 语义参考通用“样式预设 + 每对象样式 ID”的做法（Gear 自研实现，不依赖任何第三方 UI 插件）。
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Gear/UI/Style Preset", fileName = "GearStylePreset")]
    public sealed class GearStylePreset : ScriptableObject
    {
        [SerializeField, Tooltip("可选的旧主题资产；颜色/字体/精灵/渐变在其 ID 不存在时回退到这里")]
        private ImageExThemeAsset theme;

        [SerializeField] private List<GearColorStyle> colors = new List<GearColorStyle>();
        [SerializeField] private List<GearFontStyle> fonts = new List<GearFontStyle>();
        [SerializeField] private List<GearTextStyle> textStyles = new List<GearTextStyle>();
        [SerializeField] private List<GearSpriteStyle> sprites = new List<GearSpriteStyle>();
        [SerializeField] private List<GearGradientStyle> gradients = new List<GearGradientStyle>();
        [SerializeField] private List<GearShapeStyle> shapes = new List<GearShapeStyle>();
        [SerializeField] private List<GearAudioStyle> audios = new List<GearAudioStyle>();

        [NonSerialized] private Dictionary<string, GearColorStyle> colorLookup;
        [NonSerialized] private Dictionary<string, GearFontStyle> fontLookup;
        [NonSerialized] private Dictionary<string, GearTextStyle> textStyleLookup;
        [NonSerialized] private Dictionary<string, GearSpriteStyle> spriteLookup;
        [NonSerialized] private Dictionary<string, GearGradientStyle> gradientLookup;
        [NonSerialized] private Dictionary<string, GearShapeStyle> shapeLookup;
        [NonSerialized] private Dictionary<string, GearAudioStyle> audioLookup;

        public ImageExThemeAsset Theme => theme;
        public IReadOnlyList<GearColorStyle> Colors => colors;
        public IReadOnlyList<GearFontStyle> Fonts => fonts;
        public IReadOnlyList<GearTextStyle> TextStyles => textStyles;
        public IReadOnlyList<GearSpriteStyle> Sprites => sprites;
        public IReadOnlyList<GearGradientStyle> Gradients => gradients;
        public IReadOnlyList<GearShapeStyle> Shapes => shapes;
        public IReadOnlyList<GearAudioStyle> Audios => audios;

        /// <summary>重建查询表；运行时修改列表后调用。</summary>
        public void RebuildLookups()
        {
            colorLookup = null;
            fontLookup = null;
            textStyleLookup = null;
            spriteLookup = null;
            gradientLookup = null;
            shapeLookup = null;
            audioLookup = null;
        }

        private void OnValidate()
        {
            RebuildLookups();
        }

        private void EnsureLookups()
        {
            if (colorLookup != null) return;

            colorLookup = BuildLookup(colors, item => item.id);
            fontLookup = BuildLookup(fonts, item => item.id);
            textStyleLookup = BuildLookup(textStyles, item => item.id);
            spriteLookup = BuildLookup(sprites, item => item.id);
            gradientLookup = BuildLookup(gradients, item => item.id);
            shapeLookup = BuildLookup(shapes, item => item.id);
            audioLookup = BuildLookup(audios, item => item.id);
        }

        private static Dictionary<string, T> BuildLookup<T>(List<T> items, Func<T, string> getId) where T : class
        {
            Dictionary<string, T> lookup = new Dictionary<string, T>(items != null ? items.Count : 0,
                StringComparer.Ordinal);
            if (items == null) return lookup;

            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                if (item == null) continue;

                string id = getId(item);
                if (string.IsNullOrEmpty(id) || lookup.ContainsKey(id)) continue;
                lookup[id] = item;
            }

            return lookup;
        }

        /// <summary>按 ID 取颜色；先查自身颜色样式，再回退到旧主题资产。</summary>
        public bool TryGetColor(string id, out Color color)
        {
            if (!string.IsNullOrEmpty(id))
            {
                EnsureLookups();
                if (colorLookup.TryGetValue(id, out GearColorStyle style))
                {
                    color = style.normal;
                    return true;
                }
            }

            if (theme != null) return theme.TryGetColor(id, out color);

            color = default;
            return false;
        }

        /// <summary>按 ID 取颜色样式（含五态数据）；不回退旧主题。</summary>
        public bool TryGetColorStyle(string id, out GearColorStyle style)
        {
            EnsureLookups();
            if (!string.IsNullOrEmpty(id) && colorLookup.TryGetValue(id, out style)) return true;

            style = null;
            return false;
        }

        public bool TryGetFont(string id, out TMP_FontAsset font)
        {
            if (!string.IsNullOrEmpty(id))
            {
                EnsureLookups();
                if (fontLookup.TryGetValue(id, out GearFontStyle style))
                {
                    font = style.font;
                    return font != null;
                }
            }

            if (theme != null) return theme.TryGetFont(id, out font);

            font = null;
            return false;
        }

        public bool TryGetTextStyle(string id, out GearTextStyle style)
        {
            EnsureLookups();
            if (!string.IsNullOrEmpty(id) && textStyleLookup.TryGetValue(id, out style)) return true;

            style = null;
            return false;
        }

        public bool TryGetSprite(string id, out Sprite sprite)
        {
            if (!string.IsNullOrEmpty(id))
            {
                EnsureLookups();
                if (spriteLookup.TryGetValue(id, out GearSpriteStyle style))
                {
                    sprite = style.sprite;
                    return sprite != null;
                }
            }

            if (theme != null) return theme.TryGetSprite(id, out sprite);

            sprite = null;
            return false;
        }

        public bool TryGetGradient(string id, out Gradient gradient)
        {
            if (!string.IsNullOrEmpty(id))
            {
                EnsureLookups();
                if (gradientLookup.TryGetValue(id, out GearGradientStyle style))
                {
                    gradient = style.gradient;
                    return gradient != null;
                }
            }

            if (theme != null) return theme.TryGetGradient(id, out gradient);

            gradient = null;
            return false;
        }

        public bool TryGetShapeStyle(string id, out GearShapeStyle style)
        {
            EnsureLookups();
            if (!string.IsNullOrEmpty(id) && shapeLookup.TryGetValue(id, out style)) return true;

            style = null;
            return false;
        }

        public bool TryGetAudio(string id, out GearAudioStyle style)
        {
            EnsureLookups();
            if (!string.IsNullOrEmpty(id) && audioLookup.TryGetValue(id, out style)) return true;

            style = null;
            return false;
        }

        public bool HasColor(string id) => TryGetColor(id, out _);
        public bool HasFont(string id) => TryGetFont(id, out _);
        public bool HasSprite(string id) => TryGetSprite(id, out _);
        public bool HasGradient(string id) => TryGetGradient(id, out _);

#if UNITY_EDITOR
        /// <summary>编辑器/测试用：切换旧主题来源。</summary>
        public void EditorSetTheme(ImageExThemeAsset value)
        {
            theme = value;
            RebuildLookups();
        }

        public void EditorAddColor(GearColorStyle item)
        {
            if (item == null) return;
            colors.Add(item);
            RebuildLookups();
        }

        /// <summary>编辑器/测试用：写入或覆盖一个简单颜色样式。</summary>
        public void EditorSetColor(string id, Color color)
        {
            if (string.IsNullOrEmpty(id)) return;

            for (int i = 0; i < colors.Count; i++)
            {
                if (!string.Equals(colors[i].id, id, StringComparison.Ordinal)) continue;
                colors[i].normal = color;
                RebuildLookups();
                return;
            }

            colors.Add(new GearColorStyle { id = id, normal = color });
            RebuildLookups();
        }

        public void EditorAddFont(GearFontStyle item)
        {
            if (item == null) return;
            fonts.Add(item);
            RebuildLookups();
        }

        public void EditorAddTextStyle(GearTextStyle item)
        {
            if (item == null) return;
            textStyles.Add(item);
            RebuildLookups();
        }

        public void EditorAddSprite(GearSpriteStyle item)
        {
            if (item == null) return;
            sprites.Add(item);
            RebuildLookups();
        }

        public void EditorAddGradient(GearGradientStyle item)
        {
            if (item == null) return;
            gradients.Add(item);
            RebuildLookups();
        }

        public void EditorAddShapeStyle(GearShapeStyle item)
        {
            if (item == null) return;
            shapes.Add(item);
            RebuildLookups();
        }

        public void EditorAddAudio(GearAudioStyle item)
        {
            if (item == null) return;
            audios.Add(item);
            RebuildLookups();
        }
#endif
    }
}
