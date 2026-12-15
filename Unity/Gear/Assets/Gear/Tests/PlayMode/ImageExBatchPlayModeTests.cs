using System.Collections;
using System.Collections.Generic;
using Gear.Utilities.UI.ImageExtensions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gear.Tests.PlayMode
{
    public class ImageExBatchPlayModeTests
    {
        [UnityTest]
        public IEnumerator CulledDash_AdvancesPhaseWithoutWritingUntilVisible()
        {
            var tile = new GameObject("Animated tile", typeof(RectTransform), typeof(CanvasRenderer), typeof(ImageEx));
            Object.DontDestroyOnLoad(tile);
            try
            {
                var image = tile.GetComponent<ImageEx>();
                image.EnableDashedOutline = 1;
                var dash = tile.AddComponent<ImageExDashCrawler>();
                dash.SkipCulledWrites = true;
                image.canvasRenderer.cull = true;
                float initial = image.CustomTime;
                yield return null;
                yield return null;
                Assert.Greater(dash.Phase, 0f);
                Assert.AreEqual(initial, image.CustomTime);
                image.canvasRenderer.cull = false;
                yield return null;
                Assert.AreEqual(dash.Phase, image.CustomTime);
            }
            finally { Object.Destroy(tile); }
        }

        [UnityTest]
        public IEnumerator PooledGrid_SharesRenderedMaterialAcrossQualityModes()
        {
            var original = GearImageExQuality.Current;
            var root = new GameObject("ImageEx batch test", typeof(Canvas));
            Object.DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var images = new List<ImageEx>(1000);
            try
            {
                foreach (int count in new[] { 100, 500, 1000 })
                {
                    for (int i = images.Count; i < count; i++)
                    {
                        var go = new GameObject("Tile", typeof(RectTransform), typeof(CanvasRenderer));
                        var rect = (RectTransform)go.transform;
                        rect.SetParent(root.transform, false);
                        rect.sizeDelta = new Vector2(6, 6);
                        rect.anchoredPosition = new Vector2((i % 40 - 20) * 7, (i / 40 - 12) * 7);
                        var image = go.AddComponent<ImageEx>();
                        image.MaterialMode = MaterialMode.Pooled;
                        image.DrawShape = DrawShape.Rectangle;
                        image.raycastTarget = false;
                        images.Add(image);
                    }
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    AssertShared(images);
                }

                foreach (var quality in new[] { GearImageExQuality.Mode.Lite, GearImageExQuality.Mode.Standard, GearImageExQuality.Mode.Full })
                {
                    GearImageExQuality.SetMode(quality);
                    yield return null;
                    Assert.AreEqual(quality == GearImageExQuality.Mode.Lite, Shader.IsKeywordEnabled(GearImageExQuality.LiteKeyword));
                    Assert.AreEqual(quality == GearImageExQuality.Mode.Standard, Shader.IsKeywordEnabled(GearImageExQuality.StandardKeyword));
                    AssertShared(images);
                }
                images[0].OutlineWidth = 1f;
                Canvas.ForceUpdateCanvases();
                Assert.AreNotSame(images[0].canvasRenderer.GetMaterial(), images[1].canvasRenderer.GetMaterial());
                images[0].OutlineWidth = images[1].OutlineWidth;
                Canvas.ForceUpdateCanvases();
                AssertShared(images);
            }
            finally
            {
                GearImageExQuality.SetMode(original);
                Object.Destroy(root);
            }
        }

        private static void AssertShared(List<ImageEx> images)
        {
            var expected = images[0].canvasRenderer.GetMaterial();
            Assert.IsTrue(expected != null && expected.shader.isSupported);
            Assert.AreEqual("ImageEx Pooled", expected.name);
            foreach (var image in images) Assert.AreSame(expected, image.canvasRenderer.GetMaterial());
        }
    }
}
