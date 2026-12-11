using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gear.Utilities.UI.ImageExtensions
{
    /// <summary>布尔运算类型。</summary>
    public enum ShapeOperandOperation
    {
        Union = 0,
        Subtract = 1,
        Intersect = 2,
        Exclude = 3,
    }

    [Serializable]
    public struct ShapeOperand
    {
        public ImageEx target;
        public ShapeOperandOperation operation;
        [Range(0f, 0.25f)] public float smoothing;
    }

    /// <summary>
    /// ImageEx partial：多操作数 Combine（最多 4 个）。
    /// 语义参考通用 SDF 布尔组合（Gear 自研实现）：Union / Subtract / Intersect / Exclude，
    /// 操作数引用同一 Canvas 上的另一个 ImageEx；shader 只消费中心的相对矩形，不复制目标网格。
    /// </summary>
    public partial class ImageEx
    {
        public const int MaxShapeOperands = 4;

        private static readonly int operandEnabled_Sp = Shader.PropertyToID("_GearOperandEnabled");
        private static readonly int operandCenterSize_Sp = Shader.PropertyToID("_GearOperandCenterSize");
        private static readonly int operandShape_Sp = Shader.PropertyToID("_GearOperandShape");
        private static readonly int operandOp_Sp = Shader.PropertyToID("_GearOperandOp");
        private static readonly int operandSmoothing_Sp = Shader.PropertyToID("_GearOperandSmoothing");
        private static readonly int operandCorner_Sp = Shader.PropertyToID("_GearOperandCorner");

        private static readonly int operandCount_Sp = Shader.PropertyToID("_GearOperandCount");
        private static readonly int operandCenterSizeArray_Sp = Shader.PropertyToID("_GearOperandCenterSizeArr");
        private static readonly int operandShapeArray_Sp = Shader.PropertyToID("_GearOperandShapeArr");
        private static readonly int operandOpArray_Sp = Shader.PropertyToID("_GearOperandOpArr");
        private static readonly int operandSmoothingArray_Sp = Shader.PropertyToID("_GearOperandSmoothingArr");
        private static readonly int operandCornerArray_Sp = Shader.PropertyToID("_GearOperandCornerArr");

        [SerializeField] private ShapeOperand shapeOperand; // 旧单操作数字段，保留兼容
        [SerializeField] private ShapeOperand[] shapeOperands = Array.Empty<ShapeOperand>();

        private readonly Vector4[] operandCenters = new Vector4[MaxShapeOperands];
        private readonly float[] operandShapes = new float[MaxShapeOperands];
        private readonly float[] operandOps = new float[MaxShapeOperands];
        private readonly float[] operandSmoothings = new float[MaxShapeOperands];
        private readonly float[] operandCorners = new float[MaxShapeOperands];

        /// <summary>旧单操作数入口；设置后清空多操作数列表。</summary>
        public ShapeOperand Operand
        {
            get => shapeOperand;
            set
            {
                shapeOperand = value;
                shapeOperands = Array.Empty<ShapeOperand>();
                SetMaterialDirty();
            }
        }

        /// <summary>多操作数列表（只读）。</summary>
        public IReadOnlyList<ShapeOperand> Operands => shapeOperands;

        public int OperandCount => shapeOperands != null ? shapeOperands.Length : 0;

        /// <summary>设置旧单操作数（保留原有调用兼容）。</summary>
        public void SetOperand(ImageEx target, ShapeOperandOperation operation = ShapeOperandOperation.Subtract,
            float smoothing = 0.02f)
        {
            shapeOperand.target = target;
            shapeOperand.operation = operation;
            shapeOperand.smoothing = Mathf.Clamp(smoothing, 0f, 0.25f);
            shapeOperands = Array.Empty<ShapeOperand>();
            SetMaterialDirty();
        }

        public void ClearOperand()
        {
            ClearOperands();
        }

        /// <summary>
        /// 批量设置操作数；数组会被保留（与 Evo 的 SetShapeOperations 语义一致），后续可原地改条目。
        /// 超过 <see cref="MaxShapeOperands"/> 的部分会被截断。
        /// </summary>
        public void SetOperands(ShapeOperand[] operands)
        {
            if (operands == null || operands.Length == 0)
            {
                shapeOperands = Array.Empty<ShapeOperand>();
            }
            else if (operands.Length > MaxShapeOperands)
            {
                ShapeOperand[] trimmed = new ShapeOperand[MaxShapeOperands];
                Array.Copy(operands, trimmed, MaxShapeOperands);
                shapeOperands = trimmed;
            }
            else
            {
                shapeOperands = operands;
            }

            shapeOperand = default;
            SetMaterialDirty();
        }

        /// <summary>设置指定槽位的操作数；自动扩容到 index+1，上限 4。</summary>
        public void SetOperand(int index, ShapeOperand operand)
        {
            if (index < 0 || index >= MaxShapeOperands) return;

            if (shapeOperands == null || shapeOperands.Length <= index)
            {
                int size = index + 1;
                ShapeOperand[] resized = new ShapeOperand[size];
                if (shapeOperands != null)
                    Array.Copy(shapeOperands, resized, Mathf.Min(shapeOperands.Length, size));
                shapeOperands = resized;
            }

            shapeOperands[index] = operand;
            shapeOperand = default;
            SetMaterialDirty();
        }

        /// <summary>追加一个操作数；已满 4 个时忽略。</summary>
        public void AddOperand(ShapeOperand operand)
        {
            if (shapeOperands == null)
            {
                shapeOperands = new ShapeOperand[1] { operand };
            }
            else if (shapeOperands.Length < MaxShapeOperands)
            {
                ShapeOperand[] resized = new ShapeOperand[shapeOperands.Length + 1];
                Array.Copy(shapeOperands, resized, shapeOperands.Length);
                resized[resized.Length - 1] = operand;
                shapeOperands = resized;
            }
            else
            {
                return;
            }

            shapeOperand = default;
            SetMaterialDirty();
        }

        /// <summary>清空单/多操作数。</summary>
        public void ClearOperands()
        {
            shapeOperand = default;
            shapeOperands = Array.Empty<ShapeOperand>();
            SetMaterialDirty();
        }

        private void WriteShapeOperand(Material mat)
        {
            if (rectTransform == null)
            {
                DisableOperands(mat);
                return;
            }

            Rect mainRect = rectTransform.rect;
            if (mainRect.width <= 0.0001f || mainRect.height <= 0.0001f)
            {
                DisableOperands(mat);
                return;
            }

            int count = 0;
            if (shapeOperands != null && shapeOperands.Length > 0)
            {
                for (int i = 0; i < shapeOperands.Length && count < MaxShapeOperands; i++)
                    count = CollectOperand(mainRect, shapeOperands[i], count);
            }
            else if (shapeOperand.target != null)
            {
                count = CollectOperand(mainRect, shapeOperand, 0);
            }

            mat.SetFloat(operandCount_Sp, count);
            if (count == 0)
            {
                mat.SetFloat(operandEnabled_Sp, 0f);
                return;
            }

            mat.SetVectorArray(operandCenterSizeArray_Sp, operandCenters);
            mat.SetFloatArray(operandShapeArray_Sp, operandShapes);
            mat.SetFloatArray(operandOpArray_Sp, operandOps);
            mat.SetFloatArray(operandSmoothingArray_Sp, operandSmoothings);
            mat.SetFloatArray(operandCornerArray_Sp, operandCorners);

            // 旧单操作数 uniform 继续写第一项，兼容既有材质/测试/资源
            mat.SetFloat(operandEnabled_Sp, 1f);
            mat.SetVector(operandCenterSize_Sp, operandCenters[0]);
            mat.SetFloat(operandShape_Sp, operandShapes[0]);
            mat.SetFloat(operandOp_Sp, operandOps[0]);
            mat.SetFloat(operandSmoothing_Sp, operandSmoothings[0]);
            mat.SetFloat(operandCorner_Sp, operandCorners[0]);
        }

        private void DisableOperands(Material mat)
        {
            mat.SetFloat(operandCount_Sp, 0f);
            mat.SetFloat(operandEnabled_Sp, 0f);
        }

        private int CollectOperand(Rect mainRect, ShapeOperand operand, int index)
        {
            ImageEx target = operand.target;
            if (target == null || target == this || target.rectTransform == null) return index;

            Rect targetRect = target.rectTransform.rect;
            if (targetRect.width <= 0.0001f || targetRect.height <= 0.0001f) return index;

            Vector3 worldCenter = target.rectTransform.TransformPoint(targetRect.center);
            Vector3 localCenter = rectTransform.InverseTransformPoint(worldCenter);
            Vector2 center = new Vector2(
                localCenter.x / mainRect.width + 0.5f,
                localCenter.y / mainRect.height + 0.5f);
            Vector2 size = new Vector2(
                targetRect.width / mainRect.width,
                targetRect.height / mainRect.height);

            operandCenters[index] = new Vector4(center.x, center.y, size.x, size.y);
            operandShapes[index] = target.DrawShape == DrawShape.Circle ? 1f : 0f;
            operandOps[index] = (float)(int)operand.operation;
            operandSmoothings[index] = Mathf.Max(0.0001f, Mathf.Clamp(operand.smoothing, 0f, 0.25f));
            operandCorners[index] = target.DrawShape == DrawShape.Circle ? 0.5f : 0.08f;
            return index + 1;
        }
    }
}
