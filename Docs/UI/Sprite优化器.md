# Sprite 优化器（GearSpriteOptimizerWindow）

> P3.2b：菜单 Gear/UI Sprite 优化器。批量查看/修改 Texture2D 导入设置。

## 1. 用法

1. 打开菜单 Gear/UI Sprite 优化器。
2. 选择“扫描目录”（根目录默认 Assets/Gear）或“扫描选中纹理”。
3. 列表显示路径、当前 textureType/filterMode/mipmap。
4. 设置目标 FilterMode、Aniso、Mipmap、MaxSize、Compression。
5. 点“应用”，二次确认后对每个纹理 SaveAndReimport。

## 2. 注意

- 修改导入设置无法 Undo；应用前请确认列表和设置。
- 只处理 Texture2D；Sprite 子资产跟随其贴图。
- 默认根目录 Assets/Gear，避免误扫第三方/演示资产。
- 不内置压缩策略；建议按平台与 UI 用法自行决定。

## 3. 验证

菜单/代码随工程编译；全量 556 用例通过，架构守卫通过。窗口交互需在编辑器里确认。
