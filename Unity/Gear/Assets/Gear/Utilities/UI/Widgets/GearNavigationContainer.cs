using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UINavigation = UnityEngine.UI.Navigation;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 导航容器：把一组 <see cref="Selectable"/> 按“行优先顺序 + 列数”连成显式导航图，
    /// 支持边缘环绕；不接管输入，只改 UGUI 的 Navigation 链接。
    /// <para>
    /// 与 <c>UIInputSystem</c> 的分工：输入系统负责派发方向/确认；本组件负责“谁接谁”。
    /// 子项必须是行优先排列（第一行从左到右，再第二行），或由业务层保证列表顺序。
    /// </para>
    /// </summary>
    [AddComponentMenu("UI/Gear/Navigation Container")]
    [DisallowMultipleComponent]
    public sealed class GearNavigationContainer : MonoBehaviour
    {
        [SerializeField, Tooltip("候选项根节点；为空时使用自身")] private RectTransform itemsRoot;
        [SerializeField, Min(1), Tooltip("每行/每列的项数；1 表示纵向列表")] private int columns = 1;
        [SerializeField, Tooltip("边缘是否环绕")] private bool wrap = true;
        [SerializeField, Tooltip("OnEnable 时自动重建")] private bool applyOnEnable = true;
        [SerializeField, Tooltip("OnDisable 时恢复原来的 Navigation")] private bool restoreOnDisable = true;
        [SerializeField, Tooltip("可选默认选中项")] private Selectable defaultSelection;

        private readonly List<Selectable> items = new List<Selectable>();
        private readonly Dictionary<Selectable, UINavigation> original = new Dictionary<Selectable, UINavigation>();
        private bool captured;

        public IReadOnlyList<Selectable> Items => items;
        public int Columns => columns;
        public bool Wrap => wrap;

        private void OnEnable()
        {
            if (applyOnEnable) Rebuild();
        }

        private void OnDisable()
        {
            if (restoreOnDisable) Restore();
        }

        /// <summary>运行时/测试配置。</summary>
        public void Configure(RectTransform root, int itemColumns, bool wrapAround)
        {
            itemsRoot = root;
            columns = Mathf.Max(1, itemColumns);
            wrap = wrapAround;
            Rebuild();
        }

        /// <summary>收集子项并按位置顺序连成显式导航。</summary>
        public void Rebuild()
        {
            CaptureOriginal();
            CollectItems();
            if (items.Count == 0) return;

            int columnCount = Mathf.Max(1, columns);
            for (int i = 0; i < items.Count; i++)
            {
                Selectable item = items[i];
                if (item == null) continue;

                int row = i / columnCount;
                int col = i % columnCount;
                int rowStart = row * columnCount;
                int rowEnd = Mathf.Min(rowStart + columnCount, items.Count) - 1;

                Selectable up = i - columnCount >= 0
                    ? items[i - columnCount]
                    : (wrap ? FindInColumn(columnCount, col) : null);

                Selectable down = i + columnCount < items.Count
                    ? items[i + columnCount]
                    : (wrap && col < items.Count ? items[col] : null);

                Selectable left = col > 0
                    ? items[i - 1]
                    : (wrap && rowEnd != rowStart ? items[rowEnd] : null);

                Selectable right = col < columnCount - 1 && i + 1 < items.Count
                    ? items[i + 1]
                    : (wrap && rowEnd != rowStart ? items[rowStart] : null);

                UINavigation navigation = new UINavigation
                {
                    mode = UINavigation.Mode.Explicit,
                    selectOnUp = up,
                    selectOnDown = down,
                    selectOnLeft = left,
                    selectOnRight = right,
                };
                item.navigation = navigation;
            }

            if (defaultSelection != null && EventSystemCurrentExists())
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(defaultSelection.gameObject);
        }

        /// <summary>恢复重建前的 Navigation。</summary>
        public void Restore()
        {
            foreach (KeyValuePair<Selectable, UINavigation> pair in original)
            {
                if (pair.Key != null) pair.Key.navigation = pair.Value;
            }

            original.Clear();
            captured = false;
        }

        private void CollectItems()
        {
            items.Clear();
            RectTransform root = itemsRoot != null ? itemsRoot : (RectTransform)transform;
            if (root == null) return;

            Selectable[] found = root.GetComponentsInChildren<Selectable>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].IsInteractable()) items.Add(found[i]);
            }
        }

        private void CaptureOriginal()
        {
            RectTransform root = itemsRoot != null ? itemsRoot : (RectTransform)transform;
            if (root != null)
            {
                Selectable[] found = root.GetComponentsInChildren<Selectable>(true);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null && !original.ContainsKey(found[i]))
                        original[found[i]] = found[i].navigation;
                }
            }

            captured = true;
        }

        /// <summary>同列最后一个存在项；用于首行向上环绕。</summary>
        private Selectable FindInColumn(int columnCount, int col)
        {
            for (int index = items.Count - 1; index >= 0; index--)
            {
                if (index % columnCount == col) return items[index];
            }

            return null;
        }

        private static bool EventSystemCurrentExists()
        {
            return UnityEngine.EventSystems.EventSystem.current != null;
        }
    }
}
