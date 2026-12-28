# 现有 TCA

资料版本 `TCA-E-2026-12-27.1` · 已发布 · 2026-12-27（北京时间）

项目基线 `master` / `609bb2ebf00edac813e080134fad2af98bf8955f`

[玩法与接口索引](玩法与接口索引.md) · [发布状态、验证与反馈](变更与反馈.md) · [现行目录规格](../../../../openspec/specs/combat-tca-catalog/spec.md)

主线 **146 个唯一 ID**。40 T、23 条条件素材（17 真假、4 选区、2 缩放）、83 条动作素材（75 动作、5 拼点、3 光环）。按主线 JSON 去重，三组均无重复。空条件省略槽位，已移除 `cond_none`。 [本轮交接](变更与反馈.md#2026-12-27-主线增量与交接)

每段模式决定是否有 T，主线已移除 `trigger_none`。裸动作段用 Apply，拼点段用 Contest，光环段读 `Tca.Hook`。全场 `OnTick` 已接入并可抽取，`OnDeath` 保留零权重和派发缺口。权重还受槽位与实参相容性约束。 [工作台规则](玩法与接口索引.md#tca-制卡工作台) · [旧抽样](https://github.com/Yunyin64/unityworld/blob/6688362291add546680f6ac69ee7aa5ba127abca/UnityWorld/Docs/战斗/TCA工作区/随机组合试验/组合规则与问题.md)

配置档位用固定提交的 [条件目录](https://github.com/Yunyin64/unityworld/tree/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Condition) 和 [动作目录](https://github.com/Yunyin64/unityworld/tree/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Action) 核对。

## T · 触发与生命周期

当前工作树里，每名角色每批只有一次扫描出招机会。多张响应牌可以从同一事件独立提交拼点，按既有事件顺序处理。整卡事件发动与瞬发规则见[响应制卡](玩法与接口索引.md#响应制卡)。

[主线触发配置](https://github.com/Yunyin64/unityworld/tree/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Trigger) · [卡牌 Use、Apply、Tick 和事件接收](../../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs) · [待发和对拼](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) · [补灵和 MP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) · [战斗事件队列](../../../../Scripts/Game/Domain/Stage/StageEvents.cs)

触发配置分为法宝、战斗、卡牌、消耗、对拼、灵元和状态七表。33 条带 `Subject` 的素材统一为 `Self`／`Target`，抽取权重 9／1。`OnBattleStart`、`OnTick`、`OnPreContest`、`OnContest`、`OnContestOverflow`、`OnDeath` 无主语档。主语是素材选择，实际派发以事件 `Caster` 和参与者字段为准。 [分类加载](../../../../Scripts/Game/Data/GameDataMgr.cs) · [主语回归](../../../../Scripts/Tests/TcaAlignmentTests.Composition.cs)

事件接收方读 `ctx.Caster` 和 `ctx.SourceCard`。监听牌用 `event:CreateContextFromCard(self.m_Self, event.Scene)` 建立执行上下文，原来源保留在 `ctx.EventSourceCard`。卡牌发动中产生的事件先入队。[事件来源卡](玩法与接口索引.md#事件来源卡)

| 已派发事件 | 派发时机 | 上下文 | 主线派发位置 |
| --- | --- | --- | --- |
| OnBattleStart | 初始在场卡逐张入场后、首轮前，全场一次。蛇皮等五张现行材料被动监听 | 全局事件，取监听牌自己的主人结算 | [CombatStage.BeginOpeningRounds](../../../../Scripts/Game/Domain/Combat/CombatStage/CombatStage.cs) · [蛇皮](../../../../Data/Card/Lua/card_monster_shepi.lua) · [效果迁移](../../../../Scripts/Tests/EffectMigrationTests.cs) |
| OnCardEnter | 初始每张在场卡、成功部署和战中新卡（含伤势）实际进入场上后各广播一次 | Caster（入场卡主人）、SourceCard（入场卡） | [NotifyCardEnteredField](../../../../Scripts/Game/Domain/Stage/StageEvents.cs) · [效果迁移](../../../../Scripts/Tests/EffectMigrationTests.cs) |
| OnUse | 扫描或响应成功用卡，保留发动时占格。可在配对前检查实际出招 | Caster、SourceCard，出招时还带 `ContestType`、`IsAttack` | [StageCard.Use](../../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs) |
| OnApply | 卡自身 Apply 与词条回调完成后 | Caster、SourceCard | [StageCard.Use、Apply](../../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs) |
| OnAttack | 非平局正式配对的攻击侧（含败方）。有有效目标的待发攻击直击和未配对射击也派发，在伤害入队前 | Caster、SourceCard | [ResolveContest、ResolveUnpairedContest](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) · [射击回归](../../../../Scripts/Tests/TcaAlignmentTests.ShotScheduling.cs) |
| OnDefend | 非平局对拼的防御侧，含败方 | Caster、SourceCard | [ResolveContest、Straight](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) |
| OnStraight | 对有效目标的攻击未正式配对时触发一次，含射击。防御收招不触发 | Caster、SourceCard、`ContestType`、`ContestData` | [直击](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) · [射击与后招回归](../../../../Scripts/Tests/TcaAlignmentTests.ShotScheduling.cs) |
| OnPreContest | 候选双方已确定、尚未取槽和结算。`ctx:CancelContest()` 取消本次候选，取消后双方仍可参与其他候选 | Caster、SourceCard 取 A 方。ContestA/B、ContestCardA/B、ContestTypeA/B、ContestAIsDefense、ContestBIsDefense | [TryContestPair](../../../../Scripts/Game/Domain/Combat/CombatStage/CombatStageEvents.cs) · [火射击及弓招共用的 SheJi 词条](../../../../Data/LuaScripts/Keywords/Contest_SheJi.lua) · [配对回归](../../../../Scripts/Tests/TcaAlignmentTests.ShotScheduling.cs) |
| OnContest | 双方实际配对，读取最终点数前。含射击对防御与平局 | Caster、SourceCard 取 A 方，另带 ContestA、ContestB、ContestCardA、ContestCardB、ContestTypeA、ContestTypeB | [ResolveContest](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) · [射击回归](../../../../Scripts/Tests/TcaAlignmentTests.ShotScheduling.cs) |
| OnRoundStart | 本方首轮或新一轮开始，在供能和基础补灵之前 | Caster、Round | [BeginBackpackRound](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcRoundFunc.cs) |
| OnRoundEnd | 仍在战斗的角色完成本方最后一批的拼点、直击与伤害后，轮状态到期前 | Caster、Round | [StageScan](../../../../Scripts/Game/Domain/Stage/StageScan.cs) |
| OnCardDisplaced | 整牌沿固定六向或显式上、下滑移成功后，可用 WasCardDisplaced 限定被移动者 | Caster 为被移动卡的主人，SourceCard 与 MovedCard 均为被移动卡。Direction、OldX、OldY、NewX、NewY | [TrySlide](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackFunc.cs) |
| OnDisplaceOtherCard | 实际移动了其他角色的卡时，从发起方再广播一次 | Caster 为发起者，SourceCard 为发起卡，MovedCard、实际方向和前后锚点坐标沿用移动结果 | [TrySlide](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackFunc.cs) |
| OnAmmoExhausted | 本次实扣使余弹由正数变为零 | Caster、SourceCard、Amount（实际扣弹） | [CurrentAmount、TryConsume](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs) |
| OnConsumed | 实际扣除一批消耗份数。引火砂支付可涉及自身和材料两个实例 | Caster、SourceCard（被扣实例）、Amount（实扣）、Stack（扣后） | [TryConsume](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs) · [导灵砂实卡](../../../../Data/Card/Lua/card_item_daolingsha.lua) |
| OnFlexible | 灵活的请求已使卡实际离场，格子与 SP 可用 | Caster、SourceCard、RemovalReason | [Flexible.OnLeave](../../../../Data/LuaScripts/Keywords/Flexible.lua) |
| OnExhausted | 份数从正数降到零。普通物品默认仍占战斗格，药香囊可响应共边丹药耗尽。正式战后清除耗尽的普通物品 | Caster、SourceCard、Amount、Stack | [TryConsume](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardDataAmount.cs) · [药香囊实卡](../../../../Data/Card/Lua/card_item_yaoxiang.lua) · [回写规则](玩法与接口索引.md#普通物品支付与回写) |
| OnCardLeave | 场上或候补实际移除后，以及召回原实例进候补后。先走被移除卡的局部 OnLeave | Caster、SourceCard、RemovalReason（召回为 Recall） | [TryRecall、DealFieldChange、EndCardPresence](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs) · [候补专项](../../../../Scripts/Tests/BackpackCombatTests.Deployment.cs) |
| OnContestOverflow | 确定对拼结果后、两卡 Apply 前 | 双方角色、卡、类型、最终点数、IsDraw、Overflow。有胜负时附带 Winner、Loser 及各自卡、类型、类型名和点数，Caster、SourceCard 为胜方。平局时 Caster、SourceCard 取配对 A 方 | [ResolveContest、Straight](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) |
| OnBaseManaDraw | 开场和后续本方新一轮开始，供能结束后、读取基础补灵计划量及落格前。灵修的计划量现在受道途 Trait 修正 | Caster 为补灵方 | [DoManaDraw、DrawMana、ChangeMP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) · [道途 Trait](玩法与接口索引.md#出战道途装配) |
| OnManaDraw | 基础补灵或主动 Draw 实际放入灵元并扣 MP 后 | Caster 为补灵方 | [DoManaDraw、DrawMana、ChangeMP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) |
| OnMPChanged | MP 实际变化后 | Caster 为 MP 所属角色 | [DoManaDraw、DrawMana、ChangeMP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) |
| OnDamage | 护盾吸收后实际扣 HP 时，在 HP 清零处理前 | Caster 为受伤者，SourceCard 为伤害来源（可空） | [StageNpc.ApplyDamage](../../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs) |
| OnHeal | 实际正向回复 HP 后，结算已应用治疗与受疗修正 | Caster 为受治疗者，Amount 为实际回复量，SourceNpc 为施术者（可空） | [ApplyHeal](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs) |
| OnArtifactActivated / OnArtifactRenewed / OnArtifactDeactivated | 法宝分别激活、成功续期和失活 | Caster、SourceCard | [FaBao.OnScanEnd、OnPhaseChanged](../../../../Data/LuaScripts/Keywords/FaBao.lua) |
| OnManaGenerated | 生成成功后按接收者各派一次。放入 2 枚只发一次，零落格、补灵、抽灵、移动、支付及充入均跳过 | Subject=Self／Target，Caster 为接收者，SourceCard 可空，GeneratedCount 本次实放，GeneratedTotal 本场累计 | 主线手选，权重 0。[模板](../../../../Data/Trigger/Trigger_Ling_Mana.json) · [StageNpc.GenerateMana](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) · [五行轮转功](../../../../Data/Card/Lua/Ling_WuXinLunZhuan.lua) · [事件断言](../../../../Scripts/Tests/TcaAlignmentTests.Extension.cs) |
| OnManaCharged | 一枚灵元实际充入卡 | Caster、SourceCard、ChargedElement、LitCount、IsFullyCharged | [DispatchManaCharged、DispatchManaUsed](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardManaFunc.cs) |
| OnManaDustCreated | 扫描吸收格上灵元。提交充入并在原格落尘，先发 OnManaCharged，再发本事件。每次成功转移一次 | Caster（背包主人）、SourceCard（接收卡）、ChargedElement、CellX、CellY（从 0 起） | [TryAssign](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs) · [Lua 监听夹具](../../../../Scripts/Tests/CombatManaRuleTests.cs) |
| OnManaDustCleared | 扫描、减灵、部署、召回或新伤口占格实际清除尘后，按格派发一次。扫描清尘回调补回的资源留待下一次访问分配 | Caster、CellX、CellY（从 0 起），来源卡与五行为空 | [DispatchDustCleared](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs) · [TryDeploy、TryRecall、DealFieldChange](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs) · [灵元夹具](../../../../Scripts/Tests/CombatManaRuleTests.cs) |
| OnWoundGained / OnWoundHealed | 新伤实际落格或因治疗释放占格，覆盖合格的固定伤口。临时「灵力耗尽」实际落格也发 OnWoundGained；战末临时清理不派发治愈 | Caster、SourceCard、WoundSize。治疗移除时附 RemovalReason | [DealFieldChange](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs) · [战后常驻与固定](玩法与接口索引.md#常驻固定与伤口结算) |
| OnTick | 每个战斗 Tick 广播一次，位于角色局部更新后、伤害结算和背包扫描前。卡自身 Lua 和 C# 可监听 | Tick（从 1 起） | [Stage.Tick](../../../../Scripts/Game/Domain/Stage/Stage.cs) |
| OnDefeated | 同批角色因 SP 超限败退后，每人广播一次。工作台可选自身败退或当前对手败退 | Caster 为败退者 | [战斗触发表](../../../../Data/Trigger/Trigger_Base_Battle.json) · [FlushCombatChanges](../../../../Scripts/Game/Domain/Combat/CombatStage/CombatStageScan.cs) |
| OnManaUsed | 进阶。一次发动实际提交灵元支付，通用费用仍按实付五行记账 | Caster、SourceCard、Total、Kinds、各出现元素的 PaidJin / PaidMu / PaidShui / PaidHuo / PaidTu | [DispatchManaCharged、DispatchManaUsed](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardManaFunc.cs) |
| OnElementStackChanged | 进阶。指定五行状态实际变化 | Caster、ChangedBuffId、Before、After、Delta | [五行状态层数变更](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| OnShieldExhausted | 进阶。灵盾从正数降到零 | Caster、SourceCard、SourceNpc、Before、Reason（Damage/Effect） | [StageNpc.DispatchShieldExhausted](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs) |
| OnShieldChargeReady | 进阶。灵盾实际吸收累计达标 | Caster、SourceBuff、Round、Absorbed、Threshold、DamageElement、ChargeBuffId，SourceCard 可为空 | [StageNpc.ApplyDamage](../../../../Scripts/Game/Domain/Combat/Damage/StageNpcDamage.cs) |

卡牌局部回调由生命周期直接调用。与全场广播使用同一 Lua 环境。

| 局部回调 | 时机 |
| --- | --- |
| Contest | `Active` 卡完成末格提交且 `StartsContest` 为真时构造拼点。由关键词定义标记。招式另受父装备约束 |
| Tick、OnTick、OnPassiveTick | 卡自身、词条、已激活被动或 Modifier 的逐 Tick 生命周期 |
| OnPassiveActivated、OnPassiveDeactivated | 被动激活状态改变。连续续期不重复执行激活回调 |
| OnPendingCancelled | 已支付的待发因败退或战斗结束被取消。Reason 记录原因，灵活可据此检查余量 |
| OnResolveContest | 非平局正式配对的两张来源卡各执行一次词条钩子，以各自卡为来源，顺序为胜方后败方。用于通吃、格的下次强化和闪的充能或承伤。见[拼点结果词条](玩法与接口索引.md#主线发动事件与拼点) |
| OnBeforePairedContest | 实际配对比较之前，激活的来源可调整本次招式拼点。长剑在此消费加成 |

行为样例可查[对拼](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs)、[轮次与装备](../../../../Scripts/Tests/TcaAlignmentTests.RoundAndEquipment.cs)、[空间](../../../../Scripts/Tests/TcaAlignmentTests.Spatial.cs)、[弹药与离场](../../../../Scripts/Tests/TcaAlignmentTests.Consumables.cs)、[物品消耗](../../../../Scripts/Tests/TcaAlignmentTests.ItemConsumption.cs)、[扩展](../../../../Scripts/Tests/TcaAlignmentTests.Extension.cs)。剑斩、剑刺生成拼点，长剑监听结算。其他事件在行为夹具中的采用范围以各测试为准。

待实现触发保留在[主线触发表](https://github.com/Yunyin64/unityworld/tree/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Trigger)。

| 待实接 ID | 原设计与当前缺口 |
| --- | --- |
| OnDeath | 敌人死亡时触发。当前已接入的是伤势和败退结算 |

## C · 判断与选目标

当前工作树补充了下列素材，档位和 Lua 表达式以链接内的配置为准。

- [本次用卡是否攻击](../../../../Data/Condition/Condition_Base_Contest.json)只接 `OnUse`。用实际出招筛选，可在对方出手时响应格挡。
- [定量消耗](../../../../Data/Condition/Condition_Ling_ConsumeElementStatus.json)不足时不扣层。[按量消耗](../../../../Data/Condition/Scale_Ling_ConsumeElementStatus.json)取实付层数，99 表示全部。两者只消耗自身状态，禁止接光环。
- [资源缩放](../../../../Data/Condition/Scale_Base_Resource.json)取自身或对手的 HP、MP、SP 当前值、缺失值或最大值。可接[五行伤害光环](../../../../Data/Action/Aura_Base_Damage.json)。[五行亲和光环](../../../../Data/Action/Aura_Ling_Affinity.json)用所选五行展开属性回调名，例如 `OnModifierStatAffinityHuo`。
- 普通与缩放动作分别配置档位、分数和权重。缩放动作通过 `ScaleParam` 指定增量参数，覆盖灵盾、五行状态、加减速、充能、生成与填充灵元、回血和回蓝。

**本机候选，未计入主线 23 项。** 「本卡刚充满」用 [cond_this_card_filled](../../../../Data/Condition/Condition_Ling_Mana.json)。手选「灵元充入时」并指定「自己」，再选此条件。它比较本次接收卡与当前卡实例，并复用 `CheckManaCharged` 的充满标志。具体主词如何读取该条件见[响应制卡](玩法与接口索引.md#响应制卡)。

[条件 Lua 包装](../../../../Data/LuaScripts/StageCard_Condition.lua) → [CombatBaseFunc 条件实现](../../../../Scripts/Game/Domain/!Global/API/Combat/Condition/CombatBaseCondition.cs)。下表均为主线定义，参数列摘录 Lua 签名，期望的 C 类型和参数选项查 ID 链接内的 JSON。

主线的本卡、事件来源、共边及部分进阶条件可选 `Active`、`Pill`、`Accessory`、`Material`、`SpiritStone`。`FaShu` 筛法术身份。带 `Active` 的丹药可进入主动牌筛选。 [消耗条件](https://github.com/Yunyin64/unityworld/blob/a9c17d34a65c4eb58856f7c07a0a95701c37846d/UnityWorld/Data/Condition/ConditionTemplate_Consume.json) · [空间条件](https://github.com/Yunyin64/unityworld/blob/a9c17d34a65c4eb58856f7c07a0a95701c37846d/UnityWorld/Data/Condition/ConditionTemplate_Spatial.json) · [进阶条件](https://github.com/Yunyin64/unityworld/blob/a9c17d34a65c4eb58856f7c07a0a95701c37846d/UnityWorld/Data/Condition/ConditionTemplate_TcaExtension.json)

| 主线模板 ID | 玩家语义 | 调用与参数 | Lua 返回 | 行为回归 |
| --- | --- | --- | --- | --- |
| [`cond_check_consume_count`](../../../../Data/Condition/Condition_Base_Consumption.json) | 本卡库存满足 Equal、AtLeast 或 AtMost | `CheckConsumeCount(ctx, self.m_Self, "{Comparison}", {Amount})` | 布尔值 | 资源与离场 |
| [`cond_ammo_exhausted`](../../../../Data/Condition/Condition_Base_Ammo.json) | 本卡有弹药机制且余弹为零 | `CheckAmmoExhausted(ctx, self.m_Self)` | 布尔值 | 资源与离场 |
| [`cond_has_consume_stock`](../../../../Data/Condition/Condition_Base_Consumption.json) | 本卡至少有一份消耗库存 | `CheckConsumeCount(ctx, self.m_Self, "AtLeast", 1)` | 布尔值 | 资源与离场 |
| [`cond_self_has_keyword`](../../../../Data/Condition/Condition_Base_Card.json) | 监听卡有指定词 | `HasKeyword(ctx, self.m_Self, "{Keyword}")` | 布尔值 | 目录及 资源与离场 |
| [`cond_source_has_keyword`](../../../../Data/Condition/Condition_Base_Card.json) | 判断直接触发事件的来源卡是否有指定词，来源为空时为假 | `ctx.EventSourceCard ~= nil and HasKeyword(ctx, ctx.EventSourceCard, "{Keyword}")` | 布尔值 | [离场与空来源回归](../../../../Scripts/Tests/TcaAlignmentTests.Targeting.cs) · [拼装相容](玩法与接口索引.md#事件来源卡) |
| [`cond_check_contest_outcome`](../../../../Data/Condition/Condition_Base_Contest.json) | 指定角色在实际配对中胜、负或平，读 OnContestOverflow | `CheckContestOutcome(ctx, self.m_Owner, "{Outcome}")` | 布尔值 | 对拼 |
| [`cond_all_cards_in_domain`](../../../../Data/Condition/Scope_Base_Card.json) | 选己方或当前对手背包的全体场上卡 | `SelectCards(ctx, "{Domain}")` | 多目标列表 | 目标 |
| [`cond_random_card`](../../../../Data/Condition/Scope_Base_Card.json) | 随机选己方或对手的一张场上卡 | `SelectCards(ctx, "{Domain}")` | 至多一卡的列表 | 目标 |
| [`cond_select_directional_cards`](../../../../Data/Condition/Scope_Base_Spatial.json) | 按占格共边选邻卡 | `SelectDirectionalCards(ctx, "{Direction}", "{Keyword}")` | 多目标列表 | 空间 |
| [`cond_has_directional_card`](../../../../Data/Condition/Condition_Base_Spatial.json) | 判断指定方位是否有匹配邻卡 | `HasDirectionalCard(ctx, "{Direction}", "{Keyword}")` | 布尔值 | 空间 |
| [`scale_count_directional_cards`](../../../../Data/Condition/Scale_Base_Spatial.json) | 匹配的共边实例各计一次 | `CountDirectionalCards(ctx, "{Direction}", "{Keyword}")` | 整数（Scale） | 空间 |
| [`cond_was_card_used_on_side`](../../../../Data/Condition/Condition_Base_Spatial.json) | 指定方位有卡成功发动，读 OnUse 快照 | `WasCardUsedOnSide(ctx, self.m_Self, "{Direction}", "{Keyword}")` | 布尔值 | 空间 |
| [`cond_was_card_displaced`](../../../../Data/Condition/Condition_Base_Spatial.json) | 本卡是实际被移动的卡，读 OnCardDisplaced | `WasCardDisplaced(ctx, self.m_Self)` | 布尔值 | 空间 |
| [`cond_check_mana_charged`](../../../../Data/Condition/Condition_Ling_Mana.json) | 筛选实充的五行、接收卡和充满状态，读 OnManaCharged | `CheckManaCharged(ctx, "{WantedElement}", "{Keyword}", {OnlyFull})` | 布尔值 | 扩展 |
| [`cond_check_wound_event`](../../../../Data/Condition/Condition_Base_Wound.json) | 筛选所属阵营和伤势体量，读 OnWoundGained 或 OnWoundHealed | `CheckWoundEvent(ctx, self.m_Owner, "{Side}", {AtLeastSize})` | 布尔值 | 扩展 |
| [`cond_check_mana_used`](../../../../Data/Condition/Condition_Ling_Mana.json) | 进阶。检查本次实付数、种类数或某五行数量，读 OnManaUsed | `CheckManaUsed(ctx, "{Measure}", {AtLeast})` | 布尔值 | 扩展 |
| [`cond_check_element_stack_change`](../../../../Data/Condition/Condition_Ling_ElementStatus.json) | 进阶。筛选指定五行状态增减层，读 OnElementStackChanged | `CheckElementStackChange(ctx, "{StatusId}", "{Change}")` | 布尔值 | 扩展 |
| [`cond_card_moved_into_side`](../../../../Data/Condition/Condition_Base_Spatial.json) | 进阶。用 OnCardDisplaced 提交前后的两份占格判断是否新进入指定侧，保持共边不触发 | `WasCardMovedIntoSide(ctx, self.m_Self, "{Direction}", "{Keyword}")` | 布尔值 | 扩展 |
| [`cond_check_shield_exhaustion`](../../../../Data/Condition/Condition_Base_Shield.json) | 进阶。区分灵盾因伤害或效果降为零，读 OnShieldExhausted | `CheckShieldExhaustion(ctx, "{Cause}")` | 布尔值 | 扩展 |
| [`cond_is_main_card`](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Condition/ConditionTemplate_Workbench.json) | 监听牌占据主功法位 | `self.m_Self:IsMainCard()`，无参数 | 单卡布尔值 | 主线手选，权重 0。[StageCard.IsMainCard](../../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs) · [占格判定](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackData.cs) · [五行轮转功](../../../../Data/Card/Lua/Ling_WuXinLunZhuan.lua) · [组合断言](../../../../Scripts/Tests/TcaAlignmentTests.Composition.cs) |
| [`cond_backpack_mana_at_least`](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Condition/ConditionTemplate_Workbench.json) | 己方格上某色至少有指定数量 | ManaElement、Minimum（1–4），引用 `backpackMana` | 预期布尔值 | 主线拼装素材，战斗入口待补 |
| [`scale_backpack_mana`](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Condition/ConditionTemplate_Workbench.json) | 己方格上某色的枚数 | ManaElement，引用 `backpackMana` | 预期数值 | 主线拼装素材，战斗入口待补 |
| [`scope_select_npcs`](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Condition/ConditionTemplate_Workbench.json) | 选自己或当前对手，登记到角色域 Selected | `SelectNpcs(ctx, "Self")` 或 Target | 0 或 1 个角色的列表 | [角色选区与导出回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) |

[目标](../../../../Scripts/Tests/TcaAlignmentTests.Targeting.cs) · [空间](../../../../Scripts/Tests/TcaAlignmentTests.Spatial.cs) · [对拼](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) · [弹药与离场](../../../../Scripts/Tests/TcaAlignmentTests.Consumables.cs)、[物品消耗](../../../../Scripts/Tests/TcaAlignmentTests.ItemConsumption.cs) · [扩展](../../../../Scripts/Tests/TcaAlignmentTests.Extension.cs)

选卡返回独立列表，同时把该批结果登记给 `Selected`。无合法目标时清掉旧选中结果。`Adjacent` 现按实际占格取六向共边卡，`cond_adjacent_in_field_order` 已撤下。新旧用法见 [目标与坐标](玩法与接口索引.md#目标与坐标)。`IsFabao`、`IsFaShu`、`IsGongFa`、`IsItem`、`IsEquip`、`IsZhaoShi` 保留为接受 StageCard 并返回布尔值的旧入口。

`cond_all_card`、`cond_random_card_in_cd`、`cond_adjacent_cards` 的旧 Pending 模板和 Lua 包装已移除。全选和随机选卡用 `SelectCards`。共边选择可用 `SelectDirectionalCards` 或 `Left`、`UpLeft`、`UpRight`、`Right`、`DownRight`、`DownLeft`、`Adjacent`。 [主线选卡模板](../../../../Data/Condition/Scope_Base_Card.json)

## A · 动作模板及入口

实卡数值例。[灵盾术 Apply](../../../../Data/Card/Lua/card_ling_lun_zhuan_ling_dun_shu.lua) 调用 `GainShield(ctx, "Self", 3)`。模板档位见下表。

拼点与伤害有 16 个调整模板，治疗、获盾和直接回 MP 有 12 个。持续版按状态持有者的轮次计 1／2／3 轮。单次版由首次匹配的 Lua Hook 消费。削弱模板传负层数，由按轮入口按有符号状态定义校验。 [目录回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) · [参数和用例](玩法与接口索引.md#从动作目录施加强化和抗性)

下表均为主线配置条目。名称以模板 ID 和函数名双索引。效果示例用于说明语义，实卡和行为回归以条目标示为准。参数是模板给出的选择，运行语义以实现列为准。实现列按文件名和方法定位，源码类型为 `CombatBaseFunc`。调用包装分为 [角色动作](../../../../Data/LuaScripts/StageNpc_Action.lua)、[卡动作](../../../../Data/LuaScripts/StageCard_Action.lua)、[拼点](../../../../Data/LuaScripts/StageNpc_Contest.lua) 和 [光环](../../../../Data/LuaScripts/StageCard_Aura.lua)，均调用 `API:Execute`。同类规格、最小用法见 [接口索引](玩法与接口索引.md)。

| 模板 ID / 函数 | 玩家语义 | 参数 | 设计、模板与实卡 | 主线实现 |
| --- | --- | --- | --- | --- |
| `action_atk` / `Attack` | 斩、刺、打进入待发 | 五行 Element、Zhan/Ci/Da、AttackValue 1–10 | [攻击模板](../../../../Data/Action/Contest_Base_Attack.json) · [普通对拼](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | [Attack](../../../../Scripts/Game/Domain/!Global/API/Combat/Contest/CombatBaseContest.cs) → [TryPushToPendingSlot](../../../../Scripts/Game/Domain/Stage/StageCard/StageCardFunc.cs) |
| `action_atk_sheji` / `Attack` | 射击本批出手，获准可与剩余防招正式配对 | 五行 Element、AttackValue 1–10 | [射击模板](../../../../Data/Action/Contest_Base_Attack.json) · [火射击](../../../../Data/Card/Lua/card_huo_shot.lua) 固定 5 点火射 · [弓招射](../../../../Data/Card/Lua/card_form_she.lua) 读装备元素和底值 · [射击回归](../../../../Scripts/Tests/TcaAlignmentTests.ShotScheduling.cs) | [Attack](../../../../Scripts/Game/Domain/!Global/API/Combat/Contest/CombatBaseContest.cs) → [行边界](../../../../Scripts/Game/Domain/Combat/CombatStage/CombatStageScan.cs) |
| `action_defend` / `Defend` | 生成待发防御拼点 | Block／Parry／Dodge、DefendValue 1–10 | [防御拼点模板](../../../../Data/Action/Contest_Base_Defense.json) · [bp_guard](../../../../Data/Card/Lua/bp_guard.lua) 和[土招架](../../../../Data/Card/Lua/card_tu_block.lua) 均提交 4 点 Parry | [Defend](../../../../Scripts/Game/Domain/!Global/API/Combat/Contest/CombatBaseContest.cs) → `TryPushToPendingSlot` · [防招词](玩法与接口索引.md#主线发动事件与拼点) |
| `action_gain_shield` / `GainShield` | 增加现有持久灵盾，减伤后优先消耗 | Domain、Amount | 4 盾受 3 点伤害后余 1 盾，再受 2 点则扣余盾及 1 HP。[伤害回归 VerifyDamageDefense](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | [防御模板](../../../../Data/Action/Action_Base_Defense.json) · [GainShield → ChangeShield](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) |
| `action_add_armor` / `AddArmor` | 获得一次性护甲，仅敌方正向伤害消费 | Domain、Amount | 护甲 2 遇 5 点敌方伤害，进入后续结算的伤害剩 3。[伤害回归 VerifyDamageDefense](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | 同上 · [AddArmor → StageNpc.AddArmor](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) |
| `action_add_fortification` / `AddFortification` | 本方当轮的所有入伤固定减免 | Domain、Amount | 坚甲 1 使本轮两次 5 点伤害各减 1，到本方下轮失效。[伤害回归 VerifyDamageDefense](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | 同上 · [AddFortification → StageNpc.AddFortification](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) |
| `action_add_deflection` / `AddDeflection` | 获得卸力，下一次与敌方攻击配对时减点并消费 | Domain、Amount | `AddDeflection(ctx, "Self", 3)` 使下次配对的敌方 5 点攻击减至 2。[对拼回归 VerifyDeflection](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | [防御模板](../../../../Data/Action/Action_Base_Defense.json) · [卸力 Lua](../../../../Data/Modifier/CombatModifierDefines/Lua/Deflection.lua) · [AddDeflection → 卸力 Lua](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) |
| `action_change_equipment_stat` / `ChangeEquipmentStat` | 修改指定装备或招式所属装备的攻防 | Domain、Stat、Delta、Rounds | 长剑攻击 4 加 2 后，新生成剑刺用 6 点。[装备回归 VerifyEquipmentAndAffinity](../../../../Scripts/Tests/TcaAlignmentTests.RoundAndEquipment.cs) | [装备模板](../../../../Data/Action/Action_Wu_Equipment.json) · [ChangeEquipmentStat → StageNpc.ChangeEquipmentStat](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) |
| `action_change_affinity` / `ChangeAffinity` | 修改目标战斗抽灵权重 | Domain、Element、Delta、Rounds | 当前只有木权重为正时，抽取全部是木灵元。[亲和回归 VerifyEquipmentAndAffinity](../../../../Scripts/Tests/TcaAlignmentTests.RoundAndEquipment.cs) | [亲和与供能模板](../../../../Data/Action/Action_Ling_Affinity.json) · [ChangeAffinity → ChangeBattleAffinity](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageManaAction.cs) |
| `action_add_artifact_power` / `AddNpcBuff` | 给目标挂本场供能，持有者轮首按层数为场上法宝补灵 | Domain、Element、Amount（1–4），模板固定 `DurationRounds=0` | 火供能 2 层每轮最多补 2 火，优先填指定火缺口。脚本仍可施加按轮供能。 [供能回归](../../../../Scripts/Tests/TcaAlignmentTests.RoundAndEquipment.cs) | [供能模板](../../../../Data/Action/Action_Ling_ArtifactPower.json) → [Buff Lua](../../../../Data/LuaScripts/ArtifactPower.lua) · [最小例](玩法与接口索引.md#装备亲和与供能) |
| `action_refill_ammo` / `RefillAmmo` | 补充余弹至有效上限 | Domain、Amount | [弹药模板](../../../../Data/Action/Action_Base_Ammo.json) · [弹药 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Consumables.cs) | [CombatBaseFunc.RefillAmmo](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) → `StageCard.RefillAmount` |
| `action_slide_card` / `SlideCard` | 沿固定六向直滑，或明确指定上、下沿出发中线滑移，灵元可穿越，终点普通灵元让位。选目标时先排除固定词 | Domain 选目标，Direction 选走法。Random 只抽整牌可走的固定方向 | 作用于完整卡形，保持蓄灵与 SP。固定卡直传也会被拦，失败时无位移事件。[空间回归 VerifySpatialEffects、VerifyRandomSlide](../../../../Scripts/Tests/TcaAlignmentTests.Spatial.cs) | [位移模板](../../../../Data/Action/Action_Hun_Slide.json) · [SlideCard → TrySlide](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) · [随机域及移动边界](玩法与接口索引.md#指定格换位) |
| `action_heal` / `Heal` | 先修正施术者治疗量，再修正目标受疗量，按目标缺血截断 | Domain、HealValue | [效果模板](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs) → `ApplyHeal`，实际回复后派发 OnHeal |
| `action_self_heal_boost`、`action_self_heal_boost_once` / `AddNpcBuff` | 自己施加的治疗量提高 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_HP_Heal.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [ApplyHeal](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs) |
| `action_target_heal_received_weaken`、`action_target_heal_received_weaken_once` / `AddNpcBuff` | 对手受到的治疗量降低 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_HP_Heal.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [ApplyHeal](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcHealth.cs) |
| `action_self_shield_gain_boost`、`action_self_shield_gain_boost_once` / `AddNpcBuff` | 自己获得的灵盾提高 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_Shield_Modify.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [ChangeShield](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs) |
| `action_target_shield_gain_weaken`、`action_target_shield_gain_weaken_once` / `AddNpcBuff` | 对手获得的灵盾降低 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_Shield_Modify.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [ChangeShield](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcData.cs) |
| `action_self_mp_recovery_boost`、`action_self_mp_recovery_boost_once` / `AddNpcBuff` | 自己直接回复的 MP 提高 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_MP_Modify.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [RecoverMP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) |
| `action_target_mp_recovery_weaken`、`action_target_mp_recovery_weaken_once` / `AddNpcBuff` | 对手直接回复的 MP 降低 | 强度 1–3，持续版 1／2／3 轮 | [模板](../../../../Data/Action/Action_Base_MP_Modify.json) · [生成 Lua 回归](../../../../Scripts/Tests/TcaAlignmentTests.Catalog.cs) | [RecoverMP](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs) |
| `action_self_damage` / `SelfDamage` | 给自己排入伤害，经过受伤管线 | DamageValue 1–5，模板固定 Self | [直接伤害模板](../../../../Data/Action/Action_Base_HP.json) · [出血](../../../../Data/Modifier/CombatModifierDefines/Lua/Element_Debuff_Jin.lua) 在基础补灵自伤 | [SelfDamage → AddDamage](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs)。脚本也可传 Target，对敌用施加者作来源，使护甲参与结算 |
| `action_armor_break` / `ArmorBreak` | 只扣持久盾，扣量至多当前盾 | Domain、BreakValue | [破盾模板](../../../../Data/Action/Action_Base_Defense.json) · [破甲](../../../../Data/Card/Lua/card_jin_armor_break.lua) Apply 令 Target 破盾 5，定义标 Unmigrated | `CombatBaseAction.ArmorBreak` → `ChangeShield` |
| `action_self_attack_contest_boost`、`action_self_attack_contest_boost_once` / `AddNpcBuff` | 给自己攻击强化，加点。持续版或单次版 | 攻击范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Attack_Modify.json) · [强化定义](../../../../Data/Modifier/CombatModifierDefines/Contest_Improved.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_target_attack_contest_weaken`、`action_target_attack_contest_weaken_once` / `AddNpcBuff` | 给对手攻击弱化，减点。持续版或单次版 | 攻击范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Attack_Modify.json) · [强化定义](../../../../Data/Modifier/CombatModifierDefines/Contest_Improved.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_self_defense_contest_boost`、`action_self_defense_contest_boost_once` / `AddNpcBuff` | 给自己防御强化，加点。持续版或单次版 | 防御范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Defense_Modify.json) · [强化定义](../../../../Data/Modifier/CombatModifierDefines/Contest_Improved.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_target_defense_contest_weaken`、`action_target_defense_contest_weaken_once` / `AddNpcBuff` | 给对手防御弱化，减点。持续版或单次版 | 防御范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Defense_Modify.json) · [强化定义](../../../../Data/Modifier/CombatModifierDefines/Contest_Improved.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_self_damage_boost`、`action_self_damage_boost_once` / `AddNpcBuff` | 给自己伤害提高，增加出伤。持续版或单次版 | 伤害范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Damage_Modify.json) · [伤害 Buff 定义](../../../../Data/Modifier/CombatModifierDefines/Damage_Add.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_target_damage_weaken`、`action_target_damage_weaken_once` / `AddNpcBuff` | 给对手出伤弱化，降低出伤。持续版或单次版 | 伤害范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Damage_Modify.json) · [伤害 Buff 定义](../../../../Data/Modifier/CombatModifierDefines/Damage_Add.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_self_damage_resist`、`action_self_damage_resist_once` / `AddNpcBuff` | 给自己伤害抗性，降低入伤。持续版或单次版 | 伤害范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Damage_Modify.json) · [伤害 Buff 定义](../../../../Data/Modifier/CombatModifierDefines/Damage_Add.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_target_damage_vulnerability`、`action_target_damage_vulnerability_once` / `AddNpcBuff` | 给对手易伤，增加入伤。持续版或单次版 | 伤害范围、强度，持续版 1／2／3 轮 | [动作模板](../../../../Data/Action/Action_Base_Damage_Modify.json) · [伤害 Buff 定义](../../../../Data/Modifier/CombatModifierDefines/Damage_Add.json) | [StageNpc.ModifyHook](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcModifierFunc.cs) |
| `action_add_stat_buff` / `AddStatBuff` | 加战斗角色基础属性的持久修正，相关公式下次读取时按新值重算 | Self／Target，QiXue／QiGan／ShenShi／TiPo，Flat，1／2／3／5 点 | [属性模板](../../../../Data/Action/Action_Base_Stat_Modify.json) · [公式回归](../../../../Scripts/Tests/TcaAlignmentTests.Contest.cs) | [StageNpc.AddStatBuff](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcStatBuffFunc.cs) · [StatEntry](../../../../Scripts/Core/Base/Stat/StatEntry.cs) |
| `action_add_HPMAX_buff`、`action_add_MPMAX_buff` / `AddStatBuff` | 直接提高精血或灵炁上限 | Self／Target，Flat，1／2／3／5 点，固定 HpMax 或 MpMax | [精血上限模板](../../../../Data/Action/Action_Base_HP.json) · [灵炁上限模板](../../../../Data/Action/Action_Base_MP_Modify.json) · [兽肉](../../../../Data/Card/Lua/card_monster_meat.lua) 的 Apply 仍以独立 SourceId 调 HpMax | [StageNpc.AddStatBuff](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcStatBuffFunc.cs) |
| `action_add_card_stat_buff` / `AddCardStatBuff` | 给选卡加卡牌属性修正 | 卡牌 Domain、StatId（AmountMaxAdd）、Value | [卡牌属性模板](../../../../Data/Action/Action_Base_Stat_Modify.json) | [StageBaseFunc.AddCardStatBuff](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageCDAction.cs) → `CardModifier.StatBuff`，工厂设 Never。校验已注册的卡牌属性 |
| `Charge` / `Charge` | 增加整包基准扫描进度 | Self/Target、ProgressTicks | [时序模板](../../../../Data/Action/Action_Base_Speed.json)；[爆燃](../../../../Data/Card/Lua/card_huo_burst.lua) Apply 调用 | `StageBaseFunc.Charge` → `Backpack.Charge`；时序、效果子项 |
| `action_stun` / `Stun` | 停止目标背包自然推进，保留已有进度并接受充能 | Self/Target、DurationTicks | [时序模板](../../../../Data/Action/Action_Base_Speed.json) | `StageBaseFunc.Stun` → `StageBackpack.AddStun` |
| `action_freeze` / `Freeze` | 冻结有扫描资格且未冻结、未受免疫保护的主动卡，消耗卡还须有库存，目标下次完整扫描跳过发动并解冻 | 卡牌 Domain | 同上；[水系冻结](../../../../Data/Card/Lua/card_shui_freeze.lua) Apply 随机冻敌卡 | `StageBaseFunc.Freeze` → `StageCard.Freeze`，随机前筛掉无效目标 |
| `action_slow` / `Slow` | 整包半速，同类延时 | Self/Target、DurationTicks | 同上；[土系减速](../../../../Data/Card/Lua/card_tu_slow.lua) Apply | `StageBaseFunc.Slow` → `Backpack.AddSlow`；时序、效果子项 |
| `action_haste` / `Haste` | 整包双速，同类延时 | Self/Target、DurationTicks | 同上；[木系加速](../../../../Data/Card/Lua/card_mu_haste.lua) Apply | `StageBaseFunc.Haste` → `Backpack.AddHaste`；时序、效果子项 |
| `action_remove_wound`、`action_remove_wound_exact` / `RemoveRandomWound` | 都随机排队移除目标场上一张伤势，允许选中符合尺寸的固定伤口 | Domain 为 Self／Target。`action_remove_wound` 可选至多 1／2／3 格，固定 `Exact=false`。`action_remove_wound_exact` 可选恰好 1／2 格，固定 `Exact=true` | [卡组模板](../../../../Data/Action/Action_Base_Wound.json) · [目标回归](../../../../Scripts/Tests/TcaAlignmentTests.Targeting.cs) · [固定伤口回归](../../../../Scripts/Tests/CombatManaRuleTests.cs)。[疗愈](../../../../Data/Card/Lua/card_mu_heal_wound.lua) Apply 传己方、1 格、精确 | [RemoveRandomWound](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) → [HealWound、DealFieldChange](../../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcCardFunc.cs) |
| `action_convert` / `Convert` | 灵元转化／回收格上灵元为 MP，1 个回 1 点 | Domain、Element（None 任意）、MaxAmount | [灵元模板](../../../../Data/Action/Action_Ling_Mana.json)；[迁移规格](../../../../openspec/specs/combat-mana-manipulation/spec.md)；本版通过满 MP、MP 空缺、指定元素、保护已点亮测试 | [StageBaseFunc.Convert](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageManaAction.cs) → `RemoveMana`、`RestoreMP`。固定 1:1，单次回复量 Buff 留给直接回复 |
| `action_recover_mp` / `RecoverMP` | 直接回复 MP，吃回复量修正，最后受 MP 上限限制 | Domain、Amount | [MP 模板](../../../../Data/Action/Action_Base_MP.json)；浩瀚在基础补灵前按层回复 | StageBaseFunc.RecoverMP → StageNpc.RecoverMP |
| `action_reduce_mp` / `ReduceMP` | 直接减少 MP，最低降至零 | Domain、Amount | 同上；石化在基础补灵前按层削减 | StageBaseFunc.ReduceMP → StageNpc.ReduceMP |
| `action_draw` / `Draw` | 立刻将 MP 放成格上灵元，按实际入格扣款，余额不足时只补可支付部分 | Domain、Amount | [灵元模板](../../../../Data/Action/Action_Ling_Mana.json)；[回灵](../../../../Data/Card/Lua/card_huo_drain.lua) Apply 抽 3；效果测试通过 Draw 链 | `StageBaseFunc.Draw` → `StageNpc.DrawMana`。主动 Draw 不发耗尽伤口 |
| `action_gain_cultivation` / `GainCultivation` | 闭关时增加自身当周运转点数 | 模板 Self，Amount 1／2／3，权重 0。脚本可传正整数 | 主线手选。[模板](../../../../Data/Action/Action_Base_Cultivation.json) · [五行轮转功按实放数乘 2](../../../../Data/Card/Lua/Ling_WuXinLunZhuan.lua) · [组合断言](../../../../Scripts/Tests/TcaAlignmentTests.Composition.cs) · [结算](玩法与接口索引.md#闭关运转与生成灵元) |
| `action_generate_mana` / `GenerateMana` | 空格生成灵元，免 MP，实放后触发 OnManaGenerated | Self／Target，五行或 None，1–4 枚，权重 1 | [模板](../../../../Data/Action/Action_Ling_Mana.json) · [火生土 Apply](../../../../Data/Card/Lua/card_ling_lun_zhuan_huo_sheng_tu.lua) · [开局提案](../../../../openspec/changes/archive/2026-12-24-add-new-game-first-loadout/proposal.md) | [接口与限制](玩法与接口索引.md#灵元回收抽取和改色) |
| `action_reduce_mana` / `ReduceMana` | 移除格上灵元，不足时部分成功。当前随机池含软尘 | Domain、Element、Amount。模板有 None 和五行，脚本还可点名 Dust | [灵元模板](../../../../Data/Action/Action_Ling_Mana.json) · [实际减灵与清尘回归](../../../../Scripts/Tests/CombatManaRuleTests.cs)。生产卡独立采用待证 | [ReduceMana](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageManaAction.cs) → [RemoveMana](../../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackManaFunc.cs) · [范围与最小例](玩法与接口索引.md#灵元回收抽取和改色) |
| `action_add_element_buff` / `AddElementBuff` | 循环施加元素状态，每次加一层 | Domain、Element、IsDebuff、Count | [五行状态模板](../../../../Data/Action/Action_Ling_ElementBuff_Common.json)；[锐意](../../../../Data/Modifier/CombatModifierDefines/Lua/Element_Buff_Jin.lua) 与 [中毒](../../../../Data/Modifier/CombatModifierDefines/Lua/Element_Debuff_Mu.lua) 真实 Lua。具名同族下列 | `StageBaseFunc.AddElementBuff` → `AddModifier` 人物叠层；None 每次随机 |
| `action_remove_element_buff` / `RemoveElementBuff` | 循环选匹配状态，每次减一层 | Domain、Element、IsDebuff、Count | 同上；[载德](../../../../Data/Modifier/CombatModifierDefines/Lua/Element_Buff_Tu.lua) 清减益、[灼烧](../../../../Data/Modifier/CombatModifierDefines/Lua/Element_Debuff_Huo.lua) 清增益 | `StageBaseFunc.RemoveElementBuff` → `ReduceStack(1)`；None 匹配任一对应正负的五行状态 |

`AddElementBuff` 的十个固定元素/正负变体共用同一个函数和堆叠规则，模板仍分别检索。部分目标档新增分数倍率，如自身／对手为 +1／−1，实际行为按相应动作与目标域执行。

| 元素 | 增益模板 | 减益模板 | 参数 |
| --- | --- | --- | --- |
| 金 | `action_add_jin_buff` 锐意 | `action_add_jin_debuff` 出血 | Domain、Count · [模板](../../../../Data/Action/Action_Ling_ElementBuff_Jin.json) |
| 木 | `action_add_mu_buff` 再生 | `action_add_mu_debuff` 中毒 | 同上 · [模板](../../../../Data/Action/Action_Ling_ElementBuff_Mu.json) |
| 水 | `action_add_shui_buff` 浩瀚 | `action_add_shui_debuff` 寒意 | 同上 · [模板](../../../../Data/Action/Action_Ling_ElementBuff_Shui.json) |
| 火 | `action_add_huo_buff` 心火 | `action_add_huo_debuff` 灼烧 | 同上 · [模板](../../../../Data/Action/Action_Ling_ElementBuff_Huo.json) |
| 土 | `action_add_tu_buff` 载德 | `action_add_tu_debuff` 石化 | 同上 · [模板](../../../../Data/Action/Action_Ling_ElementBuff_Tu.json) |

### 进阶动作与光环

[上一版扩展动作模板](https://github.com/Yunyin64/unityworld/blob/3b6f1edfe487ef991ab8ef95d0b7c55f969df00e/UnityWorld/Data/Action/ActionTemplate_TcaExtension.json) · [扩展实战夹具](../../../../Scripts/Tests/TcaAlignmentTests.Extension.cs) · [扩展归档](../../../../openspec/changes/archive/2026-11-22-combat-tca-extension/proposal.md)

下表 8 个模板 ID 已退出当前目录。Lua 包装和 C# 入口仍在，扩展回归直接验证脚本接口。引用这些能力时请写函数名，并注明需要单卡接线。

| 旧模板 ID / 现行 Lua 函数 | 玩家语义 | 参数 | 主线实现 |
| --- | --- | --- | --- |
| `action_strip_card_mana` / `StripCardMana` | 按充入先后剥离每张目标卡已点亮的匹配灵元，重算蓄灵阶段 | 卡牌 Domain、Element（None 任意）、Amount | [StageBaseFunc.StripCardMana](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageManaAction.cs) → `StripAssignedMana`，ctx 记 RemovedCount |
| `action_add_element_immunity` / `AddElementImmunity` | 登记指定五行状态的免疫次数，抵掉后续匹配的施加 | 角色 Domain、BuffId、Amount | [StageBaseFunc.AddElementImmunity](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageManaAction.cs) → `AddModifier` |
| `action_thaw_card` / `ThawCard` | 立刻解除已有冻结，随后按原末格时机发动 | 卡牌 Domain | [StageBaseFunc.ThawCard](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageCDAction.cs) → `StageCard.Thaw` |
| `action_freeze_immunity_aura` / `GrantFreezeImmunityAura` | 来源激活时按当前位置和词过滤己方卡，给覆盖目标免疫新冻结 | Direction=All／固定六向／Adjacent、Keyword | [StageBaseAura.GrantFreezeImmunityAura](../../../../Scripts/Game/Domain/!Global/API/Stage/Aura/StageBaseAura.cs) → `StageCard.IsFreezeImmune`。类型 Aura |
| `action_root_card` / `RootCard` | 使目标无法滑移，持续到解除定身、召回或战斗结束 | 卡牌 Domain | [StageBaseFunc.RootCard](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageCDAction.cs) → `StageCard.Root`，由 `TrySlide` 检查 |
| `action_unroot_card` / `UnrootCard` | 立即解除目标已有的定身 | 卡牌 Domain | [StageBaseFunc.UnrootCard](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageCDAction.cs) → `StageCard.ClearRoot` |
| `action_grant_root_immunity` / `GrantRootImmunity` | 目标在本场战斗中免疫新施加的定身 | 卡牌 Domain | [StageBaseFunc.GrantRootImmunity](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageCDAction.cs) → `StageCard.GrantRootImmunity` |
| `action_add_shield_charge` / `AddShieldCharge` | 持久灵盾的实际吸收达标，同元素档每轮触发一次 | 角色 Domain、Element（None 任意）、Amount（阈值） | [CombatBaseAction.AddShieldCharge](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs) → `StageNpc.AddShieldCharge`、`AccumulateShieldCharge` |

### 神修背包动作

魂修候补的完整限制和调用例见 [候补部署与召回](玩法与接口索引.md#候补部署与召回)。

`SlideCard(ctx, "DownRight", "Up")` 选右下共边卡，沿原中线向上滑。`Up`、`Down` 只用作滑移方向。魂修的部署和召回使用各自的候补动作。 [主线候补动作模板](../../../../Data/Action/Action_Hun_Reserve.json) · [战斗动作入口](../../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageReserveAction.cs)

| 模板 ID / 函数 | 选卡与结算 |
| --- | --- |
| `action_deploy`、`action_deploy_specific` / `Deploy` | [引魂换阵样例](../../../../Data/Card/Lua/bp_soul_exchange.lua) 和 [候补回归](../../../../Scripts/Tests/BackpackCombatTests.Reserve.cs) 已接入。从己方候补随机选卡或指定卡，按关键词、SP 和可用落点筛选。落点可随机或从固定六向选一侧。沿同一格线找最近整牌落点，允许越过挡牌。 |
| `action_recall` / `Recall` | 从己方场上选本卡、事件来源卡、六向共边卡或随机卡。先按关键词和召回资格筛选，多张符合时按实例随机。成功后原卡回候补并释放占格与 SP。 |

召回模板将 `self.m_Self` 传给 Lua 动作。监听别的牌时，「本卡」取监听牌，「事件来源」取触发事件的牌，六向共边按监听牌结算时的实际占格判断。 [Lua 包装](../../../../Data/LuaScripts/StageCard_Action.lua)

### 工作台动作、拼点与属性光环

[主线动作素材](../../../../Data/Action/) · [拼装回归](../../../../Scripts/Tests/TcaAlignmentTests.Composition.cs) · [有效卡和 Buff 的属性汇总](../../../../Scripts/Game/Domain/Stage/StageData.cs)

| 槽位与 ID / 最终入口 | 参数及效果 | 主线证据 |
| --- | --- | --- |
| A `action_burn_scaled` / `AddElementBuff` | Domain=Target，Count 可绑缩放，给当前对手加灼烧 | 复用普通灼烧的 Lua 和 C# 路径，缩放槽接线有回归 |
| A `action_shield_scaled` / `GainShield` | Domain=Self，Amount 可绑缩放，给自己加持久灵盾 | 复用普通加盾路径，数值档 1／2 |
| Co `contest_sheji_scaled` / `Attack` | 五行射击，可绑缩放 | Element、AttackValue 1–3，分值 1／2／3.7，模板权重 2 | [射击模板](../../../../Data/Action/Contest_Base_Attack.json) · [拼点](../../../../Scripts/Game/Domain/Combat/Contest/StageNpcContest.cs) | 旧 `contest_shot_scaled` 已移除。普通射击另见 `action_atk_sheji`，缩放版实卡待核 |
| Co `contest_defend_scaled` / `Defend` | DefendType=Block／Parry／Dodge，DefendValue 1–3，可绑缩放 | 复用待发防御。普通 `action_defend` 也归 Co |
| Au `aura_owner_physique`、`aura_owner_physique_scaled` / `OnModifierStatTiPo` | 只给来源主人加体魄，Amount 为数值档，后者可绑缩放 | 主线用 Modifier 每次查询读当前值，属性路径有夹具，生产卡采用待证 |
| Au `aura_weapon_attack` / `OnModifierStatEquipmentAttack` | Domain=All／Selected，Amount=1，目标须带武器标签 | 主线属性查询夹具，依来源在场及目标范围决定 |

「天海锻体决」已提交卡定义和同 ID 的功法定义，卡面示例为固定体魄 +1，再按水灵元数加体魄。两段是制卡数据和文案证据，独立牌效 Lua 与该卡的战斗回归仍待补。 [卡表](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Card/NewCard.json) · [功法表](../../../../Data/Practice/GongFa/NewGongFa.json)

「金光闪」「磨刀石」也已进入主线卡表。前者是 `Active + FaShu + Dodge + Contest` 单格、1 枚通用灵元，描述为每枚金灵元计 3 点闪避。后者是 `Passive` 单格零耗，描述为己方全场武器攻击 +1。两张均未找到同 ID 的单卡 Lua 或牌效回归。工作台回填能准备定义字段，格上灵元统计仍缺战斗入口。 [卡表](https://github.com/Yunyin64/unityworld/blob/609bb2ebf00edac813e080134fad2af98bf8955f/UnityWorld/Data/Card/NewCard.json) · [LoadCardScript](../../../../Scripts/Game/Domain/!Global/Lua/LuaMgr.cs#L186) · [工作台回填](玩法与接口索引.md#tca-制卡工作台) · [条件与缩放](#c--判断与选目标)

### 已有函数和内联效果

| 检索名 | 接入与边界 |
| --- | --- |
| 持久加盾 | [测试卡 bp_focus](../../../../Data/Card/Lua/bp_focus.lua) 的 Apply 内联 `self.m_Owner:ChangeShield(2)`，新效果可使用上表的 GainShield 模板。 |
| 长剑下次招式对拼 +1 | [长剑脚本](../../../../Data/Card/Lua/card_fabao_jian.lua) 的 `OnContestOverflow`、`OnBeforePairedContest`、`OnPassiveDeactivated` 串联卡专用规则。拼点消费与法宝失活清理均有回归 |
| 基础补灵与灵力耗尽 | 开场及本方每轮基础补灵按空格和扣费前 MP 结算。应补量大于可用 MP 时，本次生成一张临时伤势，当前没有单独的 TCA 动作模板。可用 OnWoundGained 监听实际落格。 [补灵规则与代码](玩法与接口索引.md#基础补灵通用费用与卡形) |
| Trait 与关键词定义 | 道途 Trait 通过角色数值参与补灵，关键词经定义绑定行为表。两项均为主线能力，沿用现有 TCA 入口。 [灵修计划量](玩法与接口索引.md#出战道途装配) · [关键词装载](玩法与接口索引.md#main-keyword) |
| 常驻／固定（Resident／Fixed） | 两个普通关键词，由装配、滑移和结算入口执行。Lua `HasKeyword` 可检查词名，现成条件模板的枚举尚未列这两项。 [主线规则与样例](玩法与接口索引.md#常驻固定与伤口结算) · [条件模板](../../../../Data/Condition/Condition_Base_Card.json) |
| 灵元改色／换色、指定格换位 | 改色可组合两个格上资源操作，指定格换位仍缺整体布局操作。详见 [背包格能力](玩法与接口索引.md#背包格能力) |
