# 健康玩法实施清单

从 [设计与字段归属](design.md) 开始。勾选记录实现和用例编写进度。实际运行结果单列在 [改动与验收](implementation.md)，目前未运行。核心路径相对 `UnityWorld/`，客户端路径从仓库根目录起算。

## 1. 注册健康玩法，迁移角色数据

- [x] 1.1 在 `Scripts/Game/Domain/GamePlay/Health/HealthMgr.cs` 新增 `HealthMgr : IGameplayMgrBase`，在 `WorldMgr.Assemble` 注册，完成初始化、诊断与结束清理。用 `HealthGameplayTests.cs` 验证新开、结束重开和读档各有且只有一个当前实例，空跑帧不改变年龄。
- [x] 1.2 新增 `Object/Npc/Data/NpcHealthData.cs` 和 `Systems/NpcSystemHealth.cs`，按设计表迁出 `NpcBioData` 的年龄、出生、生死字段和 `NpcCultivationData.LifespanMax`。实现 `Clone()`、`Log()`、`Npc.HealthData` 及只读查询，接入 `Npc.LogAllInfo()`。核对姓名、种族和移速仍从 Bio 读取，同一个字段只有一个写入来源。
- [x] 1.3 在 `NpcMgr` 接入 `HealthSystem`。覆盖 `InitializeSystems`、模板装配、正式出生、`Load`、失败清理、`RemoveCore` 和 `End`。反复装配和释放临时敌人后登记数应回到原值。
- [x] 1.4 在 `Data/Npc/Opening.json` 给首徒设置 `InitAge = 16`。由 `NpcSystemHealth.OnEntityBorn` 读取 `BirthContext` 里的 `InitAge`，按每年 50 周赋龄。验收首徒出生时为 800 周、剩 14,200 点，灰狼为 250 周。同步移除模板编辑器中“初始年龄未生效”的过时提示。
- [x] 1.5 更新 `WorldMgr` 的特质筛选、`NpcSystemBehavior.Weekly`、`NpcSystemPosition`、`TrainMgr`、`Train.Combat`、`BehaviorMgr`、`CultivationMgr`、客户端 `ExplorationSession` 和直接读写旧字段的测试。复查原字段引用，确认移动、培养、闭关和开战入口的现有资格判定保持一致。
- [x] 1.6 按正式角色 ID 由 `SaveMgr.WriteAllTables/ReadAllTables` 收发健康表。更新 `WorldSaveTests.Actors.cs` 的年龄样例为 1,375 周，覆盖延寿、已折寿和缺行报错。原号读回后沿用存档年龄，不重新赋龄或扣点。

## 2. 统一伤势卡和生成入口

- [x] 2.1 新增 `Object/Card/Data/CardWoundData.cs`、`Systems/CardSystemWound.cs` 和 `CardMgr.WoundSystem`。参照装备附属数据，按卡号派生伤势资格和 Size，使用 `SaveTableMode.Derived`。在正式卡创建、读档和注销时同步登记与清理。用同名两张伤验证独立移除，舞台副本和临时耗灵伤不能新增世界数据。
- [x] 2.2 将现有 `WoundRules.cs` 接到 `HealthMgr.ResolveWoundCardId`，由 `StageNpcDamage.cs` 的 `HandleHpZero` 调用。保留局内随机源、入场、回血和 SP 判断。扩充 `CombatManaRuleTests.WoundSources` 覆盖四种物理、五行、火枪的两个结果、体魄等值与超过阈值，核对单来源不多抽、测试伤势不入选。
- [x] 2.3 核对 `StageNpcSettlement.GetGainedWounds` 和 `StageSettlement` 的交付边界。用正式战斗、试战、战内治愈、重复战果及待腾位验收世界卡号与每周伤损。同步 [背包战斗现行设计](../../../Docs/战斗/背包战斗现行设计.md) 的受伤规则，保留临时伤和局内治疗的既有语义。

