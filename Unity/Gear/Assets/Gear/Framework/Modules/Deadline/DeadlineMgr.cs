using Gear.Common;
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        /// 截止日期校验按场景执行（每次进入新场景都会重新校验），无需跨场景存活；
        /// 违规时 PurgeActiveScene 会连同自身一起销毁，场景卸载后 instance 由 OnDestroy 自动清空。
        /// </summary>
        protected override bool IsPersistentAcrossScenes => false;

        [Tooltip("是否启用日期限制（默认关闭：未配置日期时不会启动即清空场景；开启后请务必配置下方起止日期）")]
        public bool enableDateRestriction = false;

        [Tooltip("起始日期，格式建议：yyyy-MM-dd（也兼容yyyy-M-d）")]
        public string startDate = "2025-9-20";
        [Tooltip("截止日期，格式建议：yyyy-MM-dd（也兼容yyyy-M-d）")]
        public string deadlineDate = "2025-9-25";
        [Tooltip("当前日期（运行时自动填充，格式：yyyy-MM-dd）")]
        public string currentDate;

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
        private static readonly TimeSpan RollbackTolerance = TimeSpan.FromMinutes(1);

        void Start()
        {
            // 未启用日期限制时直接放行，避免默认日期过期导致启动即清空场景
            if (!enableDateRestriction)
            {
                Log.Debug("DeadlineMgr: 日期限制未启用（enableDateRestriction=false），跳过检查。");
                return;
            }
            EnforceDateRestriction();
        }

        /// <summary>
        /// 执行日期限制检查（包含离线时钟回拨检测）
        /// </summary>
        private void EnforceDateRestriction()
        {
            // 使用本地时间作日期比较（保持原行为）
            var nowLocal = DateTime.Now.Date;
            currentDate = nowLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            // 先解析日期：窗口标识要在时钟校验之前算出来（校验要按窗口区分「新授权」与「回拨篡改」）
            if (!TryParseDate(startDate, out var start) || !TryParseDate(deadlineDate, out var end))
            {
                Log.Debug("DeadlineMgr: 日期格式错误，请使用 yyyy-MM-dd 或 yyyy-M-d。");
                return;
            }

            // 容错：若起始晚于截止，自动交换
            if (start > end)
            {
                Log.Debug("DeadlineMgr: StartDate({0:yyyy-MM-dd}) 晚于 DeadlineDate({1:yyyy-MM-dd})，已自动交换。", start, end);
                var tmp = start;
                start = end;
                end = tmp;
            }

            var windowKey = BuildWindowKey(start, end);
            var windowText = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + " ~ " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            // 先做离线时钟回拨检测（基于 UTC）
            var nowUtc = DateTime.UtcNow;
            if (IsClockRolledBackOrTampered(nowUtc, windowKey))
            {
                Log.Debug("DeadlineMgr: 检测到系统时间被回拨或本地记录被篡改，触发限制处理。");
                PurgeActiveScene(windowText);
                return;
            }

            // 不在 [start, end]（含边界）范围内则清空场景
            if (nowLocal < start || nowLocal > end)
            {
                PurgeActiveScene(windowText);
            }
        }

        /// <summary>
        /// 授权窗口标识：起止日期规范化后拼接。改日期重新打包时这个值必然变化，
        /// 而同一个包重复运行（或被改系统时间）时它保持不变。
        /// </summary>
        private static string BuildWindowKey(DateTime start, DateTime end)
        {
            return start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + "|" + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 检测时钟回拨或本地记录被篡改。
        /// 逻辑：
        ///  - 无任何记录：首次运行，写基线（含窗口标识）。
        ///  - 只有旧版（v1）记录或旧标记文件：没有窗口标识，无法判断属于哪次授权；升级/重发包本身就该能跑，
        ///    迁移为当前窗口的新基线（并清理旧键 / 旧标记）。
        ///  - 新版标记文件在但 v2 记录被清空 -> 视为篡改。
        ///  - v2 记录字段缺失（window/ticks/hash 任一缺失）-> 视为篡改。
        ///  - 哈希不匹配 -> 视为篡改（先验哈希再比窗口，否则改窗口值就能重置基线）。
        ///  - 标记文件内容与 ticks 不一致 -> 视为篡改。
        ///  - 记录完整但窗口不同 -> 新授权窗口（改日期重新打包），重建基线，不判篡改。
        ///  - 同窗口且当前 UTC 早于记录 - 容忍阈值 -> 回拨，判篡改。
        ///  - 否则更新记录为 max(记录, 当前时间)。
        /// 注意：IO 与 PlayerPrefs 访问异常一律不视为篡改（返回 false），
        /// 因为返回 true 的调用方会 PurgeActiveScene()，不能让环境错误触发破坏性动作。
        /// </summary>
        private bool IsClockRolledBackOrTampered(DateTime nowUtc, string windowKey)
        {
            try
            {
                var hasWindow = PlayerPrefs.HasKey(prefKey_Window);
                var hasTicks = PlayerPrefs.HasKey(prefKey_LastUtcTicks);
                var hasHash = PlayerPrefs.HasKey(prefKey_Hash);
                var hasMarker = File.Exists(MarkerPath);

                var hasLegacyTicks = PlayerPrefs.HasKey(legacyPrefKey_Ticks);
                var hasLegacyHash = PlayerPrefs.HasKey(legacyPrefKey_Hash);

                // 没有任何 v2 记录
                if (!hasWindow && !hasTicks && !hasHash)
                {
                    // 新标记文件在、但记录被删：视为删键绕过
                    if (hasMarker)
                    {
                        Log.Debug("DeadlineMgr: 检测到安装标记存在但本地记录被清空，已视为被篡改。");
                        return true;
                    }

                    // 旧版（v1）遗留记录 / 旧标记：升级后首次运行，迁移为当前窗口的新基线。
                    // 旧记录没有窗口标识，无法判断属于哪次授权，沿用只会把新包也锁死。
                    if (hasLegacyTicks || hasLegacyHash || File.Exists(LegacyMarkerPath))
                    {
                        Log.Debug("DeadlineMgr: 检测到旧版本地记录，已迁移为当前窗口的新基线。");
                        SaveState(nowUtc.Ticks, windowKey);
                        return false;
                    }

                    // 真正的首次运行：写入当前 UTC（含标记文件）
                    SaveState(nowUtc.Ticks, windowKey);
                    return false;
                }

                // v2 记录字段缺失：视为被篡改
                if (!hasWindow || !hasTicks || !hasHash)
                {
                    Log.Debug("DeadlineMgr: 本地存储不完整（window/ticks/hash 缺失），已视为被篡改。");
                    return true;
                }

                var storedWindow = PlayerPrefs.GetString(prefKey_Window, string.Empty);
                var storedTicksStr = PlayerPrefs.GetString(prefKey_LastUtcTicks, string.Empty);
                var storedHash = PlayerPrefs.GetString(prefKey_Hash, string.Empty);

                if (!long.TryParse(storedTicksStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var storedTicks))
                {
                    // 数据异常，认为被篡改
                    Log.Debug("DeadlineMgr: 本地存储的时间格式异常，已视为被篡改。");
                    return true;
                }

                // 验证哈希（含窗口），必须在校验窗口差异之前，否则只要改窗口值就能重置基线
                var expectedHash = ComputeHash(storedTicksStr, storedWindow);
                if (!string.Equals(expectedHash, storedHash, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Debug("DeadlineMgr: 本地存储的完整性校验失败，已视为被篡改。");
                    return true;
                }

                // 标记文件交叉校验：内容须与 ticks 记录一致
                if (hasMarker)
                {
                    string markerContent = null;
                    try
                    {
                        markerContent = File.ReadAllText(MarkerPath);
                    }
                    catch (Exception ex)
                    {
                        // IO 失败（只读目录/磁盘满/文件被占用）不是篡改证据：
                        // 过去此处 return true 会走到 PurgeActiveScene() 清空整个场景，
                        // 把一次瞬时环境错误放大成"游戏被清空"。安全方向应是不执行破坏性动作。
                        Log.Debug("DeadlineMgr: 读取标记文件失败（按非篡改处理，仅记录）。{0}", ex.Message);
                        markerContent = null;
                    }

                    if (markerContent != null && !string.Equals(markerContent, storedTicksStr, StringComparison.Ordinal))
                    {
                        Log.Debug("DeadlineMgr: 安装标记与时间记录不一致，已视为被篡改。");
                        return true;
                    }
                }

                // 窗口变化 = 重新发授权（改日期重新打包）：重建基线，而不是把新包也当成篡改锁死
                if (!string.Equals(storedWindow, windowKey, StringComparison.Ordinal))
                {
                    Log.Debug("DeadlineMgr: 授权窗口已变化（旧={0}，新={1}），按新部署重建基线。", storedWindow, windowKey);
                    SaveState(nowUtc.Ticks, windowKey);
                    return false;
                }

                var storedUtc = new DateTime(storedTicks, DateTimeKind.Utc);

                // 如果当前 UTC 小于存储时间减去容忍阈值，则认为是回拨
                if (nowUtc < storedUtc - RollbackTolerance)
                {
                    Log.Debug("DeadlineMgr: 发现系统时间回拨（当前UTC={0:o}，记录UTC={1:o}）。", nowUtc, storedUtc);
                    return true;
                }

                // 更新存储为较大的时间（防止攻击者在未来设置一个更小的时间绕过检测）
                SaveState(Math.Max(storedTicks, nowUtc.Ticks), windowKey);
                return false;
            }
            catch (Exception ex)
            {
                // 兜底：本方法内的异常主要来自文件 IO / PlayerPrefs（非篡改证据）。
                // 不可返回 true —— 调用方会 PurgeActiveScene()，即用一次 IO 异常清空玩家场景。
                Log.Debug("DeadlineMgr: 检测时钟回拨时出现异常，按非篡改处理（仅记录）。异常: {0}", ex.Message);
                return false;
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

        /// <summary>
        /// 尝试解析日期字符串
        /// </summary>
        /// <param name="s"></param>
        /// <param name="date"></param>
        /// <returns></returns>
        private static bool TryParseDate(string s, out DateTime date)
        {
            date = default;
            if (string.IsNullOrEmpty(s)) return false;

            // 兼容 2025-9-7 / 2025-09-07 等
            var formats = new[] { "yyyy-MM-dd", "yyyy-M-d", "yyyy-M-dd", "yyyy-MM-d" };
            if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
                DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                date = parsed.Date;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 清空当前活动场景的所有根对象
        /// </summary>
        private void PurgeActiveScene(string windowText)
        {
            // 先展示用户可见提示（黑屏前）；动态创建的提示对象不在场景根列表，不会被后续清理销毁
            ShowViolationNotice(windowText);

            var scene = SceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();

            // 缓存自身引用，防止父对象先被销毁导致 this.gameObject 为 null
            var self = gameObject;

            // 先销毁其它根对象
            for (int i = 0; i < roots.Length; i++)
            {
                var go = roots[i];
                if (go != self)
                {
                    Destroy(go);
                }
            }

            // 最后销毁自身（避免循环中被销毁导致异常）
            if (self != null)
            {
                Destroy(self);
            }

            Log.Debug("DeadlineMgr: 当前日期不在允许范围内或检测到篡改，已删除当前场景的所有对象。");
        }

        /// <summary>
        /// 用户可见提示：场景清空前展示，避免用户面对无解释的黑屏。
        /// 编辑器弹对话框；运行时创建全屏黑底提示（动态对象不在场景根列表，不会被 Purge 销毁）。
        /// 编辑器（开发者本机）显示完整原因（当前日期 / 允许窗口 / 回拨）；
        /// 客户端只显示中性失败文案，不暴露「日期限制」的存在，避免用户顺着改系统时间或翻本地记录去绕过。
        /// </summary>
        private void ShowViolationNotice(string windowText)
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.DisplayDialog(
                "DeadlineMgr",
                "当前日期 " + currentDate + " 不在允许范围（" + windowText + "），或检测到系统时间被回拨。场景内容已被锁定。",
                "确定");
#else
            const string playerMessage = "程序启动失败，请联系供应商。";

            try
            {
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
#endif
        }
    }
}