using Gear.Utilities.UI.ImageExtensions;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 渐变描边开关写入 uniform 的用例。
    /// </summary>
    public sealed class ImageExGradientOutlineTests
    {
        [Test]
        public void GradientOutline_WritesMaterialUniform()
        {
            GameObject go = new GameObject("GradientOutline", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(ImageEx));
            try
            {
                ImageEx image = go.GetComponent<ImageEx>();
                image.GradientOutline = true;

                Material baseMat = new Material(Shader.Find("ReunionMovement/UI/ImageEx"));
                try
                {
                    Material modified = image.GetModifiedMaterial(baseMat);
                    Assert.AreEqual(1f, modified.GetFloat("_GradientOutline"), 0.001f);

                    image.GradientOutline = false;
                    Material second = image.GetModifiedMaterial(baseMat);
                    Assert.AreEqual(0f, second.GetFloat("_GradientOutline"), 0.001f);
                }
                finally
                {
                    Object.DestroyImmediate(baseMat);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GradientGlow_WritesMaterialUniform()
        {
            GameObject go = new GameObject("GradientGlow", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(ImageEx));
            try
            {
                ImageEx image = go.GetComponent<ImageEx>();
                image.GradientGlow = true;

                Material baseMat = new Material(Shader.Find("ReunionMovement/UI/ImageEx"));
                try
                {
                    Material modified = image.GetModifiedMaterial(baseMat);
                    Assert.AreEqual(1f, modified.GetFloat("_GradientGlow"), 0.001f);
                }
                finally
                {
                    Object.DestroyImmediate(baseMat);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
