using NUnit.Framework;
using UnityEngine;
using Gear.Utilities.UI.ImageExtensions;

namespace Gear.Tests
{
    /// <summary>
    /// MaterialMode.Pooled：同设置共享材质、改设置自动换新、软遮罩回退。
    /// </summary>
    public class ImageExMaterialPoolTests
    {
        private const string ShaderName = "ReunionMovement/UI/ImageEx";

        private GameObject go1;
        private GameObject go2;

        [SetUp]
        public void SetUp()
        {
            go1 = CreateImage("PoolA");
            go2 = CreateImage("PoolB");
        }

        [TearDown]
        public void TearDown()
        {
            if (go1 != null) Object.DestroyImmediate(go1);
            if (go2 != null) Object.DestroyImmediate(go2);
        }

        private static GameObject CreateImage(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(ImageEx));
            ((RectTransform)go.transform).sizeDelta = new Vector2(200f, 100f);
            return go;
        }

        private static Material NewBaseMaterial()
        {
            return new Material(Shader.Find(ShaderName));
        }

        private static void ConfigureSame(ImageEx image)
        {
            image.MaterialMode = MaterialMode.Pooled;
            image.DrawShape = DrawShape.Rectangle;
            image.Rectangle = new RectangleImg { CornerRadius = new Vector4(12f, 12f, 12f, 12f) };
            image.OutlineWidth = 2f;
            image.OutlineColor = new Color(1f, 0.5f, 0f, 1f);
        }

