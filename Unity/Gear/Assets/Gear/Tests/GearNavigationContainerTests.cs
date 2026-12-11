using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UINavigation = UnityEngine.UI.Navigation;

namespace Gear.Tests
{
    /// <summary>
    /// 导航容器的显式链接/环绕/恢复用例。
    /// </summary>
    public sealed class GearNavigationContainerTests
    {
        private GameObject root;
        private GearNavigationContainer container;
        private Button[] buttons;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Navigation", typeof(RectTransform), typeof(GearNavigationContainer));
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(300f, 300f);

            buttons = new Button[9];
            for (int i = 0; i < 9; i++)
                buttons[i] = CreateButton("Item" + i);

            container = root.GetComponent<GearNavigationContainer>();
            container.Configure(rootRect, 3, true);
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        private Button CreateButton(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                typeof(Button));
            go.transform.SetParent(root.transform, false);
            return go.GetComponent<Button>();
        }

        [Test]
        public void Rebuild_ConnectsRowMajorNeighbors()
        {
            Assert.AreEqual(UINavigation.Mode.Explicit, buttons[1].navigation.mode);
            Assert.AreSame(buttons[1], buttons[0].navigation.selectOnRight);
            Assert.AreSame(buttons[0], buttons[1].navigation.selectOnLeft);
            Assert.AreSame(buttons[7], buttons[1].navigation.selectOnUp);
            Assert.AreSame(buttons[1], buttons[7].navigation.selectOnDown);
            Assert.AreSame(buttons[2], buttons[0].navigation.selectOnLeft);
            Assert.AreSame(buttons[0], buttons[2].navigation.selectOnRight);
            Assert.AreSame(buttons[0], buttons[3].navigation.selectOnUp);
            Assert.AreSame(buttons[0], buttons[6].navigation.selectOnDown);
        }

        [Test]
        public void Rebuild_WithoutWrap_LeavesEdgesNull()
        {
            container.Configure(root.GetComponent<RectTransform>(), 3, false);
            Assert.IsNull(buttons[0].navigation.selectOnUp);
            Assert.IsNull(buttons[0].navigation.selectOnLeft);
            Assert.IsNull(buttons[8].navigation.selectOnDown);
        }

        [Test]
        public void Restore_PutsBackOriginalNavigation()
        {
            Assert.AreEqual(UINavigation.Mode.Explicit, buttons[0].navigation.mode);
            container.Restore();

            Assert.AreEqual(UINavigation.Mode.Automatic, buttons[0].navigation.mode,
                "Restore 应回到 Selectable 默认的 Automatic");
            Assert.IsNull(buttons[0].navigation.selectOnRight);
        }

        [Test]
        public void ColumnsAndWrap_AreExposed()
        {
            Assert.AreEqual(3, container.Columns);
            Assert.IsTrue(container.Wrap);
            Assert.AreEqual(9, container.Items.Count);
        }
    }
}
