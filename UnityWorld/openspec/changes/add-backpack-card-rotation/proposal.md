# 背包卡牌旋转放置

## Why

目前两格横卡只能横放，即便背包里正好剩下两个竖直相邻的空格。让玩家、模板作者和制卡者在拖动时直接旋转，可以让同一种卡形适应不同布局，并让保存、重开和战斗使用玩家看到的占格。

## What Changes

- **玩家背包**。按住左键拖卡，每按一次右键顺时针转 90°。抓住的那一格贴着鼠标，落点预览立即刷新。合法放下后记录该实例的摆放，冲突或取消时恢复拖前布局。空闲时右键仍按当前规则取下或拆分。
- **模板编辑**。从卡库添加和在背包里重排都支持同一手势。每个条目单独保存最终朝向和锚点。同名卡可以摆成不同方向，重开草稿、导出模板、生成 NPC 和试战都能还原。
- **新增卡牌**。从形状库拖入时就能旋转。保存新卡时写入原始形状引用。在可编辑模板的合法落点同时装配时，实例保存预览的最终朝向。
- **后端布局**。每个朝向均相对于初始 Shape，依次为 0°、90°、180°、270°。一次落位同时提交锚点、朝向和实际占用格。本命物的本体、扩展格绕同一点旋转。碰撞、有效空间、进战扫描、邻接和战斗显示读取同一布局。

## Capabilities

### New Capabilities

### Modified Capabilities

- [combat-backpack](specs/combat-backpack/spec.md) 规定旋转后的占格、扩包、固定格校验和战斗读取。
- [player-card-loadout](specs/player-card-loadout/spec.md) 规定玩家拖卡右键旋转、松手提交及失败恢复。
- [character-template-editor](specs/character-template-editor/spec.md) 规定模板卡库与已装配条目的旋转预览和编辑。
- [npc-template-backpack](specs/npc-template-backpack/spec.md) 规定模板条目的朝向如何写入、预检和生成实例。
- [card-definition-authoring](specs/card-definition-authoring/spec.md) 规定从形状库旋转预览和按预览装配。

玩家背包和制卡能力已分别在 `add-player-card-loadout`、`add-template-card-authoring` 中实现，沿用这两份变更里的规格目录名。

## Impact

涉及核心卡牌定义、NPC 摆放记录与模板、背包几何和战斗快照，以及 Godot 的玩家背包、模板草稿和制卡保存流程。原来的固定朝向约定在本次手动摆放中改为四向选择。自动放置按已确定的朝向查找空位。
