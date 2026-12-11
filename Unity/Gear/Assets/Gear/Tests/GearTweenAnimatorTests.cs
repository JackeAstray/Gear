using Gear.Utilities.UI.Motion;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    /// <summary>
    /// 播放器生命周期用例：不启动真实帧循环，只检查序列的启动/终止状态。
    /// </summary>
    public sealed class GearTweenAnimatorTests
    {
        private GameObject root;
        private GearTweenAnimator animator;
        private GearTweenSequence sequence;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("TweenAnimator", typeof(RectTransform), typeof(GearTweenAnimator));
            animator = root.GetComponent<GearTweenAnimator>();
            sequence = ScriptableObject.CreateInstance<GearTweenSequence>();
        }

        [TearDown]
        public void TearDown()
        {
            if (animator != null) animator.Stop(false);
            if (root != null) Object.DestroyImmediate(root);
            if (sequence != null) Object.DestroyImmediate(sequence);
        }

        [Test]
        public void Play_WithoutSequence_LeavesNotPlaying()
        {
            animator.Play();
            Assert.IsFalse(animator.IsPlaying);
        }

        [Test]
        public void Play_WithSingleStep_StartsAndStopKills()
        {
            sequence.EditorAddStep(new GearTweenStep
            {
                property = GearTweenProperty.MoveX,
                rectTarget = root.GetComponent<RectTransform>(),
                useFrom = true,
                from = 0f,
                to = 10f,
                duration = 0.05f,
            });
            animator.Sequence = sequence;

            animator.Play();
            Assert.IsTrue(animator.IsPlaying);

            animator.Stop(false);
            Assert.IsFalse(animator.IsPlaying);
        }
    }
}
