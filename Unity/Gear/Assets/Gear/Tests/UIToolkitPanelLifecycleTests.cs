using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Gear.Framework.Runtime.UIToolkit;
using System;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gear.Tests
{
    /// <summary>
    /// UIToolkitPanel 的打开钩子契约：<c>OnOpen</c> 负责同步状态，异步逻辑走 <c>OnOpenAsync</c>，
    /// 异常由基类统一记录（取代此前的 <c>async void</c> 写法）。
    /// </summary>
    public class UIToolkitPanelLifecycleTests
    {
        private sealed class ProbePanel : UIToolkitPanel
        {
            public int OpenCount;
            public object LastData;
            public bool ThrowOnOpen;

            protected override async UniTask OnOpenAsync(object data)
            {
                OpenCount++;
                LastData = data;
                if (ThrowOnOpen) throw new InvalidOperationException("probe-panel-boom");
                await UniTask.CompletedTask;
            }
        }

        private sealed class SyncThrowPanel : UIToolkitPanel
        {
            protected override UniTask OnOpenAsync(object data) => throw new InvalidOperationException("sync-open");
        }

        private sealed class PendingOpenPanel : UIToolkitPanel
        {
            public readonly UniTaskCompletionSource Gate = new UniTaskCompletionSource();
            public int Calls;
            public CancellationToken Token;
            protected override UniTask OnOpenAsync(object data, CancellationToken cancellationToken)
            {
                Calls++;
                Token = cancellationToken;
                return Gate.Task;
            }
        }

        [Test]
        public void OpenHook_ConcurrentCallsShareResult_AndCloseCancelsWaiters()
        {
            var panel = new PendingOpenPanel();
            panel.OnOpen();
            var first = panel.WaitForOpen();
            panel.OnOpen();
            var second = panel.WaitForOpen();
            Assert.IsTrue(panel.IsOpening);
            Assert.AreEqual(1, panel.Calls);
            panel.OnClose();
            Assert.IsTrue(panel.Token.IsCancellationRequested);
            Assert.AreEqual(PanelOpenStatus.Cancelled, first.GetAwaiter().GetResult().Status);
            Assert.AreEqual(PanelOpenStatus.Cancelled, second.GetAwaiter().GetResult().Status);
            panel.Gate.TrySetResult();
            Assert.IsFalse(panel.IsOpen);
            Assert.AreEqual(PanelOpenStatus.Cancelled, panel.WaitForOpen().GetAwaiter().GetResult().Status);
        }

        [Test]
        public void OpenHook_WaitsForCompletion()
        {
            var panel = new PendingOpenPanel();
            panel.OnOpen();
            var result = panel.WaitForOpen();
            Assert.IsFalse(result.GetAwaiter().IsCompleted);
            panel.Gate.TrySetResult();
            Assert.AreSame(panel, result.GetAwaiter().GetResult().Panel);
            Assert.IsFalse(panel.IsOpening);
        }

        [Test]
        public void OnOpen_ThrowBeforeReturningTask_IsIsolated()
        {
            LogAssert.Expect(LogType.Error,
                new Regex(@"\[UIToolkitPanel\] SyncThrowPanel\.OnOpen 异常: System\.InvalidOperationException: sync-open"));
            Assert.DoesNotThrow(() => new SyncThrowPanel().OnOpen());
        }

        private sealed class ClosingPanel : UIToolkitPanel
        {
            public int Calls;
            public Action Closing;
            public override void OnClose()
            {
                if (++Calls == 1) Closing();
                base.OnClose();
            }
        }

        [Test]
        public void ClosePanel_ReentrantClose_PreservesReplacement()
        {
            var system = new UIToolkitSystem();
            var field = typeof(UIToolkitSystem).GetField("panelInstances",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var panels = (System.Collections.Generic.IDictionary<string, UIToolkitPanel>)field.GetValue(system);
            var replacement = new ProbePanel();
            var old = new ClosingPanel();
            panels.Add("Settings", old);
            old.Closing = () =>
            {
                system.ClosePanel("Settings");
                panels["Settings"] = replacement;
            };
            system.ClosePanel("Settings");
            Assert.AreEqual(1, old.Calls);
            Assert.AreSame(replacement, panels["Settings"]);
        }

        [Test]
        public void CloseWithoutRoot_IsSafe()
        {
            var panel = new ProbePanel();
            panel.OnOpen();
            panel.OnClose();
            Assert.IsFalse(panel.IsOpen);
        }

        [Test]
        public void OnOpen_InvokesAsyncHookOnce()
        {
            var panel = new ProbePanel();

            panel.OnOpen(null);

            Assert.AreEqual(1, panel.OpenCount, "OnOpen 应触发一次 OnOpenAsync");
            Assert.IsTrue(panel.IsOpen, "OnOpen 应立即置 IsOpen（不等待异步逻辑）");
        }

        [Test]
        public void OnOpen_PassesDataToAsyncHook()
        {
            var panel = new ProbePanel();
            var payload = new object();

            panel.OnOpen(payload);

            Assert.AreSame(payload, panel.LastData, "OnOpen(data) 的参数应原样传给 OnOpenAsync");
        }

        [Test]
        public void OnOpen_AsyncHookThrows_IsIsolatedFromCaller()
        {
            var panel = new ProbePanel { ThrowOnOpen = true };

            LogAssert.Expect(LogType.Error,
                new Regex(@"\[UIToolkitPanel\] ProbePanel\.OnOpen 异常: System\.InvalidOperationException: probe-panel-boom"));
            Assert.DoesNotThrow(() => panel.OnOpen(null),
                "OnOpenAsync 的异常不得抛给打开流程的调用方");
            var result = panel.WaitForOpen().GetAwaiter().GetResult();
            Assert.AreEqual(PanelOpenStatus.Failed, result.Status);
            Assert.IsInstanceOf<InvalidOperationException>(result.Error);

            Assert.AreEqual(1, panel.OpenCount);
            Assert.IsTrue(panel.IsOpen, "异常不应回滚已置位的 IsOpen");
        }
    }
}
