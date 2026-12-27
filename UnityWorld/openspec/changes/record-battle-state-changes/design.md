# Design

## Context

[提案](proposal.md)中的灰狼例子来自已有战斗记录。第 120 Tick 发生两次直击，紧接着补灵不足，SP 到 10/9 后核心判负。它能证明这种顺序存在，无法单独确定玩家所见那局的每一帧。另设真正的双卡对拼用例，避免用直击替代对拼。

从本目录看，核心在 [Stage.Tick](../../../Scripts/Game/Domain/Stage/Stage.cs) 和 [批次结束](../../../Scripts/Game/Domain/Stage/StageScan.cs) 中完成多个动作，正式战斗由 [BattleReplay](../../../../scripts/client/battle/BattleReplay.cs) 在开场和每个完整 Tick 取一帧。帧中既有逐项事实，也有整步终值。[Reconcile](../../../../scripts/client/battle/BattlePresentationState.cs) 以最新快照为底，仅延迟部分卡牌和槽位。角色状态、目标和数值能越过尚未播放的动作。[MarkFinishingExchange](../../../../scripts/client/battle/BattlePresentationPlayer.cs) 又只查本 Tick 内对败者造成扣血的交手。灵力耗尽时找不到对应命中，演员便会先淡出。

## Goals / Non-Goals

- 让内容作者只写玩法。复用现有的生命、灵力、盾、属性上限、SP、Buff、卡牌、格子、待发、目标和败退机制时，每种数据只接入一次。操作在 Lua、C#、系统轮转或队列中执行都走同一记录路径。
- 保留核心的计算顺序和当前两种运行方式。正式战斗先算完、提交一次再回放。观察器按步运行。共用协议和播放器，保留修炼开场与修为飘字。
- 不记录全部 C# 对象、Lua 私有变量、公式求值过程和未结算请求。新增可见资源需要声明一次数据和通用显示方式。独立演出如召唤新演员另行设计。

## Decisions

### 1. 按实际写入位置估算 Domain 工作量

**完整方案预计改 19 个原文件，新增 1 个文件，约 380–650 行。** 先做 A，覆盖逐击扣血、自动恢复、伤口、灰狼退场和换敌，预计改 8 个原文件、新增 1 个，约 180–300 行。B 增加 5 个原文件、110–190 行。C 增加 6 个原文件、90–160 行。

统计范围为 `UnityWorld/Scripts/Game/Domain` 的运行代码。按每组要补的取值、原子提交、来源关联和清理估算新增或改写行数，删行不抵扣。共享文件只列一次，后续增加的载荷算入对应组。未计入客户端、测试、工具、配置、文档和工作区已有改动。以下是源码估算，实际实现后才能用差异统计核对。

