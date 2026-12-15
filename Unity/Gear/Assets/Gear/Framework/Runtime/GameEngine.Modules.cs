using Gear.Common;
using Gear.Base;
using Cysharp.Threading.Tasks;
using R3;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using UnityEngine;

namespace Gear.Framework.Runtime
{
    public sealed partial class GameEngine
    {
        #region 模块
        /// <summary>
        /// 已注册的游戏模块（只读视图）。
        /// <para>
        /// 返回 <see cref="IReadOnlyList{T}"/> 而不是 <see cref="IList{T}"/>：调用方无法再绕过
        /// <see cref="AddModuleAsync"/> / <see cref="RemoveModule"/> 直接增删列表 —— 直接 Add 的模块
        /// 既不 Init 也不登记更新列表，只会得到"注册了但从不驱动"的僵尸模块。
        /// 视图对象只创建一次，每次访问不分配。
        /// </para>
        /// </summary>
        public IReadOnlyList<ICustomSystem> Modules =>
            modules == null ? Array.Empty<ICustomSystem>() :
            modulesView ?? (modulesView = new ReadOnlyCollection<ICustomSystem>(modules));

        /// <summary>模块列表本体（可写）；<see cref="Modules"/> 的只读视图缓存在下。</summary>
        private IList<ICustomSystem> modules;
        private IReadOnlyList<ICustomSystem> modulesView;

        /// <summary>
        /// 在已注册模块中查找第一个 <typeparamref name="T"/> 的实现（类型或接口），不存在时返回 null。
        /// 引擎层用它按接口取能力，避免直接引用具体模块类型。
        /// 走与 <see cref="TryGetModule"/> 相同的类型索引：精确类型 O(1)，接口退化为线性扫描。
        /// </summary>
        private T FindModule<T>() where T : class
        {
            if (modules == null) return null;
            return TryGetModule(typeof(T), out ICustomSystem module) ? module as T : null;
        }

        /// <summary>需要每帧 Update 的模块（预过滤，避免空调用）</summary>
        private readonly List<ISystemUpdatable> updatableModules = new List<ISystemUpdatable>();
        // 更新循环快照缓冲（复用，零分配）：模块 Update 内移除其他模块时列表收缩，
        // 直接倒序遍历会把同一模块同帧驱动两次
        private readonly List<ISystemUpdatable> updateSnapshot = new List<ISystemUpdatable>();

        /// <summary>
        /// 三个更新列表的"移除计数"。驱动循环在帧开始时记录一次，
        /// 只有计数变化过才需要逐模块做 Contains 复查（否则快照必然与列表一致）。
        /// 因此只有"移除"要自增：新增的模块当帧不在快照里，不影响一致性判断。
        /// </summary>
        private int updatableEpoch;
        private int fixedUpdateEpoch;
        private int lateUpdateEpoch;

        /// <summary>模块类型索引（快路径）：精确类型 → 模块实例，首次访问时按当前列表构建。</summary>
        private Dictionary<Type, ICustomSystem> moduleIndex;

        /// <summary>构建索引时的模块数量，用于检测列表被外部改动后重建。</summary>
        private int moduleIndexCount = -1;

        /// <summary>
        /// 按类型取模块：精确类型命中走字典（O(1)），接口/基类退化为线性扫描（保持
        /// "取第一个可赋值实现"的原语义）。列表可在运行期被 Add/RemoveModule 改动，
        /// 所以用数量做失效检测，外部直接改 <see cref="Modules"/> 列表也能自愈。
        /// </summary>
        internal bool TryGetModule(Type type, out ICustomSystem module)
        {
            module = null;
            IList<ICustomSystem> list = modules;
            if (list == null || list.Count == 0) return false;

            if (moduleIndex == null || moduleIndexCount != list.Count)
            {
                RebuildModuleIndex(list);
            }

            if (moduleIndex.TryGetValue(type, out module)) return true;

            // 接口或基类：保持原来的"第一个可赋值者"语义
            for (int i = 0; i < list.Count; i++)
            {
                ICustomSystem candidate = list[i];
                if (candidate != null && type.IsInstanceOfType(candidate))
                {
                    module = candidate;
                    return true;
                }
            }
            module = null;
            return false;
        }

        private void RebuildModuleIndex(IList<ICustomSystem> list)
        {
            if (moduleIndex == null) moduleIndex = new Dictionary<Type, ICustomSystem>(list.Count);
            else moduleIndex.Clear();

            for (int i = 0; i < list.Count; i++)
            {
                ICustomSystem candidate = list[i];
                if (candidate == null) continue;
                // 同一类型重复注册时保留先注册的那个（与原线性扫描"取第一个"语义一致）
                Type type = candidate.GetType();
                if (!moduleIndex.ContainsKey(type)) moduleIndex.Add(type, candidate);
            }
            moduleIndexCount = list.Count;
        }

        /// <summary>需要固定步长 FixedUpdate 的模块（预过滤，避免空调用）</summary>
        private readonly List<ISystemFixedUpdatable> fixedUpdateModules = new List<ISystemFixedUpdatable>();
        private readonly List<ISystemFixedUpdatable> fixedUpdateSnapshot = new List<ISystemFixedUpdatable>();

        /// <summary>需要 LateUpdate 的模块（预过滤，在 Update 之后、渲染之前驱动）</summary>
        private readonly List<ISystemLateUpdatable> lateUpdateModules = new List<ISystemLateUpdatable>();
        private readonly List<ISystemLateUpdatable> lateUpdateSnapshot = new List<ISystemLateUpdatable>();

        /// <summary>清理路径的可复用快照列表（避免每次 ClearModuleData 分配）</summary>
        private readonly List<ICustomSystem> clearSnapshot = new List<ICustomSystem>();

