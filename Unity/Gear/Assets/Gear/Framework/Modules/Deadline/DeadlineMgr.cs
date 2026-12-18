using Gear.Common;
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

using Gear.Utilities;
namespace Gear.Framework.Modules
{
    /// <summary>
    /// 截止日期管理器
    /// <para>
    /// 判定顺序：解析日期 → 本地记录完整性 / 时钟回拨校验 → 日期区间判定。
    /// </para>
    /// <para>
    /// 本地记录里同时保存「授权窗口」（起始|截止）：窗口变化说明这次是「改日期重新打包 = 重新发授权」，
    /// 此时按新部署重建基线，不判篡改。否则客户机一旦在过期后运行过一次，记录里的「最后 UTC」会一直
    /// 大于改回后的系统时间，重新打包的新包也会被当成时钟回拨而清场（改成 2025-09-25 发的新包
    /// 在客户机上依旧起不来的根因）。窗口没变时仍然拦回拨，所以换包本身不能延长授权。
    /// </para>
    /// <para>
    /// 旧版（v1）记录没有窗口标识，无法判断它属于哪次授权；升级到本版时一次性迁移为新基线，
    /// 避免已经锁死的客户机因为旧记录而永远起不来。
    /// </para>
    /// </summary>
    public class DeadlineMgr : SingletonMgr<DeadlineMgr>
    {
        /// <summary>
        /// 截止日期校验在 Start 时执行一次；违规时保留场景并显示锁定提示，宿主可读取 IsBlocked。
        /// 离线保护只能提高绕过成本，不能替代服务端授权。
        /// </summary>
        protected override bool IsPersistentAcrossScenes => false;

        [Tooltip("是否启用日期限制（默认关闭；开启后请务必配置下方起止日期）")]
        public bool enableDateRestriction = false;

        [Tooltip("起始日期，格式建议：yyyy-MM-dd（也兼容yyyy-M-d）")]
        public string startDate = "2025-9-20";
        [Tooltip("截止日期，格式建议：yyyy-MM-dd（也兼容yyyy-M-d）")]
        public string deadlineDate = "2025-9-25";
        [Tooltip("当前日期（运行时自动填充，格式：yyyy-MM-dd）")]
        public string currentDate;

        /// <summary>当前是否因授权检查失败而锁定；宿主可据此停止游戏流程。</summary>
        public bool IsBlocked { get; private set; }
        public DeadlineBlockReason BlockReason { get; private set; } = DeadlineBlockReason.None;

        [Tooltip("是否按固定 UTC 偏移计算授权日期（开启后修改系统时区不会改变日期边界）")]
        public bool useFixedUtcOffset = false;
        [Tooltip("固定 UTC 偏移分钟数，例如 UTC+8 为 480")]
        public int utcOffsetMinutes = 480;

        /// <summary>UTC 时间来源；为 null 时使用本机时间。宿主可注入经服务端校验的时间。</summary>
        public static IDeadlineTimeSource TimeSource { get; set; }

        // 本地存储 key（v2：记录里带上「授权窗口」，窗口变化视为重新发授权而不是篡改）。
        // 命名刻意中性：客户翻注册表 / LocalLow 时看不出「截止日期」这套机制。
        private const string prefKey_Window = "GearLocal_v2_W";
        private const string prefKey_LastUtcTicks = "GearLocal_v2_T";
        private const string prefKey_Hash = "GearLocal_v2_H";

        // 旧版（v1）键：记录里没有窗口标识，升级时迁移后删除
        private const string legacyPrefKey_Ticks = "Deadline_LastUtcTicks_v1";
        private const string legacyPrefKey_Hash = "Deadline_LastUtcHash_v1";

        // 简单的内置 salt（最好构建时注入或由服务端提供）
        private const string internalSalt = "@REUNION_m0v3m3nt$alt";

        // 跨存储安装标记：仅删 PlayerPrefs 键（注册表/plist）无法绕过首次运行判定，
        // 攻击者需同时删除持久化目录下的标记文件。路径同样用中性命名。
        private static string MarkerPath =>
            Path.Combine(Application.persistentDataPath, "GearData", "state.dat");

        // 旧版标记文件（LocalLow 下的 DeadlineMgr 目录）：升级时迁移并删除，别让客户在本地看到这套名字
        private static string LegacyMarkerPath =>
            Path.Combine(Application.persistentDataPath, "DeadlineMgr", "installed.marker");

