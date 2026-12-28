# 新手教程培养实施清单

**本轮做 6.6 五本玄字诀的修炼奖励。** 第 1～4 节保留已有记录，第 5 节后置。数字均为暂定样例。

下文后端路径相对 `UnityWorld/`，客户端路径相对仓库根目录。每项附验收条件，运行测试由项目负责人另行安排。九项决定见 [design.md](design.md)。

## 1. 教程独立日期与行动入口

- 沿用 `InitialCardIds`、`BehaviorMgr` 和真实持卡。新局出生即有修炼、探索、闭关疗伤。点击修炼进入准备页，空丹田可整备或返回。当前不强制玩家按教学顺序点击。
- 现有客户端用闭关偏移显示日期，移动仍推进大世界。独立日期的剩余工作在第 4 节阶段五。

## 2. 主功法、日常练功与境界上限

- 闭关准备已读正式主功法。主功法未保存时沿用旧构筑，未装书时不能正式开始。
- 日常选书、基础公式、功法与境界两次封顶还有分歧。第 4 节阶段三、四统一处理，保留未来单独选书的能力。

## 3. 单人背包与生成事件

- 沿用 `PracticeStage`、`StageNpc`、`StageSettlement`。一次闭关单人连续运转，常速、倍速和跳过共用同一场。生成成功后派发 `OnManaGenerated`，由主功法 Lua 调用 `GainCultivation`。只取 `DirectPracticePoints` 的每周增量计分，`GeneratedManaCount` 仅作生成统计。回放按执行动作的卡牌实例显示收益。
- 当前修炼卡暂定 24 周、480 Tick。分段只用于统计，背包不重置，大世界不按 Tick 推进。[单人闭关规则](specs/seclusion-backpack/spec.md)与[生成计数](specs/combat-mana-manipulation/spec.md)是下一节的输入。

## 4. 闭关收功与节点奖励

### 阶段一　先让 200 点属性能领、能带进下一场（讨论第 1 条）

- [x] 4.1 在 `LingBase.json` 的 `Modifier` 节点直接配置 `StatModifiers`。在 `CultivationDefineMgr.Rewards.cs` 的 `MatchCardRewards` 阶段检查非空列表、目标属性、类型和数值，拒绝同时填写 `RefId`。错误能定位功法、阈值和序号。
- [x] 4.2 扩展 `CultivationMgr.GrantCardsForRange`、`GongFaSystemReward.Unlock`、`GongFaRewardData.Nodes/Clone/Log`，记录按本册原序号解锁的属性奖励和领取状态。验收时零点、初始进度和一次跨多个阈值都可追溯，玩家跨过 200 只出现待领记录，属性和持卡不变。
- [x] 4.3 在 `GongFaSystemReward.cs` 通过 `TryClaimModifier` 核对持有人、原册、原序号、类型、待领状态和整组属性。逐项生成修正并交给 `npc.Stats.AddModifier`，来源包含册号和序号，失败只撤本次来源。验收时重复提交、错册和属性失效均不增属性，成功后换功法仍生效。
- [x] 4.4 让自动 NPC 通过同一发放入口领取，保持玩家手领和模板显式装配。处理 `CultivationMgr.AddCultivation` 初始化失败时本次已挂的修正，补 `CultivationRewardTests.Birth.cs`、`CultivationRewardTests.Claims.cs`、`TemplateBackpackTests.cs` 的独立夹具。验收覆盖三种来源、失败清理、重复领取和有效快照。
- [x] 4.5 在 `PlayerLoadoutAttributes.RewardName`、`PlayerCardLoadout.OpenRewardNode` 与本册详情显示修正名称、待领和已领，领取后刷新紫府属性。同步《开局体验与五行轮转功》属性节点说明。验收路径为收功回紫府、领基础抽灵 +1、换书、再次开始，旧场不受影响，新场读取修正后的属性，百分比和实际落格照常计算。

### 阶段二　400 点只点一次，领齐攻防牌（讨论第 2 条）

