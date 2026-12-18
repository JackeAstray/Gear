using Gear.Common;
using Gear.Base;
using Gear.Framework.Runtime.Resources;
using Gear.Framework.Runtime.Scene;
using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace Gear.Framework.Runtime.Sound
{
    public partial class SoundSystem
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern bool GearAudio_IsBluetoothRoute();
#endif

        #region 播放声音
        /// <summary>
        /// 播放声音
        /// </summary>
        /// <param name="index">声音配置索引</param>
        /// <param name="emitter">声音发射器（3D 音效时建议传入，决定声源位置）</param>
        /// <param name="loop">是否循环</param>
        /// <param name="volume">音量（null 用全局设置）</param>
        /// <param name="pitch">音高</param>
        /// <param name="spatialBlend">3D 空间混合（0=纯 2D，1=纯 3D；>0 时未传 emitter 会在原点播放）</param>
        public async UniTask PlaySfx(int index, Transform emitter = null, bool loop = false, float? volume = null, float pitch = 1f, float spatialBlend = 0f, int priority = 0, SoundBus bus = SoundBus.Sfx)
        {
            try
            {
                if (IsInited && soundConfigDict != null && soundConfigDict.TryGetValue(index, out SoundConfig soundConfig))
                {
                    // 同音效限流：在 await 之前判断，防止连点瞬间叠发多个加载协程与同声源实例
                    if (minSfxRetriggerInterval > 0f)
                    {
                        string clipKey = string.Concat(soundConfig.Path, soundConfig.Name);
                        float now = Time.unscaledTime;
                        if (lastSfxPlayTimes.TryGetValue(clipKey, out float last)
                            && now - last < minSfxRetriggerInterval)
                        {
                            return;
                        }
                        // 音效路径数量可能随内容增长；限制字典规模，避免长期运行只增不减。
                        if (lastSfxPlayTimes.Count > 512) lastSfxPlayTimes.Clear();
                        lastSfxPlayTimes[clipKey] = now;
                    }

                    AudioClip clip = await GetAudioClipAsync(soundConfig.Path, soundConfig.Name);
                    // await 恢复后复查：Clear() 可能已销毁 sfxRoot（代次校验已让 clip 为 null，
                    // 但 cachedSfxPrefab/sfxRoot 仍需检查，否则 Spawn 访问 sfxRoot.transform 抛 NRE）
                    if (clip != null && cachedSfxPrefab != null && sfxRoot != null && IsInited)
                    {
                        bool occluded;
                        float occlusionStrength;
                        priority = ResolvePriority(priority, emitter, out occluded, out occlusionStrength);
                        if (!EnsureSfxCapacity(priority)) return;
                        GameObject go = Spawn(cachedSfxPrefab);
                        if (go != null)
                        {
                            if (emitter == null && spatialBlend > 0f)
                            {
                                // 3D 音效未指定发射器：提示并保持在世界原点播放
                                Log.Warning("PlaySfx: 索引 {0} 的 spatialBlend>0 但未传 emitter，将在世界原点播放 3D 音效", index);
                            }

                            // Spawn 已登记 SoundItem；Processing 内部负责设置 emitter 父子关系，
                            // 这里不再重复 SetParent。
                            if (!sfxItems.TryGetValue(go, out SoundItem soundObj))
                                soundObj = go.GetComponent<SoundItem>();
                            if (soundObj != null)
                            {
                                float effectiveVolume = volume ?? GameOption.CurrentOption.sfxVolume;
                                if (occluded)
                                {
                                    float curveValue = occlusionVolumeCurve != null
                                        ? Mathf.Clamp01(occlusionVolumeCurve.Evaluate(occlusionStrength))
                                        : 1f;
                                    effectiveVolume *= Mathf.Clamp01(occlusionVolumeFactor) * curveValue;
                                }
                                sfxPriorities[go] = priority;
                                AudioMixerGroup busGroup = bus == SoundBus.Ui ? uiMixerGroup
                                    : bus == SoundBus.Voice ? voiceMixerGroup : sfxMixerGroup;
                                if (busGroup != null && sfxSources.TryGetValue(go, out AudioSource busSource))
                                    busSource.outputAudioMixerGroup = busGroup;
                                soundObj.Processing(this, clip, emitter, loop, effectiveVolume, GameOption.CurrentOption.sfxMuted, pitch, spatialBlend);
                            }
                            else
                            {
                                Log.Warning("PlaySfx: SoundItem 组件缺失于 {0}", go.name);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("PlaySfx 异常: {0}", ex.Message);
            }
        }

        /// <summary>纯函数：距离越近优先级越高，范围外为 0。</summary>
        public static int ComputeDistancePriority(Vector3 listener, Vector3 emitter, float range, int maxPriority = 100)
        {
            float safeRange = Mathf.Max(0.01f, range);
            float distance = Vector3.Distance(listener, emitter);
            float t = Mathf.Clamp01(1f - distance / safeRange);
            return Mathf.Clamp(Mathf.RoundToInt(t * Mathf.Max(0, maxPriority)), 0, Mathf.Max(0, maxPriority));
        }

        private int ResolvePriority(int explicitPriority, Transform emitter, out bool occluded, out float occlusionStrength)
        {
            occluded = false;
            occlusionStrength = 1f;
            if (!useDistancePriority || emitter == null) return explicitPriority;

            if (listenerTransform == null)
            {
                var listener = UnityEngine.Object.FindFirstObjectByType<AudioListener>();
                if (listener != null) listenerTransform = listener.transform;
            }
            if (listenerTransform == null) return explicitPriority;

            int priority = ComputeDistancePriority(listenerTransform.position, emitter.position, distancePriorityRange);
            Vector3 from = listenerTransform.position;
            Vector3 to = emitter.position;
            if (occlusionMask.value != 0 &&
                Physics.Linecast(from, to, out RaycastHit hit, occlusionMask, QueryTriggerInteraction.Ignore))
            {
                occluded = true;
                priority -= Mathf.Max(0, occlusionPriorityPenalty);
                float totalDistance = Vector3.Distance(from, to);
                // 0 = 遮挡物紧贴听者，1 = 遮挡物紧贴声源
                occlusionStrength = totalDistance > 0.001f ? Mathf.Clamp01(hit.distance / totalDistance) : 1f;
            }
            return priority;
        }

        /// <summary>注册非循环音效的到期时间，由 SoundSystem.Update 统一回收。</summary>
        internal void TrackSfx(GameObject obj, float durationSeconds)
        {
            if (obj == null) return;
            sfxStopTimes[obj] = Time.unscaledTime + Mathf.Max(0f, durationSeconds);
        }

        internal void UntrackSfx(GameObject obj)
        {
            if (obj == null) return;
            sfxStopTimes.Remove(obj);
            sfxPriorities.Remove(obj);
        }

        private void UpdateSfxLifetimes()
        {
            if (sfxStopTimes.Count == 0) return;
            using (updateSfxLifetimesMarker.Auto())
            {
            float now = Time.unscaledTime;
            List<GameObject> due = null;

            foreach (var pair in sfxStopTimes)
            {
                if (pair.Key == null)
                {
                    // Unity fake-null：直接从表里移除，不能进入 Recycle(due) 分支。
                    sfxStopTimes.Remove(pair.Key);
                    sfxPriorities.Remove(pair.Key);
                    continue;
                }
                if (now >= pair.Value)
                    (due ?? (due = GetSpawnedList())).Add(pair.Key);
            }

            if (due == null) return;
            for (int i = 0; i < due.Count; i++)
            {
                GameObject obj = due[i];
                if (obj == null)
                {
                    sfxStopTimes.Remove(obj);
                    continue;
                }
                Recycle(obj);
            }
            due.Clear();
            }
        }

        private bool EnsureSfxCapacity(int priority)
        {
            int cap = Mathf.Max(0, maxConcurrentSfx);
            if (cap <= 0 || sfxObjects.Count < cap) return true;
            using var _ = evictSfxMarker.Auto();

            GameObject victim = null;
            int lowestPriority = int.MaxValue;
            float earliestStop = float.MaxValue;

            foreach (var pair in sfxObjects)
            {
                GameObject obj = pair.Key;
                if (obj == null) continue;
                sfxPriorities.TryGetValue(obj, out int p);
                sfxStopTimes.TryGetValue(obj, out float stop);
                if (p < lowestPriority || (p == lowestPriority && stop < earliestStop))
                {
                    lowestPriority = p;
                    earliestStop = stop;
                    victim = obj;
                }
            }

            // 容量已满时优先淘汰低优先级；如果新音效优先级更低，仍然替换最旧实例。
            if (victim == null) return false;
            Recycle(victim);
            return sfxObjects.Count < cap;
        }

        /// <summary>
        /// 停止所有音效
        /// </summary>
        public void StopSfx()
        {
            RecycleAll();
        }
        #endregion

        /// <summary>
        /// 应用自适应音频设置：
        /// - 有线耳机/扬声器：使用较小 DSP buffer 以降低延迟
        /// - 蓝牙耳机：使用较大 DSP buffer，因为蓝牙 A2DP 自带 150-300ms 延迟，
        ///   过小的 buffer 反而导致音频欠载（卡顿/爆音），无法降低实际延迟
        /// </summary>
        private void ApplyLowLatencyAudioSettings()
        {
            if (audioSettingsApplied) return;
            try
            {
                var config = AudioSettings.GetConfiguration();

                // 判断是否使用蓝牙音频输出
                bool isBluetooth = IsBluetoothAudioActive();

#if UNITY_ANDROID || UNITY_IOS
                if (isBluetooth)
                {
                    // 蓝牙模式：使用较大缓冲确保音频流稳定
                    // 蓝牙瓶颈在传输层，DSP buffer 大小不影响实际听到的延迟
                    config.dspBufferSize = 1024;
                    Log.Debug("[AudioSettings] 检测到蓝牙音频，使用最佳性能模式 (Buffer: 1024)");
                }
                else
                {
                    // 有线/扬声器模式：使用适中缓冲
                    // 256 对很多安卓设备过于激进，512 在有线模式下延迟可接受
                    config.dspBufferSize = 512;
                    Log.Debug("[AudioSettings] 有线/扬声器模式 (Buffer: 512)");
                }
#else
                config.dspBufferSize = 512; // 桌面端平衡延迟与性能
#endif
                config.speakerMode = AudioSpeakerMode.Stereo;
                config.sampleRate = 0;
                config.numVirtualVoices = 32;
                config.numRealVoices = 16;

                if (AudioSettings.Reset(config))
                {
                    audioSettingsApplied = true;
                    Log.Debug("[AudioSettings] 音频配置已应用 DSP Buffer: {0} samples, Bluetooth: {1}", config.dspBufferSize, isBluetooth);
                }
                else
                {
                    Log.Debug("[AudioSettings] 音频配置重置失败，使用系统默认");
                }
            }
            catch (System.Exception ex)
            {
                Log.Warning("[AudioSettings] 音频配置异常: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 检测当前是否使用蓝牙音频输出（A2DP 或 SCO）
        /// </summary>
        private bool IsBluetoothAudioActive()
        {
            if (bluetoothAudioProbe != null) return bluetoothAudioProbe();
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var audioManager = new AndroidJavaClass("android.media.AudioManager"))
                using (var context = new AndroidJavaClass("com.unity3d.player.UnityPlayer")
                    .GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    var service = context.Call<AndroidJavaObject>("getSystemService", "audio");
                    if (service == null) return false;

                    bool isBluetoothA2dpOn = service.Call<bool>("isBluetoothA2dpOn");
                    bool isBluetoothScoOn = service.Call<bool>("isBluetoothScoOn");
                    return isBluetoothA2dpOn || isBluetoothScoOn;
                }
            }
            catch
            {
                // 检测失败时保守估计，使用较大 buffer
                return true;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                return GearAudio_IsBluetoothRoute();
            }
            catch
            {
                // 原生插件不可用时保持有线策略。
                return false;
            }
#else
            return false;
#endif
        }

    }
}
