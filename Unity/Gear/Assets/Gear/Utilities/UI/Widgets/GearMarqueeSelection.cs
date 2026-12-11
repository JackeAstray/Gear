using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 框选：在背景上拖出矩形，收集与之相交的 <see cref="Selectable"/>。
    /// 只负责选择与框选视觉，不接管按钮的点击/导航；视觉矩形可以留空。
    /// </summary>
    [AddComponentMenu("UI/Gear/Marquee Selection")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class GearMarqueeSelection : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerUpHandler
    {
        [SerializeField, Tooltip("拖拽区域；为空时使用自身 RectTransform")] private RectTransform area;
        [SerializeField, Tooltip("候选项根节点；为空时使用 area")] private RectTransform itemsRoot;
        [SerializeField, Tooltip("可选的框选矩形视觉；建议是 area 的子节点且中心锚点")] private RectTransform selectionRect;
        [SerializeField] private bool additive;
        [SerializeField] private bool applyWhileDragging = true;
        [SerializeField] private UnityEvent onSelectionChanged = new UnityEvent();

        private readonly List<Selectable> selection = new List<Selectable>();
        private readonly List<Selectable> candidates = new List<Selectable>();
        private Vector2 startPoint;
        private bool dragging;

        public event Action<IReadOnlyList<Selectable>> SelectionChanged;
        public UnityEvent OnSelectionChanged => onSelectionChanged;
        public IReadOnlyList<Selectable> Selection => selection;
        public int SelectionCount => selection.Count;

        public bool Additive
        {
            get => additive;
            set => additive = value;
        }

        public RectTransform Area
        {
            get => area != null ? area : (RectTransform)transform;
            set { area = value; RefreshCandidates(); }
        }

        public RectTransform ItemsRoot
        {
            get => itemsRoot != null ? itemsRoot : Area;
            set { itemsRoot = value; RefreshCandidates(); }
        }

        public RectTransform SelectionRect
        {
            get => selectionRect;
            set => selectionRect = value;
        }

        private void OnEnable()
        {
            RefreshCandidates();
        }

        /// <summary>运行时/测试绑定目标。</summary>
        public void Configure(RectTransform dragArea, RectTransform root, RectTransform visualRect = null)
        {
            area = dragArea;
            itemsRoot = root;
            selectionRect = visualRect;
            RefreshCandidates();
        }

        /// <summary>刷新候选 Selectable 列表；增删子项后调用。</summary>
        public void RefreshCandidates()
        {
            candidates.Clear();
            RectTransform root = ItemsRoot;
            if (root == null) return;

            Selectable[] found = root.GetComponentsInChildren<Selectable>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].IsInteractable())
                    candidates.Add(found[i]);
            }
        }

        public void ClearSelection()
        {
            if (selection.Count == 0) return;
            selection.Clear();
            RaiseChanged();
        }

        /// <summary>按 area 本地坐标选择；additive 决定是否保留旧选择。</summary>
        public void SelectRect(Rect localRect, bool preserveExisting)
        {
            if (!preserveExisting) selection.Clear();

            for (int i = 0; i < candidates.Count; i++)
            {
                Selectable item = candidates[i];
                if (item == null || !item.IsInteractable()) continue;
                if (item.transform is not RectTransform itemRect) continue;

                Rect worldLocal = GetLocalRect(itemRect, Area);
                if (!localRect.Overlaps(worldLocal)) continue;
                if (!selection.Contains(item)) selection.Add(item);
            }

            RaiseChanged();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
            if (!TryGetLocalPoint(eventData, out startPoint)) return;

            dragging = true;
            if (!additive) selection.Clear();
            ApplyVisual(Rect.zero, false);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
            if (!dragging && !TryGetLocalPoint(eventData, out startPoint)) return;
            dragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging || eventData == null) return;
            if (!TryGetLocalPoint(eventData, out Vector2 current)) return;

            Rect rect = Rect.MinMaxRect(
                Mathf.Min(startPoint.x, current.x),
                Mathf.Min(startPoint.y, current.y),
                Mathf.Max(startPoint.x, current.x),
                Mathf.Max(startPoint.y, current.y));
            ApplyVisual(rect, true);

            if (applyWhileDragging)
                SelectRect(rect, additive);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            FinishDrag();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            FinishDrag();
        }

        private void FinishDrag()
        {
            if (!dragging) return;
            dragging = false;
            ApplyVisual(Rect.zero, false);
        }

        private void ApplyVisual(Rect rect, bool visible)
        {
            if (selectionRect == null) return;

            selectionRect.gameObject.SetActive(visible);
            if (!visible) return;

            selectionRect.anchorMin = new Vector2(0.5f, 0.5f);
            selectionRect.anchorMax = new Vector2(0.5f, 0.5f);
            selectionRect.pivot = new Vector2(0.5f, 0.5f);
            selectionRect.sizeDelta = rect.size;
            selectionRect.anchoredPosition = rect.center;
        }

        private bool TryGetLocalPoint(PointerEventData eventData, out Vector2 local)
        {
            RectTransform target = Area;
            if (target == null || target.rect.width <= 0.0001f || target.rect.height <= 0.0001f)
            {
                local = default;
                return false;
            }

            return RectTransformUtility.ScreenPointToLocalPointInRectangle(
                target, eventData.position, eventData.pressEventCamera, out local);
        }

        private static Rect GetLocalRect(RectTransform target, RectTransform relativeTo)
        {
            Vector3[] corners = new Vector3[4];
            target.GetWorldCorners(corners);

            Vector3 min = relativeTo.InverseTransformPoint(corners[0]);
            Vector3 max = relativeTo.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(
                Mathf.Min(min.x, max.x),
                Mathf.Min(min.y, max.y),
                Mathf.Max(min.x, max.x),
                Mathf.Max(min.y, max.y));
        }

        private void RaiseChanged()
        {
            onSelectionChanged?.Invoke();
            SelectionChanged?.Invoke(selection);
        }
    }
}
