using Gear.Common;
using Cysharp.Threading.Tasks;

namespace Gear.Framework.Runtime.UI
{
    /// <summary>
    /// <see cref="UIRouter"/> 的"页面返回值"部分：打开窗口时挂一个等待槽，窗口关闭时把结果交回来。
    ///
    /// <para>
    /// 三种结局：
    /// <list type="number">
    /// <item>窗口调用 <see cref="CloseWithResult{TResult}"/> → <c>HasValue = true</c>；</item>
    /// <item>窗口被直接关闭（点关闭按钮 / 场景切换）→ <c>HasValue = false</c>（视为取消）；</item>
    /// <item>窗口加载失败 → 立刻返回 <c>HasValue = false</c>，不会有人永远等下去。</item>
    /// </list>
    /// </para>
    /// </summary>
    public static partial class UIRouter
    {
        private static readonly WindowResultCoordinator pendingResults = new WindowResultCoordinator();

        /// <summary>
        /// 打开窗口并等待它回传结果（无参数版本）。
        /// </summary>
        public static UniTask<WindowResult<TResult>> PushForResultAsync<TWindow, TResult>()
            where TWindow : UIController
        {
            return PushForResultAsync<TWindow, NoWindowArgs, TResult>(NoWindowArgs.Default);
        }

        /// <summary>
        /// 打开窗口并等待它回传结果。
        /// </summary>
        /// <typeparam name="TWindow">窗口控制器类型</typeparam>
        /// <typeparam name="TArgs">窗口参数类型</typeparam>
        /// <typeparam name="TResult">结果类型</typeparam>
        /// <param name="args">窗口参数</param>
        /// <returns>窗口回传的结果；被直接关闭/加载失败时为 <see cref="WindowResult{T}.None"/></returns>
        public static async UniTask<WindowResult<TResult>> PushForResultAsync<TWindow, TArgs, TResult>(TArgs args)
            where TWindow : UIController
            where TArgs : IWindowArgs
        {
            string windowId = UIWindowCatalog.GetId(typeof(TWindow));

            if (!pendingResults.TryRegister<TResult>(windowId, out var slot))
            {
                Log.Warning("[UIRouter] {0} 已有等待中的结果请求，忽略本次", windowId);
                return WindowResult<TResult>.None;
            }

            try
            {
                UILoadState state = await PushAsync<TWindow, TArgs>(args);
                if (state?.uiWindow == null)
                {
                    // 加载失败：立刻返回取消，避免调用方永久等待
                    return WindowResult<TResult>.None;
                }

                return await slot.Task;
            }
            finally
            {
                pendingResults.Release(windowId, slot);
            }
        }

        /// <summary>
        /// 关闭栈顶窗口并回传结果（窗口内部的"确定/取消"按钮调这个）。
        /// </summary>
        /// <typeparam name="TResult">结果类型</typeparam>
        /// <param name="result">结果</param>
        /// <returns>是否成功关闭了一个窗口</returns>
        public static bool CloseWithResult<TResult>(TResult result)
        {
            // 模态窗口不一定进导航栈（UISystem.OpenWindow 直接打开的模态只登记在模态栈）。
            // 有模态时"确定/取消"必须关最上层模态，否则会把下层窗口关掉、模态反而留在屏幕上。
            string windowId = null;
            if (Modules.TryGet(out UISystem ui) && ui != null && ui.IsInited)
            {
                windowId = modalStack.TopOpen(ui.IsOpen);
            }
            if (string.IsNullOrEmpty(windowId)) windowId = stack.Top;

            if (string.IsNullOrEmpty(windowId))
            {
                Log.Warning("[UIRouter] CloseWithResult：栈为空，没有可关闭的窗口");
                return false;
            }
            return CloseWindowWithResult(windowId, result);
        }

        /// <summary>
        /// 关闭指定窗口并回传结果（不要求它在栈顶）。
        /// </summary>
        public static bool CloseWindowWithResult<TWindow, TResult>(TResult result)
            where TWindow : UIController
        {
            return CloseWindowWithResult(UIWindowCatalog.GetId(typeof(TWindow)), result);
        }

        /// <summary>
        /// 关闭指定窗口并回传结果（按窗口 Id）。
        /// 关闭抛异常时，将等待结果置为取消，并向关闭调用方传播原异常。
        /// </summary>
        public static bool CloseWindowWithResult<TResult>(string windowId, TResult result)
        {
            if (string.IsNullOrEmpty(windowId)) return false;

            var slot = pendingResults.Detach(windowId);

            if (!Modules.TryGet(out UISystem ui) || ui == null || !ui.IsInited)
            {
                slot?.Complete(result);
                return false;
            }

            bool wasOpen = ui.IsOpen(windowId);
            stack.Remove(windowId);
            try
            {
                ui.CloseWindow(windowId);
            }
            catch
            {
                slot?.Cancel("窗口关闭失败");
                throw;
            }
            slot?.Complete(result);
            return wasOpen;
        }

        internal static void NotifyDestroyed(string windowId)
        {
            if (string.IsNullOrEmpty(windowId)) return;
            stack.Remove(windowId);
            NotifyClosed(windowId);
            CancelPendingResult(windowId, "窗口被销毁");
        }

        private static void CancelPendingResult(string windowId, string reason)
        {
            if (string.IsNullOrEmpty(windowId)) return;
            pendingResults.Detach(windowId)?.Cancel(reason);
        }
    }
}
