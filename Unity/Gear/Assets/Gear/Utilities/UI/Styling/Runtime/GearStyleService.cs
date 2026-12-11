using System;
using System.Collections.Generic;
using Gear.Utilities.UI.ImageExtensions;
using UnityEngine;

namespace Gear.Utilities.UI.Styling
{
    /// <summary>
    /// 全局样式服务：保存当前预设、维护目标注册表、广播应用；应用时同步旧的 ImageEx 主题注册表，
    /// 让 <c>GearThemeColorTarget</c> / <c>ImageExThemeBinder</c> 仍然跟着换肤。
    /// </summary>
    public static class GearStyleService
    {
        public const string DefaultResourcePath = "UITheme/GearStyleDefault";
        public const string LightResourcePath = "UITheme/GearStyleLight";

        private static readonly List<IGearStyleHandler> Handlers = new List<IGearStyleHandler>(64);
        private static GearStylePreset current;

        /// <summary>当前预设；未显式设置时尝试从 Resources 读取默认预设。</summary>
        public static GearStylePreset Current
        {
            get
            {
                if (current == null) current = LoadDefault();
                return current;
            }
        }

        public static int HandlerCount => Handlers.Count;

        /// <summary>一次样式应用完成后的通知（预设、过渡时长）。</summary>
        public static event Action<GearStylePreset, float> StyleApplied;

        public static void Register(IGearStyleHandler handler)
        {
            if (handler == null || Handlers.Contains(handler)) return;
            Handlers.Add(handler);
        }

        public static void Unregister(IGearStyleHandler handler)
        {
            if (handler == null) return;
            Handlers.Remove(handler);
        }

        /// <summary>
        /// 应用预设：先同步旧主题，再广播给所有样式绑定器。
        /// 预设为空时不做任何事，避免误清空当前样式。
        /// </summary>
        public static void Apply(GearStylePreset preset, float transitionSeconds = 0.2f)
        {
            if (preset == null) return;

            current = preset;

            if (preset.Theme != null)
                GearThemeRegistry.Apply(preset.Theme, transitionSeconds);

            IGearStyleHandler[] snapshot = Handlers.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                IGearStyleHandler handler = snapshot[i];
                if (handler == null)
                {
                    Handlers.Remove(handler);
                    continue;
                }

                handler.ApplyStyle(preset, transitionSeconds);
            }

            StyleApplied?.Invoke(preset, transitionSeconds);
        }

        /// <summary>只应用到单个目标，不改变全局当前预设。</summary>
        public static void ApplyTo(IGearStyleHandler handler, GearStylePreset preset, float transitionSeconds = 0)
        {
            if (handler == null || preset == null) return;
            handler.ApplyStyle(preset, transitionSeconds);
        }

        public static GearStylePreset LoadDefault()
        {
            return Resources.Load<GearStylePreset>(DefaultResourcePath);
        }

        public static GearStylePreset LoadLight()
        {
            return Resources.Load<GearStylePreset>(LightResourcePath);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Handlers.Clear();
            current = null;
            StyleApplied = null;
        }

#if UNITY_EDITOR
        /// <summary>测试用：清空注册表与当前预设。</summary>
        public static void EditorReset()
        {
            Handlers.Clear();
            current = null;
        }
#endif
    }
}