- [x] 4.6 在 `scripts/client/ui/loadout/CultivationRewardMilestones.cs` 和 `scripts/client/ui/DetailTips.PinnedCards.cs` 共用本册按 `Threshold` 分组的展示结果，保留原序号供领取。验收时当前五行轮转功的五条配置显示四个进度位置，400 点只见一个入口，能看见两份奖励。非主功法详情遵循相同规则。
- [x] 4.7 在 `PlayerCardLoadout.OpenRewardNode/ClaimRewardCard` 逐项领取组内待领固定奖励，按各自的 `GetGrantedCardId` 刷新实际卡。抽选项留给玩家选择。配合 `SyncWorldLoadout` 保留未保存草稿。验收时一次点击得到灵气射击与灵盾术，部分成功后再点只补缺项，不增加后端分组字段。
- [x] 4.8 更新 `PlayerLoadoutHostCheck.Rewards.cs`、`PlayerLoadoutHostCheck.Hex.cs` 的奖励详情场景与开局文档的 400 点示例。验收覆盖进度条和详情两个入口、两册同名书、已领卡离手、放弃摆位不回退奖励，原有单张起手卡仍能立即拖动。

### 阶段三　悟性共用一套加值，满级节点从 N 张中选一张（讨论第 3、4 条）

- [x] 4.9 从 `CultivationMgr.PracticePerWeek` 提取按 10 为中心、距离 1、3、6、10……逐档变化的加值，保留每周基础最低 0。补正负档位和区间内取值的用例。验收时悟性 9、10、11、13 的每周基础分别为 4、5、6、7，闭关与日常使用同一计算入口。
- [x] 4.10 在 `Data/Stat/NpcStat.json` 配修士基础候选数（拟名 `GongFaDrawBase`，默认 3），在 `GongFaSystemReward.Unlock` 读属性并叠加悟性加值，再传给 `DrawCandidates`。验收时同一池可随修士变化，非空池最少 1 张，最多为不同定义数，不改变 `ManaDrawCost`。
- [x] 4.11 将 `DrawCandidates` 的固定两张改为按目标张数取样，保留标签过滤、优先未持有、去重和原随机源。更新 `CultivationRewardTests.Sampling.cs`、`CultivationRewardTests.Claims.cs`。验收覆盖小池、已持有补齐、超出池子、只有一张、同种子重现，解锁后改变悟性或重开不重抽，最终只发一张。
- [x] 4.12 调整 `scenes/loadout/cultivation_reward_picker.tscn`、`CultivationRewardPicker.cs` 和 `PlayerCardLoadout.OpenRewardNode`。按类型区分固定卡与抽选，按真实候选数生成可访问的选项，去掉固定左右两张和单候选自动领取。验收时一张也需选择，三张和五张均可点最后一张，退出仍待领。
- [x] 4.13 在 `PlayerLoadoutHostCheck.Rewards.cs` 保留两张小池并为多选项补独立夹具。同步《开局体验与五行轮转功》的 0/150 旧说明和固定三选一示例，以及《战外修炼》的悟性加值说明。验收材料能区分悟性加值、基础候选数、实际候选数和最后授予的一张，标签池与数量分别由功法和人物决定。

### 阶段四　统一日常与收功的增长规则（讨论第 4～8 条）

