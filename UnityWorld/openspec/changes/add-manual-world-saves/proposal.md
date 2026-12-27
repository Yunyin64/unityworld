# 手动保存和读取整个世界

## Why

首位修士装好《五行轮转功》、领取「万用转化」并摆好紫府后，离开游戏就得重走一遍开局。玩家需要在点「探索」前亲手留档，关掉游戏后还能带着当时的修士、其他人物和整张世界地图继续玩。

## What Changes

- 正式游戏在人物格和地图提供「保存游戏」。玩家明确保存时才写档。紫府保存只提交配装，战斗结束、回首页、退出和另开新局都不改写手动档。
- 首页提供「读取游戏」。恢复存档时的世界与受控修士，保留世界周历与各轮培养各自的日期，可以继续行走、修炼、领奖和探索。
- 保存全世界已确定的事实，包括其他位面和视野外的角色、已生成的仙苗、未领候选、已抽走的事件、伤势和掉落。允许读档后尚未结算的随机结果变化。
- 由 `WorldMgr` 组织两组管理器。保留各管理器的 `Save()`、`Load()`，为标准系统表提供自动收集能力。全部基础数据读完后，统一进入 `AfterLoad()` 恢复关联。
- 使用本地 JSON 存档。完整写出后才替换目标文件。读取损坏或无法按当前数据定义恢复的存档时，说明原因，保留原文件。
- 本次不做自动保存、事件或战斗中途存档、回放续播、旧格式迁移。地图测试、收徒测试和编辑工具继续使用独立会话。

## Capabilities

### New Capabilities

- [world-save](specs/world-save/spec.md) 规定世界存档的范围、管理器分工、数据表发现、分阶段读档、随机性和失败处理。

### Modified Capabilities

- [exploration-ui](specs/exploration-ui/spec.md) 在正式游戏的两个视角提供手动保存，隔离窗口操作和正在提交的行动。
- [client-test-home](specs/client-test-home/spec.md) 从首页读取已有进度，保持新游戏与各工具入口独立。

## Impact

- 核心沿用 [WorldMgr](../../../Scripts/Game/World/WorldMgr.cs)、[SaveMgr](../../../Scripts/Game/Save/SaveMgr.cs) 和 [SaveModel](../../../Scripts/Game/Save/SaveModel.cs)，涉及管理器生命周期、现有 Data、实例编号及随机源。核心保持纯 C#。
- Godot 经 [TestHome](../../../../scripts/client/ui/TestHome.cs)、[GameBootstrap](../../../../scripts/client/GameBootstrap.cs)、[ExplorationSession](../../../../scripts/client/exploration/ExplorationSession.cs) 和探索界面接入。沿用当前配置、Lua 和资源加载入口。
- [设计与 NpcMgr 示例](design.md) 说明哪些数据要存、怎样接回同一批实例。[实施任务](tasks.md) 分开列出核心、客户端和验收工作。
