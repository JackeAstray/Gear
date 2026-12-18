using System;
using Gear.Framework.Modules;
using NUnit.Framework;

namespace Gear.Tests
{
    public sealed class DeadlinePolicyTests
    {
        private static DateTime LocalNoon(int year, int month, int day) =>
            new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Local).ToUniversalTime();

        private static DeadlineWindow Window()
        {
            Assert.IsTrue(DeadlineWindow.TryCreate("2025-09-20", "2025-09-25", out DeadlineWindow window));
            return window;
        }

        [Test]
        public void TryCreate_SwapsReversedDates_AndRejectsInvalidText()
        {
            Assert.IsTrue(DeadlineWindow.TryCreate("2025-9-25", "2025-09-20", out DeadlineWindow reversed));
            Assert.AreEqual(new DateTime(2025, 9, 20), reversed.Start);
            Assert.AreEqual(new DateTime(2025, 9, 25), reversed.End);
            Assert.AreEqual("2025-09-20|2025-09-25", reversed.Key);
            Assert.IsFalse(DeadlineWindow.TryCreate("not-a-date", "2025-09-25", out _));
            Assert.IsFalse(DeadlineWindow.TryCreate("2025-09-20", "", out _));
        }

        [Test]
        public void Evaluate_IncludesBothWindowBoundaries()
        {
            DeadlineWindow window = Window();
            Assert.IsTrue(DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 20), false, default).Allowed);
            Assert.IsTrue(DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 25), false, default).Allowed);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow,
                DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 19), false, default).Reason);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow,
                DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 26), false, default).Reason);
        }

        [Test]
        public void Evaluate_RollbackWithinWindow_KeepsSpentHighWaterDate()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = DeadlineEvaluator.Evaluate(
                window, LocalNoon(2025, 9, 20), true, LocalNoon(2025, 9, 24));
            Assert.IsTrue(result.Allowed);
            Assert.IsTrue(result.ClockRollbackDetected);
            Assert.AreEqual(new DateTime(2025, 9, 24), result.EffectiveLocalDate);
            Assert.AreEqual(DeadlineEvaluator.NextHighWater(LocalNoon(2025, 9, 20), true, LocalNoon(2025, 9, 24)),
                LocalNoon(2025, 9, 24));
        }

        [Test]
        public void Evaluate_RollbackAfterHighWaterPassedDeadline_StaysBlocked()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = DeadlineEvaluator.Evaluate(
                window, LocalNoon(2025, 9, 20), true, LocalNoon(2025, 9, 26));
            Assert.IsFalse(result.Allowed);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, result.Reason);
            Assert.IsTrue(result.ClockRollbackDetected);
            Assert.AreEqual(new DateTime(2025, 9, 26), result.EffectiveLocalDate);
        }

        [Test]
        public void Evaluate_ForwardClockJump_IsPersistedByNextHighWater()
        {
            DeadlineWindow window = Window();
            DateTime jumped = LocalNoon(2026, 1, 1);
            DeadlineEvaluation evaluation = DeadlineEvaluator.Evaluate(window, jumped, false, default);
            Assert.IsFalse(evaluation.Allowed);
            DateTime next = DeadlineEvaluator.NextHighWater(LocalNoon(2025, 9, 21), true, jumped);
            Assert.AreEqual(jumped, next);
            Assert.IsFalse(DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 21), true, next).Allowed,
                "Moving the clock back must not recover a window already spent");
        }

        [Test]
        public void NextHighWater_AdvancesOnForwardTime_AndKeepsExistingOnRollback()
        {
            DateTime stored = LocalNoon(2025, 9, 24);
            DateTime later = LocalNoon(2025, 9, 25);
            DateTime earlier = LocalNoon(2025, 9, 20);
            Assert.AreEqual(later, DeadlineEvaluator.NextHighWater(later, true, stored));
            Assert.AreEqual(stored, DeadlineEvaluator.NextHighWater(earlier, true, stored));
            Assert.AreEqual(earlier, DeadlineEvaluator.NextHighWater(earlier, false, stored));
        }

        [Test]
        public void Evaluate_NoHighWater_FirstRunTrustsSuppliedClock()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = DeadlineEvaluator.Evaluate(window, LocalNoon(2025, 9, 22), false, default);
            Assert.IsTrue(result.Allowed);
            Assert.IsFalse(result.ClockRollbackDetected);
        }
    }
}
