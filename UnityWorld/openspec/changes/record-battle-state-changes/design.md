# Design

## Context

[提案](proposal.md)中的灰狼例子来自已有战斗记录。第 120 Tick 发生两次直击，紧接着补灵不足，SP 到 10/9 后核心判负。它能证明这种顺序存在，无法单独确定玩家所见那局的每一帧。另设真正的双卡对拼用例，避免用直击替代对拼。

从本目录看，核心在 [Stage.Tick](../../../Scripts/Game/Domain/Stage/Stage.cs) 和 [批次结束](../../../Scripts/Game/Domain/Stage/StageScan.cs) 中完成多个动作，正式战斗由 [BattleReplay](../../../../scripts/client/battle/BattleReplay.cs) 在开场和每个完整 Tick 取一帧。帧中既有逐项事实，也有整步终值。[Reconcile](../../../../scripts/client/battle/BattlePresentationState.cs) 以最新快照为底，仅延迟部分卡牌和槽位。角色状态、目标和数值能越过尚未播放的动作。[MarkFinishingExchange](../../../../scripts/client/battle/BattlePresentationPlayer.cs) 又只查本 Tick 内对败者造成扣血的交手。灵力耗尽时找不到对应命中，演员便会先淡出。

## Goals / Non-Goals

- 让内容作者只写玩法。复用现有的生命、灵力、盾、属性上限、SP、Buff、卡牌、格子、待发、目标和败退机制时，每种数据只接入一次。操作在 Lua、C#、系统轮转或队列中执行都走同一记录路径。
- 保留核心的计算顺序和当前两种运行方式。正式战斗先算完、提交一次再回放。观察器按步运行。共用协议和播放器，保留修炼开场与修为飘字。
- 不记录全部 C# 对象、Lua 私有变量、公式求值过程和未结算请求。新增可见资源需要声明一次数据和通用显示方式。独立演出如召唤新演员另行设计。

## Decisions

### 1. 后端改动的预算和边界

按当前工作区逐个定位了下面 22 个现有领域文件。链接均指向原文件。预计另加 2 个文件，放在 `Stage/Presentation`。下表按首次接入分组，同一文件后续扩展不重复计数，相关代码量记入对应阶段。

| 阶段 | 可以独立验证的结果 | 改原文件 | 新文件 | 新增或改写行估算 |
| --- | --- | ---: | ---: | ---: |
| A | 逐击扣血扣盾、回蓝回血、真实伤口与 SP、败退及目标 | 8 | 2 | 300–500 |
| B | 同名 Buff、动态上限、装备修正和战报关联 | 6 | 0 | 200–350 |
| C | 卡牌和格子资源、位移、待发与卡面状态 | 8 | 0 | 250–400 |
| 合计 | 完整后端 | **22** | **2** | **750–1,250** |

**A 的 8 个文件**。[StagePresentation](../../../Scripts/Game/Domain/Stage/Presentation/StagePresentation.cs)、[StagePresentationEvent](../../../Scripts/Game/Domain/Stage/Presentation/StagePresentationEvent.cs)、[StageEvents](../../../Scripts/Game/Domain/Stage/StageEvents.cs)、[Stage](../../../Scripts/Game/Domain/Stage/Stage.cs)、[StageNpcData](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs)、[StageNpcCardFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs)、[StageNpcDamage](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs)、[StageNpcCombat](../../../Scripts/Game/Domain/Combat/CombatStage/StageNpcCombat.cs)。

**B 的 6 个文件**。[StageNpcModifierFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs)、[StageNpcModifier](../../../Scripts/Game/Domain/Object/Modifier/StageNpcModifier.cs)、[StageNpcRoundFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcRoundFunc.cs)、[StageNpcStatBuffFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcStatBuffFunc.cs)、[StageNpcEquipmentFunc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcEquipmentFunc.cs)、[StageLog](../../../Scripts/Game/Domain/Stage/StageLog.cs)。

**C 的 8 个文件**。[StageCard](../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs)、[StageCardData](../../../Scripts/Game/Domain/Stage/StageCard/StageCardData.cs)、[StageCardDataAmount](../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs)、[StageCardManaFunc](../../../Scripts/Game/Domain/Stage/StageCard/StageCardManaFunc.cs)、[StageCardScan](../../../Scripts/Game/Domain/Stage/StageCard/StageCardScan.cs)、[StageBackpackManaFunc](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs)、[StageBackpackFunc](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackFunc.cs)、[StageNpcContest](../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs)。

