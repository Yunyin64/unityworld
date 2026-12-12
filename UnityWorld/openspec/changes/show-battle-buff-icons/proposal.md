# 战斗 Buff 图标与悬浮详情

## Why

战斗中，角色每多一个 Buff，状态栏就多一段“名称×层数”，文字长短也会挤动相邻状态。玩家需要在看交手时扫一眼有哪些状态，想看某个状态时再移上去读详情。

## What Changes

- 双方角色的状态栏按快照顺序显示图标，每条状态单独占一格。单层只显示图标，多层在右下角显示数字。
- 图标按 Buff 定义取图。首批让“中毒”和“再生”可从图形区分，尚未配图的状态使用通用图标。
- 鼠标移到图标或层数角标上，当前窗口实例化已有的 `BuffTip.tscn`，显示同一图标、名称、层数及可用时长。状态变化时就地刷新，鼠标移开或状态消失时关闭。

## Capabilities

### New Capabilities

### Modified Capabilities

- `battle-observer-ui` 增加角色状态图标及其悬停交互的要求，沿用 `client-detail-tips` 已定义的场景和窗口行为。

## Impact

影响 Godot 客户端战斗角色面板、Buff 图标资源与表现验证夹具。数据来自已有的 `BuffSnapshot`。
