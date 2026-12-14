# The Weave

Shadertoy "The Weave"（作者 chronos，https://www.shadertoy.com/view/W3SSRm）的 Unity 移植。
基于 xor 的 "Ghosts" 辉光体积步进思路：不做 SDF 求交，而是在光线步进时按距离累积发光量，
再对累计颜色做三次方与指数色调映射。

## 用法

材质 `Resources/Materials/TheWeave/TheWeave.mat` 已指向 `ReunionMovement/TheWeave`，
并勾选 `Mesh Space UV`，所以：

1. **材质球预览 / 任意面片**：直接看得到编织状的辉光（UV 当成归一化屏幕坐标）。
2. **全屏**：给一个横跨屏幕的 Quad（相机子物体）或 `Graphics.Blit`。UV 也是 0..1，与屏幕空间等价。
3. **屏幕空间**：关掉 `Mesh Space UV`，改用 `SV_Position` 像素坐标（适合脚本控制的 Blit）。

Pass 是 `Queue = Overlay` + `ZTest Always` + `ZWrite Off`，直接叠在 3D 场景上不会遮挡也不会做深度写入。

## 参数

| 参数 | 默认 | 说明 |
| --- | --- | --- |
| Time Speed | 1 | 整体速度，0 即静止 |
| Time Offset | 0 | 相位偏移，多个材质可错开 |
| Focal Length | 2.25 | 原脚本的 `focal`；越小视野越广（约 2×atan(1/focal)） |
| Exposure | 1 | 色调映射后的整体增益 |
| Anti-aliasing Samples | 1 | 亚像素抖动采样 1–4；放大到 2 可以让细密编织更稳，但成本翻倍 |
| March Iterations | 99 | 原脚本 99；降下来会明显减少体积感 |
| sRGB → Linear | 1 | 项目是 Linear 色彩空间时保持 1，画面才不会整体发白 |
| Mesh Space UV | 开 | 开 = UV 当归一化屏幕坐标；关 = `SV_Position` 屏幕空间 |

## 移植对照

| Shadertoy | Unity |
| --- | --- |
| `iTime` | `(_Time.y + _TimeOffset) * _Speed` |
| `iResolution.xy` | `_ScreenParams.xy`；归一化仍按 `.y`（按高度适配） |
| 片元像素坐标 `I` | 网格模式 `i.uv * 分辨率`；屏幕模式 `float2(i.pos.x, _ScreenParams.y - i.pos.y)` |
| `mat2(c,-s,s,c) * p.xy` | `mul(p.xy, float2x2(c, -s, s, c))`（行列互换，字面量顺序不变） |
| `for (float f = 0.; f < 9.; f++)` | `for (int f = 0; f < 9; f++)` |
| `p.yzx` | 同名 swizzle |
| `color *= color*color` | `color *= color * color`（逐分量三次方） |
| 结尾 `pow(color, 1/2.2)` | `GammaFix=1` 时换成 sRGB → Linear，由管线还原显示值 |

原式 `abs((ro - p - vec3(0,1,0)).y - 1.)` 在 `ro.y == 0` 时等价于 `abs(-p.y - 2)`，
代码里保留成 `(ro.y - p.y - 1.0) - 1.0` 以便对照原文。

## 性能

没有 SDF，但有 99 × 9 次 `cos` 湍流位移，加上每次步进的 `Cmap`（3 次 `cos` + `pow`）。
1080p 全屏大约每像素上千次三角函数，仍然建议：

- 先降分辨率渲染再放大（半分辨率 = 1/4 成本）。
- `March Iterations` 降到 64 / 48，画面会变薄但结构还在。
- `Anti-aliasing Samples` 保持 1；确实需要时再开 2。

## 注意

- 没有 UGUI Image 支持（用了 `UnityObjectToClipPos`）。
- 屏幕模式翻转了 Y，和 Shadertoy 的"原点在左下"对齐。
