using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.ImageExtensions.Overlays;

namespace Gear.Utilities.UI.TreeView
{
    /// <summary>
    /// 单行树节点视图：由 GearTreeView 池化复用，不再依赖固定 prefab 层级。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GearTreeRow : MonoBehaviour,
        IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, ISubmitHandler
    {
        [SerializeField] private ImageEx background;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private TextMeshProUGUI chevron;
        [SerializeField] private Button expandButton;
        [SerializeField] private RectTransform arrowTransform;
        [SerializeField] private float collapsedAngle = 0f;
        [SerializeField] private float expandedAngle = -90f;
        [SerializeField] private RectTransform indent;
        [SerializeField] private LayoutElement indentLayout;
        [SerializeField] private ImageEx icon;

        private GearTreeView owner;
        private GearTreeNode node;
        private float indentStep;
        private bool selected;
        private bool hovered;

        internal GearTreeNode Node => node;

        internal static GearTreeRow Create(GearTreeView owner, Transform parent, float rowHeight, float indentStep)
        {
            GameObject go = new GameObject("TreeRow",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(ImageEx), typeof(LayoutElement));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);

            GearTreeRow row = go.AddComponent<GearTreeRow>();
            row.Configure(owner, indentStep);
            row.BuildVisuals(rowHeight);
            return row;
        }

        /// <summary>绑定所属 TreeView 与缩进步长；prefab 实例由 GearTreeView 调用。</summary>
        internal void Configure(GearTreeView view, float step)
        {
            owner = view;
            indentStep = step;
            EnsureRefs();
        }

        private void Awake()
        {
            EnsureRefs();
            if (expandButton != null) expandButton.onClick.AddListener(OnExpandClicked);
        }

        private void EnsureRefs()
        {
            if (background == null) background = GetComponent<ImageEx>();
            if (indent == null) indent = transform.Find("Indent") as RectTransform;
            if (indentLayout == null && indent != null) indentLayout = indent.GetComponent<LayoutElement>();
            if (expandButton == null)
            {
                Transform expand = transform.Find("Expand");
                if (expand != null) expandButton = expand.GetComponent<Button>();
            }
            if (arrowTransform == null && expandButton != null)
                arrowTransform = expandButton.transform.Find("Arrow") as RectTransform;
            if (chevron == null && expandButton != null)
                chevron = expandButton.transform.Find("Arrow")?.GetComponent<TextMeshProUGUI>();
            if (label == null) label = transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
            if (icon == null) icon = transform.Find("Icon")?.GetComponent<ImageEx>();
        }

        private void BuildVisuals(float rowHeight)
        {
            background = GetComponent<ImageEx>();
            background.DrawShape = DrawShape.Rectangle;
            background.Rectangle = new RectangleImg
            {
                CornerRadius = new Vector4(6f, 6f, 6f, 6f),
            };
            background.raycastTarget = true;
            background.color = Color.clear;

            LayoutElement layout = GetComponent<LayoutElement>();
            layout.minHeight = rowHeight;
            layout.preferredHeight = rowHeight;

            HorizontalLayoutGroup horizontal = gameObject.AddComponent<HorizontalLayoutGroup>();
            horizontal.padding = new RectOffset(4, 8, 0, 0);
            horizontal.spacing = 2f;
            horizontal.childAlignment = TextAnchor.MiddleLeft;
            horizontal.childControlWidth = true;
            horizontal.childControlHeight = true;
            horizontal.childForceExpandWidth = false;
            horizontal.childForceExpandHeight = false;

            indent = new GameObject("Indent", typeof(RectTransform), typeof(LayoutElement))
                .GetComponent<RectTransform>();
            indent.SetParent(transform, false);
            indentLayout = indent.GetComponent<LayoutElement>();
            indentLayout.minWidth = 0f;

            expandButton = CreateExpandButton();
            icon = CreateIcon();
            label = GearOverlayLayer.CreateText(transform, "Label", 14f,
                GearOverlayTheme.Get("Text", GearOverlayTheme.TextPrimary), false, TextAlignmentOptions.Left);
            label.overflowMode = TextOverflowModes.Ellipsis;
            LayoutElement labelLayout = label.gameObject.AddComponent<LayoutElement>();
            labelLayout.flexibleWidth = 1f;
            labelLayout.minWidth = 20f;
        }