估算只含 `UnityWorld/Scripts/Game/Domain` 的运行代码。约 160–260 行用于新数据和记录器，其余按每个写入位置的采集、分组、来源传递及清理计入。删行不抵扣。未包含客户端 C#、测试、工具、文档和并行工作树的既有差异。只修灰狼画面可以在前端拖延退场，但无法还原破盾又回满。建议先完成 A 的端到端样例，再按 B、C 完成通用方案，三段合并交付同一版协议。

没有逐个改 Action 的预算。[常规回血](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs)与[回蓝](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs)复用局内属性写入，预计原文件都不用改。主要不确定项是动态光环的取值和跨队列来源，若需要补充采样，可能再涉及 `StageNpc.cs`、`StageCardModifierFunc.cs`、`CombatStageScan.cs` 等少数位置。估算不包含改写整个属性系统。

### 2. 记录已经写入的值，在共有操作内分组

```text
一次实际操作 → 目标属性或集合完成写入 → 本场记录器保存变化
                             ↓
            已有表现事件带上变化，或独立记录一次状态变化
                             ↓
           完整 Tick 交付有序事件和本步权威快照
                             ↓
           播放器到达生效时点 → 更新 DisplaySnapshot
```

拟新增 `StageStateChange.cs` 保存不可变、有类型的变化。每项包含目标角色、可选的实例或格子身份、字段、前值与后值。数值、可空目标、状态、Buff、卡牌和格子分别使用对应的强类型数据。集合复制后封存，移除带离场前信息。复用原有事件的 Tick、Sequence、ActionId、ParentActionId、ContestId、EffectId。来源卡、实际目标和生成后续反应的卡允许不同。

拟新增 `StageStateRecorder.cs` 作为本场 Stage 私有的记录器，沿用 `PresentationRecordingEnabled`，只为开启录制的战斗建立。开场由完整快照定基线，已含的初值不再叠加。以后每次真实写入保存实际值。同值写入不记录，连续两笔相反变化也不相消。空操作不生成成功事件。不开启采集不分配变化集合，不改变玩法事件编号、随机数、Lua 环境、属性缓存或原始战报。

在现有 `StagePresentationEvent` 上增加只读 `Changes` 和可空的 `CauseSequence`。同一笔操作有现成事件时把变化交给该事件。没有动画的变化单独记为新增的 `StateChanged`，与其他事实共用单调序号。只用 `ActionId` 不能区分同一动作的两次伤害，`CauseSequence` 指向已经发生的直接前因。没有明确前因时保留空值并遵循该对象的实际顺序。无需再向 EventMgr 派发同步事件。

| 结算 | 记录规则 | 画面应用时点 |
| --- | --- | --- |
| 伤害 | 先执行护甲等结算，吸盾和扣血合成一笔，交给 `DamageResolved`。后续被动、回血各自独立 | 对拼按对应接触时点，直击按自身命中，纯效果伤害按生效 |
| 卡牌或 Buff 生效 | 实际写入保留顺序，多个字段可同一刻生效，嵌套子效果另记 | 施法释放、对应触发或系统结算 |
| 伤口或普通卡入包 | 请求入队只传来源。实际放置后记录占格、被替代资源和真实 SP | 落格时一起应用，飞行中不重复显示 |
| 败退与换敌 | 记录真实状态及目标变化，包含空目标 | 本人此前交手收势、相关变化已应用后退场，按目标变更交接面板 |
| 无动画的系统操作 | 独立变化带自身序号，保留跨步前置 | 前置满足时立即应用，不增加人为停顿 |

### 3. 把记录放在数据真正改变的位置

- **简单属性。** 在 `StageNpc` 局内 HP、MP、灵盾和战斗状态的属性写入口统一收集。沿用已算好的实际值，保留直接赋值、治疗、归零恢复和上限截断。SP 从场上卡求和，在增删真正完成时读取，不能只观察未使用的私有 `Sp` 字段。目标同时考虑 `ChangeTarget` 和参战状态造成的失效，按有效目标交付，禁用仅凭数组顺序补选。
- **集合与派生值。** 以战斗内角色和卡实例编号识别对象。相同定义的 Buff 可以有多个到期轮次，现有创建路径并未保证 `StageNpcModifier.Id` 唯一，拟用本场独立递增的观察编号贯穿新增、层数变化、消费、过期和移除。按实例复制改变的值，保留列表顺序。记录正常结算已算出的上限，纯数值修正可沿用 [GetReadOnly](../../../Scripts/Core/Base/Stat/StatBlock.cs)。全场光环可能改变别的角色，在现有资源截断和判负检查取各自结果。当前没有安全结果的字段保留明确不可用状态，等下一次可靠取值再更新。
- **卡与格子。** 复用原有灵元分配、使用、待发、对拼和入包记录的身份及载荷。格子用角色与坐标，牌用实例编号，位移和入场保留实际形状及旋转。格上灵元转成软尘与充入完成分阶段交付。一次操作只允许一个位置写显示值，防止旧的卡牌推算与新变化各执行一遍。
- **作用域。** 普通写入默认立即生成一笔无需专属演出的变化。需要一起交付的底层操作在调用外部回调前封存，子效果另有归属，回到父操作后继续记录。已有伤害队列、场上变更队列和玩法事件队列在入队时保留值来源，出队写入时记录。卡牌效果的 `CardApplied` 可能在作用域退出才出现，先按该帧的 `EffectId` 找演出时点，不能把迟发的标识当成新的先决变化。空被动检查、只读查询和同一主动效果的内层调用不额外触发“生效”。

