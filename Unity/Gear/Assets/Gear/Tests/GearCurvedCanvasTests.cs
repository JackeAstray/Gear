using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.Tests
{
    /// <summary>
    /// 曲面顶点数学与控制器挂载用例。
    /// </summary>
    public sealed class GearCurvedCanvasTests
    {
        private static readonly Rect Rect = new Rect(-100f, -50f, 200f, 100f);

        [Test]
        public void CenterVertexStaysAtCenter()
        {
            Vector3 result = GearCurvedGraphic.CurveVertex(Vector3.zero, Rect, 800f, 10f, Vector2.zero, 70f);
            Assert.AreEqual(0f, result.x, 0.001f);
            Assert.AreEqual(0f, result.y, 0.001f);
            Assert.AreEqual(0f, result.z, 0.001f, "中心点不应产生深度");
        }

        [Test]
        public void LargeRadiusApproximatesStraightLine()
        {
            Vector3 result = GearCurvedGraphic.CurveVertex(new Vector3(100f, 0f, 0f), Rect, 1000000f, 0f,
                Vector2.zero, 70f);
            Assert.AreEqual(100f, result.x, 0.01f);
            Assert.AreEqual(0f, result.y, 0.01f);
        }

        [Test]
        public void EdgeMovesInwardAndBackward()
        {
            Vector3 result = GearCurvedGraphic.CurveVertex(new Vector3(100f, 50f, 0f), Rect, 800f, 10f,
                Vector2.zero, 70f);
            Assert.Less(result.x, 100f);
            Assert.Less(result.y, 50f);
            Assert.Less(result.z, 0f);
        }

        [Test]
        public void MaxAngleClampsExtremeVertices()
        {
            Vector3 result = GearCurvedGraphic.CurveVertex(new Vector3(10000f, 0f, 0f), Rect, 800f, 0f,
                Vector2.zero, 70f);
            Assert.LessOrEqual(result.x, 800f + 0.001f);
        }

        [Test]
        public void CurvedCanvasAttachesEffectToChildGraphic()
        {
            GameObject root = new GameObject("CurvedCanvas", typeof(RectTransform), typeof(GearCurvedCanvas));
            GameObject child = new GameObject("Child", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            try
            {
                child.transform.SetParent(root.transform, false);
                GearCurvedCanvas canvas = root.GetComponent<GearCurvedCanvas>();
                canvas.Apply();

                Assert.IsNotNull(child.GetComponent<GearCurvedGraphic>());
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
