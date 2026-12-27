# 健康系统改动与验收

[任务清单](tasks.md) 中第 1.1 至 5.2 项记录代码、用例和静态核对进度。第 5.3 项记录实际运行结果。目前未编译，未运行控制台用例和 Godot 窗口。

## 当前规则

练气基础寿数 15,000 周。首徒出生时 16 岁，已过 800 周，余寿 14,200 周。每周自然消耗 1 点，另扣本人全部常驻伤势的格数，含待腾位。练气一格伤治 4 周，两格伤治 12 周。最后一周仍按治疗前的伤势计费。两档都有时先选疗程，同档随机治好一张。

延寿丹的 50 周药效只写入存档测试的临时目录。正式配置没有新增药效或掉落。其他身份沿用原有 80 年初值，未定的新境界规则未加入。新档使用独立健康表，原有存档文件不改写，不兼容缺少健康表的旧档。

## 按职责查文件

| 部分 | 本次改动 | 相关文件 |
| --- | --- | --- |
| 玩法与世界 | 注册健康玩法，按一次伤害选伤，按实际过周结算。 | [WorldMgr.cs](../../../Scripts/Game/World/WorldMgr.cs)、[HealthMgr.cs](../../../Scripts/Game/Domain/GamePlay/Health/HealthMgr.cs)、[WoundRules.cs](../../../Scripts/Game/Domain/GamePlay/Health/WoundRules.cs)、[StageNpcDamage.cs](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs)、[CardDefineMgr.cs](../../../Scripts/Game/Data/Mgr/CardDefineMgr.cs) |
| 角色数据 | 按出生年龄和初始境界赋值，登记、存读和注销健康表。原有姓名、种族、移速和功法数据各留在原处。 | [Npc.cs](../../../Scripts/Game/Domain/Object/Npc/Npc.cs)、[NpcMgr.cs](../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs)、[NpcHealthData.cs](../../../Scripts/Game/Domain/Object/Npc/Data/NpcHealthData.cs)、[NpcSystemHealth.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemHealth.cs)、[NpcBioData.cs](../../../Scripts/Game/Domain/Object/Npc/Data/NpcBioData.cs)、[NpcSystemBio.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBio.cs)、[NpcCultivationData.cs](../../../Scripts/Game/Domain/Object/Npc/Data/NpcCultivationData.cs)、[NpcSystemCultivation.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemCultivation.cs) |
| 正式伤势卡 | 卡号、伤势资格和体量随正式卡恢复。局内副本不另建世界记录。 | [Card.cs](../../../Scripts/Game/Domain/Object/Card/Card.cs)、[CardMgr.cs](../../../Scripts/Game/Domain/Object/Card/CardMgr.cs)、[CardWoundData.cs](../../../Scripts/Game/Domain/Object/Card/Data/CardWoundData.cs)、[CardSystemWound.cs](../../../Scripts/Game/Domain/Object/Card/Systems/CardSystemWound.cs)、[CardSystemKeyword.cs](../../../Scripts/Game/Domain/Object/Card/Systems/CardSystemKeyword.cs) |
| 行动与收功 | 世界和培养分别结算。培养行程传入 `worldWeek: null`，由 `Train.AdvanceTo` 统一结算。收功按入场与战末的差额更新现存物品，再交付新伤。 | [NpcSystemBehavior.Weekly.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBehavior.Weekly.cs)、[NpcSystemPosition.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemPosition.cs)、[Train.cs](../../../Scripts/Game/Domain/Object/Train/Train.cs)、[TrainMgr.cs](../../../Scripts/Game/Domain/Object/Train/TrainMgr.cs)、[Train.Combat.cs](../../../Scripts/Game/Domain/Object/Train/Train.Combat.cs)、[Train.Exploration.cs](../../../Scripts/Game/Domain/Object/Train/Train.Exploration.cs)、[BehaviorMgr.cs](../../../Scripts/Game/Domain/GamePlay/Behavior/BehaviorMgr.cs)、[CultivationMgr.cs](../../../Scripts/Game/Domain/Practice/CultivationMgr.cs)、[StageSettlement.cs](../../../Scripts/Game/Domain/Stage/StageSettlement.cs) |
| 配置与用药 | 首徒起始年龄 16 岁，疗伤耗时按伤势决定。按本人持有的物品卡扣一份，末份移除。 | [Opening.json](../../../Data/Npc/Opening.json)、[BehaviorCardDefines.json](../../../Data/BehaviorCardDefines.json)、[ItemDefine.cs](../../../Scripts/Game/Data/Defines/ItemDefine.cs)、[NpcSystemInventory.cs](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemInventory.cs) |
| 界面与编辑器 | 读取本人余寿和伤损，预览并选择疗程，按治疗前的位置与完整形状显示消散。模板编辑器移除年龄尚未生效的提示。 | [CharacterInfo.tscn](../../../../scenes/exploration/CharacterInfo.tscn)、[CharacterInfo.cs](../../../../scripts/client/ui/exploration/CharacterInfo.cs)、[BehaviorCardGroup.cs](../../../../scripts/client/ui/exploration/BehaviorCardGroup.cs)、[BehaviorCardView.cs](../../../../scripts/client/ui/exploration/BehaviorCardView.cs)、[ExplorationView.cs](../../../../scripts/client/ui/exploration/ExplorationView.cs)、[ExplorationView.Healing.cs](../../../../scripts/client/ui/exploration/ExplorationView.Healing.cs)、[ExplorationSession.cs](../../../../scripts/client/exploration/ExplorationSession.cs)、[TemplateEditorValidator.cs](../../../../scripts/client/templates/TemplateEditorValidator.cs)、[TemplateEditorView.Details.cs](../../../../scripts/client/ui/templates/TemplateEditorView.Details.cs) |
| 规则与操作说明 | 同步伤势来源、收功时序、练气疗程和玩家反馈。 | [背包战斗现行设计.md](../../../Docs/战斗/背包战斗现行设计.md)、[战外修炼.md](../../../Docs/角色/战外修炼.md)、[spec.md](../../../openspec/changes/add-tutorial-cultivation/specs/tutorial-encounters/spec.md)、[README_GODOT.md](../../../../README_GODOT.md) |

