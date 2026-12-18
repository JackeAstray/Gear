using System.Collections;
using Gear.UI.Showcase;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Gear.Tests.PlayMode
{
    public sealed class InventorySamplePlayModeTests
    {
        [UnityTest]
        public IEnumerator Sorting_CapturesFixedWorkloadAndRetainsEveryCell()
        {
            var prefab = Resources.Load<GameObject>("Prefabs/UIs/InventorySampleUIPlane");
            Assert.IsNotNull(prefab);
            var instance = Object.Instantiate(prefab);
            try
            {
                instance.GetComponent<InventorySampleUIPlane>().OnInit();
                var content = instance.transform.Find("Panel/Content");
                var grid = content.Find("Grid");
                var sort = content.Find("Sort").GetComponent<Button>();
                Assert.AreEqual(24, grid.childCount);
                var cells = new System.Collections.Generic.HashSet<int>();
                foreach (Transform cell in grid) cells.Add(cell.GetInstanceID());

                const int iterations = 100;
                for (int i = 0; i < 5; i++) sort.onClick.Invoke();
                yield return null;

                long allocated = System.GC.GetAllocatedBytesForCurrentThread();
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; i++) sort.onClick.Invoke();
                long elapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                long allocatedBytes = System.GC.GetAllocatedBytesForCurrentThread() - allocated;

                Assert.AreEqual(24, grid.childCount);
                foreach (Transform cell in grid) Assert.IsTrue(cells.Remove(cell.GetInstanceID()));
                Assert.IsEmpty(cells);
                double totalMs = elapsedTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log(System.FormattableString.Invariant(
                    $"InventorySort workload={iterations} cells=24 totalMs={totalMs:F3} totalAllocatedBytes={allocatedBytes}"));
            }
            finally
            {
                Object.Destroy(instance);
            }
        }

        [UnityTest]
        public IEnumerator Sorting_ReusesCellsAndPreservesSelectionAndListeners()
        {
            var prefab = Resources.Load<GameObject>("Prefabs/UIs/InventorySampleUIPlane");
            Assert.IsNotNull(prefab);
            var instance = Object.Instantiate(prefab);
            try
            {
                var content = instance.transform.Find("Panel/Content");
                var grid = content.Find("Grid");
                var sort = content.Find("Sort").GetComponent<Button>();
                var detail = content.Find("Detail/Name").GetComponent<TextMeshProUGUI>();
                int sortClicks = 0;
                sort.onClick.AddListener(() => sortClicks++);
                instance.GetComponent<InventorySampleUIPlane>().OnInit();
                Assert.AreEqual(24, grid.childCount);
                var sword = grid.Find("Iron Sword");
                var frost = grid.Find("Frost Blade");
                Assert.IsNotNull(sword);
                Assert.AreEqual(0, sword.GetSiblingIndex());
                sword.GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual("Iron Sword", detail.text);

                sort.onClick.Invoke();
                sort.onClick.Invoke();

                Assert.AreEqual(2, sortClicks);
                Assert.AreEqual(24, grid.childCount);
                Assert.AreEqual("Ancient Key", grid.GetChild(0).name);
                Assert.AreEqual("Ember Dust", grid.GetChild(1).name);
                Assert.AreSame(sword, grid.Find("Iron Sword"));
                Assert.Greater(sword.GetSiblingIndex(), 0);
                Assert.AreEqual("Iron Sword", detail.text);
                frost.GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual("Frost Blade", detail.text);
                yield return null;
                Assert.AreEqual(24, grid.childCount);
            }
            finally
            {
                Object.Destroy(instance);
            }
        }
    }
}
