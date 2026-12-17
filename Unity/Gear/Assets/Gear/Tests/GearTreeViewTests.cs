using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Gear.Utilities.UI.TreeView;

namespace Gear.Tests
{
    public class GearTreeViewTests
    {
        private GameObject root;
        private GearTreeView tree;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("TreeViewTestRoot", typeof(RectTransform), typeof(GearTreeView));
            ((RectTransform)root.transform).sizeDelta = new Vector2(400f, 500f);
            tree = root.GetComponent<GearTreeView>();
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
        }

        [Test]
        public void SetRoots_BuildsVisibleRootAndExpandsChildren()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            a.Add(b);

            tree.SetRoots(new[] { a });
            Assert.AreEqual(1, tree.VisibleCount);

            tree.Expand("a");
            Assert.AreEqual(2, tree.VisibleCount);
            Assert.IsTrue(tree.IsExpanded("a"));

            tree.Collapse("a");
            Assert.AreEqual(1, tree.VisibleCount);
        }

        [Test]
        public void ExpandTo_ExpandsAncestors()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            var c = new GearTreeNode("c", "C");
            a.Add(b);
            b.Add(c);
            tree.SetRoots(new[] { a });

            Assert.IsTrue(tree.ExpandTo("c"));
            Assert.IsTrue(tree.IsExpanded("a"));
            Assert.IsTrue(tree.IsExpanded("b"));
            Assert.AreEqual(3, tree.VisibleCount);
        }

        [Test]
        public void Select_RaisesEventsAndActivates()
        {
            var a = new GearTreeNode("a", "A");
            tree.SetRoots(new[] { a });
            int selectionChanges = 0;
            int activations = 0;
            tree.SelectionChanged += _ => selectionChanges++;
            tree.NodeActivated += _ => activations++;

            Assert.IsTrue(tree.Select("a"));
            Assert.AreEqual(1, selectionChanges);
            Assert.AreEqual(0, activations);

            Assert.IsTrue(tree.Select("a", true));
            Assert.AreEqual(1, selectionChanges);
            Assert.AreEqual(1, activations);
            Assert.AreSame(a, tree.SelectedNode);
        }

        [Test]
        public void DuplicateIds_AreRejectedBeforeReplacingExistingTree()
        {
            tree.SetRoots(new[] { new GearTreeNode("a", "A") });
            var first = new GearTreeNode("dup", "First");
            var second = new GearTreeNode("dup", "Second");

            Assert.Throws<ArgumentException>(() => tree.SetRoots(new[] { first, second }));
            Assert.IsNotNull(tree.FindNode("a"));
        }

        [Test]
        public void AddChild_RejectsCycle()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            a.Add(b);
            Assert.Throws<ArgumentException>(() => b.Add(a));
        }

        [Test]
        public void SetRoots_PreservesExpandedAndSelectedIds()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            a.Add(b);
            tree.SetRoots(new[] { a });
            tree.Expand("a");
            tree.Select("b");

            var a2 = new GearTreeNode("a", "A2");
            var b2 = new GearTreeNode("b", "B2");
            a2.Add(b2);
            tree.SetRoots(new[] { a2 });

            Assert.IsTrue(tree.IsExpanded("a"));
            Assert.AreEqual("b", tree.SelectedId);
            Assert.AreEqual(2, tree.VisibleCount);
        }

        [Test]
        public void RowPrefab_IsUsedWhenAssigned()
        {
            GearTreeRow prefab = Resources.Load<GearTreeRow>("Prefabs/TreeView/GearTreeRow");
            Assert.IsNotNull(prefab, "GearTreeRow prefab missing");
            tree.RowPrefab = prefab;
            tree.SetRoots(new[] { new GearTreeNode("a", "A") });

            Assert.AreEqual(1, tree.Content.childCount);
            Assert.IsNotNull(tree.Content.GetChild(0).GetComponent<GearTreeRow>());
        }

        [Test]
        public void MultipleSelection_AddsAndTogglesNodes()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            tree.SelectionMode = GearTreeSelectionMode.Multiple;
            tree.SetRoots(new[] { a, b });

            tree.Select("a");
            tree.Select("b", false, true);
            Assert.AreEqual(2, tree.SelectedNodes.Count);
            Assert.IsTrue(tree.IsSelected("a"));
            Assert.IsTrue(tree.IsSelected("b"));

            tree.ToggleSelection("a");
            Assert.AreEqual(1, tree.SelectedNodes.Count);
            Assert.IsFalse(tree.IsSelected("a"));
            Assert.AreSame(b, tree.SelectedNode);
        }

        [Test]
        public void SelectionMode_MultipleToSingle_PreservesPrimaryAndNotifies()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            int changes = 0;
            tree.SelectionChangedAll += _ => changes++;
            tree.SelectionMode = GearTreeSelectionMode.Multiple;
            tree.SetRoots(new[] { a, b });
            tree.Select("a");
            tree.Select("b", false, true);

            tree.SelectionMode = GearTreeSelectionMode.Single;

            Assert.AreSame(b, tree.SelectedNode);
            Assert.AreEqual(1, tree.SelectedNodes.Count);
            CollectionAssert.AreEquivalent(new[] { "b" }, tree.SelectedIds);
            Assert.IsFalse(tree.IsSelected("a"));
            Assert.IsTrue(tree.IsSelected("b"));
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void SingleSelection_AdditiveAndToggleCannotSelectMultipleNodes()
        {
            tree.SetRoots(new[] { new GearTreeNode("a", "A"), new GearTreeNode("b", "B") });
            tree.Select("a");
            tree.Select("b", additive: true);
            CollectionAssert.AreEquivalent(new[] { "b" }, tree.SelectedIds);

            tree.ToggleSelection("a");
            Assert.AreEqual("a", tree.SelectedId);
            CollectionAssert.AreEquivalent(new[] { "a" }, tree.SelectedIds);

            tree.ToggleSelection("a");
            Assert.IsNull(tree.SelectedNode);
            Assert.IsEmpty(tree.SelectedIds);
        }

        [Test]
        public void Filter_ShowsMatchesAndAncestors()
        {
            var rootNode = new GearTreeNode("root", "Root");
            var target = new GearTreeNode("target", "Target Item");
            var other = new GearTreeNode("other", "Other");
            rootNode.Add(target, other);
            tree.SetRoots(new[] { rootNode });

            Assert.AreEqual(1, tree.VisibleCount);
            tree.SetFilter("target");
            Assert.AreEqual(2, tree.VisibleCount);
            Assert.AreEqual("target", tree.Filter);

            tree.ClearFilter();
            Assert.AreEqual(1, tree.VisibleCount);
        }

        [Test]
        public void ExpandAllAndCollapseAll()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            var c = new GearTreeNode("c", "C");
            a.Add(b);
            b.Add(c);
            tree.SetRoots(new[] { a });

            tree.ExpandAll();
            Assert.AreEqual(3, tree.VisibleCount);
            tree.CollapseAll();
            Assert.AreEqual(1, tree.VisibleCount);
        }

        [Test]
        public void FindNode_ReturnsCollapsedNodes()
        {
            var a = new GearTreeNode("a", "A");
            var b = new GearTreeNode("b", "B");
            a.Add(b);
            tree.SetRoots(new[] { a });

            Assert.AreSame(b, tree.FindNode("b"));
            Assert.AreEqual(1, tree.VisibleCount);
        }
    }
}
