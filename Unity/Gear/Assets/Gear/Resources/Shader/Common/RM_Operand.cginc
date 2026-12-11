#ifndef RM_OPERAND
#define RM_OPERAND

uniform half _GearOperandEnabled;
uniform half4 _GearOperandCenterSize; // center.xy, size.zw
uniform half _GearOperandShape;       // 0 rounded rect, 1 circle
uniform half _GearOperandOp;          // 0 union, 1 subtract, 2 intersect, 3 exclude
uniform half _GearOperandSmoothing;
uniform half _GearOperandCorner;

uniform half _GearOperandCount;
uniform half4 _GearOperandCenterSizeArr[4];
uniform half _GearOperandShapeArr[4];
uniform half _GearOperandOpArr[4];
uniform half _GearOperandSmoothingArr[4];
uniform half _GearOperandCornerArr[4];

float RM_OperandMask(float2 uv, float4 centerSize, half shape, half smoothing, half corner)
{
    float2 center = centerSize.xy;
    float2 halfSize = max(centerSize.zw, 0.0001) * 0.5;
    float2 delta = uv - center;

    float distanceToEdge;
    if (shape > 0.5)
    {
        distanceToEdge = length(delta) - min(halfSize.x, halfSize.y);
    }
    else
    {
        float2 d = abs(delta) - max(halfSize - corner, 0.0);
        distanceToEdge = length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - corner;
    }

    float softness = max(smoothing, 0.0001);
    return 1.0 - smoothstep(-softness, softness, distanceToEdge);
}

void RM_ApplyOperandAt(inout half4 color, float2 uv, float4 centerSize, half shape, half op,
    half smoothing, half corner, half tintAlpha)
{
    float mask = RM_OperandMask(uv, centerSize, shape, smoothing, corner);
    if (mask <= 0) return;

    half before = color.a;
    if (op < 0.5) // Union
    {
        color.a = max(color.a, mask * tintAlpha);
    }
    else if (op < 1.5) // Subtract
    {
        color.a *= (1.0 - mask);
    }
    else if (op < 2.5) // Intersect
    {
        color.a *= mask;
    }
    else // Exclude
    {
        color.a = max(before * (1.0 - mask), mask * (1.0 - before) * tintAlpha);
    }
}

void RM_ApplyOperand(inout half4 color, float2 uv, half tintAlpha)
{
    if (_GearOperandCount > 0.5)
    {
        RM_ApplyOperandAt(color, uv, _GearOperandCenterSizeArr[0], _GearOperandShapeArr[0],
            _GearOperandOpArr[0], _GearOperandSmoothingArr[0], _GearOperandCornerArr[0], tintAlpha);

        if (_GearOperandCount > 1.5)
            RM_ApplyOperandAt(color, uv, _GearOperandCenterSizeArr[1], _GearOperandShapeArr[1],
                _GearOperandOpArr[1], _GearOperandSmoothingArr[1], _GearOperandCornerArr[1], tintAlpha);

        if (_GearOperandCount > 2.5)
            RM_ApplyOperandAt(color, uv, _GearOperandCenterSizeArr[2], _GearOperandShapeArr[2],
                _GearOperandOpArr[2], _GearOperandSmoothingArr[2], _GearOperandCornerArr[2], tintAlpha);

        if (_GearOperandCount > 3.5)
            RM_ApplyOperandAt(color, uv, _GearOperandCenterSizeArr[3], _GearOperandShapeArr[3],
                _GearOperandOpArr[3], _GearOperandSmoothingArr[3], _GearOperandCornerArr[3], tintAlpha);

        return;
    }

    if (_GearOperandEnabled < 0.5) return;
    RM_ApplyOperandAt(color, uv, _GearOperandCenterSize, _GearOperandShape, _GearOperandOp,
        _GearOperandSmoothing, _GearOperandCorner, tintAlpha);
}

#endif
