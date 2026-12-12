using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.ImageExtensions.Overlays;

namespace Gear.Utilities.UI.TreeView
{
    /// <summary>
    /// 数据驱动的树视图：固定行高、扁平化可见列表、池化行对象。
    /// 不依赖固定 prefab 层级；没有配置 ScrollRect 时会自动生成 Viewport/Content。
    /// </summary>
    [AddComponentMenu("UI/Gear/Tree View")]
    [DisallowMultipleComponent]
    public sealed class GearTreeView : MonoBehaviour
    {
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private RectTransform content;
        [SerializeField] private GearTreeRow rowPrefab;
        [SerializeField, Min(18f)] private float rowHeight = 32f;
        [SerializeField, Min(0f)] private float indentStep = 18f;

        private readonly List<GearTreeNode> roots = new List<GearTreeNode>();
        private readonly Dictionary<string, GearTreeNode> index = new Dictionary<string, GearTreeNode>();
        private readonly HashSet<string> expanded = new HashSet<string>();
        private readonly List<RowEntry> visible = new List<RowEntry>();
        private readonly List<GearTreeRow> rows = new List<GearTreeRow>();

        private struct RowEntry
        {
            public GearTreeNode node;
            public int depth;
        }

        public GearTreeView()
        {
        }

        public GearTreeNode SelectedNode { get; private set; }
        public string SelectedId => SelectedNode != null ? SelectedNode.Id : null;
        public int VisibleCount => visible.Count;
        public RectTransform Content => content;
        public ScrollRect ScrollRect => scrollRect;

        /// <summary>行模板；为 null 时使用内置运行时行（仅作为兜底）。</summary>
        public GearTreeRow RowPrefab
        {
            get => rowPrefab;
            set => rowPrefab = value;
        }

        public event Action<GearTreeNode> SelectionChanged;
        public event Action<GearTreeNode> NodeActivated;
        public event Action<GearTreeNode, bool> ExpandedChanged;

        private void Awake()
        {
            EnsureUI();
        }

        /// <summary>替换整棵树；按 ID 保留仍存在的展开/选中状态。</summary>
        public void SetRoots(IEnumerable<GearTreeNode> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            EnsureUI();

            var newRoots = new List<GearTreeNode>();
            var newIndex = new Dictionary<string, GearTreeNode>();
            var visiting = new HashSet<GearTreeNode>();
            foreach (GearTreeNode node in items)
            {
                if (node != null) newRoots.Add(node);
                Index(node, newIndex, visiting);
            }

            string selectedId = SelectedId;
            roots.Clear();
            roots.AddRange(newRoots);
            index.Clear();
            foreach (var pair in newIndex) index.Add(pair.Key, pair.Value);

            expanded.RemoveWhere(id => !index.ContainsKey(id));
            if (!string.IsNullOrEmpty(selectedId) && index.TryGetValue(selectedId, out GearTreeNode selected))
                SelectedNode = selected;
            else
                SelectedNode = null;

            Rebuild();
        }

        private static void Index(GearTreeNode node, Dictionary<string, GearTreeNode> map, HashSet<GearTreeNode> visiting)
        {
            if (node == null) return;
            if (map.ContainsKey(node.Id))
                throw new ArgumentException("Duplicate tree node id: " + node.Id);
            if (!visiting.Add(node))
                throw new ArgumentException("Cyclic tree node: " + node.Id);

            map.Add(node.Id, node);
            for (int i = 0; i < node.Children.Count; i++) Index(node.Children[i], map, visiting);
            visiting.Remove(node);
        }

        public GearTreeNode FindNode(string id)
        {
            return id != null && index.TryGetValue(id, out GearTreeNode node) ? node : null;
        }

        public bool IsExpanded(string id) => id != null && expanded.Contains(id);

        public bool Expand(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null || !node.HasChildren) return false;
            if (expanded.Add(id))
            {
                Rebuild();
                ExpandedChanged?.Invoke(node, true);
            }
            return true;
        }

