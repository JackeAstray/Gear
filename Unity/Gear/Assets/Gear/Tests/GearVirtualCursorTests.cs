using Gear.Utilities.UI.Widgets;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 虚拟光标的位置数学：死区、速度、边界夹取。
    /// </summary>
    public sealed class GearVirtualCursorTests
    {
        [Test]
        public void ClampToRect_ClampsOutsidePoints()
        {
            Rect bounds = new Rect(-50f, -50f, 100f, 100f);
            Assert.AreEqual(new Vector2(50f, 50f), GearVirtualCursor.ClampToRect(new Vector2(80f, 80f), bounds));
            Assert.AreEqual(new Vector2(-50f, -50f), GearVirtualCursor.ClampToRect(new Vector2(-80f, -80f), bounds));
        }

        [Test]
        public void ClampToRect_ZeroSizeKeepsPosition()
        {
            Vector2 point = new Vector2(12f, 34f);
            Assert.AreEqual(point, GearVirtualCursor.ClampToRect(point, new Rect(0f, 0f, 0f, 0f)));
        }

        [Test]
        public void ApplyStick_BelowDeadZone_DoesNotMove()
        {
            Vector2 result = GearVirtualCursor.ApplyStick(Vector2.zero, new Vector2(0.1f, 0f), 100f, 1f,
                new Rect(-100f, -100f, 200f, 200f), 0.2f);
            Assert.AreEqual(Vector2.zero, result);
        }

        [Test]
        public void ApplyStick_MovesAndClampsToBounds()
        {
            Vector2 result = GearVirtualCursor.ApplyStick(Vector2.zero, new Vector2(1f, 0f), 100f, 1f,
                new Rect(-50f, -50f, 100f, 100f), 0.2f);
            Assert.AreEqual(50f, result.x, 0.001f);
            Assert.AreEqual(0f, result.y, 0.001f);
        }
    }
}
