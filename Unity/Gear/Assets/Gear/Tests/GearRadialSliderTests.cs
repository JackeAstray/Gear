using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 环形滑杆的角度/数值/填充映射用例。
    /// </summary>
    public sealed class GearRadialSliderTests
    {
        private GameObject root;
        private GearRadialSlider slider;
        private ImageEx fill;
        private RectTransform handle;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("RadialSlider", typeof(RectTransform), typeof(GearRadialSlider));
            RectTransform track = root.GetComponent<RectTransform>();
            track.sizeDelta = new Vector2(200f, 200f);

            var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(ImageEx));
            fillObject.transform.SetParent(root.transform, false);
            fill = fillObject.GetComponent<ImageEx>();

            var handleObject = new GameObject("Handle", typeof(RectTransform));
            handleObject.transform.SetParent(root.transform, false);
            handle = handleObject.GetComponent<RectTransform>();

            slider = root.GetComponent<GearRadialSlider>();
            slider.Configure(track, fill, handle);
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        [Test]
        public void Clockwise_TopIsZeroRightIsQuarter()
        {
            Assert.AreEqual(0f, slider.NormalizedFromAngle(90f), 0.0001f);
            Assert.AreEqual(0.25f, slider.NormalizedFromAngle(0f), 0.0001f);
        }

        [Test]
        public void SetNormalized_WritesFillClipAndHandle()
        {
            slider.SetNormalized(0.25f);

            Assert.AreEqual(ImageEx.ClipMode.Radial, fill.Clip);
            Assert.AreEqual(0.25f, fill.ClipAmount, 0.0001f);
            Assert.AreEqual(180f, fill.ClipAngleOffset, 0.001f);
            Assert.IsTrue(fill.ClipReverse);

            Assert.AreEqual(100f, handle.anchoredPosition.x, 0.5f);
            Assert.AreEqual(0f, handle.anchoredPosition.y, 0.5f);
        }

        [Test]
        public void CounterClockwise_RightIsThreeQuarters()
        {
            slider.Clockwise = false;

            Assert.AreEqual(0.75f, slider.NormalizedFromAngle(0f), 0.0001f);
            Assert.AreEqual(180f, slider.AngleForNormalized(0.25f), 0.001f);
        }

        [Test]
        public void StepQuantizesAndRangeClamps()
        {
            slider.SetLimits(0f, 100f);
            slider.Step = 10f;
            slider.SetValue(47f);
            Assert.AreEqual(50f, slider.Value, 0.001f);

            slider.SetValue(200f);
            Assert.AreEqual(100f, slider.Value, 0.001f);
        }

        [Test]
        public void ClipAngleOffset_WritesTurnsUniform()
        {
            fill.Clip = ImageEx.ClipMode.Radial;
            fill.ClipAngleOffset = 180f;

            Material baseMat = new Material(Shader.Find("ReunionMovement/UI/ImageEx"));
            try
            {
                Material modified = fill.GetModifiedMaterial(baseMat);
                Assert.AreEqual(0.5f, modified.GetFloat("_ClipAngleOffset"), 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(baseMat);
            }
        }
    }
}