        public bool Collapse(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null || !node.HasChildren) return false;
            if (expanded.Remove(id))
            {
                Rebuild();
                ExpandedChanged?.Invoke(node, false);
            }
            return true;
        }

        public bool Toggle(string id)
        {
            return IsExpanded(id) ? Collapse(id) : Expand(id);
        }

        public bool ExpandTo(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;

            GearTreeNode current = node.Parent;
            while (current != null)
            {
                expanded.Add(current.Id);
                current = current.Parent;
            }
            Rebuild();
            return true;
        }

        /// <summary>选中节点；activate=true 时额外触发 NodeActivated。</summary>
        public bool Select(string id, bool activate = false)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;

            bool changed = !ReferenceEquals(SelectedNode, node);
            SelectedNode = node;
            UpdateSelection();
            if (changed) SelectionChanged?.Invoke(node);
            if (activate) NodeActivated?.Invoke(node);
            return true;
        }

        public bool Activate(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;
            NodeActivated?.Invoke(node);
            return true;
        }

        public void Refresh()
        {
            Rebuild();
        }

        public void RefreshTheme()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rows[i].gameObject.activeSelf) rows[i].RefreshTheme();
            }
        }

        public void ScrollTo(string id)
        {
            if (scrollRect == null) return;
            int indexInView = visible.FindIndex(entry => entry.node != null && entry.node.Id == id);
            if (indexInView < 0)
            {
                ExpandTo(id);
                indexInView = visible.FindIndex(entry => entry.node != null && entry.node.Id == id);
            }
            if (indexInView < 0) return;
            scrollRect.verticalNormalizedPosition = 1f - (indexInView / (float)Mathf.Max(1, visible.Count - 1));
        }

        public void Clear()
        {
            roots.Clear();
            index.Clear();
            expanded.Clear();
            visible.Clear();
            SelectedNode = null;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null) rows[i].gameObject.SetActive(false);
            }
        }

        private void Rebuild()
        {
            EnsureUI();
            visible.Clear();
            for (int i = 0; i < roots.Count; i++) Flatten(roots[i], 0);
            EnsureRows(visible.Count);

            for (int i = 0; i < rows.Count; i++)
            {
                GearTreeRow row = rows[i];
                if (row == null) continue;

                bool used = i < visible.Count;
                row.gameObject.SetActive(used);
                if (!used) continue;

                RowEntry entry = visible[i];
                row.Bind(entry.node, entry.depth,
                    entry.node != null && expanded.Contains(entry.node.Id),
                    ReferenceEquals(entry.node, SelectedNode));
            }
        }

        private void Flatten(GearTreeNode node, int depth)
        {
            if (node == null) return;
            visible.Add(new RowEntry { node = node, depth = depth });
            if (!expanded.Contains(node.Id)) return;
            for (int i = 0; i < node.Children.Count; i++) Flatten(node.Children[i], depth + 1);
        }

        private void EnsureRows(int count)
        {
            while (rows.Count < count)
            {
                GearTreeRow row = rowPrefab != null
                    ? Instantiate(rowPrefab, content)
                    : GearTreeRow.Create(this, content, Mathf.Max(18f, rowHeight), Mathf.Max(0f, indentStep));
                if (rowPrefab != null) row.Configure(this, Mathf.Max(0f, indentStep));
                rows.Add(row);
            }
        }

        private void UpdateSelection()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                GearTreeRow row = rows[i];
                if (row != null && row.gameObject.activeSelf)
                    row.SetSelected(ReferenceEquals(row.Node, SelectedNode));
            }
        }

        private void EnsureUI()
        {
            if (scrollRect != null && viewport != null && content != null) return;

            RectTransform root = transform as RectTransform;
            if (root == null)
            {
                Debug.LogError("GearTreeView requires a RectTransform.", this);
                return;
            }

            if (scrollRect == null)
            {
                GameObject scrollObject = new GameObject("Scroll",
                    typeof(RectTransform), typeof(ScrollRect));
                scrollObject.layer = LayerMask.NameToLayer("UI");
                RectTransform scrollRectTransform = (RectTransform)scrollObject.transform;
                scrollRectTransform.SetParent(root, false);
                scrollRectTransform.anchorMin = Vector2.zero;
                scrollRectTransform.anchorMax = Vector2.one;
                scrollRectTransform.offsetMin = Vector2.zero;
                scrollRectTransform.offsetMax = Vector2.zero;
                scrollRect = scrollObject.GetComponent<ScrollRect>();
            }

            if (viewport == null)
            {
                GameObject viewportObject = new GameObject("Viewport",
                    typeof(RectTransform), typeof(Image), typeof(RectMask2D));
                viewportObject.layer = LayerMask.NameToLayer("UI");
                viewport = (RectTransform)viewportObject.transform;
                viewport.SetParent(scrollRect.transform, false);
                viewport.anchorMin = Vector2.zero;
                viewport.anchorMax = Vector2.one;
                viewport.offsetMin = Vector2.zero;
                viewport.offsetMax = Vector2.zero;

                Image image = viewportObject.GetComponent<Image>();
                image.color = Color.clear;
                image.raycastTarget = true;
            }

            if (content == null)
            {
                GameObject contentObject = new GameObject("Content",
                    typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                contentObject.layer = LayerMask.NameToLayer("UI");
                content = (RectTransform)contentObject.transform;
                content.SetParent(viewport, false);
                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
                content.anchoredPosition = Vector2.zero;
                content.sizeDelta = Vector2.zero;

                VerticalLayoutGroup layout = contentObject.GetComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(2, 2, 2, 2);
                layout.spacing = 2f;
                layout.childAlignment = TextAnchor.UpperLeft;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;

                ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            scrollRect.viewport = viewport;
            scrollRect.content = content;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;
        }
    }
}
