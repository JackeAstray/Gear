using Gear.Utilities.UI.ImageExtensions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.UI.Showcase
{
    /// <summary>
    /// 详情页实时调参：滑杆只通过明确的 ImageEx 适配器读写属性，不碰 SerializedObject。
    /// 面板本身是 Resources/UI/Showcase/ShowcaseCustomizer.prefab。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShowcaseCustomizer : MonoBehaviour
    {
        [SerializeField] private Slider outlineSlider;
        [SerializeField] private Slider glowSlider;
        [SerializeField] private Slider innerShadowSlider;
        [SerializeField] private Slider gradientSlider;
        [SerializeField] private TMP_Text outlineValue;
        [SerializeField] private TMP_Text glowValue;
        [SerializeField] private TMP_Text innerShadowValue;
        [SerializeField] private TMP_Text gradientValue;
        [SerializeField] private Button resetButton;

        private ImageEx target;
        private float initialOutline;
        private float initialGlow;
        private float initialInnerShadow;
        private float initialGradient;
        private bool initialGradientOutline;

        public ImageEx Target => target;

        public void Configure(Slider outline, Slider glow, Slider innerShadow, Slider gradient,
            TMP_Text outlineLabel, TMP_Text glowLabel, TMP_Text innerShadowLabel, TMP_Text gradientLabel,
            Button reset)
        {
            outlineSlider = outline;
            glowSlider = glow;
            innerShadowSlider = innerShadow;
            gradientSlider = gradient;
            outlineValue = outlineLabel;
            glowValue = glowLabel;
            innerShadowValue = innerShadowLabel;
            gradientValue = gradientLabel;
            resetButton = reset;
            Hook();
        }

        private void OnEnable()
        {
            Hook();
            ApplyThemeChrome();
        }

        private void OnDisable()
        {
            Unhook();
        }

        /// <summary>面板与滑杆也跟随主题；否则 light 下 Customize FX 仍是深色。</summary>
        private void ApplyThemeChrome()
        {
            Bind(graphic: GetComponent<ImageEx>(), token: "SurfaceRaised");

            BindText(transform, "Title", "Text");
            BindText(transform, "OutlineLabel", "TextSecondary");
            BindText(transform, "GlowLabel", "TextSecondary");
            BindText(transform, "Inner ShadowLabel", "TextSecondary");
            BindText(transform, "GradientLabel", "TextSecondary");

            Bind(outlineValue, "Text");
            Bind(glowValue, "Text");
            Bind(innerShadowValue, "Text");
            Bind(gradientValue, "Text");

            BindSlider(outlineSlider);
            BindSlider(glowSlider);
            BindSlider(innerShadowSlider);
            BindSlider(gradientSlider);

            if (resetButton != null)
            {
                Bind(resetButton.targetGraphic, "SurfaceRaised");
                Bind(resetButton.GetComponentInChildren<TMP_Text>(), "Text");
            }
        }

        private static void BindSlider(Slider slider)
        {
            if (slider == null) return;
            Bind(slider.targetGraphic, "SurfaceRaised");
            Bind(slider.fillRect != null ? slider.fillRect.GetComponent<Graphic>() : null, "Accent");
            Bind(slider.handleRect != null ? slider.handleRect.GetComponent<Graphic>() : null, "Surface");
        }

        private static void BindText(Transform root, string path, string token)
        {
            if (root == null) return;
            Bind(root.Find(path)?.GetComponent<TMP_Text>(), token);
        }

        private static void Bind(Graphic graphic, string token)
        {
            if (graphic == null) return;
            GearThemeColorTarget target = graphic.GetComponent<GearThemeColorTarget>();
            if (target == null) target = graphic.gameObject.AddComponent<GearThemeColorTarget>();
            target.Configure(token, graphic);
        }

        private void Hook()
        {
            if (outlineSlider != null)
            {
                outlineSlider.onValueChanged.RemoveListener(OnOutlineChanged);
                outlineSlider.onValueChanged.AddListener(OnOutlineChanged);
            }

            if (glowSlider != null)
            {
                glowSlider.onValueChanged.RemoveListener(OnGlowChanged);
                glowSlider.onValueChanged.AddListener(OnGlowChanged);
            }

            if (innerShadowSlider != null)
            {
                innerShadowSlider.onValueChanged.RemoveListener(OnInnerShadowChanged);
                innerShadowSlider.onValueChanged.AddListener(OnInnerShadowChanged);
            }

            if (gradientSlider != null)
            {
                gradientSlider.onValueChanged.RemoveListener(OnGradientChanged);
                gradientSlider.onValueChanged.AddListener(OnGradientChanged);
            }

            if (resetButton != null)
            {
                resetButton.onClick.RemoveListener(ResetValues);
                resetButton.onClick.AddListener(ResetValues);
            }
        }

        private void Unhook()
        {
            if (outlineSlider != null) outlineSlider.onValueChanged.RemoveListener(OnOutlineChanged);
            if (glowSlider != null) glowSlider.onValueChanged.RemoveListener(OnGlowChanged);
            if (innerShadowSlider != null) innerShadowSlider.onValueChanged.RemoveListener(OnInnerShadowChanged);
            if (gradientSlider != null) gradientSlider.onValueChanged.RemoveListener(OnGradientChanged);
            if (resetButton != null) resetButton.onClick.RemoveListener(ResetValues);
        }

        /// <summary>绑定卡片根 ImageEx，并记录初始值用于 Reset。</summary>
        public void Bind(ImageEx image)
        {
            target = image;
            if (target == null) return;

            initialOutline = target.OutlineWidth;
            initialGlow = target.BorderGlowIntensity;
            initialInnerShadow = target.InnerShadowWidth;
            initialGradient = target.GradientScale;
            initialGradientOutline = target.GradientOutline;

            SetSlider(outlineSlider, initialOutline);
            SetSlider(glowSlider, initialGlow);
            SetSlider(innerShadowSlider, initialInnerShadow);
            SetSlider(gradientSlider, initialGradient);
            RefreshLabels();
        }

        private void OnOutlineChanged(float value)
        {
            if (target != null)
            {
                target.OutlineWidth = value;
                // Neon 这类带渐变的卡片默认描边色是黑色；调宽时跟随填充渐变，
                // 避免滑杆一拖就出现一圈与卡面无关的黑边。
                target.GradientOutline = value > 0f || initialGradientOutline;
            }

            RefreshLabels();
        }

        private void OnGlowChanged(float value)
        {
            if (target != null) target.BorderGlowIntensity = value;
            RefreshLabels();
        }

        private void OnInnerShadowChanged(float value)
        {
            if (target != null) target.InnerShadowWidth = value;
            RefreshLabels();
        }

        private void OnGradientChanged(float value)
        {
            if (target != null) target.GradientScale = value;
            RefreshLabels();
        }

        private void ResetValues()
        {
            if (target == null) return;
            target.OutlineWidth = initialOutline;
            target.BorderGlowIntensity = initialGlow;
            target.InnerShadowWidth = initialInnerShadow;
            target.GradientScale = initialGradient;
            target.GradientOutline = initialGradientOutline;
            Bind(target);
        }

        private void RefreshLabels()
        {
            if (outlineValue != null) outlineValue.text = (target != null ? target.OutlineWidth : 0f).ToString("0.0");
            if (glowValue != null) glowValue.text = (target != null ? target.BorderGlowIntensity : 0f).ToString("0.00");
            if (innerShadowValue != null) innerShadowValue.text = (target != null ? target.InnerShadowWidth : 0f).ToString("0");
            if (gradientValue != null) gradientValue.text = (target != null ? target.GradientScale : 0f).ToString("0.00");
        }

        private static void SetSlider(Slider slider, float value)
        {
            if (slider == null) return;
            slider.SetValueWithoutNotify(Mathf.Clamp(value, slider.minValue, slider.maxValue));
        }
    }
}
