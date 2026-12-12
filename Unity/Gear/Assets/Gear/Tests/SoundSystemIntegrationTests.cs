using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gear.Base;
using Gear.Framework.Runtime;
using Gear.Framework.Runtime.Resources;
using Gear.Framework.Runtime.Sound;
using NUnit.Framework;

namespace Gear.Tests
{
    public class SoundSystemIntegrationTests
    {
        private sealed class StubEntry : IGameEntry
        {
            public UniTask OnBeforeInitAsync() => UniTask.CompletedTask;
            public UniTask OnGameStartAsync() => UniTask.CompletedTask;
        }

        private GameEngine engine;
        private SoundSystem sound;

        [TearDown]
        public void TearDown()
        {
            engine?.Dispose();
            engine = null;
            sound = null;
        }

        [Test]
        public void Init_LoadsConfigAndCreatesDefaultPool()
        {
            sound = new SoundSystem { applyLowLatencyAudioSettings = false };
            engine = GameEngine.Create();
            InitResult result = engine
                .LaunchAsync(new StubEntry(), new List<ICustomSystem>
                {
                    new ResourcesSystem(),
                    sound,
                })
                .GetAwaiter().GetResult();

            Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
            Assert.IsTrue(sound.IsInited);
            Assert.Greater(sound.PooledSfxCount, 0, "默认 SoundItem 池应已创建");
        }

        [Test]
        public void StopSfx_DoesNotLeaveActiveInstances()
        {
            sound = new SoundSystem { applyLowLatencyAudioSettings = false };
            engine = GameEngine.Create();
            engine.LaunchAsync(new StubEntry(), new List<ICustomSystem>
            {
                new ResourcesSystem(),
                sound,
            }).GetAwaiter().GetResult();

            sound.StopSfx();
            Assert.AreEqual(0, sound.ActiveSfxCount);
        }
    }
}
