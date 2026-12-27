# 健康玩法的职责与结算顺序

## Context

[提案](proposal.md)解决的是同一名修士跨过多次战斗、修炼和疗伤后，还能活多久。当前工作区已有三个可复用的部分。

| 已有入口 | 当前能做什么 | 还缺什么 |
|---|---|---|
| [WoundRules](../../../Scripts/Game/Domain/GamePlay/Health/WoundRules.cs) 和 [HP 清零](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs) | 按伤害生成一张局内伤势 | 世界没有注册健康玩法，选伤函数也不掌握角色的长期状态 |
| [闭关收功](../../../Scripts/Game/Domain/Practice/CultivationMgr.cs) 和 [背包结算](../../../Scripts/Game/Domain/Stage/StageSettlement.cs) | 先核对消耗，过周后交付新伤 | 过周时尚未结算健康 |
| [培养疗伤](../../../Scripts/Game/Domain/Object/Train/Train.Exploration.cs) 和 [行为提交](../../../Scripts/Game/Domain/GamePlay/Behavior/BehaviorMgr.cs) | 先耗周，再永久移除抽中的一格伤 | 现在从行为定义先取固定时长，无法表达同一行为按伤势花 4 或 12 周 |

以下类型和入口标有「拟增」的均为设计。工作区已有的选伤和收功顺序仍需集成验收。

## Goals / Non-Goals

- 让角色的年龄、余寿、伤损和生死各有唯一记录。让战斗、培养、世界和界面得到相同的结论。
- 伤势始终是卡。沿用现有背包、关键词、随机源、伤势获得与治愈事件。保留局内旧伤只在本场消失的规则。
- 本期按新手教程的练气培养流程设计，覆盖出生、探索、交战、修炼和疗伤。保留现有境界、卡牌、Lua 和未完成内容。

## Decisions

### 1. 由世界持有健康玩法，由角色和卡持有数据

```text
WorldMgr._gameplays
└─ HealthMgr                         拟增，统一决定伤势、伤损、疗程和延寿
   ├─ 读伤害和体魄，交给舞台生成伤势卡
   ├─ 读本人正式持卡，按一次实际过周结算
   └─ 让行为系统推进疗程，让角色系统提交结果

NpcMgr.HealthSystem                  拟增 NpcSystemHealth
└─ Npc.Id → NpcHealthData            该角色的年龄、寿数、折寿和生死

CardMgr.WoundSystem                  拟增 CardSystemWound
└─ Card.Id → CardWoundData           从这张卡读取伤势信息
```

参照 [IGameplayMgrBase](../../../Scripts/Core/Base/Interface/IGameplayMgrBase.cs)、[CombatMgr](../../../Scripts/Game/Domain/Combat/CombatMgr.cs) 和 [对象结构约定](../../../Docs/核心/对象结构与CSharp写法.md)。跨系统的规则放在 `HealthMgr`，写入单个修士的状态走 `NpcSystemHealth`。两者不各存一份角色字典。

- **注册。** 在 [WorldMgr.Assemble](../../../Scripts/Game/World/WorldMgr.cs) 的玩法列表中、`CombatMgr` 前加入一次 `new HealthMgr()`。新局和读档同走这里。构造时只绑定本世界的 `Instance`。构造玩法时 NPC、卡牌等领域管理器尚未全部创建。
- **运行。** `Init` 核对正式伤势定义，`Begin` 不补发伤势或推进时间。按项目接口提供 `Log`、`Tick`、`Update`、`Render`。帧回调无扣点逻辑。由两个正式时钟主动调用，避免观察通知重入或漏掉培养。
- **收尾。** `End` 释放本局引用并清空 `Instance`。玩法管理器没有单独的持久状态，沿用接口默认存读回调。世界销毁重开后只存在一个当前管理器。

### 2. 从 NPC 的旧数据里迁出哪些字段

| 现有位置 | 拟议归属 | 理由 |
|---|---|---|
| [NpcBioData](../../../Scripts/Game/Domain/Object/Npc/Data/NpcBioData.cs) 的 `AgeAccumulated`（浮点年） | `NpcHealthData.AgeWeeks`，`long` | 以完整周累计年龄，显示时按 `WorldDate.WeeksPerYear` 换算。已有测试的 27.5 年对应 1,375 周 |
| 同上 `BirthTick`、`DeathTick`、`IsAlive` | `NpcHealthData` 中的同名字段 | 迁移已有记录，沿用现有类型和判定。Tick 仅用于记录，不换算个人年龄 |
| [NpcCultivationData](../../../Scripts/Game/Domain/Object/Npc/Data/NpcCultivationData.cs) 的 `LifespanMax`（浮点年，现默认 80） | `NpcHealthData.BaseLifespanWeeks` 和 `ExtensionWeeks`，均为 `long` | 将境界给的基础寿数和已经获得的延寿分开。原数据块继续管境界与功法 |
| 现无累计伤损 | `NpcHealthData.WoundLossWeeks`，`long` | 伤势治好后仍保留已经失去的寿数 |
| 姓名、性别、种族、基础移速 | 仍归 `NpcBioData` | 保留身份、展示和移动调用方 |

