using Gear.Utilities.UI.Motion;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 动画序列的数据/时长/规范化用例（不启动 DOTween 播放）。
    /// </summary>
    public sealed class GearTweenSequenceTests
    {
        private GearTweenSequence sequence;

        [SetUp]
        public void SetUp()
        {
            sequence = ScriptableObject.CreateInstance<GearTweenSequence>();
        }

        [TearDown]
        public void TearDown()
        {
            if (sequence != null) Object.DestroyImmediate(sequence);
        }

        [Test]
        public void Normalize_ClampsStepTiming()
        {
            sequence.EditorAddStep(new GearTweenStep { delay = -2f, duration = -3f });
            sequence.Normalize();

            GearTweenStep step = sequence.Steps[0];
            Assert.AreEqual(0f, step.delay, 0.0001f);
            Assert.Greater(step.duration, 0f);
        }

        [Test]
        public void TotalDuration_UsesLatestDelayedEnd()
        {
            sequence.EditorAddStep(new GearTweenStep { delay = 0.5f, duration = 0.25f });
            sequence.EditorAddStep(new GearTweenStep { delay = 0f, duration = 1f });

            Assert.AreEqual(1f, sequence.TotalDuration, 0.0001f);
        }

        [Test]
        public void EmptySequence_TotalDurationZero()
        {
            Assert.AreEqual(0f, sequence.TotalDuration, 0.0001f);
            Assert.AreEqual(0, sequence.Steps.Count);
        }

        [Test]
        public void NewStep_HasUsableDefaults()
        {
            GearTweenStep step = new GearTweenStep();
            Assert.Greater(step.duration, 0f);
            Assert.AreEqual(GearTweenProperty.MoveX, step.property);
            Assert.AreEqual(0, step.track);
        }

        [Test]
        public void Normalize_ClampsEventTime()
        {
            sequence.EditorAddEvent(new GearTweenEvent { time = -5f });
            sequence.Normalize();

            Assert.AreEqual(0f, sequence.Events[0].time, 0.0001f);
        }

        [Test]
        public void TotalDuration_IncludesEventTime()
        {
            sequence.EditorAddEvent(new GearTweenEvent { time = 2f });
            Assert.AreEqual(2f, sequence.TotalDuration, 0.0001f);
        }
    }
}
