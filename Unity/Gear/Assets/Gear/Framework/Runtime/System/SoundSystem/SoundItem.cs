using UnityEngine;

namespace Gear.Framework.Runtime.Sound
{
    /// <summary>
    /// 声音对象
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SoundItem : MonoBehaviour
    {
        // PlayScheduled 调度偏移（秒），确保音频线程有足够时间处理
        private const float ScheduledOffset = 0.02f;

        private AudioSource source;
        private SoundSystem owner;

        private void Awake()
        {
            // 缓存AudioSource组件
            source = GetComponent<AudioSource>();
        }

        /// <summary>
        /// 处理声音对象
        /// </summary>
        /// <param name="audioClip">要播放的音频剪辑</param>
        /// <param name="emitter">声音发射源</param>
        /// <param name="loop">是否循环</param>
        /// <param name="volume">音量</param>
        /// <param name="mute">是否静音</param>
        /// <param name="pitch">音高</param>
        /// <param name="spatialBlend">3D 空间混合（0=纯 2D，1=纯 3D）</param>
        public void Processing(AudioClip audioClip, Transform emitter, bool loop, float volume, bool mute, float pitch = 1f, float spatialBlend = 0f)
        {
            Processing(owner ?? SoundSystem.GetOrInstance(), audioClip, emitter, loop, volume, mute, pitch, spatialBlend);
        }

        internal void Processing(SoundSystem system, AudioClip audioClip, Transform emitter, bool loop,
            float volume, bool mute, float pitch, float spatialBlend)
        {
            owner = system;
            if (audioClip == null)
            {
                // 如果没有有效的音频剪辑，则立即回收
                system.Recycle(gameObject);
                return;
            }

            if (emitter != null)
            {
                transform.parent = emitter;
            }
            else
            {
                // sfxRoot 可能已被 SoundSystem.Clear() 销毁并置 null（在途 PlaySfx 的 await 恢复交错）：
                // 判空并回收对象，避免 NRE 且防止已 Spawn 对象成为泄漏条目
                var root = system.sfxRoot;
                if (root == null)
                {
                    system.Recycle(gameObject);
                    return;
                }
                transform.parent = root.transform;
            }

            transform.localPosition = Vector3.zero;

            if (source == null) source = GetComponent<AudioSource>();
            source.clip = audioClip;
            source.volume = volume;
            source.loop = loop;
            source.mute = mute;
            source.pitch = pitch;
            // 3D 音效：设置空间混合比（AudioListener 相对位置与衰减曲线决定音量/声像）
            source.spatialBlend = Mathf.Clamp01(spatialBlend);

            // 使用 PlayScheduled 替代 Play，消除 Unity 音频线程调度抖动
            // 调度到当前 DSP 时间 + 20ms，确保音频线程有足够时间处理
            double scheduleTime = AudioSettings.dspTime + ScheduledOffset;
            source.PlayScheduled(scheduleTime);

            if (loop)
            {
                system.UntrackSfx(gameObject);
            }
            else
            {
                // 由 SoundSystem.Update 统一回收，避免每个短音效创建一个 UniTask。
                float clipDuration = Mathf.Abs(pitch) > 0f ? audioClip.length / Mathf.Abs(pitch) : audioClip.length;
                system.TrackSfx(gameObject, ScheduledOffset + clipDuration);
            }
        }

        /// <summary>
        /// 更新音量与静音状态（供 SetSfxProperties 批量调用）
        /// </summary>
        public void SetProperties(float volume, bool muted)
        {
            if (source != null)
            {
                source.volume = volume;
                source.mute = muted;
            }
        }

        /// <summary>对象被禁用/回收时移除统一回收表中的条目。</summary>
        private void OnDisable()
        {
            owner?.UntrackSfx(gameObject);
        }
    }
}
