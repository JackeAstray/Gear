#ifndef RM_TARGET
#define RM_TARGET

// ============================================================
// ReunionMovement 目标模式模块 (RM_Target)
// 适用场景：UI / 2D Sprite / 3D
// 
// 按目标颜色移除像素（uniform _TargetMode）：
//   1 - 移除与目标色相接近的彩色像素（无彩色/黑像素不参与色相匹配）
//   2 - 移除与目标亮度接近的像素
// 
// 需要在包含此文件的 Shader 中声明：
//   uniform half4 _TargetColor;
//   uniform half  _TargetRange;
//   uniform half  _TargetSoftness;
//   uniform half  _TargetMode;
// 
// 依赖：Base/Common.cginc（rgb_to_hsv, inv_lerp）
// ============================================================

#include "../Base/Common.cginc"

uniform half4 _TargetColor;
uniform half _TargetRange;
uniform half _TargetSoftness;
uniform half _TargetMode;   // 0=None 1=Hue 2=Luminance

// 计算目标模式可见性比例（0=不可见，1=完全可见）
half RM_GetTargetRate(const half3 color)
{
    if (_TargetMode == 1) // Hue
    {
        // 灰/黑/白没有色相：rgb_to_hsv 会退化到 hue=0，
        // 不能让它被"红色目标"误删；用饱和度/明度门控排除无彩色。
        const half3 hsv = rgb_to_hsv(color);
        const half saturationMask = smoothstep(0.02h, 0.08h, hsv.y);
        if (saturationMask <= 0.001h || hsv.z <= 0.001h) return 0;

        const half3 targetHsv = rgb_to_hsv(_TargetColor.rgb);
        if (targetHsv.y <= 0.001h) return 0;

        if (1 <= _TargetRange) return saturationMask;
        if (_TargetRange <= 0) return 0;

        const half value = hsv.x;
        const half target = targetHsv.x;
        half diff = abs(target - value);
        diff = min(diff, 1 - diff); // 色相是环形的，取最短距离
        return (1 - inv_lerp(_TargetRange * (1 - _TargetSoftness), _TargetRange, diff)) * saturationMask;
    }
    if (_TargetMode == 2) // Luminance
    {
        if (1 <= _TargetRange) return 1;
        if (_TargetRange <= 0) return 0;

        const half value = Luminance(color);
        const half target = Luminance(_TargetColor);
        const half diff = abs(target - value);
        return 1 - inv_lerp(_TargetRange * (1 - _TargetSoftness), _TargetRange, diff);
    }

    return 1;
}

// 将目标模式比例混入最终颜色
half4 RM_ApplyTarget(half4 color, half4 original, half rate)
{
    if (_TargetMode == 0)
    {
        return color;
    }
    // 目标模式是“去掉目标颜色”：与目标色相/亮度匹配的区域降低 alpha（被移除），
    // 其余像素保持原样。rate=1 完全移除，rate=0 完全保留。
    half4 filtered = color;
    filtered.a *= (1.0 - rate);
    return filtered;
}

#endif // RM_TARGET
