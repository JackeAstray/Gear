using System;
using UnityEngine;
using Gear.Common;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>圆角 X 形状：Size 控制整体大小，Thickness 控制叉臂粗细/圆角；软边走 ImageEx 的 Falloff/ShapeSoftness。</summary>
    [Serializable]
    public class RoundedXImg : IUIImageComponent
    {
        [SerializeField, Min(0.01f)] private float size = 0.5f;
        [SerializeField, Min(0f)] private float thickness = 0.1f;

        private static readonly int size_SP = Shader.PropertyToID("_RoundedXSize");
        private static readonly int thickness_SP = Shader.PropertyToID("_RoundedXThickness");

        public Material sharedMat { get; set; }
        public bool shouldModifySharedMat { get; set; }
        public RectTransform rectTransform { get; set; }
        public event EventHandler onComponentSettingsChanged;

        /// <summary>X 的整体大小（归一化短边）。</summary>
        public float Size
        {
            get => size;
            set
            {
                size = Mathf.Max(0.01f, value);
                if (shouldModifySharedMat) sharedMat.SetFloat(size_SP, size);
                onComponentSettingsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>叉臂粗细/圆角（归一化短边）。</summary>
        public float Thickness
        {
            get => thickness;
            set
            {
                thickness = Mathf.Max(0f, value);
                if (shouldModifySharedMat) sharedMat.SetFloat(thickness_SP, thickness);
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
        }

        public void InitValuesFromMaterial(ref Material material)
        {
            size = material.GetFloat(size_SP);
            thickness = material.GetFloat(thickness_SP);
        }

        public void ModifyMaterial(ref Material material, params object[] otherProperties)
        {
            material.SetFloat(size_SP, size);
            material.SetFloat(thickness_SP, thickness);
        }
    }
}
