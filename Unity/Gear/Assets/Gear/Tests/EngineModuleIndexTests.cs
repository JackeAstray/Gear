using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Gear.Framework.Runtime;
using Gear.Base;
using NUnit.Framework;
using R3;
using UnityEngine.TestTools;

namespace Gear.Tests
{
    /// <summary>
    /// <see cref="Modules"/> 类型索引（快路径）的 EditMode 测试。
    ///
    /// <para>
    /// 与 <c>ModulesAccessorTests</c> 的分工：那个只覆盖"引擎未启动 / 未注册"的失败路径，
    /// 永远走不到类型索引；索引只在引擎持有模块列表时才存在，所以这里真的把引擎跑起来。
    /// </para>
    ///
    /// <para>
    /// 覆盖三件事：精确类型命中、基类/派生类的回退扫描、以及模块增删后索引必须失效重建。
    /// </para>
    /// </summary>
    public class EngineModuleIndexTests
    {
        private abstract class BaseModule : ICustomSystem
        {
            public double InitProgress => 100;
            public UniTask Init() => UniTask.CompletedTask;
        }

        private sealed class ModuleA : ICustomSystem
        {
            public double InitProgress => 100;
            public UniTask Init() => UniTask.CompletedTask;
        }

        private sealed class DerivedModule : BaseModule
        {
        }

        private sealed class ModuleC : ICustomSystem
        {
            public double InitProgress => 100;
            public UniTask Init() => UniTask.CompletedTask;
        }

        private sealed class StubEntry : IGameEntry
        {
            public UniTask OnBeforeInitAsync() => UniTask.CompletedTask;
            public UniTask OnGameStartAsync() => UniTask.CompletedTask;
        }

        private GameEngine engine;

        [TearDown]
        public void TearDown()
        {
            // 必须销毁：Modules 读的是 GameEngine.Current，残留实例会让其他测试拿到脏状态
            engine?.Dispose();
            engine = null;
        }

        private void Launch(params ICustomSystem[] modules)
        {
            engine = GameEngine.Create();
            InitResult result = engine
                .LaunchAsync(new StubEntry(), new List<ICustomSystem>(modules))
                .GetAwaiter().GetResult();
            Assert.IsTrue(result.IsSuccess, "引擎启动失败：" + result.ErrorMessage);
        }

        private sealed class PendingModule : ICustomSystem, ISystemDisposable
        {
            public readonly UniTaskCompletionSource Ready = new UniTaskCompletionSource();
            public int Clears;
            public double InitProgress => 0;
            public UniTask Init() => Ready.Task;
            public void Clear() => Clears++;
        }

        private sealed class ClearProbe : ICustomSystem, ISystemDisposable
        {
            public int ClearCalls;
            public Action OnClear;
            public double InitProgress => 100;
            public UniTask Init() => UniTask.CompletedTask;
            public void Clear()
            {
                ClearCalls++;
                OnClear?.Invoke();
            }
        }

        private sealed class ClearLastProbe : ICustomSystem, ISystemDisposable, ISystemClearLast
        {
            private readonly string name;
            private readonly List<string> order;

            public ClearLastProbe(string name, List<string> order)
            {
                this.name = name;
                this.order = order;
            }

            public double InitProgress => 100;
            public UniTask Init() => UniTask.CompletedTask;
            public void Clear() => order.Add(name);
        }

        private sealed class CancellableModule : ICustomSystem, ICustomSystemCancellableInit
        {
            public readonly UniTaskCompletionSource Ready = new UniTaskCompletionSource();
            public CancellationToken Token;
            public double InitProgress => 100;
            public UniTask Init() => throw new InvalidOperationException("Expected cancellable Init");
            public UniTask Init(CancellationToken ct)
            {
                Token = ct;
                return Ready.Task;
            }
        }

        private sealed class InitProbe : ICustomSystem
        {
            public int InitCalls;
            public double InitProgress => 100;
            public UniTask Init()
            {
                InitCalls++;
                return UniTask.CompletedTask;
            }
        }

        [Test]
        public void ClearModuleData_IgnoresRecursiveClear()
        {
            var first = new ClearProbe();
            var next = new ClearProbe();
            Launch(first, next);
            first.OnClear = () =>
            {
                first.OnClear = null;
                engine.ClearModuleData();
            };

            Assert.DoesNotThrow(engine.ClearModuleData);
            Assert.AreEqual(1, first.ClearCalls);
            Assert.AreEqual(1, next.ClearCalls);
            engine.Dispose();
            Assert.IsNull(GameEngine.Current);
        }