## 运行验收

从仓库根目录使用 `dotnet run --project .\UnityWorld\Console\UnityWorld.Console.csproj -- <参数>`，每次单独传入一个控制台参数。最后一行是 Godot 客户端参数，实窗验收使用 1920×1080。

| 入口 | 结果 | 核对内容 | 用例 |
| --- | --- | --- | --- |
| `--backpack-tests` | 未运行 | 单来源、火枪两个结果、盾前伤害、战内治疗、重复交付。 | [CombatManaRuleTests.cs](../../../Scripts/Tests/CombatManaRuleTests.cs) |
| `--template-tests` | 未运行 | 出生与注销、伤势登记、闭关中途超限、过周补药、两档疗程和局内治疗。 | [HealthGameplayTests.cs](../../../Scripts/Tests/HealthGameplayTests.cs)、[TemplateBackpackTests.cs](../../../Scripts/Tests/TemplateBackpackTests.cs)、[TemplateBackpackTests.Healing.cs](../../../Scripts/Tests/TemplateBackpackTests.Healing.cs) |
| `--npc-movement-tests` | 未运行 | 世界周、培养移动、探索、无效请求、跨年、周初成员及重复观察。 | [NpcMovementLifecycleTests.cs](../../../Scripts/Tests/NpcMovementLifecycleTests.cs)、[NpcMovementWeekTests.cs](../../../Scripts/Tests/NpcMovementWeekTests.cs)、[NpcWeeklyEncounterTests.cs](../../../Scripts/Tests/NpcWeeklyEncounterTests.cs) |
| `--world-save-tests` | 未运行 | 首徒正式受伤、闭关、存读、两张同名伤、疗伤和延寿。核对健康表范围、缺行拒绝和读回的卡号、位置、份数。 | [WorldSaveTests.Actors.cs](../../../Scripts/Tests/WorldSaveTests.Actors.cs)、[WorldSaveTests.Tables.cs](../../../Scripts/Tests/WorldSaveTests.Tables.cs)、[WorldSaveTests.World.cs](../../../Scripts/Tests/WorldSaveTests.World.cs)、[HealthGameplayTests.cs](../../../Scripts/Tests/HealthGameplayTests.cs) |
| `--story-option-tests` | 未运行 | 同编号角色重建夹具补齐必需的健康数据。 | [StoryOptionTests.Pool.cs](../../../Scripts/Tests/StoryOptionTests.Pool.cs) |
| `--check-tutorial-combat` | 未运行 | 正常回放看人物信息与近景重伤，另加 `--skip-replay` 看地图待腾位伤。两次都核对回放不改变已结算结果。 | [PlayerLoadoutHostCheck.TutorialCombat.cs](../../../../scripts/client/ui/PlayerLoadoutHostCheck.TutorialCombat.cs) |

### 首徒存读用例的预期数值

| 时点 | 年龄（周） | 累计伤损 | 延寿 | 健康 | 持卡情况 |
| --- | ---: | ---: | ---: | ---: | --- |
| 正式受伤后 | 800 | 0 | 0 | 14,200 | 流血落位 |
| 闭关 24 周后 | 824 | 24 | 0 | 14,152 | 原流血保留 |
| 另加一张同名待腾位伤，服药一次，存读后 | 824 | 24 | 50 | 14,202 | 两张原号伤，药剩一份 |
| 疗伤 4 周后 | 828 | 32 | 50 | 14,190 | 随机治好其中一张 |
| 用完余药 | 828 | 32 | 100 | 14,240 | 剩一张伤，药卡注销 |
