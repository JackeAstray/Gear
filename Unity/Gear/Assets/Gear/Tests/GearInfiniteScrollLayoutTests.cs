using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 无限回收布局的首尾换位/位置补偿用例。
    /// </summary>
    public sealed class GearInfiniteScrollLayoutTests
    {
        private GameObject root;
        private RectTransform content;
        private GearInfiniteScrollLayout layout;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("InfiniteScroll", typeof(RectTransform), typeof(GearInfiniteScrollLayout));
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(300f, 200f);

            content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(root.transform, false);
            content.sizeDelta = new Vector2(300f, 200f);

            layout = root.GetComponent<GearInfiniteScrollLayout>();
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        private void CreateItems(Vector2 size)
        {
            for (int i = 0; i < 3; i++)
            {
                var item = new GameObject(((char)('A' + i)).ToString(), typeof(RectTransform));
                item.transform.SetParent(content, false);
                RectTransform rect = item.GetComponent<RectTransform>();
                rect.sizeDelta = size;
            }
        }

        [Test]
        public void Rebuild_UsesFirstChildExtent()
        {
            CreateItems(new Vector2(100f, 50f));
            layout.Configure(content, true, 10f);

            Assert.AreEqual(110f, layout.ItemExtent, 0.001f);
            Assert.AreEqual(3, layout.ItemCount);
        }

        [Test]
        public void Recenter_HorizontalMovesFirstToLastAndCompensates()
        {
            CreateItems(new Vector2(100f, 50f));
            layout.Configure(content, true, 0f);
            content.anchoredPosition = new Vector2(-120f, 0f);

            bool moved = layout.Recenter();

            Assert.IsTrue(moved);
            Assert.AreEqual("A", content.GetChild(2).name);
            Assert.AreEqual(-20f, content.anchoredPosition.x, 0.001f);
        }

        [Test]
        public void Recenter_VerticalMovesFirstToLastAndCompensates()
        {
            CreateItems(new Vector2(50f, 100f));
            layout.Configure(content, false, 0f);
            content.anchoredPosition = new Vector2(0f, -120f);

            bool moved = layout.Recenter();

            Assert.IsTrue(moved);
            Assert.AreEqual("A", content.GetChild(2).name);
            Assert.AreEqual(-20f, content.anchoredPosition.y, 0.001f);
        }

        [Test]
        public void Recenter_WithinExtentDoesNotMove()
        {
            CreateItems(new Vector2(100f, 50f));
            layout.Configure(content, true, 0f);
            content.anchoredPosition = new Vector2(-50f, 0f);

            bool moved = layout.Recenter();

            Assert.IsFalse(moved);
            Assert.AreEqual("A", content.GetChild(0).name);
        }

        [Test]
        public void Recenter_ZeroExtentDoesNotMove()
        {
            CreateItems(Vector2.zero);
            layout.Configure(content, true, 0f);
            content.anchoredPosition = new Vector2(-120f, 0f);

            Assert.IsFalse(layout.Recenter());
            Assert.AreEqual("A", content.GetChild(0).name);
        }
    }
}