| 阶段 | 工作 | 涉及原文件及新增文件 | 原有 + 新增 | 行数估算 |
| --- | --- | --- | ---: | ---: |
| A | 变化数据、来源和已有事件的一次性交付 | [StagePresentation](../../../Scripts/Game/Domain/Stage/Presentation/StagePresentation.cs)、[StagePresentationEvent](../../../Scripts/Game/Domain/Stage/Presentation/StagePresentationEvent.cs)，新增 `StageStateChange.cs` | 2 + 1 | 100–170 |
| A | HP、MP 归口和命中时的扣盾扣血 | [StageNpcData](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs)、[StageNpcHealth](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs)、[StageNpcManaFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs)、[StageNpcDamage](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs) | 4 + 0 | 40–60 |
| A | 实际入离场、SP、败退与有效目标 | [StageNpcCardFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs)、[StageNpcCombat](../../../Scripts/Game/Domain/Combat/CombatStage/StageNpcCombat.cs) | 2 + 0 | 40–70 |
| B | 角色 Buff 身份、层数、计时、移除 | [StageNpcModifierFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs)、[StageNpcModifier](../../../Scripts/Game/Domain/Object/Modifier/StageNpcModifier.cs) | 2 + 0 | 60–110 |
| B | 可见上限、装备修正和换轮 | [StageNpcStatBuffFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcStatBuffFunc.cs)、[StageNpcEquipmentFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcEquipmentFunc.cs)、[StageNpcRoundFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcRoundFunc.cs) | 3 + 0 | 50–80 |
| C | 卡牌阶段、冻结、余弹、次数 | [StageCard](../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs)、[StageCardData](../../../Scripts/Game/Domain/Stage/StageCard/StageCardData.cs)、[StageCardDataAmount](../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs) | 3 + 0 | 30–50 |
| C | 卡上蓄灵、格上灵元与软尘 | [StageCardManaFunc](../../../Scripts/Game/Domain/Stage/StageCard/StageCardManaFunc.cs)、[StageBackpackManaFunc](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs) | 2 + 0 | 40–70 |
| C | 滑移提交和方向、占格 | [StageBackpackFunc](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackFunc.cs) | 1 + 0 | 20–40 |
| 合计 | 完整领域侧 | 其中 2 个原文件和 1 个新文件负责通用记录，其余 17 个原文件处理状态 | **19 + 1** | **380–650** |

估算按可交付工作拆分。通用部分约 40–70 行定义变化与身份，约 60–100 行处理记录、分组、来源和清理。四个资源文件直接复用现有结算，预计新增两个私有写值函数、改调用和处理同次命中，共 40–60 行。Buff 和卡牌的预算另含各自新增的载荷，前端已有事件的消费不计入 Domain。行数区间是规划判断，不能仅凭文件数量等比折算。

**为什么与首版不同**