        [Test]
        public void ClearModuleData_DisposeFromCallback_FinishesCurrentPassOnce()
        {
            var first = new ClearProbe();
            var next = new ClearProbe();
            Launch(first, next);
            first.OnClear = engine.Dispose;

            engine.ClearModuleData();

            Assert.AreEqual(1, first.ClearCalls);
            Assert.AreEqual(1, next.ClearCalls);
            Assert.IsNull(GameEngine.Current);
            Assert.IsEmpty(engine.Modules);
        }

        [Test]
        public void ClearModuleData_ClearsEveryClearLastModuleAfterConsumers()
        {
            var order = new List<string>();
            var firstProvider = new ClearLastProbe("first provider", order);
            var consumer = new ClearProbe { OnClear = () => order.Add("consumer") };
            var secondProvider = new ClearLastProbe("second provider", order);
            Launch(firstProvider, consumer, secondProvider);

            engine.ClearModuleData();

            CollectionAssert.AreEqual(new[] { "consumer", "first provider", "second provider" }, order);
        }

        [Test]
        public void Launch_RetryFromFailedState_ClearsOldModulesAndKeepsRetryCancellation()
        {
            engine = GameEngine.Create();
            var oldModule = new ClearProbe();
            var newModule = new ClearProbe();
            var pending = new CancellableModule();
            using var firstCancellation = new CancellationTokenSource();
            using var retryCancellation = new CancellationTokenSource();
            firstCancellation.Cancel();
            int oldClearsAtRetry = -1;
            UniTask<InitResult> retry = default;
            using var subscription = GameEngine.OnStateChangedSubject.Subscribe(state =>
            {
                if (state != EngineState.Failed || oldClearsAtRetry >= 0) return;
                oldClearsAtRetry = oldModule.ClearCalls;
                retry = engine.LaunchAsync(new StubEntry(),
                    new List<ICustomSystem> { newModule, pending }, retryCancellation.Token);
            });

            LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("初始化被外部取消"));
            var first = engine.LaunchAsync(new StubEntry(),
                new List<ICustomSystem> { oldModule }, firstCancellation.Token);
            Assert.IsFalse(first.GetAwaiter().GetResult().IsSuccess);
            Assert.AreEqual(1, oldClearsAtRetry);
            Assert.AreEqual(0, newModule.ClearCalls);
            Assert.IsFalse(retry.GetAwaiter().IsCompleted);

            LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("初始化被外部取消"));
            retryCancellation.Cancel();
            bool completedOnCancellation = retry.GetAwaiter().IsCompleted;
            pending.Ready.TrySetResult();
            Assert.IsTrue(completedOnCancellation);
            Assert.IsFalse(retry.GetAwaiter().GetResult().IsSuccess);
            Assert.AreEqual(1, newModule.ClearCalls);
        }

        [Test]
        public void Launch_ModuleReturningAfterDispose_DoesNotStartNextModule()
        {
            engine = GameEngine.Create();
            var pending = new CancellableModule();
            var next = new InitProbe();
            var launch = engine.LaunchAsync(new StubEntry(), new List<ICustomSystem> { pending, next });
            Assert.IsTrue(pending.Token.CanBeCanceled);
            Assert.IsFalse(launch.GetAwaiter().IsCompleted);

            engine.Dispose();
            Assert.IsTrue(pending.Token.IsCancellationRequested);
            pending.Ready.TrySetResult();

            Assert.IsFalse(launch.GetAwaiter().GetResult().IsSuccess);
            Assert.AreEqual(0, next.InitCalls);
            Assert.IsEmpty(engine.InitReport);
        }

        [Test]
        public void Dispose_StopsPlayingAndEmptiesView()
        {
            Launch(new ModuleA());
            engine.Dispose();
            Assert.IsFalse(GameEngine.IsAppPlaying);
            Assert.IsEmpty(engine.Modules);
        }

        [Test]
        public void Launch_PausedRestartRejectsNestedLaunchAndStopsIfClearDisposes()
        {
            var previous = new ClearProbe();
            var nestedModule = new InitProbe();
            var restartModule = new InitProbe();
            Launch(previous);
            engine.SetPaused(true);
            Assert.IsTrue(engine.IsPaused);
            UniTask<InitResult> nested = default;
            previous.OnClear = () =>
            {
                nested = engine.LaunchAsync(new StubEntry(), new List<ICustomSystem> { nestedModule });
                engine.Dispose();
            };

            var restart = engine.LaunchAsync(new StubEntry(), new List<ICustomSystem> { restartModule });

            Assert.IsFalse(nested.GetAwaiter().GetResult().IsSuccess);
            Assert.IsFalse(restart.GetAwaiter().GetResult().IsSuccess);
            Assert.AreEqual(0, nestedModule.InitCalls);
            Assert.AreEqual(0, restartModule.InitCalls);
            Assert.AreEqual(EngineState.Disposed, engine.State);
            Assert.IsNull(GameEngine.Current);
            Assert.IsEmpty(engine.Modules);
        }

        [Test]
        public void DisposedEngine_RejectsLaunch()
        {
            Launch(new ModuleA());
            engine.Dispose();
            var result = engine.LaunchAsync(new StubEntry(), new List<ICustomSystem> { new ModuleA() })
                .GetAwaiter().GetResult();
            Assert.IsFalse(result.IsSuccess);
            Assert.IsNull(GameEngine.Current);
        }

        [Test]
        public void AddModule_DisposedDuringInit_CleansUpWithoutRegistering()
        {
            Launch(new ModuleA());
            var module = new PendingModule();
            var adding = engine.AddModuleAsync(module);
            engine.Dispose();
            module.Ready.TrySetResult();
            Assert.IsFalse(adding.GetAwaiter().GetResult());
            Assert.AreEqual(1, module.Clears);
        }

        [Test]
        public void AddModule_PreviousEngineCannotClearNewRegistration()
        {
            Launch(new ModuleA());
            var module = new PendingModule();
            var adding = engine.AddModuleAsync(module);
            engine.Dispose();
            Launch(new ModuleA());
            var current = engine.AddModuleAsync(module);
            module.Ready.TrySetResult();
            Assert.IsFalse(adding.GetAwaiter().GetResult());
            Assert.IsTrue(current.GetAwaiter().GetResult());
            Assert.AreEqual(0, module.Clears);
        }

        [Test]
        public void AddModule_ConcurrentRequests_RegisterOnce()
        {
            Launch(new ModuleA());
            var module = new PendingModule();
            var first = engine.AddModuleAsync(module);
            var second = engine.AddModuleAsync(module);
            module.Ready.TrySetResult();
            Assert.IsTrue(first.GetAwaiter().GetResult());
            Assert.IsTrue(second.GetAwaiter().GetResult());
            Assert.AreEqual(2, engine.Modules.Count);
        }

        [Test]
        public void Get_ExactType_ReturnsRegisteredInstance()
        {
            var a = new ModuleA();
            Launch(a, new ModuleC());

            Assert.AreSame(a, Modules.Get<ModuleA>());
            Assert.IsTrue(Modules.Contains<ModuleA>());
        }

        [Test]
        public void Get_BaseType_FallsBackToAssignableScan()
        {
            var derived = new DerivedModule();
            Launch(new ModuleA(), derived);

            Assert.AreSame(derived, Modules.Get<BaseModule>(),
                "精确类型没命中时应退回线性扫描，保持“取第一个可赋值实现”的原语义");
        }

        [Test]
        public void RemoveModule_InvalidatesIndex()
        {
            var a = new ModuleA();
            var c = new ModuleC();
            Launch(a, c);

            Assert.AreSame(a, Modules.Get<ModuleA>());

            Assert.IsTrue(engine.RemoveModule(a), "移除已注册模块应成功");

            Assert.IsFalse(Modules.Contains<ModuleA>(), "移除后索引必须失效，不能继续返回旧模块");
            Assert.Throws<InvalidOperationException>(() => Modules.Get<ModuleA>());
            Assert.AreSame(c, Modules.Get<ModuleC>(), "移除一个模块不应影响其他模块的解析");
        }

        [Test]
        public void AddModuleAsync_InvalidatesIndex()
        {
            Launch(new ModuleA());

            Assert.IsFalse(Modules.Contains<ModuleC>());

            var c = new ModuleC();
            bool added = engine.AddModuleAsync(c).GetAwaiter().GetResult();
            Assert.IsTrue(added, "引擎运行期注册模块应成功");

            Assert.AreSame(c, Modules.Get<ModuleC>(), "新注册的模块必须立刻能被解析到");
        }
    }
}