        private static void AssertColor(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, 1e-4f);
            Assert.AreEqual(expected.g, actual.g, 1e-4f);
            Assert.AreEqual(expected.b, actual.b, 1e-4f);
            Assert.AreEqual(expected.a, actual.a, 1e-4f);
        }

        [Test]
        public void RendererRefresh_ReusesCachedMaterialAndPreservesPendingStyleChange()
        {
            var image = go1.GetComponent<ImageEx>();
            ConfigureSame(image);
            var template = NewBaseMaterial();
            try
            {
                var original = image.GetModifiedMaterial(template);
                image.RefreshRendererMaterial();
                Assert.AreSame(original, image.GetModifiedMaterial(template));

                image.OutlineWidth = 5f;
                image.RefreshRendererMaterial();
                var updated = image.GetModifiedMaterial(template);
                Assert.AreNotSame(original, updated);
                Assert.AreEqual(2f, original.GetFloat("_OutlineWidth"));
                Assert.AreEqual(5f, updated.GetFloat("_OutlineWidth"));

                template.renderQueue = 3012;
                image.SetMaterialDirty();
                Assert.AreEqual(3012, image.GetModifiedMaterial(template).renderQueue);
            }
            finally { Object.DestroyImmediate(template); }
        }

        [Test]
        public void DifferentRenderQueues_StayIndependent()
        {
            var a = go1.GetComponent<ImageEx>();
            var b = go2.GetComponent<ImageEx>();
            ConfigureSame(a);
            ConfigureSame(b);
            var template = NewBaseMaterial();
            try
            {
                template.renderQueue = 3011;
                var first = a.GetModifiedMaterial(template);
                template.renderQueue = 3012;
                var second = b.GetModifiedMaterial(template);
                Assert.AreEqual(3011, first.renderQueue);
                Assert.AreEqual(3012, second.renderQueue);
            }
            finally { Object.DestroyImmediate(template); }
        }

        [Test]
        public void Replica_FirstDefaultPreset_OverridesExistingSettings()
        {
            var target = go1.GetComponent<ImageEx>();
            var preset = ScriptableObject.CreateInstance<ImageExPreset>();
            try
            {
                target.GradientOffset = 0.75f;
                Assert.AreNotEqual(preset.gradientOffset, target.GradientOffset);
                var replica = go1.AddComponent<ImageExReplica>();
                replica.Source = ImageExReplica.SourceType.Preset;
                replica.SourcePreset = preset;
                Assert.AreEqual(preset.gradientOffset, target.GradientOffset);
                preset.gradientOffset = -0.25f;
                replica.Apply();
                Assert.AreEqual(-0.25f, target.GradientOffset);
            }
            finally { Object.DestroyImmediate(preset); }
        }

        [Test]
        public void AlternatingTemplates_ReuseOneProbeAcrossHundredHits()
        {
            var image = go1.GetComponent<ImageEx>();
            ConfigureSame(image);
            var a = NewBaseMaterial();
            var b = NewBaseMaterial();
            try
            {
                var pooled = image.GetModifiedMaterial(a);
                Assert.AreSame(pooled, image.GetModifiedMaterial(b));
                var field = typeof(ImageEx).Assembly.GetType(typeof(ImageEx).Namespace + ".ImageExMaterialPool")
                    .GetField("s_spare", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var probe = (Material)field.GetValue(null);
                Assert.IsTrue(probe != null);
                Assert.AreNotSame(pooled, probe);
                for (int i = 0; i < 100; i++)
                {
                    Assert.AreSame(pooled, image.GetModifiedMaterial(i % 2 == 0 ? a : b));
                    Assert.AreSame(probe, field.GetValue(null));
                }
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void DifferentTextureTransforms_DoNotShare()
        {
            var a = go1.GetComponent<ImageEx>();
            var b = go2.GetComponent<ImageEx>();
            ConfigureSame(a);
            ConfigureSame(b);
            var template = NewBaseMaterial();
            try
            {
                template.SetTextureOffset("_MainTex", Vector2.zero);
                var first = a.GetModifiedMaterial(template);
                template.SetTextureOffset("_MainTex", new Vector2(0.25f, 0.5f));
                var second = b.GetModifiedMaterial(template);
                Assert.AreNotSame(first, second);
                Assert.AreEqual(Vector2.zero, first.GetTextureOffset("_MainTex"));
                Assert.AreEqual(new Vector2(0.25f, 0.5f), second.GetTextureOffset("_MainTex"));
            }
            finally { Object.DestroyImmediate(template); }
        }

        [TestCase(0.25f)]
        [TestCase(0.5f)]
        public void Transition_ReturnHasSameDurationAsRise(float hold)
        {
            var motion = go1.AddComponent<ImageExTransitionLooper>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(ImageExTransitionLooper);
            type.GetField("edgeHold", flags).SetValue(motion, hold);
            var evaluate = type.GetMethod("Evaluate", flags);
            float At(float phase) => (float)evaluate.Invoke(motion, new object[] { phase });
            Assert.AreEqual(At(1f), At(3f), 0.0001f);
            Assert.AreEqual(1f, At(2f));
            Assert.AreEqual(0f, At(4f - hold));
        }

        [Test]
        public void SameSettings_ShareMaterial()
        {
            ImageEx a = go1.GetComponent<ImageEx>();
            ImageEx b = go2.GetComponent<ImageEx>();
            ConfigureSame(a);
            ConfigureSame(b);

            Material baseA = NewBaseMaterial();
            Material baseB = NewBaseMaterial();
            try
            {
                Material matA = a.GetModifiedMaterial(baseA);
                Material matB = b.GetModifiedMaterial(baseB);

                Assert.AreSame(matA, matB, "设置相同的 Pooled 实例应共享同一份材质");
                Assert.AreEqual("ImageEx Pooled", matA.name);
                AssertColor(new Color(1f, 0.5f, 0f, 1f), matA.GetColor("_OutlineColor"));
                Assert.AreEqual((int)DrawShape.Rectangle, (int)matA.GetInt("_DrawShape"));
            }
            finally
            {
                Object.DestroyImmediate(baseA);
                Object.DestroyImmediate(baseB);
            }
        }

        [Test]
        public void DifferentSettings_DoNotShare()
        {
            ImageEx a = go1.GetComponent<ImageEx>();
            ImageEx b = go2.GetComponent<ImageEx>();
            ConfigureSame(a);
            ConfigureSame(b);
            b.OutlineColor = new Color(0f, 1f, 1f, 1f);

            Material baseA = NewBaseMaterial();
            Material baseB = NewBaseMaterial();
            try
            {
                Material matA = a.GetModifiedMaterial(baseA);
                Material matB = b.GetModifiedMaterial(baseB);
                Assert.AreNotSame(matA, matB, "描边色不同的实例不能共享材质");
            }
            finally
            {
                Object.DestroyImmediate(baseA);
                Object.DestroyImmediate(baseB);
            }
        }

        [Test]
        public void ChangedSettings_GetNewMaterialWithoutTouchingOld()
        {
            ImageEx a = go1.GetComponent<ImageEx>();
            ConfigureSame(a);
            a.OutlineColor = new Color(1f, 0f, 0f, 1f);

            Material baseA = NewBaseMaterial();
            try
            {
                Material red = a.GetModifiedMaterial(baseA);
                AssertColor(new Color(1f, 0f, 0f, 1f), red.GetColor("_OutlineColor"));

                a.OutlineColor = new Color(0f, 0f, 1f, 1f);
                Material blue = a.GetModifiedMaterial(baseA);

                Assert.AreNotSame(red, blue);
                AssertColor(new Color(1f, 0f, 0f, 1f), red.GetColor("_OutlineColor"));
                AssertColor(new Color(0f, 0f, 1f, 1f), blue.GetColor("_OutlineColor"));
            }
            finally
            {
                Object.DestroyImmediate(baseA);
            }
        }

        [Test]
        public void SoftMask_FallsBackToInstanceMaterial()
        {
            var maskRoot = new GameObject("MaskRoot", typeof(RectTransform), typeof(GearSoftMask));
            var child = new GameObject("Masked", typeof(RectTransform), typeof(CanvasRenderer), typeof(ImageEx));
            Material baseMat = NewBaseMaterial();
            try
            {
                child.transform.SetParent(maskRoot.transform, false);
                ImageEx image = child.GetComponent<ImageEx>();
                image.MaterialMode = MaterialMode.Pooled;
                image.DrawShape = DrawShape.Rectangle;

                Material mat = image.GetModifiedMaterial(baseMat);

                Assert.AreNotEqual("ImageEx Pooled", mat.name);
                Assert.AreEqual(1, (int)mat.GetInt("_GearMaskEnabled"));
            }
            finally
            {
                Object.DestroyImmediate(baseMat);
                Object.DestroyImmediate(child);
                Object.DestroyImmediate(maskRoot);
            }
        }

        [Test]
        public void DynamicMode_StillWritesInstanceMaterial()
        {
            ImageEx image = go1.GetComponent<ImageEx>();
            image.OutlineWidth = 3f;
            image.OutlineColor = new Color(0.2f, 0.4f, 0.6f, 1f);

            Material baseMat = NewBaseMaterial();
            try
            {
                Material mat = image.GetModifiedMaterial(baseMat);
                AssertColor(new Color(0.2f, 0.4f, 0.6f, 1f), mat.GetColor("_OutlineColor"));
                Assert.AreEqual(3f, mat.GetFloat("_OutlineWidth"), 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(baseMat);
            }
        }
    }
}