- 原清单 22 个文件中，[StageEvents](../../../Scripts/Game/Domain/Stage/StageEvents.cs#L42) 已在入队和出队时传递表现来源，[Stage](../../../Scripts/Game/Domain/Stage/Stage.cs#L108) 已管理开关、完整步和清理。扩展被调用的观察方法即可。[StageNpcContest](../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs#L72) 的入槽、取走、取消共用 `RecordPending`。[StageCardScan](../../../Scripts/Game/Domain/Stage/StageCard/StageCardScan.cs#L37) 已有 `CardUsed` 和动作编号。[StageLog](../../../Scripts/Game/Domain/Stage/StageLog.cs#L14) 原样保留，由客户端控制展示。以上 5 个文件列为复用和验收对象。
- 补入此前漏算的 `StageNpcHealth.cs` 与 `StageNpcManaFunc.cs`。治疗和普通灵力变化各有一处直接赋值要改成调用统一函数。原文件共 22 − 5 + 2 = 19 个。
- 新增文件只留变化值类型。记录方法放在已有 `StagePresentation.cs`，用原作用域、编号及队列。已记录的动作沿用原载荷，减少重复序列化和重复应用。行数下降主要来自省去重复记录和独立记录器，不取决于少碰几个文件。
- 估算包含对位移、无来源变化、派生值和延迟回调的处理。若现有结算点确实拿不到动态值，可能还要改 `StageNpc.cs`、`StageCardModifierFunc.cs` 或 `CombatStageScan.cs`。这些文件需用具体缺口说明，未算进基准。无法关联的原始战报等对应步收尾再显示。若要求每一行调试文本都精确跟随动作，则另评估 `StageLog.cs`。

### 2. 逐项排查结果

依据为当前局内 C# 写入、正式 Lua 调用和 [战斗快照字段](../../../../scripts/client/battle/BattleContracts.cs)。排查时分别判断写入是否集中、表现记录是否完整。比如灵盾只有一个修改函数，仍需补实值。待发槽有三处赋值，已有同一个记录函数。下表中的 `SetHP`、`SetMP`、`RecordChange` 为拟新增方法。

#### 角色资源和战斗状态

| 状态 | 目前怎么写 | 需要做什么 |
| --- | --- | --- |
| HP | **分散**。[扣血](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs#L51)、[归零恢复](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs#L142)、[治疗](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs#L41)及[截断](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs#L90)分别赋值 | 统一调用私有 `SetHP(int value)`。普通治疗事件仍由治疗路径派发。保留负血量及归零后的真实恢复，扣血随原命中记录交付 |
| MP | **主入口有旁路**。抽灵、回复和扣蓝共用 [ChangeMP](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs#L148)，但 `ClampResources` 直接写入 | `ChangeMP` 和截断共用私有 `SetMP(int value)`。记录实际值后，只有原来派发 `OnMPChanged` 的路径保留该通知。两个资源的 `InitData` 由开场快照覆盖 |
| 灵盾 | **单入口**。获盾、主动破盾和伤害吸收都经过 [ApplyShieldChange](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs#L48) | 夹紧后记录一次。伤害中的扣盾与扣血绑定同一笔命中。保留 `OnShieldExhausted` 时序 |
| SP 与场上卡 | **派生值，多条写入路径**。[GetSp](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs#L27) 汇总在场卡体量。部署、召回、队列增删和[销毁清理](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs#L34)都会改变场上集合 | 在 `StageNpcCardFunc.cs` 内统一处理实际增删后的占用。取增删前后真实 SP，复用已记录的入包和召回，补齐普通移除和在场销毁。排队时不记成功，读取时不发通知 |
| 败退 | **单入口**。[CheckDefeated](../../../Scripts/Game/Domain/Combat/CombatStage/StageNpcCombat.cs#L57) 判定，`Status` 写入战斗数据 | 只在状态实际改变时记录一次。保留原先取消待发和整批 `OnDefeated` 分发。禁止由受伤、HP 或 SP 在前端重判 |
| 目标 | **写入集中，有效性另算**。[ChangeTarget](../../../Scripts/Game/Domain/Combat/CombatStage/StageNpcCombat.cs#L49) 改目标引用。[当前有效目标](../../../../scripts/client/battle/BattleSnapshotProjector.cs#L42)还受玩家和目标的在场状态约束 | 采集目标变更与败退两种事实。目标失效时按已有有效性规则清空，后续切换只认核心选择。原目标和演员按实例分开处理 |
| 待发、对拼 | **已有记录**。`AddContestData`、`TakePending`、`CancelPending` 都经过 `RecordPending`，[ResolveContest](../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs#L177) 记录双方 | 直接消费 `PendingChanged` 与 `ContestResolved`。对拼和待发面板各自显示同一份事实，不再发第二份状态记录 |

#### Buff 和动态数值

| 状态 | 目前怎么写 | 需要做什么 |
| --- | --- | --- |
| 角色 Buff 新增、移除 | **入口成对**。[AddModifierCore](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs#L132) 实际加入，[DoRemoveModifier](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs#L349) 执行移除。[Consume](../../../Scripts/Game/Domain/Object/Modifier/StageNpcModifier.cs#L48) 可先使实例失效 | 以独立观察编号记录实例。首次失效与稍后的物理移除只交付一次，允许回调添加同名新实例 |
| Buff 层数 | **没有统一业务函数**。普通与有符号叠层、触发减层、五行消耗、免疫抵扣及[护盾蓄积阈值](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs#L68)均能改值。[公共增减层](../../../Scripts/Game/Domain/Object/Modifier/ModifierBase.cs#L84)最终也写 `CurrentStack` | 在 `StageNpcModifier` 内让现有属性转到同一个局内写值方法。保留各处上限和正负规则，不修改世界、地块和卡牌共用的增减层实现。对象初始化未入场时不记层数事件 |
| Buff 时长、轮数 | **部分集中**。刷新会写 `RemainingTime`，[Tick](../../../Scripts/Game/Domain/Object/Modifier/StageNpcModifier.cs#L161) 直接推进计时，`RemainingRounds` 由最后轮和当前轮算出 | 刷新与自然扣时统一记录，轮数在换轮后取实际值，过期归入移除。处理同层数只刷新时长 |
| HP、MP、SP 上限 | **派生值**。[属性修正](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcStatBuffFunc.cs#L23)、[Buff 修正](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs#L326)与[全场光环](../../../Scripts/Game/Domain/Stage/StageData.cs#L35)均可影响上限 | 在有效修正变更、资源截断和判负时复用已算结果。只读查询不能重新执行玩法脚本。区分上限变化与当前值截断两个时点 |
| 装备属性 | **增加、到期分开**。[ChangeEquipmentStat](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcEquipmentFunc.cs#L68) 添加，[ExpireRoundEffects](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcRoundFunc.cs#L24) 移除。装备攻击另受光环影响 | 在两处提交实际变化，按绑定装备实例定位。仅取安全值，禁止为录制重复调用带光环逻辑的 `ReadStageEquipment` |

#### 卡牌、背包和扫描

| 状态 | 目前怎么写 | 需要做什么 |
| --- | --- | --- |
| 卡牌阶段 | **单入口**。字符串入口也转到 [SetPhase(StageCardPhase)](../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs#L39) | 成功切换后、阶段回调前记录。只读查询和重复设置不产生变化 |
| 冻结 | **入口成对**。[Freeze / Thaw](../../../Scripts/Game/Domain/Stage/StageCard/StageCardData.cs#L95) 写入，扫描结束和召回均复用解冻 | 两处成功分支交给同一个记录方法，冻结免疫和重复解冻不记 |
| 余弹 | **战中单入口**。[CurrentAmount](../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs#L9) 接受扣弹和回填。构造及[初始化脚本](../../../Scripts/Game/Domain/Stage/StageCard/StageCardLuaFunc.cs#L48)会直接写底值 | 只在有效值改变后、耗尽通知前记录。开场和新卡取初值，重部署沿用实例余弹。弹药上限沿用安全读取 |
| 使用、生效次数 | **各有单一写入点**。[CommitScanUse](../../../Scripts/Game/Domain/Stage/StageCard/StageCardScan.cs#L46) 增加使用次数，[Apply](../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs#L158) 增加生效次数 | 在现有卡牌快照补上真实次数，分别关联 `CardUsed` 和主动 `Apply`。被动响应也可有 `CardApplied`，不能把全部生效提示都当作次数加一 |
| 格上灵元与软尘 | **按操作集中**。[PlaceMana](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs#L37) 放入，`TryAssign` 用软尘替换，`RemoveManaAt` 移除 | 补放入时的格子和元素。分配、移除复用 `ManaAssigned`、`ManaRemoved`，同一粒资源只提交一次 |
| 卡上蓄灵 | **增加集中，剥离和清空分开**。[TryReceiveMana](../../../Scripts/Game/Domain/Stage/StageCard/StageCardManaFunc.cs#L60) 接收来自格子或直接充入的灵元，`StripAssignedMana`、`ClearAssignedMana` 各自改列表 | 格上转移沿用分配记录。补直接充入和剥离的前后序列。使用清空归 `CardUsed`，入离场重置归相应记录，无来源充入不画飞行 |
| 位置、方向 | **滑移有单入口**。[TrySlide](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackFunc.cs#L36) 决定最终占格，插入和移除另有路径 | 只在终点提交后记录位移。沿用实际入包和离场位置，保留不同方向的同形卡。失败不记成功，不把两种位移玩法通知重复播放 |
| 扫描和速度 | **独立时钟**。[加速、减速、眩晕、充能](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackScan.cs#L59)、自然推进、扣批和换轮共同更新 | 扫描进度、轮次、批次和速度状态沿用每个已提交的快照，遵守特写等待规则。此处不为每帧计时新增事件 |

**范围边界。** 战斗阵营、外观、基础卡面和布局取本场或入场快照。临时关键词以实际卡牌事实为准。消耗份数有 `TryConsume` 扣除及 `ConsumeStack` 回填两条路径，定身有 `Root / ClearRoot`，卡牌自身修正也有独立的增减与过期。它们目前没有独立的 [CardSnapshot](../../../../scripts/client/battle/BattleContracts.cs#L28) 显示字段，只追踪已经对外展示的结果。修炼沿用 [GainCultivation](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcSettlement.cs#L12) 的来源与飘字。未将隐藏数据、世界结算写回或新 UI 计入本次估算。

**容易漏记的条件。** `GetField()` 返回可变列表，当前正式路径在角色自身完成增删。新增普通效果应继续走已有玩法函数。直接操作集合、改底层字段或只改 Lua 局部变量不能自动获得顺序记录。新增一类可见状态时，只接入该状态的写入位置、值类型与通用显示时点，并补前后值对照，不在卡牌列表中逐张登记。

### 3. 复用现有记录通道

拟新增 `StageStateChange.cs` 保存不可变、有类型的变化。每项包含目标角色、可选的实例或格子身份、字段、前值与后值。数值、可空目标、状态、Buff、卡牌和格子分别使用对应的强类型数据。集合复制后封存，移除带离场前信息。复用原有事件的 Tick、Sequence、ActionId、ParentActionId、ContestId、EffectId。来源卡、实际目标和生成后续反应的卡允许不同。

在 `StagePresentation.cs` 内增加 `RecordChange`，使用现有 Stage 私有事件列表、`PresentationScope`、`CaptureQueuedPresentationOrigin` 和 `EnterQueuedPresentationOrigin`。通过 `EnablePresentationRecording` 与 `ClearPresentationEvents` 管理观察状态。只为已开启录制的战斗收集，开场已含的初值不再叠加。不开启采集不创建变化集合，不能改变玩法事件编号、随机数、Lua 环境、属性缓存或原始战报。

保留 `TriggerEvent`、Lua 与 EventMgr 的顺序和去重规则。`MarkPresentationEffect` 仅标记本卡确实生效，无法单独还原变化量。`OnMPChanged` 虽然携带数值，系统截断未触发它。把记录放在新增的 `SetMP`，既覆盖两条路径，又不改变旧通知的触发条件。

在现有 `StagePresentationEvent` 上增加只读 `Changes` 和可空的 `CauseSequence`。已有事件携带完整事实时直接复用，只附加缺失的值。载荷与变化共用一个应用时点，同一字段不能由两套逻辑重复写入。没有动画的变化单独记为新增的 `StateChanged`，与其他事实共用单调序号。只用 `ActionId` 不能区分同一动作的两次伤害，`CauseSequence` 指向已经发生的直接前因。没有明确前因时保留空值并遵循该对象的实际顺序。无需再向 EventMgr 派发同步事件。

| 结算 | 记录规则 | 画面应用时点 |
| --- | --- | --- |
| 伤害 | 先执行护甲等结算，吸盾和扣血合成一笔，交给 `DamageResolved`。后续被动、回血各自独立 | 对拼按对应接触时点，直击按自身命中，纯效果伤害按生效 |
| 卡牌或 Buff 生效 | 实际写入保留顺序，多个字段可同一刻生效，嵌套子效果另记 | 施法释放、对应触发或系统结算 |
| 伤口或普通卡入包 | 请求入队只传来源。实际放置后记录占格、被替代资源和真实 SP | 落格时一起应用，飞行中不重复显示 |
| 败退与换敌 | 记录真实状态及目标变化，包含空目标 | 本人此前交手收势、相关变化已应用后退场，按目标变更交接面板 |
| 无动画的系统操作 | 独立变化带自身序号，保留跨步前置 | 前置满足时立即应用，不增加人为停顿 |

- **读取约束。** 以战斗内角色和卡实例编号识别对象。相同定义的 Buff 可以有多个到期轮次，现有创建路径并未保证 `StageNpcModifier.Id` 唯一，拟用本场独立递增的观察编号贯穿新增、层数变化、消费、过期和移除。按实例复制改变的值，保留列表顺序。记录正常结算已算出的上限，纯数值修正可沿用 [GetReadOnly](../../../Scripts/Core/Base/Stat/StatBlock.cs)。全场光环可能改变别的角色，在现有资源截断和判负检查取各自结果。当前没有安全结果的字段保留明确不可用状态，等下一次可靠取值再更新。

- **卡与格子。** 复用原有灵元分配、使用、待发、对拼和入包记录的身份及载荷。格子用角色与坐标，牌用实例编号，位移和入场保留实际形状及旋转。格上灵元转成软尘与充入完成分阶段交付。一次操作只允许一个位置写显示值，防止旧的卡牌推算与新变化各执行一遍。

- **作用域。** 没有已有记录承载的普通写入，默认立即生成一笔独立变化。需要一起交付的底层操作在调用外部回调前封存，子效果另有归属，回到父操作后继续记录。已有伤害队列、场上变更队列和玩法事件队列在入队时保留值来源，出队写入时记录。卡牌效果的 `CardApplied` 可能在作用域退出才出现，先按该帧的 `EffectId` 找演出时点，不能把迟发的标识当成新的先决变化。空被动检查、只读查询和同一主动效果的内层调用不额外触发“生效”。

一个检验自动化的例子是[碎玉回灵诀](../../../Data/Card/Lua/Ling_SuiYuHuiLing.lua)与[逆鳞](../../../Data/Card/Lua/card_item_ni_lin.lua)。在无其他修正、盾 4、HP 5、MP 9/10 的夹具中，减伤后承受 9 点攻击。命中同时记录盾 4 → 0 和 HP 5 → 0。破盾触发回灵，实际只回 1 点。没有其他干预时，[归零处理](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs)先请求伤口，随即恢复 HP，稍后伤口才真正入场。逆鳞随后使灵盾 0 → 4。不能凭调用顺序把请求等同于落格，也不能只看净变化为零的盾。

**方案取舍。** 仅包装 `APIMgr.Execute` 会漏掉[直接加盾](../../../Data/Card/Lua/bp_focus.lua)及系统恢复。只在 Tick 或整个效果结束时做一次差分会吞掉相互抵消的变化。逐次深拷贝 [CopyNpc](../../../../scripts/client/battle/BattleSnapshotProjector.cs) 又会复制未变的布局和外观，且装备读取可进入属性钩子。采用共享写入点，复杂集合仅在实际操作前后对受影响部分做只读比较，保留整步快照作独立对照。

### 4. 调整现有播放器，让状态跟着事件走

[播放器](../../../../scripts/client/battle/BattlePresentationPlayer.cs)已有开始、结束时点和按人物、卡牌、待发槽分开的等待关系。拟增加命中、释放和落格等**值生效时点**。按帧预先关联事实，在原时间线上按时间和稳定序号推进。即使一次更新跨过多个时点，也依次处理，不能依赖绘制恰好经过某个百分比。

- 同一字段的下一次写入等待前一次生效。响应等待本次触发事件，入包后的生效等待落格。已有演员占用关系负责交手排队，命中结果可在交手中段交付，不等待它自己的收势。独立人物和资源可并行，飘字淡出不持有资源。
- 对没有直接来源的轮首或系统变化，播放器按事实顺序保存该角色在此前参与的最后一次交手序号。由实际双方识别参与者，出手方和承受方都参与排序。比如灰狼的耗尽伤口要排在咬的命中之后，即使它自己并未受击。后续败退承接落格，失去目标承接败退。跨 Tick 保留未满足的前置。不得把同一次命中的变化反向排在自身结束之后。
- 败退取真实状态变化，依赖本人此前已排队的全部交手与必要状态变化，包括等待飞入的对拼、本人是出手方的直击及没有攻击者的伤口。若相关交手仍有收势，退场可接其收势，不能跳过另一场已排队的动作。多人同时败退分开处理。只在退场结束释放演员，禁止在收到终态时启动另一套淡出。保留无演员来源的后续效果记录和已经确定的画面位置。
- [显示状态](../../../../scripts/client/battle/BattlePresentationState.cs)从上一份已展示的值开始，只修改本次涉及的字段。卡牌飞行中的临时图形独立绘制。静态资料来自开场或新实例，扫描轮次、批次、进度、加速、减速和眩晕时钟继续取最新已提交扫描状态。其余受管字段不能整块套用未来快照。最终结果等待实际收尾。整场逐 Tick 串行等待会拖停扫描和独立交手，故只保留必要的等待关系。
- 完整战报原样导出。客户端只在有可靠关联时为记录附上展示时点，不修改日志原文或核心记录函数。按记录顺序显示已经满足条件的连续前缀。缺少可靠对应关系时等该 Tick 的状态和交手都交付完再揭示，不能用日志文本猜伤害或败退。收尾和跳过后交付所有应见记录。
- 正式回放暂停或阅读战报时冻结表现时间。观察器暂停仍允许已提交动作收尾，单步只推进一个逻辑步。正常结束由播放器报告最后一项退场结束。当前固定 0.8 秒不能承担同步职责。跳过和关闭取消旧回调，正式战果不重复提交。

### 5. 规范衔接

[观察会话](specs/battle-observer-session/spec.md)将原“不得添加核心字段”的限制收窄到玩法接口和模拟行为，允许扩充只读观察通道。[事件流](specs/battle-presentation-stream/spec.md)保留每 Tick 的完整交付。[播放器](specs/battle-presentation-playback/spec.md)、[界面](specs/battle-observer-ui/spec.md)和[属性](specs/stat-readonly-projection/spec.md)分别约束进度、对象和可靠数值。

沿用未归档的 `add-tutorial-cultivation` 的先结算后回放、`add-player-focused-team-battle-stage` 的实际交手者与目标分离、`show-battle-buff-icons` 的实例详情，以及射击、软尘与卡牌朝向规则。其他变更目录保持独立。

## Risks / Trade-offs

- **终态一致但中间缺失** → 用开场状态逐笔还原，写入前核对前值，逐 Tick 比较受管字段。另用独立预期检验破盾回满、短命 Buff 和同一步入槽出槽。不可先用终态覆盖再比较。
- **额外观察改变游戏** → 记录器只读原有结果，不额外调用 Lua、随机、属性玩法查询或分发事件。用相同输入对比开启与关闭记录的逐步状态、事件顺序和随机进度。
- **积压和重放** → 仅提交完整 Tick。每笔变化随本场事件释放。重复帧去重，断序或超限时诊断并对齐最近可靠完整快照，未完成的 Tick 不充当恢复点。长局对比开关两份的时长、事件数、序列化体积和内存，未实测前不承诺开销。
- **新增机制绕开统一入口** → 新增资源时补一个值类型、受管字段映射和用例。验证列出最早不一致的 Tick、序号、角色、实例和字段。新增内容只组合已支持操作时，测试要求零新增前端分支。

## Migration Plan

1. 先在独立夹具上贯通 A，接着完成 B、C。每步都能独立比对已接入的字段，不向用户交付混用版本。
2. 同步切换 `BattlePresentationFrame`、本地与远程观察器、正式及修炼回放、工具和录制文件到 v3。保留历史材料，不增加旧格式解析或旧存档迁移。禁用动画直接显示可靠快照。
3. 若交付后出现异常，可使用现有无动画观察方式定位，必要时整套恢复至上一版核心和客户端，并用对应版本重新录制。没有存档或玩法数据回滚步骤。
