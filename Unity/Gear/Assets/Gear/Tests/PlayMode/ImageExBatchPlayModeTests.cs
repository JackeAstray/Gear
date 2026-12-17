using System.Collections;
using System.Collections.Generic;
using System.IO;
using Gear.Utilities.UI.ImageExtensions;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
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
                        images.Add(CreateTile(root.transform, i, MaterialMode.Pooled));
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

        private const int WarmupFrames = 20;
        private const int CaptureFrames = 60;
        private const int RebuildSamples = 30;

        [System.Serializable]
        private sealed class Capture
        {
            public string mode;
            public int materials;
            public double drawCalls;
            public double batches;
            public double gpuFrameMs;
            public double rebuildMedianMs;
            public double rebuildP95Ms;
            public double rendererRefreshMedianMs;
            public double rendererRefreshP95Ms;
        }

        [System.Serializable]
        private sealed class Comparison
        {
            public string unityVersion;
            public string graphicsDevice;
            public string graphicsApi;
            public int width;
            public int height;
            public int tiles;
            public int framesPerMode;
            public int rebuildsPerMode;
            public Capture[] samples;
        }

        [UnityTest, Category("ProfilerCapture")]
        public IEnumerator CaptureDynamicAndPooledGridCosts()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("ImageEx rendering capture requires a graphics device.");

            const int tileCount = 1000;
            var originalQuality = GearImageExQuality.Current;
            bool profilerWasEnabled = Profiler.enabled;
            var root = new GameObject("ImageEx comparison", typeof(Canvas));
            Object.DontDestroyOnLoad(root);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var images = new List<ImageEx>(tileCount);
            var samples = new List<Capture>();
            try
            {
                Profiler.enabled = true;
                GearImageExQuality.SetMode(GearImageExQuality.Mode.Full);
                for (int i = 0; i < tileCount; i++)
                    images.Add(CreateTile(root.transform, i, MaterialMode.Dynamic));

                // Bracket the grid measurements with an inactive canvas to expose background rendering.
                foreach (string mode in new[] { "Baseline", "Dynamic", "Pooled", "Dynamic", "Baseline" })
                {
                    bool baseline = mode == "Baseline";
                    root.SetActive(!baseline);
                    if (!baseline)
                    {
                        var materialMode = mode == "Pooled" ? MaterialMode.Pooled : MaterialMode.Dynamic;
                        foreach (var image in images) image.MaterialMode = materialMode;
                    }
                    yield return CaptureGrid(mode, images, samples);
                }

                Assert.AreEqual(tileCount, samples[1].materials);
                Assert.AreEqual(1, samples[2].materials);
                Assert.AreEqual(tileCount, samples[3].materials);
                var report = new Comparison
                {
                    unityVersion = Application.unityVersion,
                    graphicsDevice = SystemInfo.graphicsDeviceName,
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                    width = Screen.width,
                    height = Screen.height,
                    tiles = tileCount,
                    framesPerMode = CaptureFrames,
                    rebuildsPerMode = RebuildSamples,
                    samples = samples.ToArray(),
                };
                string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/profiler"));
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "imageex-comparison.json"), JsonUtility.ToJson(report, true));
            }
            finally
            {
                Object.Destroy(root);
                GearImageExQuality.SetMode(originalQuality);
                Profiler.enabled = profilerWasEnabled;
            }
        }

        private static IEnumerator CaptureGrid(string mode, List<ImageEx> images, List<Capture> results)
        {
            for (int i = 0; i < WarmupFrames; i++) yield return null;
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
            bool frameTiming = FrameTimingManager.IsFeatureEnabled();
            var timings = new FrameTiming[1];
            ulong previousTimestamp = 0;
            double drawTotal = 0, batchTotal = 0, gpuTotal = 0;
            int drawSamples = 0, batchSamples = 0, gpuSamples = 0;
            for (int i = 0; i < CaptureFrames; i++)
            {
                if (frameTiming) FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if (draws.Valid && draws.Count > 0) { drawTotal += draws.LastValue; drawSamples++; }
                if (batches.Valid && batches.Count > 0) { batchTotal += batches.LastValue; batchSamples++; }
                if (frameTiming && FrameTimingManager.GetLatestTimings(1, timings) > 0 &&
                    timings[0].frameStartTimestamp != previousTimestamp && timings[0].gpuFrameTime > 0)
                {
                    previousTimestamp = timings[0].frameStartTimestamp;
                    gpuTotal += timings[0].gpuFrameTime;
                    gpuSamples++;
                }
            }

            var result = new Capture
            {
                mode = mode,
                drawCalls = drawSamples == 0 ? -1 : drawTotal / drawSamples,
                batches = batchSamples == 0 ? -1 : batchTotal / batchSamples,
                gpuFrameMs = gpuSamples == 0 ? -1 : gpuTotal / gpuSamples,
                rebuildMedianMs = -1,
                rebuildP95Ms = -1,
                rendererRefreshMedianMs = -1,
                rendererRefreshP95Ms = -1,
            };
            if (mode != "Baseline")
            {
                var materials = new HashSet<Material>();
                foreach (var image in images)
                {
                    var material = image.canvasRenderer.GetMaterial();
                    Assert.IsTrue(material != null && material.shader.isSupported);
                    materials.Add(material);
                }
                result.materials = materials.Count;
                var full = new double[RebuildSamples];
                var refresh = new double[RebuildSamples];
                var timer = new System.Diagnostics.Stopwatch();
                for (int sample = 0; sample < RebuildSamples; sample++)
                {
                    yield return null;
                    full[sample] = MeasureCanvasRefresh(images, timer, fullRebuild: true);
                    yield return null;
                    refresh[sample] = MeasureCanvasRefresh(images, timer, fullRebuild: false);
                }
                (result.rebuildMedianMs, result.rebuildP95Ms) = SummarizeRefresh(full);
                (result.rendererRefreshMedianMs, result.rendererRefreshP95Ms) = SummarizeRefresh(refresh);
            }
            results.Add(result);
        }

        private static double MeasureCanvasRefresh(List<ImageEx> images, System.Diagnostics.Stopwatch timer, bool fullRebuild)
        {
            foreach (var image in images)
            {
                if (fullRebuild) image.SetMaterialDirty();
                else image.RefreshRendererMaterial();
            }
            timer.Restart();
            Canvas.ForceUpdateCanvases();
            timer.Stop();
            return timer.Elapsed.TotalMilliseconds;
        }

        private static (double Median, double P95) SummarizeRefresh(double[] samples)
        {
            System.Array.Sort(samples);
            int middle = samples.Length / 2;
            int p95 = (int)System.Math.Ceiling(samples.Length * 0.95) - 1;
            return ((samples[(samples.Length - 1) / 2] + samples[middle]) / 2, samples[p95]);
        }

        private static ImageEx CreateTile(Transform parent, int index, MaterialMode mode)
        {
            var go = new GameObject("Tile", typeof(RectTransform), typeof(CanvasRenderer));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(6, 6);
            rect.anchoredPosition = new Vector2((index % 40 - 20) * 7, (index / 40 - 12) * 7);
            var image = go.AddComponent<ImageEx>();
            image.MaterialMode = mode;
            image.DrawShape = DrawShape.Rectangle;
            image.raycastTarget = false;
            return image;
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