        // 容忍的向后跳阈值（例如：1 分钟）。如果跳得比这个多则认为可疑。
        void Start()
        {
            // 未启用日期限制时直接放行，避免默认日期已过期导致场景被锁定
            if (!enableDateRestriction)
            {
                Log.Debug("DeadlineMgr: 日期限制未启用（enableDateRestriction=false），跳过检查。");
                return;
            }
            EnforceDateRestriction();
        }

        /// <summary>
        /// 执行日期限制检查。先校验配置与本地记录，再以只增不减的高水位时间判定窗口。
        /// 离线模式无法识别首次启动前的本机时钟修改，正式授权应接入可信时间源。
        /// </summary>
        private void EnforceDateRestriction()
        {
            if (!DeadlineWindow.TryCreate(startDate, deadlineDate, out DeadlineWindow window))
            {
                Log.Warning("DeadlineMgr: 日期配置无效（start={0}, deadline={1}），已锁定。", startDate, deadlineDate);
                Block(DeadlineBlockReason.InvalidConfiguration, string.Empty);
                return;
            }

            DateTime nowUtc = GetUtcNow();
            TimeSpan utcOffset = ResolveUtcOffset(nowUtc);
            if (!TryPrepareWindowState(window, nowUtc, out bool hasHighWater, out DateTime highWaterUtc))
                return;

            DeadlineEvaluation evaluation = DeadlineEvaluator.Evaluate(window, nowUtc, hasHighWater, highWaterUtc, utcOffset);
            currentDate = evaluation.EffectiveLocalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            if (!evaluation.Allowed)
            {
                Log.Debug("DeadlineMgr: 有效日期 {0:yyyy-MM-dd} 不在授权窗口（{1}），当前 UTC={2:o}。",
                    evaluation.EffectiveLocalDate, window.Display, nowUtc);
                Block(evaluation.Reason, window.Display);
                return;
            }

            if (evaluation.ClockRollbackDetected)
            {
                Log.Warning("DeadlineMgr: 检测到系统时钟回拨（当前 UTC={0:o}）。授权时间保持为高水位 {1:o}。",
                    nowUtc, evaluation.EffectiveUtc);
            }
            IsBlocked = false;
            BlockReason = DeadlineBlockReason.None;
        }

        private static DateTime GetUtcNow()
        {
            try
            {
                DateTime value = (TimeSource ?? LocalDeadlineTimeSource.Instance).GetUtcNow();
                if (value.Kind == DateTimeKind.Local) return value.ToUniversalTime();
                return DateTime.SpecifyKind(value, DateTimeKind.Utc);
            }
            catch (Exception ex)
            {
                Log.Warning("DeadlineMgr: 时间源异常，回退本机 UTC。{0}", ex.Message);
                return DateTime.UtcNow;
            }
        }

        private TimeSpan ResolveUtcOffset(DateTime nowUtc)
        {
            if (useFixedUtcOffset) return TimeSpan.FromMinutes(Mathf.Clamp(utcOffsetMinutes, -840, 840));
            return TimeZoneInfo.Local.GetUtcOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
        }

