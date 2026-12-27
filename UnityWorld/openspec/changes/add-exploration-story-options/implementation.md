# 培养期探索实施对照

[设计](design.md)中的过渡入口已由本次实现接替。[任务清单](tasks.md)第 1～7 组记录代码、配置与测试样例，第 8 组记录实际验收。

```text
人物格或地图点探索
    → 检查本人持卡、日期、空闲与待答
    → 本人劫缘池筛选并抽一条
    → 新手池移出该 ID，结算 4 个培养周，所选卡计次一次
    → 事件动作 → 按条件显示选项 → 等待玩家确认
    → 迎战的 JSON 动作 → RequestBattle → 战前准备 → 玩家点开战
    → 正式结算完成 → 交还原故事 → 命中的后续进入本人队尾
```

空池和暂时无合格条目都不扣周。没有主功法也能遇狼。只要准备已接收，整备、开战和回放都不会再结算探索。正式狼妖没有战后分支，配置示例见 [StoryOptionTests.Triggers.cs](../../../Scripts/Tests/StoryOptionTests.Triggers.cs)，字段见 [StoryTrigger.cs](../../../Scripts/Game/Data/Defines/StoryTrigger.cs)，战果事件见 [EventDefines.json](../../../Data/EventDefines.json)。

## 文件索引