        /// <summary>启动取消链（外部 ct + 超时 + Dispose 取消），LaunchAsync 执行期间非 null</summary>
        private CancellationTokenSource launchCts;
        private readonly Dictionary<ICustomSystem, UniTaskCompletionSource<bool>> pendingAdds = new();

        /// <summary>
        /// 运行时注册模块（主线程调用）。引擎已运行时先执行 Init 再纳入更新列表；
        /// 同一模块的并发请求共享一次初始化。引擎销毁后不再接收注册。
        /// </summary>
        /// <returns>注册成功或已经注册返回 true，初始化失败或引擎不可用返回 false。</returns>
        public async UniTask<bool> AddModuleAsync(ICustomSystem module)
        {
            if (disposeStarted || State == EngineState.Failed) return false;
            if (module == null)
            {
                Log.Warning("[GameEngine] AddModuleAsync: module 为 null");
                return false;
            }
            if (modules == null)
            {
                Log.Warning("[GameEngine] AddModuleAsync: 模块列表未初始化（LaunchAsync 尚未调用）");
                return false;
            }
            if (modules.Contains(module))
            {
                Log.Debug("[GameEngine] 模块已注册，跳过: {0}", module.GetType().Name);
                return true;
            }

            if (pendingAdds.TryGetValue(module, out var pending)) return await pending.Task;
            var completion = new UniTaskCompletionSource<bool>();
            pendingAdds.Add(module, completion);
            bool registered = false;
            try
            {
                registered = await RegisterModuleAsync(module);
                return registered;
            }
            finally
            {
                pendingAdds.Remove(module);
                completion.TrySetResult(registered);
            }
        }

        private async UniTask<bool> RegisterModuleAsync(ICustomSystem module)
        {
            var target = modules;
            // Starting 阶段 InitModulesAsync 已结束，若在此阶段注册而不 Init，模块会
            // 以未初始化状态被每帧驱动（可能 NRE 或静默错乱）
            if (State == EngineState.Running || State == EngineState.Paused || State == EngineState.Starting)
            {
                try
                {
                    await module.Init();
                }
                catch (Exception ex)
                {
                    Log.Error("[GameEngine] 运行时模块 {0} Init 异常（未注册）: {1}", module.GetType().Name, ex.Message);
                    return false;
                }
            }

            // Init 等待期间可能退出或重新启动，旧请求不能写入新列表。
            if (disposeStarted || State == EngineState.Failed || !ReferenceEquals(target, modules))
            {
                bool adopted = Current?.modules?.Contains(module) == true ||
                    (Current != this && Current?.pendingAdds.ContainsKey(module) == true);
                if (!adopted)
                {
                    try { (module as ISystemDisposable)?.Clear(); }
                    catch (Exception ex) { Log.Error("[GameEngine] 未注册模块清理异常: {0}", ex.Message); }
                }
                return false;
            }
            modules.Add(module);

            // BeforeInit / Initializing 期间 modules 正是 InitModulesAsync 遍历的列表：
            // 它稍后会自己把该模块 Init 并登记进三个更新列表。这里再登记一次会让模块每帧被驱动两次。
            bool registeringUpdateLists =
                State == EngineState.Running || State == EngineState.Paused || State == EngineState.Starting;

            if (registeringUpdateLists)
            {
                // Contains 兜底：同一次启动里重复 AddModuleAsync 同一实例时也不重复登记
                if (module is ISystemUpdatable updatable && !updatableModules.Contains(updatable)) updatableModules.Add(updatable);
                if (module is ISystemFixedUpdatable fixedUpdatable && !fixedUpdateModules.Contains(fixedUpdatable)) fixedUpdateModules.Add(fixedUpdatable);
                if (module is ISystemLateUpdatable lateUpdatable && !lateUpdateModules.Contains(lateUpdatable)) lateUpdateModules.Add(lateUpdatable);
            }
            // 让类型索引在下一次 Modules.Get 时重建（数量变化即失效）
            moduleIndex = null;
            moduleIndexCount = -1;
            Log.Debug("[GameEngine] 模块已注册: {0}", module.GetType().Name);
            return true;
        }

        /// <summary>
        /// 运行时移除模块（主线程调用）：从列表与更新列表摘除，并清理其数据（ISystemDisposable.Clear）。
        /// 模块可在自身 Update 内调用（更新循环的越界防护已覆盖列表收缩场景）。
        /// </summary>
        /// <returns>是否移除成功（模块为 null/未注册返回 false）</returns>
        public bool RemoveModule(ICustomSystem module)
        {
            if (module == null || modules == null) return false;
            if (!modules.Remove(module))
            {
                Log.Warning("[GameEngine] RemoveModule: 模块未注册: {0}", module.GetType().Name);
                return false;
            }

            if (module is ISystemUpdatable updatable)
            {
                if (updatableModules.Remove(updatable)) updatableEpoch++;
            }
            if (module is ISystemFixedUpdatable fixedUpdatable)
            {
                if (fixedUpdateModules.Remove(fixedUpdatable)) fixedUpdateEpoch++;
            }
            if (module is ISystemLateUpdatable lateUpdatable)
            {
                if (lateUpdateModules.Remove(lateUpdatable)) lateUpdateEpoch++;
            }

            // 让类型索引在下一次 Modules.Get 时重建
            moduleIndex = null;
            moduleIndexCount = -1;

            if (module is ISystemDisposable disposable)
            {
                try
                {
                    disposable.Clear();
                }
                catch (Exception ex)
                {
                    Log.Error("[GameEngine] 模块 {0} Clear 异常（已隔离）: {1}", module.GetType().Name, ex.Message);
                }
            }
            Log.Debug("[GameEngine] 模块已移除: {0}", module.GetType().Name);
            return true;
        }
        #endregion
    }
}
