using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Styling
{
    /// <summary>样式目标类型：决定默认拿哪个组件做绑定。</summary>
    public enum GearStyleTargetType
    {
        Graphic = 0,
        Text = 1,
        Image = 2,
        ImageEx = 3,
    }

    /// <summary>
    /// 把 <see cref="GearStylePreset"/> 的样式 ID 绑定到一个 UI 对象：
    /// 颜色、字体、文字样式、精灵、ImageEx 形状参数、点击音效，并可按 <see cref="GearInteractive"/> 五态取色。
    /// <para>
    /// 与旧 <c>GearThemeColorTarget</c> 的关系：后者只绑颜色 token；本组件是样式系统的完整目标。
    /// 同一物体上不要同时挂两者，避免互相覆盖颜色。
    /// </para>
    /// </summary>
    [AddComponentMenu("UI/Gear/Style Binder")]
    [DisallowMultipleComponent]
    public sealed partial class GearStyleBinder : MonoBehaviour, IGearStyleHandler
    {
        [Header("样式来源")]
        [SerializeField, Tooltip("为空时回退到 GearStyleService.Current（由展厅/业务层统一切换）")]
        private GearStylePreset preset;

        [SerializeField, Tooltip("未指定预设时使用全局默认预设")]
        private bool useDefaultPreset = true;

        [Header("目标")]
        [SerializeField] private GearStyleTargetType targetType = GearStyleTargetType.Graphic;
        [SerializeField] private Graphic graphic;
        [SerializeField] private TMP_Text text;
        [SerializeField] private Image image;
        [SerializeField] private ImageEx imageEx;
        [SerializeField, Tooltip("用于点击音效和五态来源；留空时自动向上查找")]
        private Selectable selectable;

        [Header("样式 ID")]
        [SerializeField] private string colorID = "Primary";
        [SerializeField] private string fontID = "Regular";
        [SerializeField] private string textStyleID = "";
        [SerializeField] private string spriteID = "";
        [SerializeField] private string gradientID = "";
        [SerializeField] private string shapeStyleID = "";
        [SerializeField] private string audioID = "";

        [Header("交互五态（留空回退主色）")]
        [SerializeField] private bool enableInteraction = true;
        [SerializeField] private string disabledColorID = "";
        [SerializeField] private string normalColorID = "";
        [SerializeField] private string highlightedColorID = "";
        [SerializeField] private string pressedColorID = "";
        [SerializeField] private string selectedColorID = "";

        [Header("音效")]
        [SerializeField, Tooltip("点击 Selectable 时播放 audioID 对应的音效")]
        private bool playAudioOnClick = true;
        [SerializeField, Tooltip("为空时用同物体上的 AudioSource；没有则 PlayClipAtPoint")]
        private AudioSource audioSource;

        [Header("过渡")]
        [SerializeField, Min(0f)] private float transitionDuration = 0.1f;
        [SerializeField] private bool useUnscaledTime = true;

        private GearInteractive interactive;
        private Button subscribedButton;
        private AudioClip audioClip;
        private float audioVolume = 1f;
        private bool subscribed;

        private Color colorFrom;
        private Color colorTo;
        private float colorElapsed;
        private float colorDuration;
        private bool colorAnimating;

        /// <summary>绑定的预设；运行时可直接换。</summary>
        public GearStylePreset Preset
        {
            get => preset;
            set
            {
                preset = value;
                useDefaultPreset = false;
                ApplyStyle(ResolvePreset(), 0f);
            }
        }

        public bool UseDefaultPreset
        {
            get => useDefaultPreset;
            set => useDefaultPreset = value;
        }

        public string ColorID
        {
            get => colorID;
            set => colorID = value;
        }

        public float TransitionDuration
        {
            get => transitionDuration;
            set => transitionDuration = Mathf.Max(0f, value);
        }

        public bool EnableInteraction
        {
            get => enableInteraction;
            set
            {
                if (enableInteraction == value) return;
                enableInteraction = value;
                Unsubscribe();
                Subscribe();
                if (enableInteraction) ApplyState(Interactive != null ? Interactive.State : GearInteractionState.Normal);
            }
        }

        public bool PlayAudioOnClick
        {
            get => playAudioOnClick;
            set
            {
                if (playAudioOnClick == value) return;
                playAudioOnClick = value;
                Unsubscribe();
                Subscribe();
            }
        }

        public GearInteractive Interactive
        {
            get
            {
                if (interactive == null) interactive = GetComponent<GearInteractive>();
                if (interactive == null) interactive = GetComponentInParent<GearInteractive>();
                return interactive;
            }
        }

        public Graphic TargetGraphic
        {
            get
            {
                if (graphic != null) return graphic;

                switch (targetType)
                {
                    case GearStyleTargetType.Text: return TextTarget;
                    case GearStyleTargetType.Image: return ImageTarget;
                    case GearStyleTargetType.ImageEx: return ImageExTarget;
                    default: return GetComponent<Graphic>();
                }
            }
        }

        public TMP_Text TextTarget
        {
            get
            {
                if (text != null) return text;
                return GetComponent<TMP_Text>();
            }
        }

        public Image ImageTarget
        {
            get
            {
                if (image != null) return image;
                return GetComponent<Image>();
            }
        }

        public ImageEx ImageExTarget
        {
            get
            {
                if (imageEx != null) return imageEx;
                return GetComponent<ImageEx>();
            }
        }

        public Selectable SelectableTarget
        {
            get
            {
                if (selectable != null) return selectable;
                return GetComponent<Selectable>();
            }
        }

        private void OnEnable()
        {
            GearStyleService.Register(this);
            Subscribe();
            ApplyStyle(ResolvePreset(), 0f);
        }

        private void OnDisable()
        {
            GearStyleService.Unregister(this);
            Unsubscribe();
            colorAnimating = false;
        }

        /// <summary>重新解析目标与交互源，并立即应用当前样式。</summary>
        public void Refresh()
        {
            interactive = null;
            Unsubscribe();
            Subscribe();
            ApplyStyle(ResolvePreset(), 0f);
        }

        private GearStylePreset ResolvePreset()
        {
            if (preset != null) return preset;
            return useDefaultPreset ? GearStyleService.Current : null;
        }

        private void Subscribe()
        {
            if (subscribed) return;

            GearInteractive source = Interactive;
            if (enableInteraction && source != null)
            {
                source.StateChanged += OnInteractionStateChanged;
                subscribed = true;
            }

            if (playAudioOnClick)
            {
                Button button = SelectableTarget as Button;
                if (button != null)
                {
                    button.onClick.AddListener(PlayAudio);
                    subscribedButton = button;
                }
            }
        }

        private void Unsubscribe()
        {
            GearInteractive source = interactive;
            if (source != null && subscribed)
            {
                source.StateChanged -= OnInteractionStateChanged;
            }

            if (subscribedButton != null)
            {
                subscribedButton.onClick.RemoveListener(PlayAudio);
                subscribedButton = null;
            }

            subscribed = false;
        }

        private void OnInteractionStateChanged(GearInteractionState state)
        {
            ApplyState(state);
        }

        /// <summary>按五态应用颜色；测试/业务层可直接调用。</summary>
        public void ApplyState(GearInteractionState state)
        {
            if (!enableInteraction) return;

            GearStylePreset active = ResolvePreset();
            if (active == null) return;

            string id = ResolveStateColorId(state);
            if (string.IsNullOrEmpty(id)) id = colorID;
            if (string.IsNullOrEmpty(id)) return;
            if (!TryResolveColor(active, id, state, out Color color)) return;

            ApplyGraphicColor(color, transitionDuration);
        }

        private string ResolveStateColorId(GearInteractionState state)
        {
            switch (state)
            {
                case GearInteractionState.Disabled:
                    return string.IsNullOrEmpty(disabledColorID) ? colorID : disabledColorID;
                case GearInteractionState.Highlighted:
                    return string.IsNullOrEmpty(highlightedColorID) ? colorID : highlightedColorID;
                case GearInteractionState.Pressed:
                    return string.IsNullOrEmpty(pressedColorID) ? colorID : pressedColorID;
                case GearInteractionState.Selected:
                    return string.IsNullOrEmpty(selectedColorID) ? colorID : selectedColorID;
                default:
                    return string.IsNullOrEmpty(normalColorID) ? colorID : normalColorID;
            }
        }

        /// <summary>播放 audioID 对应的音效（没有配置时静默跳过）。</summary>
        public void PlayAudio()
        {
            if (audioClip == null) ResolveAudio(ResolvePreset());
            if (audioClip == null) return;

            AudioSource source = audioSource != null ? audioSource : GetComponent<AudioSource>();
            if (source != null) source.PlayOneShot(audioClip, audioVolume);
            else AudioSource.PlayClipAtPoint(audioClip, transform.position, audioVolume);
        }

        private void ResolveAudio(GearStylePreset stylePreset)
        {
            if (stylePreset == null || string.IsNullOrEmpty(audioID)) return;
            if (!stylePreset.TryGetAudio(audioID, out GearAudioStyle style) || style.clip == null) return;

            audioClip = style.clip;
            audioVolume = Mathf.Clamp01(style.volume);
        }

        // ---------------- 运行时/测试配置 ----------------

        /// <summary>运行时绑定一个 Graphic 目标，并立即应用。</summary>
        public void Configure(GearStylePreset stylePreset, Graphic target, string colorId = null)
        {
            preset = stylePreset;
            useDefaultPreset = false;
            targetType = GearStyleTargetType.Graphic;
            graphic = target;
            if (!string.IsNullOrEmpty(colorId)) colorID = colorId;
            Refresh();
        }

        /// <summary>运行时绑定一个 TMP 文本目标，并立即应用。</summary>
        public void ConfigureText(GearStylePreset stylePreset, TMP_Text target, string colorId = null,
            string textStyleId = null, string fontId = null)
        {
            preset = stylePreset;
            useDefaultPreset = false;
            targetType = GearStyleTargetType.Text;
            text = target;
            graphic = target;
            if (!string.IsNullOrEmpty(colorId)) colorID = colorId;
            if (!string.IsNullOrEmpty(textStyleId)) textStyleID = textStyleId;
            if (!string.IsNullOrEmpty(fontId)) fontID = fontId;
            Refresh();
        }

        /// <summary>运行时绑定一个 ImageEx 目标，并立即应用。</summary>
        public void ConfigureImageEx(GearStylePreset stylePreset, ImageEx target, string colorId = null,
            string shapeStyleId = null)
        {
            preset = stylePreset;
            useDefaultPreset = false;
            targetType = GearStyleTargetType.ImageEx;
            imageEx = target;
            graphic = target;
            if (!string.IsNullOrEmpty(colorId)) colorID = colorId;
            if (!string.IsNullOrEmpty(shapeStyleId)) shapeStyleID = shapeStyleId;
            Refresh();
        }

        /// <summary>运行时绑定一个 Image 目标（精灵/颜色），并立即应用。</summary>
        public void ConfigureImage(GearStylePreset stylePreset, Image target, string colorId = null,
            string spriteId = null)
        {
            preset = stylePreset;
            useDefaultPreset = false;
            targetType = GearStyleTargetType.Image;
            image = target;
            graphic = target;
            if (!string.IsNullOrEmpty(colorId)) colorID = colorId;
            if (!string.IsNullOrEmpty(spriteId)) spriteID = spriteId;
            Refresh();
        }
    }
}
