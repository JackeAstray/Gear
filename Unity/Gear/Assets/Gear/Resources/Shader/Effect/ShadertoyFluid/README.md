# ShadertoyFluid

[Shadertoy sc2yDK](https://www.shadertoy.com/view/sc2yDK) 的 Unity 移植，Unlit 单 Pass，
Built-in Render Pipeline 与 URP（靠 `SRPDefaultUnlit` 通道绘制）都能用。

## 接入步骤

1. Project 窗口右键 → Create → Material，例如 `M_ShadertoyFluid`。
2. Shader 选择 `ReunionMovement/ShadertoyFluid`。
3. 材质拖到面片上（Quad / Plane / 自建 Mesh 均可）：
   - 全屏效果：相机前方放一个与视野对齐的大 Quad；
   - 面板 / 传送门 / 特效面片：任意尺寸 Quad；
   - 背景：Quad 放在近远裁剪面之间，并把 Render Queue 改成 `Background (1000)`。
4. 不需要挂脚本：时间用 `_Time.y`，分辨率用 `_ScreenParams`，材质复制后各自独立。

## 两种坐标模式

`Mesh Space UV` 复选框（关键词 `_MESHSPACE_ON`）默认**不勾选**，此时走屏幕空间：

| 状态 | 行为 |
| --- | --- |
| 不勾选（默认） | 用像素位置还原 Shadertoy 坐标 `uv = (I*2-R)/R.y`，逐像素与网页版一致。面片相当于开了一个窗口，显示屏幕对应区域的图案。 |
| 勾选 | 用网格 UV 铺满整个面片，横向按 `Mesh Aspect` 拉伸，适合把完整图案贴到一块面板上。 |

> 关键词默认关闭是有意的：新建材质时 Unity 不会根据属性默认值自动打开关键词，
> 默认走「关键词关」的分支才能保证材质刚创建就是屏幕空间模式。

## 参数

| 属性 | 默认值 | 说明 |
| --- | --- | --- |
| Base Color | (0.2, 0.3, 0.6) | 底色，对应原 `O.rgb = vec3(.2,.3,.6)` |
| Glow Power | 0.7 | 三通道叠加系数，对应原 `.7` |
| Glow Color | 白 | 叠加色，原实现为纯白 |
| Time Speed | 1 | 时间流速，0 即静止 |
| Time Offset | 0 | 相位偏移，多个材质可错开动画 |
| UV Scale | 8 | 对应原 `uv *= 8.`，越大纹样越密 |
| Chromatic Spread | 0.1 | 对应原 `e = .1 * dot(cos(...))` 的色散量 |
| Mesh Aspect | 1.777778 | 仅网格模式使用，填面片的宽高比 |

想复刻网页版观感：Base Color = (0.2, 0.3, 0.6)、Glow = 0.7、UV Scale = 8、Spread = 0.1、
Speed = 1、Mesh Space UV 不勾选。

## 移植对照

| Shadertoy | Unity |
| --- | --- |
| `iTime` | `_Time.y * _Speed + _TimeOffset` |
| `iResolution.xy` | `_ScreenParams.xy` |
| 片元像素坐标 `I` | `SV_POSITION.xy` |
| `mat2(c, s, -s, c)`（按列构造） | `float2x2(c, -s, s, c)`（按行构造）+ `mul(m, v)` |
| `p += sin(...)` 标量广播 | `p += float2(w, w)` |
| `dot(cos(p), vec2(1.))` | 原样保留 |

## 性能

`Map()` 每像素调用 3 次、每次 14 层循环（约 42 次三角函数密集迭代）。
移动端或 WebGL（本项目含 WebGL 构建）建议限制面片面积，或先降分辨率渲染再放大；
需要更亮的效果请配合 Bloom，而不是单纯抬高 Glow。

## 注意

- Pass 未打 `LightMode` 标签：URP 走 `SRPDefaultUnlit`，Built-in 也能正常绘制。
- 它不是 UGUI Image 的 shader（用了 `UnityObjectToClipPos`）。要放进 Canvas 请改用
  Blit / 后处理，或替换顶点变换与混合状态。
- 最终颜色最亮约 1.3：HDR 管线下会被 Bloom 拾取，非 HDR 下直接截断，和 Shadertoy 行为一致。
