using System;
using System.Collections.Generic;

namespace Gear.Utilities.UI.TreeView
{
    /// <summary>
    /// 新 TreeView 的数据节点：ID 稳定、父子关系受控、子节点只读暴露。
    /// 展开/选中状态由 <see cref="GearTreeView"/> 持有，不污染业务数据。
    /// </summary>
    public sealed class GearTreeNode
    {
        private readonly List<GearTreeNode> children = new List<GearTreeNode>();
        private GearTreeNode parent;

        public GearTreeNode(string id, string label, object payload = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Tree node id is required.", nameof(id));

            Id = id;
            Label = string.IsNullOrEmpty(label) ? id : label;
            Payload = payload;
        }

        /// <summary>稳定唯一 ID；同一棵树内不可重复。</summary>
        public string Id { get; }

        public string Label { get; set; }

        /// <summary>业务对象；由调用方自行解释。</summary>
        public object Payload { get; set; }

        /// <summary>可选节点图标；为 null 时只显示文本。</summary>
        public UnityEngine.Sprite Icon { get; set; }

        public GearTreeNode Parent => parent;
        public IReadOnlyList<GearTreeNode> Children => children;
        public bool HasChildren => children.Count > 0;

        /// <summary>添加子节点。会从旧父节点移除，并拒绝自环/祖先环。</summary>
        public GearTreeNode AddChild(GearTreeNode child)
        {
            if (child == null) throw new ArgumentNullException(nameof(child));
            if (ReferenceEquals(child, this)) throw new ArgumentException("A node cannot be its own child.", nameof(child));
            if (child.IsAncestorOf(this)) throw new ArgumentException("Adding this child would create a cycle.", nameof(child));

            if (ReferenceEquals(child.parent, this))
                return this;

            child.parent?.RemoveChild(child);
            child.parent = this;
            children.Add(child);
            return this;
        }

        public GearTreeNode Add(params GearTreeNode[] items)
        {
            if (items == null) return this;
            for (int i = 0; i < items.Length; i++) AddChild(items[i]);
            return this;
        }

        public bool RemoveChild(GearTreeNode child)
        {
            if (child == null) return false;
            int index = children.IndexOf(child);
            if (index < 0) return false;

            children.RemoveAt(index);
            if (ReferenceEquals(child.parent, this)) child.parent = null;
            return true;
        }

        public void ClearChildren()
        {
            for (int i = 0; i < children.Count; i++)
            {
                if (ReferenceEquals(children[i].parent, this)) children[i].parent = null;
            }
            children.Clear();
        }

        public bool IsAncestorOf(GearTreeNode node)
        {
            GearTreeNode current = node;
            while (current != null)
            {
                if (ReferenceEquals(current, this)) return true;
                current = current.parent;
            }
            return false;
        }

        public GearTreeNode FindById(string id)
        {
            if (id == null) return null;
            if (Id == id) return this;
            for (int i = 0; i < children.Count; i++)
            {
                GearTreeNode found = children[i].FindById(id);
                if (found != null) return found;
            }
            return null;
        }

        public T GetPayload<T>()
        {
            return Payload is T value ? value : default;
        }

        public bool TryGetPayload<T>(out T value)
        {
            if (Payload is T typed)
            {
                value = typed;
                return true;
            }
            value = default;
            return false;
        }
    }
}
