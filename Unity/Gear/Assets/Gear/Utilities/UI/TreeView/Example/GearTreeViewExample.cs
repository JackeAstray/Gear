using System.Collections.Generic;
using UnityEngine;
using Gear.Utilities.UI.TreeView;

namespace Gear.Example
{
    /// <summary>新 GearTreeView 的最小示例：构造数据、展开、选中。</summary>
    [AddComponentMenu("Gear/Example/Tree View")]
    public sealed class GearTreeViewExample : MonoBehaviour
    {
        [SerializeField] private GearTreeView tree;

        private void Awake()
        {
            if (tree == null) tree = GetComponent<GearTreeView>();
            Build();
        }

        private void OnEnable()
        {
            if (tree == null) return;
            tree.NodeActivated += OnNodeActivated;
        }

        private void OnDisable()
        {
            if (tree != null) tree.NodeActivated -= OnNodeActivated;
        }

        private void Build()
        {
            if (tree == null) return;

            var scene = new GearTreeNode("scene", "场景");
            var characters = new GearTreeNode("characters", "角色");
            characters.Add(
                new GearTreeNode("characters/hero", "主角"),
                new GearTreeNode("characters/npc", "NPC"));
            var props = new GearTreeNode("props", "道具");
            props.Add(
                new GearTreeNode("props/weapon", "武器"),
                new GearTreeNode("props/consumable", "消耗品"));

            scene.Add(characters, props);
            tree.SetRoots(new List<GearTreeNode> { scene });
            tree.Expand("scene");
            tree.Expand("characters");
            tree.Select("characters/hero");
        }

        private static void OnNodeActivated(GearTreeNode node)
        {
            Debug.Log("TreeView activated: " + node.Id + " / " + node.Label);
        }
    }
}
