using Gear.Common;
using Gear.Base;
using Gear.Framework.Runtime.Resources;
using Cysharp.Threading.Tasks;
using R3;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Gear.Framework.Runtime.UI
{
    public partial class UISystem
    {
        #region UI operation - open / close / pool
        /// <summary>
        /// 打开窗口（非复制）
        /// <summary>
        /// 打开窗口（字符串键）—— 保持现有 API 兼容
        /// </summary>
        internal UILoadState OpenWindow(string uiName, params object[] args)
        {
            if (!IsInited)
            {
                Log.Warning("[UISystem] OpenWindow({0}) 在未初始化/已清理时被调用，已忽略", uiName);
                return null;
            }
            // 新的打开意图覆盖此前"加载中关闭"的记录，否则刚打开就会被自动关闭
            pendingCloseRequests.Remove(uiName);

            //TODO: 需要先创建脚本对象，再根据脚本中的值进行加载资源
            UILoadState uiState;

            if (!uiStateCache.TryGetValue(uiName, out uiState))
            {
                uiState = LoadWindow(uiName, true, args);
                Log.Debug("[UISystem] OpenWindow({0}) LoadWindow → {1}", uiName, (uiState != null ? "OK" : "NULL"));
                if (uiState != null) NotifyOpened(uiName);
                return uiState;
            }

            if (!uiState.isOnInit)
            {
                uiState.isOnInit = true;
                if (uiState.uiWindow != null)
                {
                    // 用窗口自身初始化标志（池化复用场景 IsInitialized 已为 true，不再重复 OnInit）
                    if (!uiState.uiWindow.IsInitialized)
                    {
                        uiState.uiWindow.OnInit();
                        uiState.uiWindow.MarkInitialized();
                    }
                }
            }

            // Static 窗口关闭后实例仍在，状态停在 Closed；重开前先走 OnSpawned 回到 Ready，
            // 否则 OnOpen 会触发 Closed→Open 的非法转换告警（且焦点域不会重新置顶）。
            if (uiState.uiWindow != null && uiState.uiWindow.State == UIWindowState.Closed)
            {
                uiState.uiWindow.OnSpawned();
            }

            OnOpen(uiState, args);
            NotifyOpened(uiName);
            return uiState;
        }

        /// <summary>
        /// [推荐] 异步打开窗口 —— 走 LoadWindowAsync（Addressables 双轨加载，失败自动降级 Resources）。
        /// </summary>
        internal async UniTask<UILoadState> OpenWindowAsync(string uiName, params object[] args)
        {
            if (!IsInited)
            {
                Log.Warning("[UISystem] OpenWindowAsync({0}) 在未初始化/已清理时被调用，已忽略", uiName);
                return null;
            }
            // 同上：重新打开优先于加载期间记录的关闭意图
            pendingCloseRequests.Remove(uiName);

            UILoadState uiState;

            if (!uiStateCache.TryGetValue(uiName, out uiState))
            {
                uiState = await LoadWindowAsync(uiName, true, args);
                Log.Debug("[UISystem] OpenWindowAsync({0}) LoadWindowAsync → {1}", uiName, (uiState != null ? "OK" : "NULL"));
                if (uiState != null) NotifyOpened(uiName);
                return uiState;
            }

            if (!uiState.isOnInit)
            {
                uiState.isOnInit = true;
                if (uiState.uiWindow != null)
                {
                    if (!uiState.uiWindow.IsInitialized)
                    {
                        uiState.uiWindow.OnInit();
                        uiState.uiWindow.MarkInitialized();
                    }
                }
            }

            // Static 窗口关闭后实例仍在，状态停在 Closed；重开前先走 OnSpawned 回到 Ready，
            // 否则 OnOpen 会触发 Closed→Open 的非法转换告警（且焦点域不会重新置顶）。
            if (uiState.uiWindow != null && uiState.uiWindow.State == UIWindowState.Closed)
            {
                uiState.uiWindow.OnSpawned();
            }

            OnOpen(uiState, args);
            NotifyOpened(uiName);
            return uiState;
        }

        /// <summary>
        /// 打开成功后同步给路由层：登记模态并重算下层阻断。
        /// 这样直接调用 <c>OpenWindow(Async)</c>（不经过 UIRouter）的 Modal 窗口也能正确阻断下层。
        /// 路由层自身的 NotifyPushed 重复调用是幂等的（同一 Id Remove 再 Add）。
        /// </summary>
        private void NotifyOpened(string uiName)
        {
            if (string.IsNullOrEmpty(uiName)) return;

            // 记录打开顺序：模态阻断需要区分"模态之前/之后"打开的窗口。
            if (uiStateCache.TryGetValue(uiName, out var state) && state.uiWindow != null)
            {
                state.uiWindow.OpenSequence = ++openSequence;
            }

            var descriptor = UIWindowCatalog.Get(uiName);
            UIRouter.NotifyPushed(uiName, descriptor.Modal);
        }

        /// <summary>
        /// [推荐] 类型安全的异步打开窗口 —— 通过 UIController 类型名自动推断 UI 名称。
        /// 使用方式：Modules.Get&lt;UISystem&gt;().OpenWindowAsync&lt;PopupUIPlane&gt;(args);
        /// </summary>
        public async UniTask<UILoadState> OpenWindowAsync<T>(params object[] args) where T : UIController
        {
            return await OpenWindowAsync(UIWindowCatalog.GetId(typeof(T)), args);
        }

        /// <summary>
        /// [推荐] 类型安全的打开窗口重载 —— 通过 <c>[UIWindow]</c> 的 Id（未标注时回退类名）推断 UI 名称。
        /// 使用方式：Modules.Get&lt;UISystem&gt;().OpenWindow&lt;PopupUIPlane&gt;(args);
        /// 优点：编译时检查、重构安全、无字符串拼写错误。
        /// </summary>
        /// <typeparam name="T">UI 控制器类型</typeparam>
        /// <param name="args">打开参数</param>
        public UILoadState OpenWindow<T>(params object[] args) where T : UIController
        {
            // 必须走 catalog Id：窗口可能用 [UIWindow("SomeId")] 声明了与类名不同的 Id，
            // 直接用 typeof(T).Name 会把它当成另一个窗口（开两份、IsOpen 永远 false）。
            string uiName = UIWindowCatalog.GetId(typeof(T));
            return OpenWindow(uiName, args);
        }

        /// <summary>
        /// 关闭窗口
        /// </summary>
        /// <param name="t"></param>
        public void CloseWindow(Type t)
        {
            CloseWindow(UIWindowCatalog.GetId(t));
        }

        /// <summary>
        /// 关闭窗口
        /// </summary>
        /// <typeparam name="T"></typeparam>
        public void CloseWindow<T>()
        {
            CloseWindow(typeof(T));
        }

        /// <summary>
        /// 关闭窗口
        /// </summary>
        /// <param name="name"></param>
        public void CloseWindow(string name)
        {
            UILoadState uiState;

            // 未开始Load
            if (!uiStateCache.TryGetValue(name, out uiState))
            {
                // 异步加载尚未完成：窗口还没登记，但用户已经点了关闭/返回。
                // 记下关闭意图，加载完成后立即关闭并按"取消"返回（否则取消操作会变成"弹出窗口"）。
                if (windowLoadGate.IsInflight(name))
                {
                    pendingCloseRequests.Add(name);
                    Log.Debug("[CloseWindow] 窗口 {0} 正在加载，已登记关闭意图", name);
                    return;
                }

                Log.Error("[CloseWindow]没有加载的UIWindow: {0}", name);
                return;
            }

            // LoadWindow 为同步加载，不存在“加载中”状态，无需 isLoading 分支
            // 判空防护：窗口 GameObject 被外部销毁（极端并发/误删）时不得 NRE 中断关闭流程
            if (uiState?.uiWindow == null)
            {
                Log.Warning("[CloseWindow] uiWindow 已不存在，移除残留缓存项: {0}", name);
                uiStateCache.Remove(name);
                // 窗口实例没了也要解除它可能留下的模态阻断，否则下层 UI 永久不可交互。
                UIRouter.NotifyClosed(name);
                return;
            }
            uiState.uiWindow.gameObject.SetActive(false);

            uiState.uiWindow.OnClose();

            // 订阅者异常隔离：坏订阅者不应中断 CloseWindow 后续的窗口销毁
            try
            {
                OnCloseSubject.OnNext(uiState.uiWindow);
            }
            catch (Exception ex)
            {
                Log.Error("OnCloseSubject 订阅者异常（已隔离）: {0}", ex.Message);
            }

            // 直接调用 UISystem.CloseWindow 时 UIRouter 的关闭订阅可能从未安装
            // （EnsureHooked 原本只在 PushAsync 里调用）。不在这里补一次，模态窗口关闭后
            // 它给下层加的 CanvasGroup.interactable=false 永远不会还原。NotifyClosed 幂等，
            // 已安装订阅时重复调用只多一次 Recompute。
            UIRouter.NotifyClosed(name);

            if (!uiState.isStaticUI)
            {
                DestroyWindow(name);
            }
        }

        /// <summary>
        /// 销毁所有具有LoadState的窗口。请小心使用。
        /// </summary>
        public void DestroyAllWindows()
        {
            CloseAllWindows();

            List<string> LoadList = new List<string>(uiStateCache.Keys);
            foreach (string item in LoadList)
            {
                DestroyWindow(item);
            }
        }

        /// <summary>
        /// 关闭全部窗口
        /// </summary>
        public void CloseAllWindows()
        {
            // 重入守卫：CloseWindow 会触发用户 OnClose 回调。回调里再调一次 CloseAllWindows 时，
            // 内层 closeBuffer.Clear() 会把外层正在按索引倒序遍历的列表清空（越界或漏关窗口）。
            // 内层直接返回即可 —— 外层本来就在关闭全部窗口。
            if (closingAllWindows) return;
            closingAllWindows = true;
            try
            {
                // 复用成员缓冲（避免每次批量关闭 new List 分配）
                closeBuffer.Clear();
                foreach (KeyValuePair<string, UILoadState> uiWindow in uiStateCache)
                {
                    if (IsOpen(uiWindow.Key))
                    {
                        closeBuffer.Add(uiWindow.Key);
                    }
                }

                for (int i = closeBuffer.Count - 1; i >= 0; i--)
                {
                    CloseWindow(closeBuffer[i]);
                }
            }
            finally
            {
                closeBuffer.Clear();
                closingAllWindows = false;
            }
        }

        /// <summary>
        /// 销毁窗口
        /// </summary>
        /// <param name="uiName"></param>
        /// <param name="destroyImmediate"></param>
        public void DestroyWindow(string uiName)
        {
            UILoadState uiState;
            uiStateCache.TryGetValue(uiName, out uiState);
            if (uiState == null || uiState.uiWindow == null)
            {
                Log.Warning("{0} 已被销毁", uiName);
                return;
            }

            // 池化路径：白名单内的轻量窗口放池复用（消除反复 DestroyImmediate/Instantiate 的 GC 与 Canvas 重建）；
            // 同帧关闭再打开时从池取出同一对象，天然避免双实例
            // 池化：窗口声明了 [UIWindow(Pooled = true)] 或仍在老白名单里就复用。
            // 老白名单保留是为了不破坏现有工程的显式配置。
            bool poolable = UIWindowCatalog.Get(uiName).Pooled;
            if (enableWindowPool && poolable)
            {
                PoolWindow(uiName, uiState.uiWindow.gameObject);
            }
            else
            {
                // 使用 DestroyImmediate 立即销毁：Destroy 延迟到帧末，若同帧内重新打开同名窗口，
                // LoadWindow 会实例化新对象而旧对象尚未销毁 → 短暂双实例。
                // UI 窗口关闭时本应停止自身协程/动画，立即销毁是安全且符合预期的。
                UnityEngine.Object.DestroyImmediate(uiState.uiWindow.gameObject);
            }

            uiState.uiWindow = null;
            uiStateCache.Remove(uiName);
            UIRouter.NotifyDestroyed(uiName);
        }

        /// <summary>窗口放回对象池：调用 OnDespawned 钩子 → 挂池根并隐藏。池满直接销毁当前对象。</summary>
        private void PoolWindow(string uiName, GameObject windowObj)
        {
            // Clear() 已销毁 UI 根（uiRoot=null）：不再池化，直接销毁，避免窗口挂到根层级成为孤儿对象
            if (uiRoot == null)
            {
                UnityEngine.Object.DestroyImmediate(windowObj);
                return;
            }
            if (!windowPool.TryGetValue(uiName, out var stack))
            {
                stack = new Stack<GameObject>();
                windowPool[uiName] = stack;
            }
            if (stack.Count >= Mathf.Max(0, maxPooledWindowsPerName))
            {
                UnityEngine.Object.DestroyImmediate(windowObj);
                return;
            }

            var controller = windowObj.GetComponent<UIController>();
            if (controller != null)
            {
                try { controller.OnDespawned(); }
                catch (Exception ex) { Log.Warning("[UISystem] {0} OnDespawned 异常（已隔离）: {1}", uiName, ex.Message); }
            }
            windowObj.transform.SetParent(uiRoot != null ? uiRoot.transform : null);
            windowObj.SetActive(false);
            stack.Push(windowObj);
        }

        /// <summary>从对象池取出窗口（无则返回 null）。fake-null 对象自动丢弃。</summary>
        private GameObject GetPooledWindow(string uiName)
        {
            if (!enableWindowPool) return null;
            if (!windowPool.TryGetValue(uiName, out var stack) || stack.Count == 0) return null;

            var go = stack.Pop();
            if (go == null) return null; // 池内对象被外部销毁（fake-null）：丢弃

            var controller = go.GetComponent<UIController>();
            if (controller != null)
            {
                try { controller.OnSpawned(); }
                catch (Exception ex) { Log.Warning("[UISystem] {0} OnSpawned 异常（已隔离）: {1}", uiName, ex.Message); }
            }
            return go;
        }
        #endregion
    }
}
