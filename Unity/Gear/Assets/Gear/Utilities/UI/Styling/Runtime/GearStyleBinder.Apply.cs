using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Styling
{
    /// <summary>GearStyleBinder 的“读预设 → 写组件”部分。</summary>
    public sealed partial class GearStyleBinder
    {
        /// <summary>应用整套样式；由 GearStyleService 或业务层调用。</summary>
        public void ApplyStyle(GearStylePreset stylePreset, float transitionSeconds)
        {
            if (stylePreset == null) stylePreset = ResolvePreset();
            if (stylePreset == null) return;

            ApplyColor(stylePreset, transitionSeconds);
            ApplyText(stylePreset);
            ApplySprite(stylePreset);
            ApplyShape(stylePreset);
            ApplyGradient(stylePreset);
            ResolveAudio(stylePreset);
        }

        private void ApplyColor(GearStylePreset stylePreset, float transitionSeconds)
        {
            GearInteractionState state = enableInteraction && Interactive != null
                ? Interactive.State
                : GearInteractionState.Normal;

            string id = enableInteraction && Interactive != null ? ResolveStateColorId(state) : colorID;
            if (string.IsNullOrEmpty(id)) return;
            if (!TryResolveColor(stylePreset, id, state, out Color color)) return;

            ApplyGraphicColor(color, transitionSeconds);
        }

        /// <summary>先查带五态数据的颜色样式，再回退旧主题颜色。</summary>
        private bool TryResolveColor(GearStylePreset stylePreset, string id, GearInteractionState state, out Color color)
        {
            if (stylePreset.TryGetColorStyle(id, out GearColorStyle style))
            {
                color = style.useStateColors ? SelectStateColor(style, state) : style.normal;
                return true;
            }

            return stylePreset.TryGetColor(id, out color);
        }

        private static Color SelectStateColor(GearColorStyle style, GearInteractionState state)
        {
            switch (state)
            {
                case GearInteractionState.Disabled: return style.disabled;
                case GearInteractionState.Highlighted: return style.highlighted;
                case GearInteractionState.Pressed: return style.pressed;
                case GearInteractionState.Selected: return style.selected;
                default: return style.normal;
            }
        }

        private void ApplyGraphicColor(Color color, float seconds)
        {
            Graphic target = TargetGraphic;
            if (target == null) return;

            if (seconds <= 0f || !Application.isPlaying)
            {
                colorAnimating = false;
                target.color = color;
                return;
            }

            colorFrom = target.color;
            colorTo = color;
            colorElapsed = 0f;
            colorDuration = Mathf.Max(0.01f, seconds);
            colorAnimating = true;
        }

        private void Update()
        {
            if (!colorAnimating) return;

            Graphic target = TargetGraphic;
            if (target == null)
            {
                colorAnimating = false;
                return;
            }

            colorElapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float t = Mathf.Clamp01(colorElapsed / colorDuration);
            target.color = Color.Lerp(colorFrom, colorTo, t);
            if (t >= 1f) colorAnimating = false;
        }

        private void ApplyText(GearStylePreset stylePreset)
        {
            TMP_Text target = TextTarget;
            if (target == null) return;

            if (!string.IsNullOrEmpty(fontID) && stylePreset.TryGetFont(fontID, out TMP_FontAsset font))
                target.font = font;

            if (string.IsNullOrEmpty(textStyleID) || !stylePreset.TryGetTextStyle(textStyleID, out GearTextStyle style))
                return;

            if (style.applySize) target.fontSize = style.size;
            if (style.applyAlignment) target.alignment = style.alignment;
            if (style.applySpacing)
            {
                target.characterSpacing = style.characterSpacing;
                target.lineSpacing = style.lineSpacing;
            }

            if (style.applyFontStyle) target.fontStyle = style.fontStyle;
        }

        private void ApplySprite(GearStylePreset stylePreset)
        {
            if (string.IsNullOrEmpty(spriteID)) return;

            Image target = ImageTarget;
            if (target == null) return;
            if (!stylePreset.TryGetSprite(spriteID, out Sprite sprite) || sprite == null) return;

            target.sprite = sprite;
        }

        private void ApplyShape(GearStylePreset stylePreset)
        {
            if (string.IsNullOrEmpty(shapeStyleID)) return;

            ImageEx target = ImageExTarget;
            if (target == null) return;
            if (!stylePreset.TryGetShapeStyle(shapeStyleID, out GearShapeStyle style)) return;

            if (style.applyFill) target.color = style.fill;

            if (style.applyOutline)
            {
                target.OutlineColor = style.outlineColor;
                target.OutlineWidth = style.outlineWidth;
            }

            if (style.applyInnerShadow)
            {
                target.InnerShadowColor = style.innerShadowColor;
                target.InnerShadowWidth = style.innerShadowWidth;
                target.InnerShadowSoftness = style.innerShadowSoftness;
            }

            if (style.applyOuterShadow)
            {
                target.ShadowColor = style.shadowColor;
                target.ShadowBlurIntensity = style.shadowBlur;
                target.ShadowScale = style.shadowScale;
            }

            if (style.applyGlow)
            {
                target.BorderGlowColor = style.glowColor;
                target.BorderGlowWidth = style.glowWidth;
                target.BorderGlowIntensity = style.glowIntensity;
            }
        }

        private void ApplyGradient(GearStylePreset stylePreset)
        {
            if (string.IsNullOrEmpty(gradientID)) return;

            ImageEx target = ImageExTarget;
            if (target == null) return;
            if (!stylePreset.TryGetGradient(gradientID, out Gradient gradient) || gradient == null) return;

            GradientEffect effect = target.GradientEffect;
            effect.Enabled = true;
            effect.Gradient = gradient;
            target.GradientEffect = effect;
        }
    }
}
