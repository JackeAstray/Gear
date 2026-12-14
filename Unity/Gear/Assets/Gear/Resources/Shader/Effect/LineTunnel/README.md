# LineTunnel

Shadertoy "Line tunnel"（作者 Jan Mróz / jaszunio15，CC BY 3.0）的 Unity 移植。
沿 z 轴无限延伸的发光线段隧道，光线步进 + 27 邻域的胶囊线段 SDF。

## 用法

材质 `Resources/Materials/LineTunnel/LineTunnel.mat` 已指向 `ReunionMovement/LineTunnel`，
勾了 `Mesh Space UV`，所以：

1. **材质球预览 / 任意面片**：直接看得到隧道（UV 当成归一化屏幕坐标）。
2. **全屏**：把材质给一个横跨屏幕的 Quad（相机子物体或 `Graphics.Blit`）。UV 也是 0..1，
   结果与屏幕空间模式一致。
3. **屏幕空间**：关掉 `Mesh Space UV`，改用 `SV_Position` 像素坐标；适合
   `Blitter.BlitCameraTexture` 这类由脚本控制的 Blit。

Pass 使用 `Queue = Overlay` + `ZTest Always` + `ZWrite Off`：当全屏特效 Quad 挂在相机前时
不会挡住场景，也不做深度写入，因此可以直接叠在 3D 场景上。

它不是 UGUI Image 的 shader（用了 `UnityObjectToClipPos`）。要放进 Canvas 请改用
Blit / 后处理，或替换顶点变换与混合状态。

## 参数

| 参数 | 默认 | 说明 |
| --- | --- | --- |
| First Color | (1.44, 0.6, 0.24) | 主色调（HDR，原脚本的 `FIRST_COLOR` 已乘以 1.2） |
| Second Color | (0.2, 0.8, 1.1) | 副色调（HDR） |
| Time Speed | 1 | 整体速度，0 即静止 |
| Time Offset | 0 | 相位偏移，多个材质可错开 |
| Exposure | 1 | 最终颜色整体增益 |
| Anti-aliasing Samples | 2 | 亚像素抖动采样数 1–4；细线在 1px 上会闪烁，2 起明显干净 |
| sRGB → Linear | 1 | 项目是 Linear 色彩空间时保持 1，才能复现 Shadertoy 的亮度与对比；Gamma 空间改为 0 |
| Raymarch Iterations | 60 | 步进次数；原脚本 60，移动端建议 16–24 |
| Fog Distance | 30 | 雾衰减距离 |
| Bounding Cylinder | 1.8 | 隧道外半径 |
| Inside Cylinder | 0.32 | 中空内半径（挖掉中心的管子） |
| Line Length | 1 | 线段长度 |
| Line Space | 1 | 线段间距 |
| Line Width | 0.007 | 线段粗细 |
| Mesh Space UV | 开 | 开 = UV 当归一化屏幕坐标（材质球/面片/全屏 Quad 都适用）；关 = `SV_Position` 屏幕空间 |

## 移植对照

| Shadertoy | Unity |
| --- | --- |
| `iTime` | `(_Time.y + _TimeOffset) * _Speed`，内部再乘 `TIME_SCALE = 0.4` |
| `iResolution.xy` | `_ScreenParams.xy` |
| 片元像素坐标 `I` | 屏幕模式：`float2(i.pos.x, _ScreenParams.y - i.pos.y)`（翻转 Y） |
| `v * mat3x3(...)`（向量在左、按列构造） | `mul(float3x3(...), v)` |
| `mat3x3(col0, col1, col2) * v` | `mul(v, float3x3(col0, col1, col2))` |
| `mix(a, b, t)` | `lerp(a, b, t)` |
| `for (float i = 0.; i < 60.; i++)` | `for (int i = 0; i < 60; i++)` + `_Iterations` 提前 break |
| `#define` 常量 | `LINE_LENGTH` 等改为材质属性；`TIME_SCALE` / `HASH_SCALE` 保留为宏 |

未移植：`rotationMatrix(...)` 与 `hash22(...)` —— 原脚本里从未被调用，属于无用代码。
`EPS` 同样未被使用。

## 性能

每条光线最多 60 步，每一步在 27 个邻域盒子里求 SDF，约 1600 次盒体求交 + 大量 `sin`。
在 1080p 全屏下对 GPU 压力明显（`Anti-aliasing Samples` 还会成倍放大）：

- 优先降分辨率渲染再放大（半分辨率 = 1/4 成本）。
- 把 `Raymarch Iterations` 降到 32 / 24 / 16，画面结构仍在，只是远处线条变稀。
- 需要更亮的高光请配合 Bloom，而不是把颜色推到极端 HDR。

## 注意

- Pass 未打 `LightMode` 标签：URP 走 `SRPDefaultUnlit`，Built-in 也能正常绘制。
- 屏幕模式翻转了 Y，和 Shadertoy 的"原点在左下"对齐；如果接入的 Blit 已经上下颠倒，
  把 `fragCoord.y` 那行的翻转去掉即可。
- `SpaceBounding` 的偏移按**原始** point 计算（原脚本就是 `point += spaceBounding(point)`），
  不是迭代后的 point，改动时注意保持。