- [x] 4.14 在 `CultivationMgr.AddProgress/SettleWeek/PreparePractice` 共用正式 `MainGongFaCardId` 对应的实例。核对 `NpcSystemBackpack.SaveDraft`、`SelectMainForPracticeIfEmpty`，收起 `PlayerCardLoadout.PracticeAction` 和旧选中提示，保留 `NowGongFaCardIds`、`TrySetPracticeGongFa`。验收时正式换书才改变日常与闭关目标，旧选择不覆盖主功法，空丹田和同名书不会串进度。
- [x] 4.15 在 `NpcPracticeData.cs`、`NpcSystemCultivation.OnEntityBorn` 明确修士当前境界的定义来源，按 `RealmDefineMgr` 读取名称和上限。随所选字段同步 `NpcDefine.cs`、出生输入、`Data/Npc/Opening.json` 和涉及的模板与夹具，更新复制与日志。验收时练气修士换道途或卸书仍保留原境界、修为和上限，无境界模板不被赋予练气期。
- [x] 4.16 让 `CultivationMgr.SettleWeek` 与 `SettlePractice` 共用一次增长写入。先取 `AddProgress` 返回的本册实增，再按修士境界剩余容量限制 `RealmProgress`。验收覆盖功法先满、修为先满、二者同时满和两册切换，溢出不转移，修为满后闭关仍正常跑完并解锁功法节点。
- [x] 4.17 改 `NpcSystemBehavior.Weekly.OnWeek` 与 `CultivationMgr.SettleWeek` 的传参和计算，移除悟性原值、亲和平均、气感、地块和秒制闭关旧倍率。让 `PracticeStage` 只额外提供本场实际运转点，基础展示与最终入账取同一份。验收时相同耗周只有一份基础，灵根只放大运转，按周舍余，战斗和普通周行为均不产生闭关额外收益。
- [x] 4.18 用 `PracticeResult` 区分基础、运转、功法实增和修为实增。更新 `PracticePreparation`、`PlayerLoadoutAttributes.ShowCharacter/RealmName`、`PlayerCardLoadout` 与 `CharacterInfo`。验收时收功数字能解释封顶差额，紫府能同时看到修士总修为与本册进度，预览别的道途不会改变境界。
- [x] 4.19 更新 `NpcWeeklyEncounterTests.WeeklyCultivation` 及同文件的旧公式用例。把 `CultivationRewardTests.Birth.cs`、`TemplateBackpackTests.cs`、`PlayerLoadoutHostCheck.DragDrop.cs` 中依赖另选书才能练功的场景改为准备正式主功法，另保留独立选择接口覆盖。同步 `PlayerLoadoutHostCheck.CharacterRules.cs` 和《战外修炼》的收益示例。验收覆盖换书、普通行动、闭关连续计分、按周舍余和封顶。首次闭关 1.2 倍只作纸面目标，断言以实际生成与直接点数为准。

### 阶段五　把教程时间和大世界分开（讨论第 9 条）

- [x] 4.20 在 `Scripts/Game/Domain/Practice/CultivationMgr.cs` 所属的本局培养状态中记录受控起始日期与已完成的耗周，用 `WorldDate` 表示独立日期。接入新局建立和 `End` 清理。验收时切界面不丢时间，重开不继承上局时间，普通探索仍读真实世界日期。
- [x] 4.21 把闭关耗周写入 `SettlePractice` 已有的单次成功提交，沿用修士、行为卡实例、使用次数、主功法和 `Settlement` 校验。核对消耗、伤势及随机进度写回。验收时取消和失效提交不记时，重复读取或跳过不重复入账，完成一次闭关只增加一次使用次数，世界周不动。
- [x] 4.22 从 `NpcSystemBehavior.Weekly.cs` 复用已确认移动的真实进度与抵达处理。教程只推进本次有效行动与对应日常收益，普通探索保留 `WorldMgr.AdvanceWeek`。验收时闭关后移动一周只增加一周教程耗时，地点真实变化，不驱动其他 NPC，不触发全局周事件。
- [x] 4.23 在 `scripts/client/exploration/ExplorationSession.cs` 让 `DisplayDate` 和 `PracticeSettled` 读取后端已提交结果，去掉 `tutorialPracticeWeeks` 加世界日期的算法。同步 `WorldCalendarTests.cs` 相关边界、教程行动夹具和两份文档的时间说明。验收时重绘、重开窗口与重复通知均不加周，教程结束不进入「正在成道」等待。
- [x] 4.24 交付贯通前四个奖励位置的手动验收路径。新局从空丹田点修炼 → 整备、装书、领取并摆放万用转化、保存 → 闭关收功看实际增长 → 回紫府领属性 → 再次运转 → 同点领齐攻防牌 → 满级选一张 → 换书后继续。按真实过线次数操作，记录每步的本册进度、修为、属性、持卡和两处日期，确认没有把 240 点或固定闭关次数写成通关条件。

## 5. 新局入口、预设与闭关表现

后续保留玩家命名和切换多套配装预设、准备与播放表现打磨。当前已有入口、单人舞台和第 4 节所需的奖励展示沿用现有界面。

## 6. 狼妖战、疗伤、探索与筑基

### 6.1 从新游戏进入正式战斗

仅接现有灰狼模板。约束见[教程遭遇](specs/tutorial-encounters/spec.md)与[探索界面](specs/exploration-ui/spec.md)。

