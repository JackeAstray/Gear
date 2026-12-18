using System;
using Gear.Framework.Modules;
using NUnit.Framework;

namespace Gear.Tests
{
    public sealed class DeadlinePolicyTests
    {
        private static DateTime Utc(int year, int month, int day, int hour = 12) =>
            new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Utc);

        private static DeadlineWindow Window()
        {
            Assert.IsTrue(DeadlineWindow.TryCreate("2025-09-20", "2025-09-25", out DeadlineWindow window));
            return window;
        }

        private static DeadlineEvaluation Evaluate(DeadlineWindow window, DateTime nowUtc,
            bool hasHighWater = false, DateTime highWaterUtc = default, TimeSpan offset = default) =>
            DeadlineEvaluator.Evaluate(window, nowUtc, hasHighWater, highWaterUtc, offset);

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
            Assert.IsTrue(Evaluate(window, Utc(2025, 9, 20, 0)).Allowed);
            Assert.IsTrue(Evaluate(window, Utc(2025, 9, 25, 23)).Allowed);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, Evaluate(window, Utc(2025, 9, 19, 23)).Reason);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, Evaluate(window, Utc(2025, 9, 26, 0)).Reason);
        }

        [Test]
        public void Evaluate_FixedUtcOffset_ChangesDateBoundary()
        {
            DeadlineWindow window = Window();
            TimeSpan offset = TimeSpan.FromHours(8);
            Assert.IsFalse(Evaluate(window, Utc(2025, 9, 25, 20), offset: offset).Allowed);
            Assert.IsTrue(Evaluate(window, Utc(2025, 9, 25, 15), offset: offset).Allowed);
            Assert.IsFalse(Evaluate(window, Utc(2025, 9, 19, 15), offset: offset).Allowed);
        }

        [Test]
        public void Evaluate_HighWaterDate_UsesConfiguredOffset()
        {
            DateTime high = Utc(2025, 9, 25, 20);
            Assert.IsTrue(Evaluate(Window(), Utc(2025, 9, 20), true, high).Allowed);
            Assert.IsFalse(Evaluate(Window(), Utc(2025, 9, 20), true, high, TimeSpan.FromHours(8)).Allowed);
        }

        [Test]
        public void Evaluate_RollbackWithinWindow_KeepsSpentHighWaterDate()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = Evaluate(window, Utc(2025, 9, 20), true, Utc(2025, 9, 24));
            Assert.IsTrue(result.Allowed);
            Assert.IsTrue(result.ClockRollbackDetected);
            Assert.AreEqual(new DateTime(2025, 9, 24), result.EffectiveLocalDate);
            Assert.AreEqual(Utc(2025, 9, 24), DeadlineEvaluator.NextHighWater(Utc(2025, 9, 20), true, Utc(2025, 9, 24)));
        }

        [Test]
        public void Evaluate_RollbackAfterHighWaterPassedDeadline_StaysBlocked()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = Evaluate(window, Utc(2025, 9, 20), true, Utc(2025, 9, 26));
            Assert.IsFalse(result.Allowed);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, result.Reason);
            Assert.IsTrue(result.ClockRollbackDetected);
            Assert.AreEqual(new DateTime(2025, 9, 26), result.EffectiveLocalDate);
        }

        [Test]
        public void Evaluate_ForwardClockJump_IsPersistedByNextHighWater()
        {
            DeadlineWindow window = Window();
            DateTime jumped = Utc(2026, 1, 1);
            DeadlineEvaluation evaluation = Evaluate(window, jumped);
            Assert.IsFalse(evaluation.Allowed);
            DateTime next = DeadlineEvaluator.NextHighWater(Utc(2025, 9, 21), true, jumped);
            Assert.AreEqual(jumped, next);
            Assert.IsFalse(Evaluate(window, Utc(2025, 9, 21), true, next).Allowed,
                "Moving the clock back must not recover a window already spent");
        }

        [Test]
        public void NextHighWater_AdvancesOnForwardTime_AndKeepsExistingOnRollback()
        {
            DateTime stored = Utc(2025, 9, 24);
            DateTime later = Utc(2025, 9, 25);
            DateTime earlier = Utc(2025, 9, 20);
            Assert.AreEqual(later, DeadlineEvaluator.NextHighWater(later, true, stored));
            Assert.AreEqual(stored, DeadlineEvaluator.NextHighWater(earlier, true, stored));
            Assert.AreEqual(earlier, DeadlineEvaluator.NextHighWater(earlier, false, stored));
        }

        [Test]
        public void Evaluate_NoHighWater_FirstRunTrustsSuppliedClock()
        {
            DeadlineWindow window = Window();
            DeadlineEvaluation result = Evaluate(window, Utc(2025, 9, 22));
            Assert.IsTrue(result.Allowed);
            Assert.IsFalse(result.ClockRollbackDetected);
        }
    }
}