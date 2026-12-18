using System.Collections;
using Gear.Utilities.UI.Navigation;
using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Gear.Tests.PlayMode
{
    public sealed class ShowcasePanelPlayModeTests
    {
        [UnityTest]
        public IEnumerator Buttons_PreserveExternalListenersAndRespectEnableAndReconfigure()
        {
            var root = new GameObject("Showcase", typeof(RectTransform), typeof(GearPageView), typeof(GearShowcasePanel));
            try
            {
                var panel = root.GetComponent<GearShowcasePanel>();
                var view = root.GetComponent<GearPageView>();
                var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
                content.SetParent(root.transform, false);
                var pages = new RectTransform[3];
                for (int i = 0; i < pages.Length; i++)
                {
                    pages[i] = new GameObject("Page " + i, typeof(RectTransform)).GetComponent<RectTransform>();
                    pages[i].SetParent(content, false);
                }
                view.Configure(root.GetComponent<RectTransform>(), content, pages);
                var items = new GearShowcasePanel.Item[3];
                var oldButton = new GameObject("OldButton", typeof(Button)).GetComponent<Button>();
                oldButton.transform.SetParent(root.transform, false);
                var nextButton = new GameObject("NextButton", typeof(Button)).GetComponent<Button>();
                nextButton.transform.SetParent(root.transform, false);
                int externalCalls = 0;
                int pageChanges = 0;
                oldButton.onClick.AddListener(() => externalCalls++);
                panel.OnPageChanged.AddListener(_ => pageChanges++);

                panel.Configure(view, null, null, null, null, items, new[] { null, oldButton });
                oldButton.onClick.Invoke();
                Assert.AreEqual(1, panel.CurrentIndex);

                panel.GoTo(0);
                panel.enabled = false;
                oldButton.onClick.Invoke();
                Assert.AreEqual(0, panel.CurrentIndex);
                panel.enabled = true;
                panel.enabled = false;
                panel.enabled = true;
                oldButton.onClick.Invoke();
                Assert.AreEqual(1, panel.CurrentIndex);
                Assert.AreEqual(3, pageChanges);

                panel.Configure(view, null, null, null, null, items, new[] { null, null, nextButton });
                panel.GoTo(0);
                oldButton.onClick.Invoke();
                Assert.AreEqual(0, panel.CurrentIndex);
                Assert.AreEqual(4, externalCalls);
                nextButton.onClick.Invoke();
                Assert.AreEqual(2, panel.CurrentIndex);
                Assert.AreEqual(5, pageChanges);
                yield return null;
            }
            finally
            {
                Object.Destroy(root);
            }
        }
    }
}