## 3. 让角色经历的每一周只结算一次

- [x] 3.1 实现 `HealthMgr.GetWeeklyWoundLoss`、`SettleWeek` 与 `NpcSystemHealth` 的单周写入。遍历正式持卡，已落位和待腾位一起按实例计算。测试一格加两格每周伤损 3，年龄增加 1 周，余寿减少 4。只查数、换位、发卡和同周多次战斗都不另扣点。
- [x] 3.2 将单周结算接入 `Train.AdvanceTo` 和 `NpcSystemBehavior.Weekly.cs` 的正式世界周分支。保留 `WorldMgr.AdvanceWeek` 排除培养者和 `worldWeek: null` 只推进培养行程的边界。扩充 `NpcWeeklyEncounterTests.cs`，覆盖移动、忙碌、受阻、探索、跨年、培养切换与非本人过周，逐人核对累计年龄和累计伤损。
- [x] 3.3 在 `CultivationMgr.SettlePractice` 保留耗周前验证、`CommitBasic` 过周、收功写回三步。用 `TemplateBackpackTests.CheckPracticeWoundTiming` 增加一张旧伤和中途持卡变化，核对 24 周只计旧伤、收功后才有新伤、无效请求不耗时、跳过回放不再计费。

## 4. 疗伤与延寿

- [x] 4.1 由 `HealthMgr.GetHealWeeks` 给出练气一格 4 周、两格 12 周。拆开 `BehaviorMgr.PrepareTrainingCard` 的通用校验与结束日期计算，调整 `Behavior_heal` 的固定 4 周预览及说明。验证主功法为空、待腾位和 SP 超限仍能疗伤，修炼和探索本来的耗时不变。
- [x] 4.2 `Train.Heal` 委托 `HealthMgr.TryHeal` 确定目标与耗周，最后一周结算完再移除同一卡号。更新 `TemplateBackpackTests.Healing.cs` 中「只有两格重伤不能闭关疗伤」的旧断言，保留一格、同名、待腾位和失效日期用例。分别验证因伤损耗 4、24 点和只计一次使用。
- [x] 4.3 接入 `HealthMgr.TryUseLongevityPill` 与真实物品份数校验，药效用隔离样例给定 N 周。验证有药时一份换 N 点、末份走完整移除、无药时不生效。年龄、已折寿数、在身伤势与突破资格不变。
- [x] 4.4 同步 [战外修炼](../../../Docs/角色/战外修炼.md) 的疗程和健康段落，并对照 [教程战外疗伤规格](../add-tutorial-cultivation/specs/tutorial-encounters/spec.md) 消除练气重伤被拒绝的冲突。逐项核对战外疗伤与装配后在局内发动的行为卡仍有不同效果。

## 5. 玩家反馈与完整验收

- [x] 5.1 在 `scripts/client/ui/exploration/CharacterInfo.cs` 展示实际年龄、健康、换算余寿和每周伤损。`BehaviorCardView.cs`、`ExplorationView.Healing.cs`、`ExplorationSession.cs` 使用同一份疗程信息。更新 `PlayerLoadoutHostCheck.TutorialCombat.cs`，验证显示的 4 或 12 周与实际耗周相同，伤势名和消散对象匹配。
- [x] 5.2 用首徒从 16 岁开局，串起正式受伤、带伤闭关、存读、疗伤和延寿。核对伤损、年龄、持卡编号、位置和剩余药量。正常回放与跳过的结果一致。对照 [健康规格](specs/npc-health/spec.md) 和 [周结算规格](specs/world-weekly-simulation/spec.md) 逐个确认。
- [ ] 5.3 将新增健康用例接入现有控制台测试入口。按授权分别验证 `--backpack-tests`、`--template-tests`、`--npc-movement-tests`、`--world-save-tests`，记录各组实际结果和未覆盖场景。窗口验收单独记录，不以文档校验替代。
