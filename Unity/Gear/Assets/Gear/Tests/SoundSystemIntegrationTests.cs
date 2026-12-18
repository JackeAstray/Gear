using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Gear.Base;
using Gear.Framework.Runtime;
using Gear.Framework.Runtime.Resources;
using Gear.Framework.Runtime.Sound;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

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

        [Test]
        public void CreatePool_PrewarmsThreeDistinctVoices()
        {
            StartSound();
            var prefab = new GameObject("Test prefab");
            var emitter = new GameObject("Test emitter");
            try
            {
                int before = sound.PooledSfxCount;
                sound.CreatePool(prefab, 3, emitter.transform);
                Assert.AreEqual(before + 3, sound.PooledSfxCount);
                for (int i = 0; i < 3; ++i)
                    Assert.IsNotNull(sound.Spawn(prefab, emitter.transform));
                Assert.AreEqual(before, sound.PooledSfxCount);
                Assert.AreEqual(3, emitter.transform.childCount);
            }
            finally
            {
                sound.Clear();
                if (emitter != null) Object.DestroyImmediate(emitter);
                if (prefab != null) Object.DestroyImmediate(prefab);
            }
        }

        [Test]
        public void Clear_DestroysVoicesParentedToExternalEmitter()
        {
            StartSound();
            var prefab = new GameObject("Test prefab", typeof(AudioSource));
            var emitter = new GameObject("Test emitter");
            try
            {
                var voice = sound.Spawn(prefab, emitter.transform);
                Assert.IsTrue(voice != null);
                sound.Clear();
                Assert.IsTrue(voice == null, "The external emitter voice must be destroyed");
                Assert.IsTrue(prefab != null, "The pool template must remain available");
                Assert.AreEqual(0, emitter.transform.childCount);
            }
            finally
            {
                if (emitter != null) Object.DestroyImmediate(emitter);
                if (prefab != null) Object.DestroyImmediate(prefab);
            }
        }

        [UnityTest]
        public IEnumerator PlaySfx_DoesNotThrottleDifferentClipsInSameFolder()
        {
            StartSound();
            var first = sound.PlaySfx(300001, loop: true);
            var second = sound.PlaySfx(300002, loop: true);
            var repeated = sound.PlaySfx(300001, loop: true);
            while (!first.GetAwaiter().IsCompleted) yield return null;
            first.GetAwaiter().GetResult();
            while (!second.GetAwaiter().IsCompleted) yield return null;
            second.GetAwaiter().GetResult();
            while (!repeated.GetAwaiter().IsCompleted) yield return null;
            repeated.GetAwaiter().GetResult();
            Assert.AreEqual(2, sound.ActiveSfxCount, "Immediate replay of the same clip remains throttled");
        }

        [UnityTest]
        public IEnumerator DirectMusicPlay_CancelsPreviousSwitchFade()
        {
            StartSound();
            var initial = sound.PlayMusic(100001);
            while (!initial.GetAwaiter().IsCompleted) yield return null;
            initial.GetAwaiter().GetResult();
            sound.fadeDuration = 0.5f;
            var previousSwitch = sound.PlaySwitch(100002);
            for (int i = 0; i < 3; i++)
            {
                sound.Update(0f, 0.05f);
                yield return null;
            }

            var latestPlay = sound.PlayMusic(100003);
            while (!latestPlay.GetAwaiter().IsCompleted) yield return null;
            latestPlay.GetAwaiter().GetResult();
            for (int i = 0; i < 15; i++)
            {
                sound.Update(0f, 0.1f);
                yield return null;
            }

            var sourceField = typeof(SoundSystem).GetField("source", BindingFlags.Instance | BindingFlags.NonPublic);
            var source = (AudioSource)sourceField.GetValue(sound);
            Assert.AreEqual(100003, sound.CurrentMusicIndex);
            Assert.IsTrue(source != null && source.isPlaying, "The superseded fade must not stop the latest music");
            Assert.IsTrue(previousSwitch.GetAwaiter().IsCompleted, "The superseded switch waiter must be released");
            yield return null;
        }

        [UnityTest]
        public IEnumerator SwitchToMissingMusic_KeepsCurrentTrackPlaying()
        {
            StartSound();
            var initial = sound.PlayMusic(100001);
            while (!initial.GetAwaiter().IsCompleted) yield return null;
            initial.GetAwaiter().GetResult();
            var source = (AudioSource)typeof(SoundSystem).GetField("source",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sound);
            Assert.IsTrue(source != null && source.isPlaying);
            var originalClip = source.clip;
            float originalVolume = source.volume;

            const int missingIndex = -100;
            const string missingName = "__GearTestMissingMusicClip__";
            var configs = (Dictionary<int, SoundConfig>)typeof(SoundSystem).GetField("soundConfigDict",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sound);
            configs.Add(missingIndex, new SoundConfig { Number = missingIndex, Path = "Sounds/", Name = missingName });
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("资源没有找到,路径为:Sounds/" + missingName));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("加载AudioClip失败: Sounds/" + missingName));
            sound.fadeDuration = 0.1f;
            var switching = sound.PlaySwitch(missingIndex);
            for (int frame = 0; frame < 300 && !switching.GetAwaiter().IsCompleted; frame++)
            {
                sound.Update(0f, 0.1f);
                yield return null;
            }
            Assert.IsTrue(switching.GetAwaiter().IsCompleted, "Missing clip lookup should finish");
            switching.GetAwaiter().GetResult();
            Assert.AreSame(originalClip, source.clip);
            Assert.AreEqual(originalVolume, source.volume, 0.0001f);
            Assert.IsTrue(source.isPlaying);
            Assert.AreEqual(100001, sound.CurrentMusicIndex);
        }

        [UnityTest]
        public IEnumerator Update_CapturesFixedNonLoopingSfxWorkload()
        {
            StartSound();
            const int voices = 32;
            const int updates = 1000;
            sound.minSfxRetriggerInterval = 0f;
            sound.maxConcurrentSfx = voices;

            // Slow the clip so every voice remains in lifetime tracking during the sample.
            var warmClip = sound.PlaySfx(300001, pitch: 0.01f, volume: 0f);
            for (int frame = 0; frame < 300 && !warmClip.GetAwaiter().IsCompleted; frame++)
                yield return null;
            Assert.IsTrue(warmClip.GetAwaiter().IsCompleted, "The sample clip must finish loading");
            warmClip.GetAwaiter().GetResult();

            for (int i = 1; i < voices; i++)
            {
                var play = sound.PlaySfx(300001, pitch: 0.01f, volume: 0f);
                Assert.IsTrue(play.GetAwaiter().IsCompleted, "The sample clip should be cached");
                play.GetAwaiter().GetResult();
            }
            Assert.AreEqual(voices, sound.ActiveSfxCount);
            for (int i = 0; i < 20; i++) sound.Update(0f, 0f);

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < updates; i++) sound.Update(0f, 0f);
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            long allocatedBytes = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(voices, sound.ActiveSfxCount);
            double totalMs = ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Debug.Log(System.FormattableString.Invariant(
                $"SoundUpdate voices={voices} updates={updates} totalMs={totalMs:F3} totalAllocatedBytes={allocatedBytes}"));
        }

        private void StartSound()
        {
            sound = new SoundSystem { applyLowLatencyAudioSettings = false };
            engine = GameEngine.Create();
            var result = engine.LaunchAsync(new StubEntry(), new List<ICustomSystem>
            {
                new ResourcesSystem(), sound,
            }).GetAwaiter().GetResult();
            Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
        }
    }
}
