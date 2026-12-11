using UnityEngine;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 无限回收布局：把 ScrollRect 的同尺寸子项当成一条环，滚过一项的阈值时把首项移到最后
    /// （或反过来），并补偿 content 位置，避免视觉跳变。
    /// <para>
    /// 只负责“换位 + 位置补偿”，不接管子项尺寸；要求子项在滚动轴上同尺寸。
    /// 与 LoopScrollRect 的区别：本组件面向少量、常驻的子项（菜单/轮播/画廊），
    /// LoopScrollRect 面向大数据集的虚拟化复用。
    /// </para>
    /// </summary>
    [AddComponentMenu("UI/Gear/Infinite Scroll Layout")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class GearInfiniteScrollLayout : MonoBehaviour
    {
        [SerializeField, Tooltip("为空时使用自身 RectTransform")] private RectTransform content;
        [SerializeField] private bool horizontal = true;
        [SerializeField, Min(0f)] private float itemSpacing;
        [SerializeField] private bool autoRebuildOnEnable = true;
        [SerializeField] private bool autoRecenter = true;

        public RectTransform Content
        {
            get => content != null ? content : (RectTransform)transform;
            set { content = value; Rebuild(); }
        }

        public bool Horizontal
        {
            get => horizontal;
            set { horizontal = value; Rebuild(); }
        }

        public float Spacing
        {
            get => itemSpacing;
            set { itemSpacing = Mathf.Max(0f, value); Rebuild(); }
        }

        public float ItemExtent { get; private set; }
        public int ItemCount => Content != null ? Content.childCount : 0;

        private void OnEnable()
        {
            if (autoRebuildOnEnable) Rebuild();
        }

        /// <summary>运行时/测试配置。</summary>
        public void Configure(RectTransform targetContent, bool useHorizontal, float spacing)
        {
            content = targetContent;
            horizontal = useHorizontal;
            itemSpacing = Mathf.Max(0f, spacing);
            Rebuild();
        }

        /// <summary>重新计算单项跨度；不做排版（排版交给 LayoutGroup/ScrollRect）。</summary>
        public void Rebuild()
        {
            RectTransform target = Content;
            if (target == null || target.childCount == 0)
            {
                ItemExtent = 0f;
                return;
            }

            RectTransform first = target.GetChild(0) as RectTransform;
            if (first == null)
            {
                ItemExtent = 0f;
                return;
            }

            ItemExtent = Mathf.Max(0f, (horizontal ? first.rect.width : first.rect.height) + itemSpacing);
            LayoutGroup layout = target.GetComponent<LayoutGroup>();
            if (layout != null) LayoutRebuilder.ForceRebuildLayoutImmediate(target);
        }

        private void LateUpdate()
        {
            if (autoRecenter) Recenter();
        }

        /// <summary>检查滚动位置并翻转子项；返回是否发生了换位。</summary>
        public bool Recenter()
        {
            RectTransform target = Content;
            if (target == null || target.childCount < 2 || ItemExtent <= 0.0001f) return false;

            bool moved = false;
            int guard = 0;
            while (guard++ < target.childCount)
            {
                float offset = horizontal ? target.anchoredPosition.x : target.anchoredPosition.y;
                if (offset < -ItemExtent)
                {
                    MoveFirstToLast(target);
                    target.anchoredPosition += horizontal ? new Vector2(ItemExtent, 0f) : new Vector2(0f, ItemExtent);
                    moved = true;
                }
                else if (offset > ItemExtent)
                {
                    MoveLastToFirst(target);
                    target.anchoredPosition -= horizontal ? new Vector2(ItemExtent, 0f) : new Vector2(0f, ItemExtent);
                    moved = true;
                }
                else
                {
                    break;
                }
            }

            return moved;
        }

        private static void MoveFirstToLast(RectTransform target)
        {
            Transform first = target.GetChild(0);
            if (first != null) first.SetAsLastSibling();
        }

        private static void MoveLastToFirst(RectTransform target)
        {
            int last = target.childCount - 1;
            Transform child = target.GetChild(last);
            if (child != null) child.SetAsFirstSibling();
        }
    }
}
