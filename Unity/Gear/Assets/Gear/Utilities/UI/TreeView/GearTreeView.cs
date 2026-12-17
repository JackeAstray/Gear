using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.ImageExtensions.Overlays;

namespace Gear.Utilities.UI.TreeView
{
    public enum GearTreeSelectionMode
    {
        Single = 0,
        Multiple = 1,
    }

    /// <summary>
    /// 数据驱动的树视图：固定行高、扁平化可见列表、池化行对象。
    /// 支持单选/多选、搜索过滤、全部展开/折叠、右键与双击事件。
    /// 行模板和 ScrollRect 都可以放在 prefab 里，运行时只负责填充数据。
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
        [SerializeField] private GearTreeSelectionMode selectionMode = GearTreeSelectionMode.Single;
        [SerializeField] private bool buildUIWhenMissing = true;

        private readonly List<GearTreeNode> roots = new List<GearTreeNode>();
        private readonly Dictionary<string, GearTreeNode> index = new Dictionary<string, GearTreeNode>();
        private readonly HashSet<string> expanded = new HashSet<string>();
        private readonly List<RowEntry> visible = new List<RowEntry>();
        private readonly List<GearTreeRow> rows = new List<GearTreeRow>();
        private readonly HashSet<string> selectedIds = new HashSet<string>();
        private readonly List<GearTreeNode> selectedNodes = new List<GearTreeNode>();
        private readonly HashSet<string> filteredIds = new HashSet<string>();
        private string filterQuery = string.Empty;

        private struct RowEntry
        {
            public GearTreeNode node;
            public int depth;
        }

        public GearTreeNode SelectedNode { get; private set; }
        public string SelectedId => SelectedNode != null ? SelectedNode.Id : null;
        public IReadOnlyList<GearTreeNode> SelectedNodes => selectedNodes;
        public IReadOnlyCollection<string> SelectedIds => selectedIds;
        public int VisibleCount => visible.Count;
        public RectTransform Content => content;
        public ScrollRect ScrollRect => scrollRect;
        public string Filter => filterQuery;
        public bool HasFilter => !string.IsNullOrEmpty(filterQuery);

        public GearTreeSelectionMode SelectionMode
        {
            get => selectionMode;
            set
            {
                if (selectionMode == value) return;
                selectionMode = value;
                if (value != GearTreeSelectionMode.Single || selectedNodes.Count <= 1) return;

                GearTreeNode primary = SelectedNode;
                selectedIds.Clear();
                selectedNodes.Clear();
                if (primary != null)
                {
                    selectedIds.Add(primary.Id);
                    selectedNodes.Add(primary);
                }
                UpdateSelection();
                NotifySelection();
            }
        }

        /// <summary>行模板；为 null 时使用内置运行时行（仅作为兜底）。</summary>
        public GearTreeRow RowPrefab
        {
            get => rowPrefab;
            set => rowPrefab = value;
        }

        public event Action<GearTreeNode> SelectionChanged;
        public event Action<IReadOnlyList<GearTreeNode>> SelectionChangedAll;
        public event Action<GearTreeNode> NodeActivated;
        public event Action<GearTreeNode, Vector2> NodeContextClicked;
        public event Action<GearTreeNode> NodeDoubleClicked;
        public event Action<GearTreeNode, bool> ExpandedChanged;
        public event Action<string> FilterChanged;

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

            var previousSelection = new List<GearTreeNode>(selectedNodes);
            string primaryId = SelectedId;

            roots.Clear();
            roots.AddRange(newRoots);
            index.Clear();
            foreach (var pair in newIndex) index.Add(pair.Key, pair.Value);

            expanded.RemoveWhere(id => !index.ContainsKey(id));

            selectedIds.Clear();
            selectedNodes.Clear();
            for (int i = 0; i < previousSelection.Count; i++)
            {
                GearTreeNode previous = previousSelection[i];
                if (previous == null || !index.TryGetValue(previous.Id, out GearTreeNode node)) continue;
                if (selectedIds.Add(node.Id)) selectedNodes.Add(node);
            }

            if (!string.IsNullOrEmpty(primaryId) && index.TryGetValue(primaryId, out GearTreeNode primary))
                SelectedNode = primary;
            else
                SelectedNode = selectedNodes.Count > 0 ? selectedNodes[selectedNodes.Count - 1] : null;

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

        public bool IsSelected(string id) => id != null && selectedIds.Contains(id);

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

        /// <summary>展开所有有子节点的节点。</summary>
        public void ExpandAll()
        {
            expanded.Clear();
            for (int i = 0; i < roots.Count; i++) ExpandAllRecursive(roots[i]);
            Rebuild();
        }

        private void ExpandAllRecursive(GearTreeNode node)
        {
            if (node == null) return;
            if (node.HasChildren) expanded.Add(node.Id);
            for (int i = 0; i < node.Children.Count; i++) ExpandAllRecursive(node.Children[i]);
        }

