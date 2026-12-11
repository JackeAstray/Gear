# Evo 能力内化与移除计划

> **基线**：Gear 2.0.0 + 当前 Unreleased（Unity 6000.3.10f1，URP）；参照物 `Assets/Evo`（Evo UI 2.0.6 + Evo Tween）。
> **目标**：把 Evo 中真正有价值的能力用 Gear 自有代码重写并接入 Gear UI；完成后从工程移除 `Assets/Evo`。
> **边界**：Evo 是 Asset Store 商业资产，**只做行为/参数级参照**。不复制其源码、shader、预制体、贴图、字体、图标；
> 所有实现必须是 Gear 自己的组件、shader 与数据模型。代码里可以写“语义参考 Evo 的 X”，但不能出现 Evo 的类型名作为依赖。

---

## 一、先定“优秀部分”

不是所有 Evo 组件都值得搬。按“对 Gear 有系统收益 / 缺失程度 / 维护成本”排序：

| 能力 | 为什么值得内化 | Gear 当前 | 优先级 |
|---|---|---|---|
| **全局样式系统**（预设 + 每对象样式 ID + 五态映射 + 字体/精灵/文字/形状/音效） | Evo 观感一致性的根因；换皮、品牌化、多主题都靠它 | 只有颜色 token + 两类绑定，字体/形状/音效没有运行时闭环 | **P0** |
| **UI 源背景模糊** | 玻璃面板/弹窗背后的 UI 也能糊，是 Evo 最有辨识度的效果之一 | 只能糊 3D 场景；`UIBackdropSource` 未做 | **P1** |
| **多操作数布尔形状** | Evo 可 4 操作数 Union/Subtract/Intersect/Exclude，Gear 只有单操作数圆/矩形 | 单操作数 + 只覆盖两种形状 | **P1** |
| **虚拟光标 / 导航容器** | 纯手柄/无鼠标场景的指针式交互 | Gear 有焦点域与多外设，但没有虚拟光标 | **P2** |
| **缺失控件**：RadialSlider、MarqueeSelection、CurvedCanvas、InfiniteScrollLayout | 补齐“菜单/仪表盘/画廊”常用件 | 未找到等价实现 | **P2** |
| **创作工具**：控件目录、图标浏览器、Sprite 优化器 | 决定新界面搭建速度；Evo 的核心效率来源 | 只有自定义 Inspector + 展厅生成器 | **P3** |
| **动效编排**：Sequence 预设 + 时间线式作者工具 | Evo 的过场/弹窗/列表动效可编排、可复用 | 定制 Motion 组件 + DOTween 代码补间 | **P4** |
| **文本提供者抽象（TMP/UniText）** | 多文本后端/迁移 | TMP 单后端 | 按需（P2.5） |
| **多管线支持（Built-in/URP/HDRP）** | 包外接入 | 工程 URP；模糊仅 URP/Built-in | 按需（P1.5） |

**明确不做**：复制 Evo 的图标库、字体、Demo 预制体、Demo 场景；搬 Evo 的完整 Tween 引擎源码；为了“像”而引入 Evo 运行时依赖。

---

## 二、阶段与验收

### P0｜全局样式系统（本阶段先做）

**交付**：
1. `GearStylePreset` 资产：颜色/字体/精灵/渐变/文字样式/形状样式/音效七类条目，按字符串 ID 查询；可引用旧 `ImageExThemeAsset` 作为颜色/字体/精灵/渐变来源（兼容迁移）。
2. `GearStyleService`：当前预设、注册表、广播、默认/亮色预设加载；应用预设时同步旧主题注册表。
3. `GearStyleBinder`：挂到 Graphic / TMP / Image / ImageEx / Selectable，按 ID 应用颜色、字体、文字样式、精灵、形状参数、音效；接 `GearInteractive` 五态。
4. 编辑器：预设 Inspector（重复 ID 警告、条目增删）、绑定器 Inspector（ID 下拉）、样式浏览器（应用/设为默认）、从 ImageEx 主题创建预设。
5. 测试：预设查询/旧主题回退/服务广播/绑定器颜色与五态/文字样式/音效查询。
6. 文档：`Docs/UI/样式系统.md`。

