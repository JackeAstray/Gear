using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Gear.Framework.Runtime.Sound;

namespace Gear.EditorTools.Sound
{
    /// <summary>SoundSystem 运行时状态与快速操作。</summary>
    public sealed class GearSoundDebugWindow : EditorWindow
    {
        [MenuItem("Gear/开发与诊断/SoundSystem", false, 550)]
        public static void Open()
        {
            var window = GetWindow<GearSoundDebugWindow>();
            window.titleContent = new GUIContent("SoundSystem");
            window.minSize = new Vector2(360f, 260f);
            window.Show();
        }

        private double priorityBenchmarkMs;
        private int stressCount = 100;

        private void OnGUI()
        {
            SoundSystem sound = SoundSystem.GetOrInstance();
            if (sound == null)
            {
                EditorGUILayout.HelpBox("SoundSystem 单例不可用。", MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("状态", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("IsInited", sound.IsInited.ToString());
            EditorGUILayout.LabelField("Active SFX", sound.ActiveSfxCount.ToString());
            EditorGUILayout.LabelField("Pooled SFX", sound.PooledSfxCount.ToString());
            EditorGUILayout.LabelField("Cached Clips", sound.CachedAudioClipCount.ToString());
            EditorGUILayout.LabelField("Current Music Index", sound.CurrentMusicIndex.ToString());
            EditorGUILayout.LabelField("Max Concurrent SFX", sound.maxConcurrentSfx.ToString());
            EditorGUILayout.LabelField("Fade Duration", sound.fadeDuration.ToString("0.00"));

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("停止所有音效")) sound.StopSfx();
                if (GUILayout.Button("停止音乐")) sound.StopMusic();
            }

            if (sound.IsInited)
            {
                stressCount = Mathf.Max(1, EditorGUILayout.IntField("次数", stressCount));
                if (GUILayout.Button("压力测试：连续 PlaySfx"))
                {
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < stressCount; i++) _ = sound.PlaySfx(300001);
                    watch.Stop();
                    UnityEngine.Debug.Log($"[SoundSystem] 发起 {stressCount} 次 PlaySfx，耗时 {watch.Elapsed.TotalMilliseconds:0.00} ms");
                }
            }
            else
            {
                EditorGUILayout.HelpBox("SoundSystem 尚未 Init；上面是当前静态状态。", MessageType.Info);
            }

            if (GUILayout.Button("刷新")) Repaint();

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("优先级微基准", EditorStyles.boldLabel);
            if (GUILayout.Button("运行 1M 次距离优先级"))
            {
                var watch = Stopwatch.StartNew();
                for (int i = 0; i < 1000000; i++)
                {
                    SoundSystem.ComputeDistancePriority(
                        Vector3.zero, new Vector3(i % 50, 0f, 0f), 30f);
                }
                watch.Stop();
                priorityBenchmarkMs = watch.Elapsed.TotalMilliseconds;
            }
            EditorGUILayout.LabelField("耗时", priorityBenchmarkMs.ToString("0.00") + " ms");
        }
    }
}
