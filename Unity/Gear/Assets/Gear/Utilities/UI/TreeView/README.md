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
- `Expand` / `Collapse` / `Toggle` / `ExpandTo`：控制展开状态。
- `Select(id, activate = false)`：选中；`activate=true` 额外触发 `NodeActivated`。
- `FindNode(id)`、`VisibleCount`、`ScrollTo(id)`、`Refresh()`。
- 事件：`SelectionChanged`、`NodeActivated`、`ExpandedChanged`。

## 设计

- `GearTreeNode` 持有稳定 ID、Label、Payload、Icon 和只读子节点列表。
- `GearTreeView` 保存展开/选中状态，不污染业务数据。
- 行对象由 `GearTreeRow` prefab 实例化并池化复用；修改
  `Assets/Gear/Resources/Prefabs/TreeView/GearTreeRow.prefab` 即可统一调整行外观。
- 使用 `ImageEx`、`ImageExThemeAsset` 配色。
- 展开箭头如果换成 `ImageEx`/Sprite，`GearTreeRow` 会旋转 `Expand/Arrow`：
  默认折叠 `0°`、展开 `-90°`，可在 Row Prefab 上改 `collapsedAngle` / `expandedAngle`。
- 没有配置 ScrollRect 时自动生成 Viewport/Content；也可以手动指定 `scrollRect`、`viewport`、`content`。

## 生命周期

节点数据变化后调用 `SetRoots`（替换）或 `Refresh()`（同数据刷新）。同一棵树内不要复用节点对象；每个节点 ID 唯一。