**验收**：
- 新建预设资产，给一张 ImageEx 卡片挂 `GearStyleBinder`，改预设颜色/描边/字体后场景不重建即变；
- 切换默认/亮色预设，所有绑定器与旧 `GearThemeColorTarget` 一起更新；
- EditMode 新增用例全绿，且现有 517 条不回退。

### P1｜视觉对齐

- `UIBackdropSource`：把同 Canvas 的 UI 拷到抓屏相机，让 `UIBackdropBlur` 能糊“UI 后的 UI”；保留 `UseSharedCapture` 与抓屏间隔。
- ShapeOperand：最多 4 操作数，Union/Subtract/Intersect/Exclude + smoothing；覆盖 12 种形状参数；命中检测镜像同一份数据。
- 渐变接到描边/图案/外发光；补“渐变空间/缩放/反向”参数。
- 验收：新增展卡（玻璃叠玻璃、四操作数布尔、渐变描边）在展厅可见；EditMode 用例覆盖参数与命中。

### P2｜输入与控件

- `GearVirtualCursor`：手柄右摇杆驱动指针，与 `UIInputSystem` 焦点域共存；可开关。
- `GearNavigationContainer`：自动收集 Selectable、Tab 顺序、限制导航、选择恢复；与五态/样式绑定器打通。
- `GearRadialSlider`、`GearMarqueeSelection`、`GearCurvedCanvas`、`GearInfiniteScrollLayout`：按 Gear 组件规范实现，配展卡与用例。
- 验收：手柄可完成“悬停/按下/选择”指针式操作；新控件有 EditMode 用例与展厅卡。

### P3｜创作工具

- 控件目录窗口：预览、搜索、双击/拖放创建；创建时自动补 Canvas/EventSystem（复用 `UISystem` 规则）。
- 图标浏览器：搜索/分类/应用到 Image、ImageEx、Button。
- Sprite 优化器：批量改 Filter/Mipmap/压缩（只读扫描 + 二次确认）。
- 验收：新建界面从“手搭预制体”变为“目录创建 + Inspector 微调”；工具全部可撤销或二次确认。

### P4｜动效编排

- `GearTweenSequence` 资产 + `GearTweenAnimator` 组件：属性/目标/曲线/延迟/循环，Inspector 编排，运行时复用。
- 时间线窗口（最小可用）：横向轨道、拖拽条目、预览播放。
- 与现有 Motion 组件共存：Motion 组件作为“预设动作”，编排器负责组合。
- 验收：一个弹窗“背景淡入 + 卡片错峰 + 关闭回退”可由一个 Sequence 资产描述；用例覆盖序列求值与打断。

### P5｜移除 Evo

前置条件（全部满足才删）：
1. `rg -n "Evo\\.UI|Evo\\.Tween|Assets/Evo" Unity/Gear/Assets Unity/Gear/Packages` 无运行时/编辑器引用（注释除外）。
2. `Assets/Evo` 不在任何 asmdef 的引用里；Gear 场景/预制体不引用 Evo 脚本 GUID。
3. 全量 EditMode + PlayMode 通过；展厅可正常打开。
4. 文档中的 Evo 对照改为“历史参考”；`Docs/design/EVO对照-UI复刻差距与开发计划.md` 标记为归档。
5. 删除 `Unity/Gear/Assets/Evo` 及其 `.meta`；清理 `ProjectSettings/Evo`（若存在）；更新 CHANGELOG。

**删除方式**：`git rm -r Unity/Gear/Assets/Evo`（保留历史可回溯）；不要直接 `rm -rf` 造成未跟踪删除。
删除是最后一步，不在 P0 阶段做，避免失去参照。

---

## 三、风险与约束

