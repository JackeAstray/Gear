# Gear Tree View

新 TreeView 是数据驱动的扁平化列表，不再依赖旧版固定 prefab 层级。

## 快速使用

```csharp
var root = new GearTreeNode("root", "根节点");
var child = new GearTreeNode("child", "子节点");
root.Add(child);

var tree = gameObject.AddComponent<GearTreeView>();
tree.SetRoots(new[] { root });
tree.Expand("root");
tree.Select("child", true);
```

## API

- `SetRoots(IEnumerable<GearTreeNode>)`：替换整棵树。ID 必须唯一，重复/环会抛 `ArgumentException`。
- `Expand` / `Collapse` / `Toggle` / `ExpandTo` / `ExpandAll()` / `CollapseAll()`。
- `Select(id, activate = false, additive = false)`：选中；`activate=true` 触发 `NodeActivated`。
- `ToggleSelection(id)`、`ClearSelection()`、`IsSelected(id)`、`SelectedNodes`。
- `SelectionMode = Single / Multiple`：单选或多选。
- `SetFilter(query)` / `ClearFilter()`：搜索，自动显示匹配节点、祖先和后代。
- `FindNode(id)`、`VisibleCount`、`ScrollTo(id)`、`Refresh()`、`RefreshTheme()`。
- 事件：`SelectionChanged`、`SelectionChangedAll`、`NodeActivated`、`NodeContextClicked`、
  `NodeDoubleClicked`、`ExpandedChanged`、`FilterChanged`。

## 设计

- `GearTreeNode` 持有稳定 ID、Label、Payload、Icon 和只读子节点列表。
- `GearTreeView` 保存展开/选中状态，不污染业务数据。
- 行对象由 `GearTreeRow` prefab 实例化并池化复用；修改
  `Assets/Gear/Resources/Prefabs/TreeView/GearTreeRow.prefab` 即可统一调整行外观。
- 使用 `ImageEx`、`ImageExThemeAsset` 配色。
- 展开箭头如果换成 `ImageEx`/Sprite，`GearTreeRow` 会旋转 `Expand/Arrow`：
  默认折叠 `0°`、展开 `-90°`，可在 Row Prefab 上改 `collapsedAngle` / `expandedAngle`。
- `GearTreeView.prefab` 内已经放好可编辑的 `Scroll / Viewport / Content`，运行时不再生成这些结构；
  只有在手动给空 GameObject 挂组件且没有指定引用时，才使用自动生成兜底。
- 行对象仍然按可见数据运行时实例化，但实例化的是 `GearTreeRow.prefab`，可以直接编辑模板。

## 生命周期

节点数据变化后调用 `SetRoots`（替换）或 `Refresh()`（同数据刷新）。同一棵树内不要复用节点对象；每个节点 ID 唯一。
