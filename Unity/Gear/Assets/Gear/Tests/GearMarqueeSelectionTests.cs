using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Tests
{
    /// <summary>
    /// 框选范围/候选/追加选择用例。
    /// </summary>
    public sealed class GearMarqueeSelectionTests
    {
        private GameObject root;
        private RectTransform area;
        private RectTransform itemsRoot;
        private GearMarqueeSelection marquee;
        private Button itemA;
        private Button itemB;
        private Button itemC;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Marquee", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                typeof(GearMarqueeSelection));
            area = root.GetComponent<RectTransform>();
            area.sizeDelta = new Vector2(400f, 400f);

            itemsRoot = new GameObject("Items", typeof(RectTransform)).GetComponent<RectTransform>();
            itemsRoot.SetParent(root.transform, false);
            itemsRoot.sizeDelta = new Vector2(400f, 400f);

            itemA = CreateItem("A", new Vector2(-100f, 100f));
            itemB = CreateItem("B", new Vector2(100f, 100f));
            itemC = CreateItem("C", new Vector2(0f, -100f));

            marquee = root.GetComponent<GearMarqueeSelection>();
            marquee.Configure(area, itemsRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        private Button CreateItem(string name, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                typeof(Button));
            go.transform.SetParent(itemsRoot, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(60f, 60f);
            rect.anchoredPosition = position;
            return go.GetComponent<Button>();
        }

        [Test]
        public void SelectRect_CollectsIntersectingItems()
        {
            marquee.SelectRect(new Rect(-160f, 50f, 100f, 100f), false);

            Assert.AreEqual(1, marquee.SelectionCount);
            Assert.AreEqual("A", marquee.Selection[0].name);
        }

        [Test]
        public void SelectRect_PreservesWhenAdditive()
        {
            marquee.SelectRect(new Rect(-160f, 50f, 100f, 100f), false);
            marquee.Additive = true;
            marquee.SelectRect(new Rect(50f, 50f, 100f, 100f), true);

            Assert.AreEqual(2, marquee.SelectionCount);
        }

        [Test]
        public void SelectRect_ReplacesWhenNotAdditive()
        {
            marquee.SelectRect(new Rect(-160f, 50f, 100f, 100f), false);
            marquee.SelectRect(new Rect(-40f, -160f, 100f, 100f), false);

            Assert.AreEqual(1, marquee.SelectionCount);
            Assert.AreEqual("C", marquee.Selection[0].name);
        }

        [Test]
        public void ClearSelection_EmptiesList()
        {
            marquee.SelectRect(new Rect(-200f, -200f, 400f, 400f), false);
            Assert.AreEqual(3, marquee.SelectionCount);

            marquee.ClearSelection();
            Assert.AreEqual(0, marquee.SelectionCount);
        }

        [Test]
        public void RefreshCandidates_ExcludesNonInteractable()
        {
            itemB.interactable = false;
            marquee.RefreshCandidates();
            marquee.SelectRect(new Rect(-200f, -200f, 400f, 400f), false);

            Assert.AreEqual(2, marquee.SelectionCount);
        }
    }
}