- [x] 6.1.1 正式战斗与临时对手。`Train` 接收选项指定的对手，开战时按最近保存的构筑、本局种子和可配上限交给 `CombatMgr` 计算并录制。探索计次留在抽中事件时。战斗返回前由本轮培养清理敌人，准备销毁、培养结束和异常也清理。
- [x] 6.1.2 录制与同窗回放。复用已有战斗快照、战报、交手特写和舞台，开场至末帧按序播放。暂停、变速、跳过不重算，独立试战保留原入口。
- [x] 6.1.3 探索与战前整备。新游戏两种视角都能点探索，原场景浮层对照双方构筑、属性和卡牌详情，整备往返保持敌方实例。非法配装可调整，按开战才运行。
- [x] 6.1.4 初版自然收场。保留返回原视角和展示一次实际胜负、新伤的处理。看完与跳过后的停留、重放交互由[战斗回放第 8 组](../record-battle-state-changes/tasks.md)接续。
- [x] 6.1.5 更新后端与客户端验收用例和新局手动路径，覆盖准备、真实结算、回放一致、立即清理、伤势反馈和重复操作。

### 6.2 狼妖构筑

沿用现有灰狼的《凡兽诀》、利爪、斩、咬和四种材料。6.3 不调整战斗强度，不用掉落逻辑干预伤势。

### 6.3 培养战斗掉落

- [x] 6.3.1 `ItemMgr.Drop` 从全部持有的物品卡中随机抽取，按定义复制一份，沿用库存补堆，返回实际发放的定义 ID。
- [x] 6.3.2 `Train.StartCombat` 在实际获胜后、释放对手前发放一次。败退、平局、无物品、未提交和独立试战无掉落。
- [x] 6.3.3 原战后短句在新伤后显示实际掉落，支持悬停，空行隐藏。回放与跳过均不重新发放。
- [x] 6.3.4 更新后端与客户端验收用例、[开局体验](../../../Docs/角色/开局体验与五行轮转功.md)和[新局手动路径](../../../../README_GODOT.md)。勾选代表用例已编写，运行验收另计。

### 6.4 闭关疗伤

- [x] 6.4.1 `Train.Heal` 按实际持卡和培养日期提交。单格常驻伤势含待腾位实例等概率抽一张，永久移除。成功才记一次使用、耗周和日常练功。
- [x] 6.4.2 闭关疗伤装配为三格、三任意主动卡。与疗愈共用单格伤势扫描条件，治疗后仅闭关疗伤召回自身。局内治疗保留旧伤的局外实例。
- [x] 6.4.3 两种视角在原地播放人物调息、指定伤势消散和实际治疗短句。无目标时只提示原因。
- [x] 6.4.4 补充培养、战斗、修炼、人物格和地图的验收用例及[新局手动路径](../../../../README_GODOT.md)。运行与画面验收另计。

### 6.5 灵修招生简章

- [x] 6.5.1 配置狼妖战后向本人探索池追加简章。胜负平局均可，下一次探索才显示，沿用现有故事界面。
- [x] 6.5.2 新增 Story 动作 `GiveGongFa`，选项一次给本人五本零进度玄字诀，保留原配装。奖励节点和功法上限不改。
- [x] 6.5.3 通过五本功法的 Lua 保留轮首增益，按本人成功使用的对应五行法术计入主功法闭关收益。同步卡面描述。
- [x] 6.5.4 更新受影响的新局验收路径和用例，覆盖授书时机、重复请求、五行归属和计分边界。本轮未运行验收。

### 6.6 五本玄字诀的修炼奖励

- [x] 6.6.1 配齐本系基础射击、盾术、进阶射击和通用化灵的卡定义及 Lua。沿用五张增益术和现有拼点规则。
- [x] 6.6.2 五本书各配六个节点，接入固定卡、永久属性和三次本系抽选，不改闭关计分。
- [x] 6.6.3 同步受影响的卡牌展示索引、说明和用例。抽选池取舍和运行验收由玩家实测。

跨弟子的功法解锁留待收徒阶段。

## 7. 收徒、后续培养与首位金丹

后续接访仙苗、收徒和首位结丹。一次 Train 只培养一名修士。一个用户前后开启的两轮培养独立计时。结束后普通修士的世界倒计时可以并行，另行实现。未来功法可以授予「龙族血脉」等 `Trait`，本轮只实现永久 `Modifier`。