| 风险 | 处理 |
|---|---|
| 商业资产复制 | 只读参照、行为级重写；代码不出现 Evo 类型名；不复制资产。 |
| asmdef 依赖方向 | 新增程序集只依赖 `Gear.Utilities`/`Gear.Common`/`UnityEngine.UI`/TMP；编辑器程序集 `includePlatforms=Editor`。 |
| 单文件 600 行守卫 | 样式绑定器拆 partial；预设/浏览器各自 <600 行。 |
| 测试棘轮 | 新增用例只会抬高 `minTests`；不得删旧用例。 |
| ImageEx 巨组件 | 新能力优先做“独立组件 + 样式数据”，不再把参数继续塞进 ImageEx。 |
| Evo 删除不可逆感 | 用 `git rm` 保留历史；删除前打 tag/提交说明。 |

---

## 四、当前进度

### P5 移除记录（2026-12）

- `git ls-files Unity/Gear/Assets/Evo` = 0；目录已从工作区删除，历史保留在 git。
- `ProjectSettings.asset` 的 `EVO_UI` 宏已清理；`ProjectSettings/Evo` 不存在。
- Gear 代码、asmdef、Packages 无 Evo 类型/路径引用；旧对照文档移至 `Docs/archive/`。
- 已知限制：P1.2 UI 源背景模糊（Overlay Canvas 不能直接被相机抓取）、P4.2d 独立关键帧窗口未做。


- [x] 对比分析（`Docs/archive/EVO对照-UI复刻差距与开发计划.md` + 本轮静态复核；Evo 已移除）
- [x] P0 计划
- [x] P0 实现（`GearStylePreset` / `GearStyleService` / `GearStyleBinder` / 编辑器 / 7 条用例；
  EditMode 524 通过，架构守卫通过；文档 `Docs/UI/样式系统.md`）
- [x] P1.1 多操作数 ShapeOperand（4 操作数 / 4 种布尔运算 / 3 条用例；EditMode 527 通过）
- [x] P2.1 `GearRadialSlider` + `ImageEx.ClipAngleOffset`（5 条用例；EditMode 532 通过）
- [x] P2.2 `GearCurvedGraphic` / `GearCurvedCanvas`（5 条用例；EditMode 537 通过）
- [x] P2.3 `GearMarqueeSelection`（5 条用例；EditMode 542 通过）
- [x] P2.4 `GearNavigationContainer`（4 条用例；EditMode 546 通过）
- [x] P3.1 `GearUICatalogWindow`（浏览/搜索/预览/实例化；编译与 546 用例通过）
- [x] P4.1 `GearTweenSequence` / `GearTweenAnimator` + 迷你时间线（6 条用例；EditMode 552 通过）
- [deferred] P1.2 `UIBackdropSource`（UI 后方的 UI 也能被玻璃面板模糊）：
  Gear 当前只做场景抓屏；Overlay Canvas 不能被相机直接抓取，UI 拷贝源需要复制/重定向 Canvas，
  成本与渲染风险高，作为已知限制保留，不阻塞 Evo 移除。
- [x] P1.3a 渐变描边 + 图案渐变（1 条用例；EditMode 564 通过）
- [x] P1.3b 渐变外发光（BorderGlow；1 条用例；EditMode 565 通过）
- [x] P2.5a `GearVirtualCursor`（4 条用例；EditMode 556 通过）
- [x] P2.5b `GearInfiniteScrollLayout`（5 条用例；EditMode 561 通过）
- [x] P3.2a `GearSpriteBrowserWindow`（图标/Sprite 浏览器；编译与 556 用例通过）
- [x] P3.2b `GearSpriteOptimizerWindow`（编译与 556 用例通过）
- [x] P4.2a 拖拽式迷你时间线（delay/duration，Undo；编译与 556 用例通过）
- [x] P4.2b 事件轨道（time + UnityEvent；2 条用例；EditMode 563 通过）
- [x] P4.2c 多轨独立轨道字段（4 轨；编译与 565 用例通过）
- [deferred] P4.2d 关键帧编辑（步骤起止值已可表达关键帧，独立的逐帧编辑窗口未做）
- [x] P5 移除 Assets/Evo（2026-12：git rm 2699 文件；清理 EVO_UI 宏；旧对照文档归档）
