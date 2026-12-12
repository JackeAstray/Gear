using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Gear.Framework.Runtime.Sound
{
    /// <summary>
    /// SoundSystem 的资产化配置。放到 Resources/ScriptableObjects/SoundSystemSettings.asset 后，
    /// Init 会自动读取；避免把池、Mixer、预热等参数写死在代码里。
    /// </summary>
    [CreateAssetMenu(menuName = "Gear/Sound System Settings", fileName = "SoundSystemSettings")]
    public sealed class SoundSystemSettings : ScriptableObject
    {
        [Header("播放")]
        [Min(0f)] public float fadeDuration = 3f;
        [Min(0f)] public float minSfxRetriggerInterval = 0.05f;
        public bool applyLowLatencyAudioSettings = true;
        [Min(0)] public int maxConcurrentSfx = 0;
        public bool useDistancePriority = false;
        [Min(1f)] public float distancePriorityRange = 30f;
        public LayerMask occlusionMask;
        [Min(0)] public int occlusionPriorityPenalty = 25;
        [Range(0f, 1f)] public float occlusionVolumeFactor = 0.6f;
        [Tooltip("X=遮挡物距离比例，Y=额外音量系数")]
        public AnimationCurve occlusionVolumeCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
        [Tooltip("启动时预热的 SoundConfig Number")]
        public List<int> preloadAudioIndices = new List<int>();

        [Header("对象池")]
        public List<StartupPool> startupPools = new List<StartupPool>();

        [Header("AudioMixer（可选）")]
        public AudioMixer musicMixer;
        public AudioMixerGroup musicMixerGroup;
        public AudioMixer sfxMixer;
        public AudioMixerGroup sfxMixerGroup;
        public AudioMixer uiMixer;
        public AudioMixerGroup uiMixerGroup;
        public AudioMixer voiceMixer;
        public AudioMixerGroup voiceMixerGroup;

        [Header("Music Ducking（可选 Snapshot）")]
        public AudioMixerSnapshot musicNormalSnapshot;
        public AudioMixerSnapshot musicDuckedSnapshot;
    }
}
