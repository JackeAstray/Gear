using Gear.Common;
using Gear.Base;
using Gear.Framework.Runtime.Resources;
using Gear.Framework.Runtime.Scene;
using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace Gear.Framework.Runtime.Sound
{
    public partial class SoundSystem
    {
        /// <summary>
        /// 设置音乐属性（供 GameOption 直接调用，避免反射）
        /// </summary>
        public void SetMusicProperties(float volume, bool muted)
        {
            EnsureAudioSource();
            targetVolume = muted ? 0f : volume;
            if (source != null)
            {
                source.volume = volume;
                source.mute = muted;
            }
            // 总线音量与 source.volume 叠加；未配置 Mixer 时 AudioMixerBus 安全 no-op。
            AudioMixerBus.SetBusVolume(musicMixer, AudioMixerBus.MusicVolumeParam, muted ? 0f : volume);
        }

        /// <summary>
        /// 配置可选 AudioMixer 总线。建议在 Init 前调用；已创建的池会在下次 Get 时应用 SFX Group。
        /// </summary>
        public void ConfigureAudioMixers(AudioMixer music, AudioMixerGroup musicGroup,
            AudioMixer sfx, AudioMixerGroup sfxGroup,
            AudioMixer ui = null, AudioMixerGroup uiGroup = null,
            AudioMixer voice = null, AudioMixerGroup voiceGroup = null)
        {
            musicMixer = music;
            musicMixerGroup = musicGroup;
            sfxMixer = sfx;
            sfxMixerGroup = sfxGroup;
            uiMixer = ui;
            uiMixerGroup = uiGroup;
            voiceMixer = voice;
            voiceMixerGroup = voiceGroup;

            EnsureAudioSource();
            if (source != null) source.outputAudioMixerGroup = musicMixerGroup;
        }

        /// <summary>把当前所有活跃 SFX 立即重路由到指定 Mixer Group。</summary>
        public void ApplySfxMixerGroup(AudioMixerGroup group)
        {
            sfxMixerGroup = group;
            foreach (var pair in sfxSources)
            {
                if (pair.Value != null) pair.Value.outputAudioMixerGroup = group;
            }
        }

        /// <summary>切换 BGM normal/ducking Snapshot；未配置 Snapshot 时 no-op。</summary>
        public void SetMusicDucked(bool ducked, float transitionSeconds = 0.2f)
        {
            AudioMixerSnapshot snapshot = ducked ? musicDuckedSnapshot : musicNormalSnapshot;
            AudioMixerBus.SwitchSnapshot(musicMixer, snapshot, transitionSeconds);
        }

        public void SetUiProperties(float volume, bool muted)
        {
            AudioMixerBus.SetBusVolume(uiMixer, AudioMixerBus.UiVolumeParam, muted ? 0f : volume);
        }

        public void SetVoiceProperties(float volume, bool muted)
        {
            AudioMixerBus.SetBusVolume(voiceMixer, AudioMixerBus.VoiceVolumeParam, muted ? 0f : volume);
        }

        /// <summary>
        /// 设置音效属性（批量更新所有活跃音效）
        /// </summary>
        public void SetSfxProperties(float volume, bool muted)
        {
            AudioMixerBus.SetBusVolume(sfxMixer, AudioMixerBus.SfxVolumeParam, muted ? 0f : volume);
            if (sfxObjects.Count == 0) return;
            // 使用可复用列表避免每次分配
            var snapshot = GetSpawnedList();
            foreach (var kvp in sfxObjects)
            {
                snapshot.Add(kvp.Key);
            }
            foreach (var obj in snapshot)
            {
                if (obj == null) continue;
                if (sfxItems.TryGetValue(obj, out SoundItem item) && item != null)
                    item.SetProperties(volume, muted);
            }
            snapshot.Clear();
        }

        /// <summary>
        /// 播放音乐
        /// </summary>
        /// <param name="index">音乐配置索引</param>
        /// <param name="volume">音量（null 表示使用默认音量）</param>
        public async UniTask PlayMusic(int index, float? volume = null)
        {
            if (!IsInited || soundConfigDict == null) return;
            if (soundConfigDict.TryGetValue(index, out SoundConfig soundConfig))
            {
                // 与 PlaySwitch 共用版本号：并发 PlayMusic/PlaySwitch 时最新调用优先，旧链 await 恢复后退出
                int version = ++musicSwitchVersion;
                CancelMusicFade(restoreVolume: true);
                AudioClip audioClip = await GetAudioClipAsync(soundConfig.Path, soundConfig.Name);
                if (!IsInited || version != musicSwitchVersion) return; // Clear 或更新的 PlayMusic/PlaySwitch
                if (audioClip != null)
                {
                    EnsureAudioSource();
                    if (source == null) return;

                    source.clip = audioClip;
                    source.volume = volume ?? GameOption.CurrentOption.musicVolume;
                    source.loop = true;
                    source.mute = GameOption.CurrentOption.musicMuted;
                    source.Play();
                    currentMusicIndex = index;
                }
            }
        }

        /// <summary>
        /// 播放BGM
        /// </summary>
        public void PlayMusic()
        {
            EnsureAudioSource();
            source?.Play();
        }

        /// <summary>
        /// 暂停BGM
        /// </summary>
        public void PauseMusic()
        {
            EnsureAudioSource();
            source?.Pause();
        }

        /// <summary>
        /// 结束背景音乐
        /// </summary>
        public void StopMusic()
        {
            EnsureAudioSource();
            source?.Stop();
        }

        /// <summary>
        /// 新曲加载成功后，淡出当前曲目并淡入新曲。
        /// </summary>
        /// <param name="index"></param>
        // 音乐切换版本号：最新调用优先，旧链在每次 await 恢复后校验版本并退出，
        // 避免并发 PlaySwitch 互相改写共享 fadeTcs/fadeState 导致淡入淡出被截断
        private int musicSwitchVersion;

        public async UniTask PlaySwitch(int index)
        {
            if (!IsInited || soundConfigDict == null ||
                !soundConfigDict.TryGetValue(index, out SoundConfig soundConfig))
                return;

            int version = ++musicSwitchVersion;
            AudioClip newClip = await GetAudioClipAsync(soundConfig.Path, soundConfig.Name);
            if (!IsInited || version != musicSwitchVersion) return; // Clear 或更新的 PlaySwitch
            if (newClip == null)
            {
                CancelMusicFade(restoreVolume: true);
                return;
            }

            // 只有确认新曲可用后才淡出，避免缺失资源让当前曲目静音。
            var fadeOutTask = FadeOut();
            await fadeOutTask;
            if (!IsInited || version != musicSwitchVersion) return;

            // 切换曲目并淡入
            EnsureAudioSource();
            if (source != null && newClip != null)
            {
                source.clip = newClip;
                source.volume = 0f;
                source.loop = true;
                source.mute = GameOption.CurrentOption.musicMuted;
                source.Play();
                currentMusicIndex = index;
            }
            if (version != musicSwitchVersion) return;
            await FadeIn();
        }

        /// <summary>
        /// 渐入（由 Update 驱动，避免每帧 async 状态机分配）
        /// </summary>
        private UniTask FadeIn()
        {
            EnsureAudioSource();
            if (source == null) return UniTask.CompletedTask;

            // 如果上一次淡入淡出尚未完成，先完成旧的 TCS 防止泄漏
            fadeTcs?.TrySetResult(false);

            fadeStartVolume = 0f;
            fadeTargetVolume = GameOption.CurrentOption.musicVolume;
            fadeTimer = 0f;
            fadeState = FadeState.FadingIn;
            fadeTcs = new UniTaskCompletionSource<bool>();
            return fadeTcs.Task;
        }

        private void CancelMusicFade(bool restoreVolume)
        {
            var pending = fadeTcs;
            fadeTcs = null;
            fadeState = FadeState.None;
            if (restoreVolume && source != null && source.isPlaying)
                source.volume = GameOption.CurrentOption.musicVolume;
            pending?.TrySetResult(false);
        }

        /// <summary>
        /// 渐出（由 Update 驱动，配合 UniTaskCompletionSource 实现零 GC）
        /// </summary>
        private UniTask FadeOut()
        {
            EnsureAudioSource();
            if (source == null) return UniTask.CompletedTask;

            // 如果上一次淡入淡出尚未完成，先完成旧的 TCS 防止泄漏
            fadeTcs?.TrySetResult(false);

            fadeStartVolume = source.volume;
            fadeTargetVolume = 0f;
            fadeTimer = 0f;
            fadeState = FadeState.FadingOut;
            fadeTcs = new UniTaskCompletionSource<bool>();
            return fadeTcs.Task;
        }

    }
}