        /// <summary>读取并准备本地状态；返回 false 表示存储记录异常，调用方已进入锁定状态。</summary>
        private bool TryPrepareWindowState(DeadlineWindow window, DateTime nowUtc, out bool hasHighWater, out DateTime highWaterUtc)
        {
            hasHighWater = false;
            highWaterUtc = default;

            try
            {
                bool hasWindow = PlayerPrefs.HasKey(prefKey_Window);
                bool hasTicks = PlayerPrefs.HasKey(prefKey_LastUtcTicks);
                bool hasHash = PlayerPrefs.HasKey(prefKey_Hash);
                bool hasMarker = File.Exists(MarkerPath);
                bool hasLegacy = PlayerPrefs.HasKey(legacyPrefKey_Ticks) ||
                                 PlayerPrefs.HasKey(legacyPrefKey_Hash) || File.Exists(LegacyMarkerPath);

                if (!hasWindow && !hasTicks && !hasHash)
                {
                    if (hasMarker)
                    {
                        Log.Warning("DeadlineMgr: 安装标记存在但本地授权记录被清空。");
                        Block(DeadlineBlockReason.StorageAnomaly, window.Display);
                        return false;
                    }
                    if (hasLegacy)
                        Log.Debug("DeadlineMgr: 检测到旧版本地记录，已迁移为当前窗口的新基线。");
                    SaveState(nowUtc.Ticks, window.Key);
                    return true;
                }

                if (!hasWindow || !hasTicks || !hasHash)
                {
                    Log.Warning("DeadlineMgr: 本地授权记录字段不完整。");
                    Block(DeadlineBlockReason.StorageAnomaly, window.Display);
                    return false;
                }

                string storedWindow = PlayerPrefs.GetString(prefKey_Window, string.Empty);
                string storedTicksStr = PlayerPrefs.GetString(prefKey_LastUtcTicks, string.Empty);
                string storedHash = PlayerPrefs.GetString(prefKey_Hash, string.Empty);

                if (!long.TryParse(storedTicksStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long storedTicks))
                {
                    Log.Warning("DeadlineMgr: 本地授权记录的时间格式异常。");
                    Block(DeadlineBlockReason.StorageAnomaly, window.Display);
                    return false;
                }

                string expectedHash = ComputeHash(storedTicksStr, storedWindow);
                if (!string.Equals(expectedHash, storedHash, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Warning("DeadlineMgr: 本地授权记录的完整性校验失败。");
                    Block(DeadlineBlockReason.StorageAnomaly, window.Display);
                    return false;
                }

                if (hasMarker)
                {
                    string markerContent = null;
                    try { markerContent = File.ReadAllText(MarkerPath); }
                    catch (Exception ex)
                    {
                        // 读取失败不作为篡改证据，避免临时环境错误锁定正常授权。
                        Log.Debug("DeadlineMgr: 读取安装标记失败（跳过交叉校验）。{0}", ex.Message);
                    }
                    if (markerContent != null && !string.Equals(markerContent, storedTicksStr, StringComparison.Ordinal))
                    {
                        Log.Warning("DeadlineMgr: 安装标记与时间记录不一致。");
                        Block(DeadlineBlockReason.StorageAnomaly, window.Display);
                        return false;
                    }
                }

                if (!string.Equals(storedWindow, window.Key, StringComparison.Ordinal))
                {
                    // 授权窗口变化视为重新发授权：重建高水位基线。
                    Log.Debug("DeadlineMgr: 授权窗口变化（旧={0}，新={1}），重建本地时间基线。", storedWindow, window.Key);
                    SaveState(nowUtc.Ticks, window.Key);
                    return true;
                }

                DateTime storedUtc = new DateTime(storedTicks, DateTimeKind.Utc);
                DateTime nextHighWater = DeadlineEvaluator.NextHighWater(nowUtc, true, storedUtc);
                hasHighWater = true;
                highWaterUtc = storedUtc;
                SaveState(nextHighWater.Ticks, window.Key);
                return true;
            }
            catch (Exception ex)
            {
                // 环境异常不触发限制；无高水位时按当前系统时间评估窗口。
                Log.Warning("DeadlineMgr: 读取本地授权记录异常，按当前系统时间继续检查。{0}", ex.Message);
                hasHighWater = false;
                highWaterUtc = default;
                return true;
            }
        }

        /// <summary>
        /// 写入完整记录（窗口 + UTC ticks + 哈希 + 标记文件），并清理旧版键。
        /// 仅变化时写盘：每场景 Start 都会调用本方法（Max 后多数情况不变），
        /// 无条件 PlayerPrefs.Save() 每次强制同步落盘，造成无意义的 IO 卡顿。
        /// </summary>
        private void SaveState(long ticks, string windowKey)
        {
            string ticksStr = ticks.ToString(CultureInfo.InvariantCulture);
            string hash = ComputeHash(ticksStr, windowKey);

            bool unchanged =
                PlayerPrefs.HasKey(prefKey_Window) &&
                string.Equals(PlayerPrefs.GetString(prefKey_Window, string.Empty), windowKey, StringComparison.Ordinal) &&
                string.Equals(PlayerPrefs.GetString(prefKey_LastUtcTicks, string.Empty), ticksStr, StringComparison.Ordinal) &&
                string.Equals(PlayerPrefs.GetString(prefKey_Hash, string.Empty), hash, StringComparison.OrdinalIgnoreCase);

            if (unchanged)
            {
                // 记录没变但标记文件被删了：补写（与旧行为一致，不算篡改）
                if (!File.Exists(MarkerPath))
                {
                    WriteMarkerFile(ticksStr);
                }
                return;
            }

            PlayerPrefs.SetString(prefKey_Window, windowKey);
            PlayerPrefs.SetString(prefKey_LastUtcTicks, ticksStr);
            PlayerPrefs.SetString(prefKey_Hash, hash);
            PlayerPrefs.DeleteKey(legacyPrefKey_Ticks);
            PlayerPrefs.DeleteKey(legacyPrefKey_Hash);
            PlayerPrefs.Save();
            WriteMarkerFile(ticksStr);
            DeleteLegacyMarker();
        }

        /// <summary>
        /// 删除旧版标记文件及其目录（LocalLow 下的 DeadlineMgr）。
        /// 迁移后旧链路不再使用，留着只会让客户在本地看到这套命名。
        /// </summary>
        private static void DeleteLegacyMarker()
        {
            try
            {
                if (File.Exists(LegacyMarkerPath))
                {
                    File.Delete(LegacyMarkerPath);
                }

                var legacyDir = Path.GetDirectoryName(LegacyMarkerPath);
                if (!string.IsNullOrEmpty(legacyDir) && Directory.Exists(legacyDir))
                {
                    // 非递归：目录里若还有别的文件就不要动
                    Directory.Delete(legacyDir);
                }
            }
            catch (Exception ex)
            {
                Log.Debug("DeadlineMgr: 清理旧版标记失败（忽略）。{0}", ex.Message);
            }
        }

        /// <summary>写安装标记文件（跨存储冗余：删 PlayerPrefs 键无法单独绕过）</summary>
        private void WriteMarkerFile(string ticksStr)
        {
            try
            {
                var dir = Path.GetDirectoryName(MarkerPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(MarkerPath, ticksStr);
            }
            catch (Exception ex)
            {
                Log.Debug("DeadlineMgr: 写入标记文件失败（不影响 PlayerPrefs 记录）: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 计算完整性哈希：SHA256(ticks|窗口|Application.identifier|salt)
        /// 窗口参与哈希，保证「窗口值被改写」不能伪装成新授权。
        /// </summary>
        private static string ComputeHash(string ticksStr, string windowKey)
        {
            var payload = ticksStr + "|" + windowKey + "|" + Application.identifier + "|" + internalSalt;
            using (var sha = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(payload);
                var hash = sha.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        /// <summary>进入锁定状态并显示中性提示，不销毁场景。</summary>
        private void Block(DeadlineBlockReason reason, string windowText)
        {
            IsBlocked = true;
            BlockReason = reason;
            Log.Warning("DeadlineMgr: 授权检查未通过（{0}），已显示锁定提示。", reason);
            ShowViolationNotice(windowText, reason);
        }

        /// <summary>
        /// 用户可见提示：各平台运行时都不销毁场景，只显示不可操作的提示层。
        /// 编辑器额外把具体原因写入日志；EditMode 下不创建运行层。
        /// </summary>
        private void ShowViolationNotice(string windowText, DeadlineBlockReason reason)
        {
#if UNITY_EDITOR
            string detail = reason switch
            {
                DeadlineBlockReason.InvalidConfiguration => "日期配置无效，请检查 startDate / deadlineDate。",
                DeadlineBlockReason.OutsideWindow => "当前有效日期 " + currentDate + " 不在允许范围（" + windowText + "）。",
                DeadlineBlockReason.StorageAnomaly => "本地授权记录不完整或被修改。",
                _ => "授权检查未通过。",
            };
            Log.Warning("DeadlineMgr: {0}", detail);
            if (!Application.isPlaying) return;
#endif
            const string playerMessage = "程序启动失败，请联系供应商。";

            try
            {
                var existingNotices = UnityEngine.Object.FindObjectsByType<Canvas>(
                    FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < existingNotices.Length; i++)
                    if (existingNotices[i] != null && existingNotices[i].name == "[SystemNotice]") return;
                var notice = new GameObject("[SystemNotice]");
                UnityEngine.Object.DontDestroyOnLoad(notice);
                var canvas = notice.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                var bgGo = new GameObject("Background");
                bgGo.transform.SetParent(notice.transform, false);
                var bg = bgGo.AddComponent<UnityEngine.UI.Image>();
                bg.color = Color.black;
                var bgRt = bg.rectTransform;
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;

                var textGo = new GameObject("Text");
                textGo.transform.SetParent(notice.transform, false);
                var text = textGo.AddComponent<UnityEngine.UI.Text>();
                text.text = playerMessage;
                // Unity 2022.2+ 内置字体已从 Arial.ttf 改为 LegacyRuntime.ttf；
                // Unity 6 下继续取 Arial.ttf 会报 "Arial.ttf is no longer a valid built in font"，
                // 字体为 null 时 UI.Text 不渲染（提示界面空白）。优先新名字，旧版本回退。
                Font font = null;
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                catch { /* 旧版本没有该内置字体，回退 Arial */ }
                if (font == null)
                {
                    try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                    catch { /* 忽略：下面判空处理 */ }
                }
                if (font != null) text.font = font;
                text.fontSize = 28;
                text.alignment = TextAnchor.MiddleCenter;
                text.color = Color.white;
                var rt = text.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            catch (Exception ex)
            {
                Log.Debug("DeadlineMgr: 创建违规提示 UI 失败: {0}", ex.Message);
            }
        }
    }
}