```text
剩余健康 = max(0, 基础寿数周 + 延寿周 − 实龄周 − 累计伤损周)
本周伤损 = 本人所有正式常驻伤势卡的 GetSize() 之和
```

只存上表中的原始数据。健康、每周伤损、寿命上限和年岁按需读取。更新年龄只记一次，伤损另记一次。

**出生时赋龄。** 按[宗门设计](../../../Docs/game-design-sect-frontier/02_core_loop_and_systems.md)，在[开局模板](../../../Data/Npc/Opening.json)给首徒显式设置 `InitAge = 16`。[NpcDefineMgr.ToBirthContext](../../../Scripts/Game/Data/Mgr/NpcDefineMgr.cs) 已传递每个模板的 `InitAge`，现有 `NpcSystemBio.OnEntityBorn` 却统一写入 0。改由 `NpcSystemHealth.OnEntityBorn` 在出生时读取本人初始年龄并换算成周。首徒为 800 周，灰狼按自己的 5 岁为 250 周。进入培养和读档均沿用已有年龄。

`NpcMgr.InitializeSystems` 在 `CultivationSystem.OnEntityBorn` 确定初始境界后接入 `HealthSystem.OnEntityBorn`。练气按 `ling_qi_refining` 识别，等于 300 × 50 周。不能把其他道途的一级都当作练气。[RealmDefine](../../../Scripts/Game/Data/Defines/Practice/RealmDefine.cs) 的 `LifespanBonus` 是比例，不能当作绝对寿数。其他身份沿用已有初值的单位换算，本案不给筑基定寿数或疗程。换境界只更新已确定的基础值，年龄、已获延寿和已折寿数保留。

`Npc` 提供只读的 `IsAlive`、`GetHealth()` 和 `GetWeeklyWoundLoss()`。改掉直接读写旧字段的调用方。`NpcMgr.RemoveCore` 注销健康数据。临时敌人同样走装配与清理，不能混进正式存档。

### 3. 伤势的来源、实例和每周代价

| 拟增玩法入口 | 接收什么 | 由谁完成后续动作 |
|---|---|---|
| `HealthMgr.ResolveWoundCardId` | 当次伤害、受击者体魄、舞台随机入口 | `StageNpc.HandleHpZero` 取得定义 ID 后仍用 `AddWound`，按原比例恢复 HP |
| `HealthMgr.GetWeeklyWoundLoss` | 正式角色的持卡实例 | 只读，供周结算和人物信息复用 |
| `HealthMgr.SettleWeek` | 一名实际经历这一周的角色 | `NpcSystemHealth` 一次提交年龄和累计伤损 |
| `HealthMgr.GetHealWeeks`、`HealthMgr.TryHeal` | 当前境界、伤势格数、实际持卡和培养日期 | 行为系统计时，完成后走 `Npc.RemoveCard` |
| `HealthMgr.TryUseLongevityPill` | 药品持有者和丹药卡号 | 物品侧扣一份，健康系统增加相应周数 |

保留 `WoundRules.cs`，将它作为健康玩法内部的选伤规则。仅在打空 HP 时选一次，判断依据用 [DamageInfo](../../../Scripts/Game/Domain/Combat/Damage/DamageInfo.cs) 的实际物理类型与元素。轻伤同时有两种来源时沿用工作区的等概率抽取，单一来源和重伤不消耗选伤随机数。物理和五行的对应关系由玩法直接决定。无须遍历卡库、读 Tag、解析参数化关键词或另拉映射表。临时耗灵伤仍由基础补灵单独产生。

参照 [CardEquipData](../../../Scripts/Game/Domain/Object/Card/Data/CardEquipData.cs) 的附属访问方式。拟增 `CardWoundData` 按 `CardId` 读取本卡现有的 `IsWound`、`IsTemp`、`IsResident` 和 `GetSize()`，提供伤势资格和实际格数。没有独立伤势编号、伤势实例管理器、每伤倒计时或另存的体量。正式持卡是唯一清单，`PendingWounds` 只标记待腾位，不能再加一遍。局内副本只操作局内卡，正式提交时沿用 [StageSettlement](../../../Scripts/Game/Domain/Stage/StageSettlement.cs) 创建世界卡。

### 4. 一周只从一个入口结算

