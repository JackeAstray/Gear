using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gear.Common;

namespace Gear.Framework.Runtime.UI
{
    /// <summary>管理 UI 主线程上的结果等待槽，摘除与完成分开以支持同步重入。</summary>
    internal sealed class WindowResultCoordinator
    {
        /// <summary>等待结果的槽（非泛型接口，便于按窗口 Id 存放）。</summary>
        internal interface IWindowResultSlot
        {
            void Complete(object value);
            void Cancel(string reason);
        }

        internal sealed class WindowResultSlot<TResult> : IWindowResultSlot
        {
            private readonly UniTaskCompletionSource<WindowResult<TResult>> source =
                new UniTaskCompletionSource<WindowResult<TResult>>();

            public UniTask<WindowResult<TResult>> Task => source.Task;

            public void Complete(object value)
            {
                if (value is TResult typed)
                {
                    source.TrySetResult(new WindowResult<TResult>(typed));
                }
                else
                {
                    Log.Warning("[UIRouter] 窗口回传的结果类型不符：期望 {0}，实际 {1}，按取消处理",
                        typeof(TResult).Name, value?.GetType().Name ?? "null");
                    source.TrySetResult(WindowResult<TResult>.None);
                }
            }

            public void Cancel(string reason)
            {
                if (!string.IsNullOrEmpty(reason))
                {
                    Log.Debug("[UIRouter] 窗口结果取消：{0}", reason);
                }
                source.TrySetResult(WindowResult<TResult>.None);
            }
        }

        private readonly Dictionary<string, IWindowResultSlot> pending =
            new Dictionary<string, IWindowResultSlot>(StringComparer.Ordinal);

        internal bool TryRegister<TResult>(string id, out WindowResultSlot<TResult> slot)
        {
            if (pending.ContainsKey(id))
            {
                slot = null;
                return false;
            }

            slot = new WindowResultSlot<TResult>();
            pending.Add(id, slot);
            return true;
        }

        internal void Release(string id, IWindowResultSlot slot)
        {
            // 旧等待者恢复时，同名窗口可能已经注册了一个新请求。
            if (pending.TryGetValue(id, out var current) && ReferenceEquals(current, slot))
                pending.Remove(id);
        }

        internal IWindowResultSlot Detach(string id)
        {
            if (!pending.TryGetValue(id, out var slot)) return null;
            pending.Remove(id);
            return slot;
        }

        internal IWindowResultSlot[] DetachAll()
        {
            if (pending.Count == 0) return Array.Empty<IWindowResultSlot>();
            var slots = new IWindowResultSlot[pending.Count];
            pending.Values.CopyTo(slots, 0);
            pending.Clear();
            return slots;
        }
    }
}