        /// <summary>折叠所有节点。</summary>
        public void CollapseAll()
        {
            expanded.Clear();
            Rebuild();
        }

        /// <summary>选中节点；activate=true 时额外触发 NodeActivated。</summary>
        public bool Select(string id, bool activate = false, bool additive = false)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;

            bool setChanged = false;
            // 单选约束适用于所有调用者，包括传入 additive 的代码。
            if (selectionMode == GearTreeSelectionMode.Single)
            {
                if (selectedIds.Count != 1 || !selectedIds.Contains(id))
                {
                    selectedIds.Clear();
                    selectedNodes.Clear();
                    setChanged = true;
                }
            }

            if (selectedIds.Add(id))
            {
                selectedNodes.Add(node);
                setChanged = true;
            }

            bool primaryChanged = !ReferenceEquals(SelectedNode, node);
            SelectedNode = node;
            UpdateSelection();
            if (setChanged || primaryChanged) NotifySelection();
            if (activate) NodeActivated?.Invoke(node);
            return true;
        }

        /// <summary>切换指定节点；单选模式下，选中新节点会替换原选中项。</summary>
        public bool ToggleSelection(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;
            if (selectionMode == GearTreeSelectionMode.Single && !selectedIds.Contains(id))
                return Select(id);

            if (selectedIds.Remove(id))
            {
                selectedNodes.RemoveAll(item => ReferenceEquals(item, node));
                if (ReferenceEquals(SelectedNode, node))
                    SelectedNode = selectedNodes.Count > 0 ? selectedNodes[selectedNodes.Count - 1] : null;
            }
            else
            {
                selectedIds.Add(id);
                selectedNodes.Add(node);
                SelectedNode = node;
            }

            UpdateSelection();
            NotifySelection();
            return true;
        }

        public void ClearSelection()
        {
            if (selectedIds.Count == 0 && SelectedNode == null) return;
            selectedIds.Clear();
            selectedNodes.Clear();
            SelectedNode = null;
            UpdateSelection();
            NotifySelection();
        }

        private void NotifySelection()
        {
            SelectionChanged?.Invoke(SelectedNode);
            SelectionChangedAll?.Invoke(selectedNodes);
        }

        public bool Activate(string id)
        {
            GearTreeNode node = FindNode(id);
            if (node == null) return false;
            NodeActivated?.Invoke(node);
            return true;
        }

        /// <summary>设置搜索过滤；匹配节点及其祖先、后代都会显示，并自动展开。</summary>
        public bool SetFilter(string query)
        {
            query = string.IsNullOrEmpty(query) ? string.Empty : query.Trim();
            if (string.Equals(filterQuery, query, StringComparison.Ordinal)) return false;

            filterQuery = query;
            Rebuild();
            FilterChanged?.Invoke(filterQuery);
            return true;
        }

        public void ClearFilter() => SetFilter(string.Empty);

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
            selectedIds.Clear();
            selectedNodes.Clear();
            filteredIds.Clear();
            filterQuery = string.Empty;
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
            BuildFilter();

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
                    HasFilter || (entry.node != null && expanded.Contains(entry.node.Id)),
                    entry.node != null && selectedIds.Contains(entry.node.Id));
            }
        }

        private void BuildFilter()
        {
            filteredIds.Clear();
            if (!HasFilter) return;
            for (int i = 0; i < roots.Count; i++) CollectFiltered(roots[i]);
        }

        private bool CollectFiltered(GearTreeNode node)
        {
            if (node == null) return false;

            bool selfMatch = node.Label != null &&
                node.Label.IndexOf(filterQuery, StringComparison.OrdinalIgnoreCase) >= 0;
            bool childMatch = false;
            for (int i = 0; i < node.Children.Count; i++)
            {
                if (CollectFiltered(node.Children[i])) childMatch = true;
            }

            if (selfMatch)
            {
                AddSubtree(node);
                return true;
            }

            if (childMatch) filteredIds.Add(node.Id);
            return childMatch;
        }

        private void AddSubtree(GearTreeNode node)
        {
            if (node == null) return;
            filteredIds.Add(node.Id);
            for (int i = 0; i < node.Children.Count; i++) AddSubtree(node.Children[i]);
        }

        private void Flatten(GearTreeNode node, int depth)
        {
            if (node == null) return;
            if (HasFilter && !filteredIds.Contains(node.Id)) return;

            visible.Add(new RowEntry { node = node, depth = depth });
            if (!HasFilter && !expanded.Contains(node.Id)) return;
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
                    row.SetSelected(row.Node != null && selectedIds.Contains(row.Node.Id));
            }
        }

        internal void RaiseContextClicked(GearTreeNode node, Vector2 position)
        {
            NodeContextClicked?.Invoke(node, position);
        }

        internal void RaiseDoubleClicked(GearTreeNode node)
        {
            NodeDoubleClicked?.Invoke(node);
        }

        private void EnsureUI()
        {
            if (scrollRect != null && viewport != null && content != null) return;
            if (!buildUIWhenMissing) return;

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
