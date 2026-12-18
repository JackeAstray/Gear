using System;
using System.Globalization;

namespace Gear.Framework.Modules
{
    /// <summary>授权检查使用的时间来源。宿主可注入经服务端校验的 UTC 时间。</summary>
    public interface IDeadlineTimeSource
    {
        DateTime GetUtcNow();
    }

    /// <summary>默认时间来源：本机 UTC。</summary>
    public sealed class LocalDeadlineTimeSource : IDeadlineTimeSource
    {
        public static readonly LocalDeadlineTimeSource Instance = new LocalDeadlineTimeSource();
        public DateTime GetUtcNow() => DateTime.UtcNow;
    }

    /// <summary>导致授权检查不通过的明确原因。</summary>
    public enum DeadlineBlockReason
    {
        None = 0,
        InvalidConfiguration = 1,
        OutsideWindow = 2,
        StorageAnomaly = 3,
    }

    /// <summary>规范化后的授权日期窗口。起止日期均包含当天。</summary>
    public readonly struct DeadlineWindow
    {
        public DateTime Start { get; }
        public DateTime End { get; }

        public DeadlineWindow(DateTime start, DateTime deadline)
        {
            start = start.Date;
            deadline = deadline.Date;
            if (start > deadline)
            {
                DateTime tmp = start;
                start = deadline;
                deadline = tmp;
            }
            Start = start;
            End = deadline;
        }

        public string Key => Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" +
                           End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public string Display => Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " ~ " +
                                 End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public bool Contains(DateTime localDate) => localDate.Date >= Start && localDate.Date <= End;

        public static bool TryCreate(string startText, string deadlineText, out DeadlineWindow window)
        {
            window = default;
            if (!TryParseDate(startText, out DateTime start) || !TryParseDate(deadlineText, out DateTime deadline))
                return false;
            window = new DeadlineWindow(start, deadline);
            return true;
        }

        // 兼容旧版 2025-9-7 / 2025-09-07 写法。
        private static bool TryParseDate(string text, out DateTime date)
        {
            date = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] formats = { "yyyy-MM-dd", "yyyy-M-d", "yyyy-M-dd", "yyyy-MM-d" };
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ||
                DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                date = date.Date;
                return true;
            }
            return false;
        }
    }

    /// <summary>一次授权判定的结果；不修改任何存储。</summary>
    public readonly struct DeadlineEvaluation
    {
        public DeadlineBlockReason Reason { get; }
        public DateTime EffectiveUtc { get; }
        public DateTime EffectiveLocalDate { get; }
        public bool ClockRollbackDetected { get; }
        public bool Allowed => Reason == DeadlineBlockReason.None;

        public DeadlineEvaluation(DeadlineBlockReason reason, DateTime effectiveUtc, bool clockRollbackDetected, TimeSpan utcOffset)
        {
            Reason = reason;
            EffectiveUtc = effectiveUtc;
            EffectiveLocalDate = DateTime.SpecifyKind(effectiveUtc + utcOffset, DateTimeKind.Unspecified).Date;
            ClockRollbackDetected = clockRollbackDetected;
        }
    }

    /// <summary>
    /// 授权窗口与本地高水位时间的纯判定逻辑。
    /// 高水位只增不减：系统时钟回拨不会重新获得已消耗的时间；首次启动仍以本机时间为准。
    /// </summary>
    public static class DeadlineEvaluator
    {
        public static DeadlineEvaluation Evaluate(DeadlineWindow window, DateTime nowUtc,
            bool hasHighWater, DateTime highWaterUtc, TimeSpan utcOffset)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            bool rollback = hasHighWater && nowUtc < highWaterUtc;
            DateTime effectiveUtc = hasHighWater && highWaterUtc > nowUtc ? highWaterUtc : nowUtc;
            DateTime localDate = DateTime.SpecifyKind(effectiveUtc + utcOffset, DateTimeKind.Unspecified).Date;
            DeadlineBlockReason reason = window.Contains(localDate)
                ? DeadlineBlockReason.None
                : DeadlineBlockReason.OutsideWindow;
            return new DeadlineEvaluation(reason, effectiveUtc, rollback, utcOffset);
        }

        /// <summary>下一次高水位记录：只向未来推进，不会因时钟回拨而缩小。</summary>
        public static DateTime NextHighWater(DateTime nowUtc, bool hasHighWater, DateTime highWaterUtc)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            if (!hasHighWater) return nowUtc;
            return highWaterUtc > nowUtc ? DateTime.SpecifyKind(highWaterUtc, DateTimeKind.Utc) : nowUtc;
        }
    }
}
