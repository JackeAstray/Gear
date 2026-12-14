using System;
using UnityEngine;
using Gear.Common;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>圆环形状：Size/Thickness/Progress，StartAngle 和 Clockwise 控制弧段起点与方向；软边走 Falloff/ShapeSoftness。</summary>
    [Serializable]
    public class RingImg : IUIImageComponent
    {
        [SerializeField, Min(0.001f)] private float size = 1f;
        [SerializeField, Min(0.001f)] private float thickness = 0.2f;
        [SerializeField, Range(0f, 1f)] private float progress = 1f;
        [SerializeField, Range(0f, 360f)] private float startAngle = 90f;
        [SerializeField] private bool clockwise = true;

        private static readonly int size_SP = Shader.PropertyToID("_RingSize");
        private static readonly int thickness_SP = Shader.PropertyToID("_RingThickness");
        private static readonly int progress_SP = Shader.PropertyToID("_RingProgress");
        private static readonly int startAngle_SP = Shader.PropertyToID("_RingStartAngle");
        private static readonly int clockwise_SP = Shader.PropertyToID("_RingClockwise");

        public Material sharedMat { get; set; }
        public bool shouldModifySharedMat { get; set; }
        public RectTransform rectTransform { get; set; }
        public event EventHandler onComponentSettingsChanged;

        /// <summary>圆环外径（归一化短边，1 = 铺满短边）。</summary>
        public float Size
        {
            get => size;
            set
            {
                size = Mathf.Max(0.001f, value);
                if (shouldModifySharedMat) sharedMat.SetFloat(size_SP, size);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>环带粗细（归一化短边）。</summary>
        public float Thickness
        {
            get => thickness;
            set
            {
                thickness = Mathf.Max(0.001f, value);
                if (shouldModifySharedMat) sharedMat.SetFloat(thickness_SP, thickness);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>弧长进度：0 = 空，1 = 完整圆环。</summary>
        public float Progress
        {
            get => progress;
            set
            {
                progress = Mathf.Clamp01(value);
                if (shouldModifySharedMat) sharedMat.SetFloat(progress_SP, progress);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>弧段起始角度（度）：0=右，90=上，180=左，270=下。</summary>
        public float StartAngle
        {
            get => startAngle;
            set
            {
                startAngle = Mathf.Repeat(value, 360f);
                if (shouldModifySharedMat) sharedMat.SetFloat(startAngle_SP, startAngle);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>true=从 StartAngle 顺时针，false=逆时针。</summary>
        public bool Clockwise
        {
            get => clockwise;
            set
            {
                clockwise = value;
                if (shouldModifySharedMat) sharedMat.SetInt(clockwise_SP, clockwise ? 1 : 0);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Init(Material sharedMat, Material renderMat, RectTransform rectTransform)
        {
            this.sharedMat = sharedMat;
            shouldModifySharedMat = sharedMat == renderMat;
            this.rectTransform = rectTransform;
        }

        public void OnValidate()
        {
            Size = size;
            Thickness = thickness;
            Progress = progress;
            StartAngle = startAngle;
            Clockwise = clockwise;
        }

        public void InitValuesFromMaterial(ref Material material)
        {
            size = material.GetFloat(size_SP);
            thickness = material.GetFloat(thickness_SP);
            progress = material.GetFloat(progress_SP);
            startAngle = material.GetFloat(startAngle_SP);
            clockwise = material.GetInt(clockwise_SP) == 1;
        }

        public void ModifyMaterial(ref Material material, params object[] otherProperties)
        {
            material.SetFloat(size_SP, size);
            material.SetFloat(thickness_SP, thickness);
            material.SetFloat(progress_SP, progress);
            material.SetFloat(startAngle_SP, startAngle);
            material.SetInt(clockwise_SP, clockwise ? 1 : 0);
        }
    }
}
