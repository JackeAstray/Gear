using UnityEngine;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>
    /// GradientEffect 的描边扩展：开启后 SDF 描边使用同一套渐变（仅 Local 空间；屏幕空间回退描边色）。
    /// 独立 partial，避免把参数继续塞进 Properties.Transition。
    /// </summary>
    public partial class ImageEx
    {
        [SerializeField, Tooltip("渐变同时应用到 SDF 描边（Local 空间）")]
        private bool gradientOutline;

        private static readonly int gradientOutline_Sp = Shader.PropertyToID("_GradientOutline");

        public bool GradientOutline
        {
            get => gradientOutline;
            set
            {
                if (gradientOutline == value) return;
                gradientOutline = value;
                SetMaterialDirty();
            }
        }
    }
}
