using UnityEngine;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>
    /// ImageEx 全局画质档：Standard 跳过最重的三项叠加效果，Lite 跳过全部高成本效果，Full 保持完整。
    /// </summary>
    public static class GearImageExQuality
    {
        public enum Mode
        {
            Full = 0,
            Lite = 1,
            Standard = 2,
        }

        public const string LiteKeyword = "GEAR_UI_LITE";
        public const string StandardKeyword = "GEAR_UI_STANDARD";

        public static Mode Current { get; private set; } = Mode.Full;

        public static void SetMode(Mode mode)
        {
            Current = mode;
            Shader.DisableKeyword(LiteKeyword);
            Shader.DisableKeyword(StandardKeyword);
            if (mode == Mode.Lite) Shader.EnableKeyword(LiteKeyword);
            else if (mode == Mode.Standard) Shader.EnableKeyword(StandardKeyword);
        }

        public static void SetLite(bool lite) => SetMode(lite ? Mode.Lite : Mode.Full);

        public static void SetStandard(bool standard) => SetMode(standard ? Mode.Standard : Mode.Full);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = Mode.Full;
            Shader.DisableKeyword(LiteKeyword);
            Shader.DisableKeyword(StandardKeyword);
        }
    }
}
