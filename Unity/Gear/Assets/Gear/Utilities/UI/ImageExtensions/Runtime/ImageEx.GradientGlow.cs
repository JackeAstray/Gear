using UnityEngine;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>
    /// GradientEffect 的边缘辉光扩展：开启后 BorderGlow 的颜色取自同一套 Local 渐变；
    /// 屏幕空间渐变回退 _BorderGlowColor。
    /// </summary>
    public partial class ImageEx
    {
        [SerializeField, Tooltip("渐变同时应用到边缘辉光（Local 空间）")]
        private bool gradientGlow;

        private static readonly int gradientGlow_Sp = Shader.PropertyToID("_GradientGlow");

        public bool GradientGlow
        {
            get => gradientGlow;
            set
            {
                if (gradientGlow == value) return;
                gradientGlow = value;
                SetMaterialDirty();
            }
        }
    }
}