一个检验自动化的例子是[碎玉回灵诀](../../../Data/Card/Lua/Ling_SuiYuHuiLing.lua)与[逆鳞](../../../Data/Card/Lua/card_item_ni_lin.lua)。在无其他修正、盾 4、HP 5、MP 9/10 的夹具中，减伤后承受 9 点攻击。命中同时记录盾 4 → 0 和 HP 5 → 0。破盾触发回灵，实际只回 1 点。没有其他干预时，[归零处理](../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs)先请求伤口，随即恢复 HP，稍后伤口才真正入场。逆鳞随后使灵盾 0 → 4。不能凭调用顺序把请求等同于落格，也不能只看净变化为零的盾。

**方案取舍。** 仅包装 `APIMgr.Execute` 会漏掉[直接加盾](../../../Data/Card/Lua/bp_focus.lua)及系统恢复。只在 Tick 或整个效果结束时做一次差分会吞掉相互抵消的变化。逐次深拷贝 [CopyNpc](../../../../scripts/client/battle/BattleSnapshotProjector.cs) 又会复制未变的布局和外观，且装备读取可进入属性钩子。采用共享写入点，复杂集合仅在实际操作前后对受影响部分做只读比较，保留整步快照作独立对照。

### 4. 调整现有播放器，让状态跟着事件走

[播放器](../../../../scripts/client/battle/BattlePresentationPlayer.cs)已有开始、结束时点和按人物、卡牌、待发槽分开的等待关系。拟增加命中、释放和落格等**值生效时点**。按帧预先关联事实，在原时间线上按时间和稳定序号推进。即使一次更新跨过多个时点，也依次处理，不能依赖绘制恰好经过某个百分比。

- 同一字段的下一次写入等待前一次生效。响应等待本次触发事件，入包后的生效等待落格。已有演员占用关系负责交手排队，命中结果可在交手中段交付，不等待它自己的收势。独立人物和资源可并行，飘字淡出不持有资源。
- 败退取真实状态变化，依赖本人此前已排队的全部交手与必要状态变化，包括等待飞入的对拼、本人是出手方的直击及没有攻击者的伤口。若相关交手仍有收势，退场可接其收势，不能跳过另一场已排队的动作。多人同时败退分开处理。只在退场结束释放演员，禁止在收到终态时启动另一套淡出。保留无演员来源的后续效果记录和已经确定的画面位置。
- [显示状态](../../../../scripts/client/battle/BattlePresentationState.cs)从上一份已展示的值开始，只修改本次涉及的字段。卡牌飞行中的临时图形独立绘制。静态资料来自开场或新实例，扫描轮次、批次、进度、加速、减速和眩晕时钟继续取最新已提交扫描状态。其余受管字段不能整块套用未来快照。最终结果等待实际收尾。整场逐 Tick 串行等待会拖停扫描和独立交手，故只保留必要的等待关系。
- 完整战报原样导出。结构化记录及原始日志旁附本场观察关联，不修改原文。按记录顺序显示已经满足条件的连续前缀。缺少可靠对应关系时等该 Tick 的状态和交手都交付完再揭示，不能用日志文本猜伤害或败退。收尾和跳过后交付所有应见记录。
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
2. 同步切换 `BattlePresentationFrame`、本地与远程观察器、正式及修炼回放、工具和录制文件到 v3。保留历史材料，不增加旧格式解析或旧存档迁移。禁用表演直接显示可靠快照。
3. 若交付后出现异常，可使用现有无动画观察方式定位，必要时整套恢复至上一版核心和客户端，并用对应版本重新录制。没有存档或玩法数据回滚步骤。