| 范围 | 文件 | 对玩家或调用方的影响 |
|---|---|---|
| 加载和脚本 | [GameDataMgr.cs](../../../Scripts/Game/Data/GameDataMgr.cs)、[StoryBaseDefine.cs](../../../Scripts/Game/Data/Defines/StoryBaseDefine.cs)、[StoryDefine.cs](../../../Scripts/Game/Data/Defines/StoryDefine.cs)、[OptionDefine.cs](../../../Scripts/Game/Data/Defines/OptionDefine.cs)、[StoryDefineMgr.cs](../../../Scripts/Game/Data/Mgr/StoryDefineMgr.cs)、[StoryDefineMgr.Options.cs](../../../Scripts/Game/Data/Mgr/StoryDefineMgr.Options.cs)、[DefineMgrBase.cs](../../../Scripts/Core/Base/DefineMgrBase.cs) | 递归读取 `Data/Story`，按每条定义的 `Type` 分表。读完再合并双向引用。可选脚本位于定义所在目录的 `Lua/<ID>.lua`。 |
| 世界 API | [LuaRuntime.cs](../../../Scripts/Core/Lua/LuaRuntime.cs)、[LuaMgr.cs](../../../Scripts/Game/Domain/!Global/Lua/LuaMgr.cs)、[APIMgr.cs](../../../Scripts/Game/Domain/!Global/API/APIMgr.cs)、[APIMgr.Export.cs](../../../Scripts/Game/Domain/!Global/API/APIMgr.Export.cs)、[StoryBaseFunc.cs](../../../Scripts/Game/Domain/!Global/API/Story/StoryBaseFunc.cs) | JSON 和 Lua 共用世界 API。`AddGongFaProgress` 返回主功法实增值。链式触发沿用原主体和随机序列。请求战斗需返回接收结果。 |
| 个人故事状态 | [NpcStoryData.cs](../../../Scripts/Game/Domain/Object/Npc/Data/NpcStoryData.cs)、[NpcSystemStory.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemStory.cs)、[Story.cs](../../../Scripts/Game/Domain/Story/Story.cs)、[NpcMgr.cs](../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs) | 个人池与队列随修士登记和注销，轮到当前故事再执行动作。 |
| 触发和选择 | [StoryCondition.cs](../../../Scripts/Game/Domain/Story/StoryCondition.cs)、[StoryContext.cs](../../../Scripts/Game/Domain/Story/StoryContext.cs)、[StoryApiCall.cs](../../../Scripts/Game/Domain/Story/StoryApiCall.cs)、[StoryEffectEntry.cs](../../../Scripts/Game/Domain/Story/StoryEffectEntry.cs)、[StoryEffectFunc.cs](../../../Scripts/Game/Domain/Story/StoryEffectFunc.cs)、[StoryMgr.cs](../../../Scripts/Game/Domain/Story/StoryMgr.cs)、[StoryMgr.Options.cs](../../../Scripts/Game/Domain/Story/StoryMgr.Options.cs)、[StoryPrompt.cs](../../../Scripts/Game/Domain/Story/StoryPrompt.cs) | JSON 条件全通过后再检查可选 Lua 条件，按序结算 JSON 动作后再调用可选 `Apply`。一次待答绑定本局修士和遭遇，确认时重新检查条件。 |
| 事件池和退出 | [KarmaPool.cs](../../../Scripts/Game/Domain/Story/KarmaPool.cs)、[FatePool.cs](../../../Scripts/Game/Domain/Story/FatePool.cs)、[NpcMgr.cs](../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs) | 主动与周期抽取共用正权重筛选。宿命按到期条目快照触发。注销时清掉该修士的池与脚本。 |
| 培养定义 | [TrainDefines.json](../../../Data/TrainDefines.json)、[TrainDefine.cs](../../../Scripts/Game/Data/Defines/TrainDefine.cs)、[TrainDefineMgr.cs](../../../Scripts/Game/Data/Mgr/TrainDefineMgr.cs) | 普通培养沿用世界起始日，开局配置另设起始周和首遇。 |
| 培养过程 | [TrainMgr.cs](../../../Scripts/Game/Domain/Object/Train/TrainMgr.cs)、[Train.cs](../../../Scripts/Game/Domain/Object/Train/Train.cs)、[Train.Exploration.cs](../../../Scripts/Game/Domain/Object/Train/Train.Exploration.cs)、[WorldMgr.cs](../../../Scripts/Game/World/WorldMgr.cs) | 每轮只绑定一名修士。接收行走和探索指令，独立推进日期。 |
| 闭关和战斗交接 | [CultivationMgr.cs](../../../Scripts/Game/Domain/Practice/CultivationMgr.cs)、[PracticeStage.cs](../../../Scripts/Game/Domain/Practice/PracticeStage.cs)、[Train.Combat.cs](../../../Scripts/Game/Domain/Object/Train/Train.Combat.cs) | 收功核对原轮次和日期，每轮培养负责保留与释放自己的对手。 |
| 首遇数据 | [Tutorial/wolf.json](../../../Data/Story/Tutorial/wolf.json) | 同一数组含故事和「迎战」，均只用 JSON。故事不自动开战，选项向世界发出一次请求。 |
| 行为卡 | [BehaviorCardDefines.json](../../../Data/BehaviorCardDefines.json)、[Behavior.json](../../../Data/Card/Behavior.json)、[Behavior_explore.lua](../../../Data/Card/Lua/Behavior_explore.lua) | 人物格按配置耗时。背包中先部署物品，随后独立召回自己。 |
| 世界包装 | [Npc_Condition.lua](../../../Data/LuaScripts/Npc_Condition.lua)、[Npc_Action.lua](../../../Data/LuaScripts/Npc_Action.lua)、[Global_Action.lua](../../../Data/LuaScripts/Global_Action.lua) | 按导出模板同步条件、动作及可选主体参数。控制台用例将与真实导出结果对比。 |
| 地图和人物格 | [ExplorationSession.cs](../../../../scripts/client/exploration/ExplorationSession.cs)、[ExplorationView.cs](../../../../scripts/client/ui/exploration/ExplorationView.cs)、[ExplorationView.Story.cs](../../../../scripts/client/ui/exploration/ExplorationView.Story.cs)、[BehaviorCardView.cs](../../../../scripts/client/ui/exploration/BehaviorCardView.cs) | 两个视角提交同一份修士、卡实例和日期快照，重绘时只读当前待答。 |
| 事件窗口 | [StoryDialog.tscn](../../../../scenes/exploration/StoryDialog.tscn)、[StoryDialog.cs](../../../../scripts/client/ui/exploration/StoryDialog.cs)、[ExplorationView.Combat.cs](../../../../scripts/client/ui/exploration/ExplorationView.Combat.cs)、[StoryDialog.cs.uid](../../../../scripts/client/ui/exploration/StoryDialog.cs.uid)、[ExplorationView.Story.cs.uid](../../../../scripts/client/ui/exploration/ExplorationView.Story.cs.uid) | 动态排列选项，隔离地图输入。只用已接收的对手打开战前准备。 |
| 控制台验收 | [Program.cs](../../../Program.cs)、[StoryOptionTests.cs](../../../Scripts/Tests/StoryOptionTests.cs)、[StoryOptionTests.Execution.cs](../../../Scripts/Tests/StoryOptionTests.Execution.cs)、[StoryOptionTests.Lua.cs](../../../Scripts/Tests/StoryOptionTests.Lua.cs)、[StoryOptionTests.Queue.cs](../../../Scripts/Tests/StoryOptionTests.Queue.cs)、[StoryOptionTests.Pool.cs](../../../Scripts/Tests/StoryOptionTests.Pool.cs)、[NpcWeeklyEncounterTests.cs](../../../Scripts/Tests/NpcWeeklyEncounterTests.cs)、[BackpackCombatTests.cs](../../../Scripts/Tests/BackpackCombatTests.cs)、[BackpackCombatTests.Deployment.cs](../../../Scripts/Tests/BackpackCombatTests.Deployment.cs)、[TemplateBackpackTests.TutorialCombat.cs](../../../Scripts/Tests/TemplateBackpackTests.TutorialCombat.cs) | 用独立夹具覆盖 JSON 与 Lua 顺序、条件、答复、重入、交接拒绝、换局、周收益与卡牌发动。 |
| 客户端验收 | [PlayerLoadoutHostCheck.TutorialCombat.cs](../../../../scripts/client/ui/PlayerLoadoutHostCheck.TutorialCombat.cs)、[README_GODOT.md](../../../../README_GODOT.md) | 分别从人物格和地图进入，检查按钮、重建、原地返回及真实渲染尺寸。 |
| 配置和玩法说明 | [开局体验与五行轮转功.md](../../../Docs/角色/开局体验与五行轮转功.md)、[战外修炼.md](../../../Docs/角色/战外修炼.md)、[叙事_三池架构.txt](../../../Docs/叙事/叙事_三池架构.txt)、[叙事_执行与行为卡.txt](../../../Docs/叙事/叙事_执行与行为卡.txt)、[lua-runtime.md](../../../Docs/lua-runtime.md) | 更新首次主动探索的时点、耗周、执行顺序和配置示例。 |

## 验收入口

以下命令从仓库根目录执行，每个入口独立运行。

```powershell
dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- --story-option-tests
dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- --npc-movement-tests
dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- --backpack-tests
dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- --tca-tests
dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- --template-tests
```

- 叙事检查要区分未请求、明确拒绝、成功接收和脚本报错。成功交接一次后，旧按钮和重复通知不能再开准备。
- 正式新局按 [客户端说明](../../../../README_GODOT.md)第 6.1 步，在 1920×1080 实窗分别从两种视角进入。确认原位置、本人日期、用卡次数、装备前后的对手和战斗交接。
- 这次交付仅做了静态检查。编译、后端回归和游戏内验收尚未运行。
