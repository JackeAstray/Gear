using System;
using System.Text;
using System.Security.Cryptography;
using UnityEngine;
using Gear.Common;

namespace Gear.Framework.Modules
{
    public partial class GachaSystem : MonoBehaviour
    {
        #region 保底状态持久化
        private const string PitySaveKey = "gacha_pity_save_v1";
        /// <summary>保底存档完整性盐：PlayerPrefs 明文 JSON 可被随手篡改，加 SHA256 校验提高篡改成本。
        /// 注意：客户端存档始终可被彻底清空（删 PlayerPrefs），权威保底必须由服务端下发。</summary>
        private const string PityHashSalt = "@Gear_GachaPity_v1";

        [Serializable]
        private class PitySaveData
        {
            public int pity5Star;
            public int pity4Star;
            public bool isGuaranteedUp5Star;
            public bool isGuaranteedUp4Star;
            public int last5StarPullCount;
            public bool isLastPullUp;
            /// <summary>完整性校验（SHA256，旧存档无此字段视为合法）</summary>
            public string integrityHash;
        }

        /// <summary>计算保底状态的完整性哈希</summary>
        private static string ComputePityHash(PitySaveData data)
        {
            string payload = string.Concat(
                data.pity5Star, "|", data.pity4Star, "|",
                data.isGuaranteedUp5Star, "|", data.isGuaranteedUp4Star, "|",
                data.last5StarPullCount, "|", data.isLastPullUp, "|", PityHashSalt);
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// 判定保底存档内容是否发生变化（值未变则无需落盘，避免无条件 Save 造成的无意义同步 IO）。
        /// 抽成纯函数是为了能在 Unity 之外直接断言 —— SavePityState 依赖 PlayerPrefs，脱离 Unity 无法执行。
        /// </summary>
        internal static bool PityStateChanged(string storedJson, string newJson)
        {
            return !string.Equals(storedJson ?? string.Empty, newJson ?? string.Empty, StringComparison.Ordinal);
        }

        /// <summary>
        /// 保存保底状态到 PlayerPrefs（SetString 为内存操作）。
        /// 落盘策略：<b>内容发生变化时立即落盘</b>（值未变则跳过，避免无条件 Save 造成的无意义同步 IO —— 与
        /// DeadlineMgr 的"变更才落盘"一致）；<paramref name="flush"/> 为 true 时无论是否变化都强制落盘，
        /// 供关键节点（账号登出/付费点）使用。
        /// 之所以不再只依赖"退出时统一落盘"：WebGL 关页不会可靠触发 OnApplicationQuit，
        /// 仅靠退出落盘会丢失保底进度（玩家资产级数据）；另有失焦/暂停钩子作为兜底。
        /// </summary>
        public void SavePityState(bool flush = false)
        {
            var data = new PitySaveData
            {
                pity5Star = pity5Star,
                pity4Star = pity4Star,
                isGuaranteedUp5Star = isGuaranteedUp5Star,
                isGuaranteedUp4Star = isGuaranteedUp4Star,
                last5StarPullCount = last5StarPullCount,
                isLastPullUp = isLastPullUp,
            };
            data.integrityHash = ComputePityHash(data);

            string json = JsonUtility.ToJson(data);
            bool changed = PityStateChanged(PlayerPrefs.GetString(PitySaveKey, string.Empty), json);
            PlayerPrefs.SetString(PitySaveKey, json);
            if (flush || changed) PlayerPrefs.Save();
        }

        /// <summary>从 PlayerPrefs 恢复保底状态（玩家重启后保底不清零，避免"重开"绕过保底）</summary>
        public void LoadPityState()
        {
            if (!PlayerPrefs.HasKey(PitySaveKey)) return;
            try
            {
                var data = JsonUtility.FromJson<PitySaveData>(PlayerPrefs.GetString(PitySaveKey));
                if (data == null) return;

                // 完整性校验：哈希不匹配（数据被篡改）时拒绝加载，保持默认状态
                if (!string.IsNullOrEmpty(data.integrityHash)
                    && !string.Equals(data.integrityHash, ComputePityHash(data), StringComparison.OrdinalIgnoreCase))
                {
                    Log.Warning("GachaSystem 保底存档完整性校验失败，已忽略篡改数据");
                    return;
                }

                // 值域钳制：防手改 PlayerPrefs 把计数改成负数/超限值
                pity5Star = Mathf.Clamp(data.pity5Star, 0, HARD_PITY_5STAR);
                pity4Star = Mathf.Clamp(data.pity4Star, 0, 10);
                isGuaranteedUp5Star = data.isGuaranteedUp5Star;
                isGuaranteedUp4Star = data.isGuaranteedUp4Star;
                last5StarPullCount = Mathf.Max(0, data.last5StarPullCount);
                isLastPullUp = data.isLastPullUp;
            }
            catch (Exception ex)
            {
                Log.Warning("GachaSystem 保底状态恢复失败: {0}", ex.Message);
            }
        }

        /// <summary>清空当前及持久化的保底状态（测试/重置账号）</summary>
        public void ResetPityState()
        {
            pity5Star = 0;
            pity4Star = 0;
            isGuaranteedUp5Star = false;
            isGuaranteedUp4Star = false;
            last5StarPullCount = 0;
            isLastPullUp = false;
            PlayerPrefs.DeleteKey(PitySaveKey);
            // DeleteKey 只改内存状态；WebGL 下关页不会可靠触发 OnApplicationQuit，不显式落盘则这次删除可能不生效
            // （与 DeadlineMgrEditor 删除注册表键后紧接 PlayerPrefs.Save() 的做法保持一致）
            PlayerPrefs.Save();
        }

        // 生命周期兜底落盘：WebGL 关页/切后台不一定触发 OnApplicationQuit，
        // 失焦与暂停是浏览器环境下最可靠的落盘时机（主路径仍是 SavePityState 的"值变化即落盘"）。
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) PlayerPrefs.Save();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) PlayerPrefs.Save();
        }

        private void OnApplicationQuit()
        {
            PlayerPrefs.Save();
        }
        #endregion
    }
}