| 角色经历 | 具体调用位置 | 防止重复 |
|---|---|---|
| 正在培养 | [Train.AdvanceTo](../../../Scripts/Game/Domain/Object/Train/Train.cs) 每次循环推进本人一周时调用一次，放在该周定时故事前 | 包括移动、探索、疗伤和闭关。闭关已结算练功时仍要结算健康 |
| 参加世界周 | [WorldMgr.AdvanceWeek](../../../Scripts/Game/World/WorldMgr.cs) 已排除培养者。在 [NpcSystemBehavior.Weekly](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBehavior.Weekly.cs) 的世界周分支通过有效成员和活动位面检查后、忙碌或受阻返回前调用一次 | `AdvanceAction(..., worldWeek: null)` 只负责培养中的行程，健康由培养循环结算。参与资格沿用现有判断 |
| 本次没有经历一周 | 仅创建伤势卡、查看结算、运行舞台、播放、切换培养、纯周历、秒更新、读档 | 均不调用周结算。两个日历各自有起点，不能用世界日期倒推培养年龄 |

本周结算读取此时正式持有的伤。正式入账后立即改变每周伤损，无需等待下一场战斗。健康只在过周时扣。周末的完成动作发生在这次扣减之后。

```text
练气，一张两格伤，开始疗伤
第 1～12 周    每周年龄 +1，累计伤损 +2
第 12 周结束   移除该伤势实例，后续每周少损失 2 点
本次合计       因伤 24 点，时间 12 周，共少 36 点余寿
```

### 5. 闭关和疗伤共用过周，完成时做不同的事

**闭关。** 保留 [CultivationMgr.SettlePractice](../../../Scripts/Game/Domain/Practice/CultivationMgr.cs) 的前置校验和延后写回。通过校验后由 `BehaviorMgr.CommitBasic` 逐周推进，收功时才提交消耗、新伤和收益。原有一格伤闭关 24 周时累计伤损只增加 24，即使收功又带出一张两格伤。SP 超限只截断修炼收益，实际耗周仍按行为。

**疗伤。** 从 [Train.Heal](../../../Scripts/Game/Domain/Object/Train/Train.Exploration.cs) 移出选伤和耗时规则。先按持有者、行为卡及预期日期校验，再由健康玩法返回本次目标和耗周。[BehaviorMgr](../../../Scripts/Game/Domain/GamePlay/Behavior/BehaviorMgr.cs) 现有准备步骤提前以定义的 4 周计算结束日期，需要把通用校验与求结束日期分开。按实际疗程计算一次终点，完成后按原实例移除，清理待腾位或自动补位。日常练功和行为使用次数仍由原流程负责。局内的闭关疗伤卡与疗愈仍按牌效执行。

**建议交互。** 只有一种体量时沿用一次点击。两种都有时先选「一格 · 4 周」或「两格 · 12 周」，同档按实例等概率选一张。预览不消耗随机数。避免点击显示 4 周的按钮却经过 12 周。此处为提案建议，已确定的是两档疗程。

**用药。** 延寿丹按真实持卡验证，扣一份和增加延寿在同一操作内完成。用独立样例给出药效，正式药效、来源和使用入口另定。

### 6. 存读与数据归属

[NpcSystemBase](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBase.cs) 已实现存档表接口。拟增公开的 `NpcMgr.HealthSystem` 由现有 [SaveMgr](../../../Scripts/Game/Save/SaveMgr.Tables.cs) 自动收发，按正式 NPC 编号完整对齐，在 `NpcMgr.Load` 登记 `PendingData`。健康不需要独立的玩法存档。姓名与基础移速照常由原表恢复。

卡侧只有按编号可重新取得的信息，拟将 `CardMgr.WoundSystem` 标为 `SaveTableMode.Derived`，与正式卡登记、读档重建和注销同步。这样不会把只含伤势的稀疏记录误交给要求全部卡号的自动表。无论选择何种布局，读档都不再发卡、抽位置或扣健康。

## Risks / Trade-offs

- **过周故事改变持卡。** 当前准备阶段保留了消耗卡引用。收功要保留过周新获得的其他卡，并核对同一卡被动用的情况，不能拿旧堆数覆盖实际变动。已知的请求失效在推进前拒绝。
- **读档漏接。** 只在出生时注册会使读档角色缺表。只改领域调用会让探索界面仍读旧生死字段。两条路径都列入[任务](tasks.md)。

## Migration Plan

同一次修改对齐 NPC 数据、初始化、读档、移除、诊断、客户端和测试。现有 [培养规格](../add-tutorial-cultivation/specs/tutorial-encounters/spec.md) 中「仅重伤则拒绝」被练气 12 周疗程取代。同步规格时合并这一条，保留原先对空丹田、同名卡和重试的要求。[存档变更](../add-manual-world-saves/specs/world-save/spec.md) 的实例归属继续有效。采用新存档结构，不加旧字段双读和迁移分支。验证使用独立新档，保留原存档文件。

## Open Questions

筑基及更高境界的寿数与治疗耗时、延寿丹每份增加多少周及正式获取途径尚未定。练气周结算、两档疗伤与存读可以独立验收。