        private Button CreateExpandButton()
        {
            ImageEx image = GearOverlayLayer.CreateRoundedPanel(transform, "Expand",
                Color.clear, 4f, true);
            LayoutElement layout = image.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = 18f;
            layout.preferredWidth = 18f;
            layout.minHeight = 18f;
            layout.preferredHeight = 18f;

            Button button = image.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.AddListener(OnExpandClicked);

            chevron = GearOverlayLayer.CreateText(image.transform, "Arrow", 14f,
                GearOverlayTheme.Get("TextSecondary", GearOverlayTheme.TextSecondary), false, TextAlignmentOptions.Center);
            GearOverlayLayer.Stretch(chevron.rectTransform);
            chevron.text = "\u25B8";
            return button;
        }

        private ImageEx CreateIcon()
        {
            ImageEx image = GearOverlayLayer.CreateRoundedPanel(transform, "Icon", Color.white, 4f, false);
            LayoutElement layout = image.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = 16f;
            layout.preferredWidth = 16f;
            layout.minHeight = 16f;
            layout.preferredHeight = 16f;
            image.gameObject.SetActive(false);
            return image;
        }

        internal void Bind(GearTreeNode value, int depth, bool isExpanded, bool isSelected)
        {
            node = value;
            selected = isSelected;
            hovered = false;
            if (node == null) return;

            if (indentLayout != null)
                indentLayout.preferredWidth = Mathf.Max(0, depth) * indentStep;
            if (label != null) label.text = node.Label;
            if (chevron != null) chevron.text = isExpanded ? "\u25BE" : "\u25B8";
            // 纯 TMP 箭头用字形切换；换成 ImageEx/Sprite 后走旋转。
            bool imageArrow = arrowTransform != null && arrowTransform.GetComponent<ImageEx>() != null;
            if (arrowTransform != null && (imageArrow || chevron == null))
                arrowTransform.localEulerAngles = new Vector3(0f, 0f, isExpanded ? expandedAngle : collapsedAngle);
            if (expandButton != null) expandButton.gameObject.SetActive(node.HasChildren);

            if (icon != null)
            {
                icon.sprite = node.Icon;
                icon.gameObject.SetActive(node.Icon != null);
            }

            ApplyColors();
        }

        internal void SetSelected(bool value)
        {
            if (selected == value) return;
            selected = value;
            ApplyColors();
        }

        internal void RefreshTheme()
        {
            ApplyColors();
        }

        private void ApplyColors()
        {
            Color accent = GearOverlayTheme.Get("Accent", GearOverlayTheme.Accent);
            Color surface = GearOverlayTheme.Get("SurfaceRaised", GearOverlayTheme.SurfaceRaised);
            Color text = GearOverlayTheme.Get("Text", GearOverlayTheme.TextPrimary);

            if (background != null)
            {
                background.color = selected
                    ? new Color(accent.r, accent.g, accent.b, 0.32f)
                    : hovered
                        ? new Color(surface.r, surface.g, surface.b, 0.9f)
                        : Color.clear;
            }

            if (label != null)
                label.color = selected ? Color.white : text;
            Color secondary = GearOverlayTheme.Get("TextSecondary", GearOverlayTheme.TextSecondary);
            if (chevron != null) chevron.color = selected ? Color.white : secondary;
            if (arrowTransform != null && arrowTransform.TryGetComponent(out Graphic arrowGraphic))
                arrowGraphic.color = selected ? Color.white : secondary;
        }

        private void OnExpandClicked()
        {
            if (owner != null && node != null) owner.Toggle(node.Id);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner == null || node == null) return;
            if (eventData != null && eventData.button == PointerEventData.InputButton.Right)
            {
                owner.RaiseContextClicked(node, eventData.position);
                return;
            }
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            if (eventData != null && eventData.clickCount >= 2)
            {
                owner.RaiseDoubleClicked(node);
                return;
            }

            if (owner.SelectionMode == GearTreeSelectionMode.Multiple)
                owner.ToggleSelection(node.Id);
            else
                owner.Select(node.Id, true);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            ApplyColors();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            ApplyColors();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (owner != null && node != null) owner.Select(node.Id, true);
        }
    }
}
