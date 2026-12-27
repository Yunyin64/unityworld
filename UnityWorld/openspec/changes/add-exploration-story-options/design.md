# 培养期探索如何把一次选择交给世界

## Context

玩家第一次点「探索」时，[选择入口](../../../../scripts/client/ui/exploration/ExplorationView.cs)已经知道修士和行为卡实例。教程 6.1 已有临时直连，`SelectBehaviorCard` 通过 `OpenWindow("combat", selected)` 进入固定灰狼的战前准备。[StoryMgr](../../../Scripts/Game/Domain/Story/StoryMgr.cs) 能触发故事并广播 `story.show`，但不会保存本次答复机会，也没有提交 Option 的入口。直接把战斗放进 Story 的触发动作会在玩家看到正文前开战。

[提案](proposal.md)覆盖六处衔接和卡牌本体。先用独立定义验收[两次执行](specs/story-option-execution/spec.md)，再让狼妖走同一条路径。以下新增文件名、函数名和接口名均为拟议写法。JSON 与 Lua 的执行顺序、4 周耗时、单选迎战与两个独立卡牌动作是已定规则。

## Goals / Non-Goals

- 让内容作者按剧情组织 JSON 文件，把一次遭遇的事件和选项写在一起，复杂条件与效果可在同 ID Lua 中补充。同一个 Option 可以被多个故事引用，动作能追加新事件。
- 让后端在没有 Godot 的环境下完成抽取、执行、条件筛选、答复和交接验证。界面只读本局结果、提交选择。
- 沿用现有 `StoryMgr`、`KarmaPool`、`LuaMgr` 和 `APIMgr`。不新建探索舞台、另一套事件管理器、脚本解释器或战斗模拟。不涉及跨进程存档、NPC 自动选项 AI 或通用剧情编辑器。

## Decisions

### 1. 一次遭遇有两个明确的执行时机

```text
点「探索」 ── 校验本人持卡、空闲、日期和待选状态
   ↓
本人劫缘池 ── 筛选池条目和 Story 条件，按权重选一条
   ↓
本次行动 ─── 新手条目移出候选，记 4 周、日常练功与一次用卡
   ↓
显示事件排进本人队列，轮到当前才执行。隐形事件立即执行
   ↓
事件动作 ─── JSON Actions → 可选 Lua Apply，隐形事件在这里完成
   ↓ 显示事件
每项先查 JSON Conditions，再查可选 Lua CanChoose → 保存本次待选 → story.show
   ↓ 玩家点选
核对原遭遇、修士和选项，按相同顺序重查条件
   ↓
选项动作 ─── JSON Actions → 可选 Lua Apply → 本次答复完成或转交战斗
```

**事件时机由 StoryMgr 掌握。** 直接触发和抽池都先判事件条件。抽池沿用出发时的判断，不因探索经过 4 周而重复筛选。隐形事件即时执行。显示事件每次生成一个独立的 `Story`，排到本人队尾。轮到它时才执行 `Story.Actions` 和可选 Lua，再按修士此时的状态判断选项。

**选择权属于本次遭遇。** `NpcSystemStory` 通过 `NpcStoryData` 管理本人的宿命池、劫缘池、`CurrentStory` 和 `PendingStories`。同一时刻来访的三位道友可共用定义，每次都有自己的 `EncounterId` 和 `StoryContext`。只有当前故事可发布 `StoryPrompt`。甲的选择可能改变乙可用的按钮，乙的到访事实仍然成立。

| 玩家或调用方做什么 | 后端如何处理 |
|---|---|
| 打开或恢复弹窗 | 读取已有记录，不再抽取或执行 Story。即使只有「迎战」也等待输入。 |
| 提交选项 | 拟增 `TryChooseOption`。确认是本局本人、本次仍待答、选项确属本次列表且条件仍成立。失效时不执行，按原遭遇重算可选项。 |
| 重入或连续点击 | 执行首个动作前将本次标为处理中。旧提交不得再次进入。成功后只结束这一条，避免误清选项刚触发的下一条。 |
| 收到另一条显示事件 | 当前处理中的故事保留。新实例进入队尾。原故事结束后处理最早的一条，战前准备持有对手期间暂缓推进。 |
| 退出本局 | 在原世界结束时清理当前故事、待处理队列、个人池及脚本引用，解除窗口监听。新局即使复用数值 ID，也不能接收上局的答复。 |

显示事件没有可用选项属于内容错误。报告故事 ID 和合并、过滤结果，不自动代选或挂起无按钮弹窗。首遇的「迎战」无条件，正常内容不会走到这里。

### 2. JSON 配置固定条件和动作，同 ID Lua 补充复杂逻辑

`GameDataMgr` 为叙事注册一个 [StoryDefineMgr](../../../Scripts/Game/Data/Mgr/StoryDefineMgr.cs)。它用[定义加载器](../../../Scripts/Core/Base/DefineMgrBase.cs)递归读取 `Data/Story` 下所有 `.json` 数组，按每个对象首字段 `Type` 将 `Story` 和 `Option` 登记到各自的索引。文件名不参与类型判断。全部读完后调用 `BuildMergedOptions`，先按故事正向声明，再按文件路径及数组顺序补入反向注入，去重并过滤无效引用。公共定义只存合并结果，不存某次显示或选择的状态。

狼妖首遇没有额外门槛，两个定义都在 [Tutorial/wolf.json](../../../Data/Story/Tutorial/wolf.json) 中，无需 Lua 文件。

```json
[
  {
    "Type": "Story",
    "ID": "tutorial_wolf",
    "IsHide": false,
    "Title": "遭遇狼妖",
    "Text": "山路拐弯处，一头灰狼正伏在路中。它抬起头，獠牙间凝着一缕灵气。",
    "OptionIds": ["tutorial_wolf_fight"]
  },
  {
    "Type": "Option",
    "ID": "tutorial_wolf_fight",
    "Text": "迎战",
    "Actions": [
      { "Action": "RequestBattle", "OpponentDefineId": "monster_wolf_0" }
    ]
  }
]
```

Story 和 Option 都可以直接配置 `Conditions` 与 `Actions`。例如，下面的示例选项要求机缘大于 10，确认后给本次修士的主功法增加 20 点进度。

```json
{
  "Type": "Option",
  "ID": "meditate",
  "Text": "静心参悟",
  "Conditions": [
    { "Condition": "NpcStatAbove", "StatId": "JiYuan", "Threshold": 10 }
  ],
  "Actions": [
    { "Action": "AddGongFaProgress", "Amount": 20 }
  ]
}
```

同一条定义可以同时使用两种写法。先逐项检查 JSON 条件，全部通过后再调用脚本条件。执行时按数组顺序结算 JSON 动作，随后调用脚本动作。条件缺省时通过。Story 可以没有动作，Option 至少提供一个 JSON 动作或 `Apply`。脚本存在时使用下列函数。

| 相对各自 JSON 所在目录的脚本位置 | 条件，只读，可省略 | 动作，可省略 |
|---|---|---|
| `Lua/<StoryId>.lua` | `CanTrigger(ctx)` | `Apply(ctx)` 在轮到该故事时调用，隐形事件立即执行 |
| `Lua/<OptionId>.lua` | `CanChoose(ctx)` | `Apply(ctx)` 在有效答复时调用 |

`AddGongFaProgress` 复用 [CultivationMgr.AddProgress](../../../Scripts/Game/Domain/Practice/CultivationMgr.cs) 的封顶、节点解锁和境界修为规则。需要按实际增加量决定后续奖励时，可把该动作写在 Lua 中，读取 `AddGongFaProgress(ctx, 20)` 的返回值并处理分支。若 JSON 已发放这笔进度，Lua 不应再发放一次。

两类文件都用 [LuaMgr.LoadScriptTable](../../../Scripts/Game/Domain/!Global/Lua/LuaMgr.cs) 加载。脚本顶层只定义函数和局部数据。按本次遭遇创建独立表，不用 `require` 缓存可变实例。条件函数省略时通过，声明后必须返回布尔值。检查返回值要区分缺少函数和已调用却没有返回，不能以 `CallLuaHook<bool>` 的默认值代替这两种语义。结束后释放本次表和函数引用。

### 3. 复用 TCA 的条件和动作调用

[APIMgr](../../../Scripts/Game/Domain/!Global/API/APIMgr.cs) 已按 `[APIFunc]` 反射登记签名与处理函数。[StoryBaseFunc](../../../Scripts/Game/Domain/!Global/API/Story/StoryBaseFunc.cs) 中已有增加特质、发行为卡、向劫缘池添加条目等世界动作。[TcaEffectMgr](../../../Scripts/Game/Domain/GamePlay/TcaEffect/TcaEffectMgr.cs) 服务于制卡拼装，不能直接拿来处理玩家选择。

| 职责 | 这条路径的做法 |
|---|---|
| 触发 T | 由抽取成功和玩家提交这两个时机执行对应动作。无需添加战斗卡牌触发器。 |
| 条件 C | JSON 逐项查询，Lua 可追加组合判断。用真实属性和 `Npc.HasTrait` 验收。查询不得改变游戏状态、随机流或待选项。 |
| 动作 A | JSON 动作和 Lua 包装都调用 `APIMgr.Execute`。条件和动作只登记一次。 |

JSON 中 `Condition` 或 `Action` 指定接口名，其他字段按签名中的参数名传值。`Result` 只做输出。`Scope.Npc` 接口省略 `int` 或 `SubjectId` 主体参数时使用本次修士，例如 `GiveTrait` 只需填 `TraitId`。

`StoryContext` 继承 `ContextBase`。每次 API 调用独立使用一个参数区，共享原修士、来源、遭遇标识、事件 ID、触发时刻和 `Rng` 引用。行为发起的故事另保留本次选中的行为卡实例 ID，选项提交时带上选项 ID。用单独的事实字段保留故事身份，避免 `AddToKarmaPool` 写入的目标 `StoryId` 覆盖原事件。`TriggerStory` 默认沿用主体和来源，嵌套触发使用同一随机序列。世界侧使用 `Npc`、`Global` 等合适的作用域。不要把 `StoryContext` 当成带有 `StageNpc` 和 `StageCard` 的 `APIContext`。

[Lua 包装生成器](../../../Scripts/Game/Domain/!Global/API/APIMgr.Export.cs) 将 `Result` 识别为输出，战斗请求使用 `Result:Bool`，功法进度使用 `Result:Int`。新接口按其规则生成到临时目录，对比后只同步相关模块。每个有返回值的处理函数都要显式写入本次结果，包含 false。JSON 和 Lua 连续调用多个 API 时，不得沿用上一调用的输出或可选实参。

`GameDataMgr.Initialize` 先读定义，随后才执行世界各管理器的 `Init`。因此加载 JSON 时只检查结构和引用，在 Lua 与 API 初始化后的 `StoryMgr.Begin` 校验 JSON 调用的接口类别、参数名称和类型，以及可选脚本的结构。检查不执行动作。避免在制卡工具或单独加载数据时启动世界。

### 4. 把狼妖交给战斗入口

[教程 6.1](../add-tutorial-cultivation/design.md#10-首次实战) 的战前准备由[当前培养实例](../../../Scripts/Game/Domain/Object/Train/Train.Combat.cs)接收。各轮培养独立持有对手，探索计次留在抽中时。

| 时机 | 谁处理 | 唯一写入 |
|---|---|---|
| 点「探索」并抽中 | 培养与劫缘池 | 移出新手条目，推进 4 个培养周，结算日常练功，所选卡使用次数加一。此时不创建对手。 |
| 点「迎战」 | 选项 JSON → 世界动作 `RequestBattle` | 找到原修士的培养实例，按 `OpponentDefineId` 指定的[灰狼模板](../../../Data/Npc/Monster.json) `monster_wolf_0` 装配对手。 |
| 点「开战」 | `Train.StartCombat` → `CombatMgr.ResolveCombat` | 核对培养轮次、对手和正式构筑，结算并录制，不再读取探索卡或扣周。 |

`Train.PrepareCombat` 接收对手模板，传回真实对手或拒绝原因。`RequestBattle` 提供 `Result:Bool` 供脚本读取。[OpenCombat](../../../../scripts/client/ui/exploration/ExplorationView.Combat.cs) 直接绑定该对手。`Train.CloseCombat` 只释放这一轮的原对手。

- **接收。** 战前准备返回真实对手后，选项完成，客户端转交输入。当前故事卸下按钮、保留原对手的关联，等待正式结果。整备往返继续使用同一临时对手，配装未通过时可以重试。
- **明确拒绝且无写入。** 保留原遭遇并显示原因。这里仅指战前准备尚未接收请求。空丹田时仍能遇狼，准备页接收后再发生的配装问题由准备页处理，不能因此恢复一份已消费的选择。
- **程序报错。** 原错误向外传，禁止转成普通拒绝或自动重跑。只允许对明确未接收、没有先前副作用的单次交接恢复选择，不承诺任意动作串都能回滚。

### 战果通知与后续故事

当前 `Story` 向 [EventMgr](../../../Scripts/Core/Systems/EventMgr.cs) 登记本人作用域内的 `Triggers`。单条只含事件名和目标故事 ID。排队中的故事不监听。故事中的 [TriggerEvent](../../../Scripts/Game/Domain/!Global/API/Story/StoryBaseFunc.cs) 同时通知本人和原有的全局监听者。

战斗提交成功、掉落已结算后，培养关闭原对手并将 `CombatResult` 交给原故事。按甲方胜、乙方胜、无胜方分别发布 `OnBattleVictory`、`OnBattleDefeat`、`OnBattleDraw`。监听只匹配这次交付的结果对象。广播完成后注销原故事，检查目标条件并将后续放进队尾。与普通即时隐形事件不同，扳机指定的隐形后续也要等到队首才执行。

配装失败不发通知，取消准备、注销和结束培养都释放关联。客户端回放不参与结算。正式狼妖没有配置扳机，继续使用已有战后提示，三种结果在 [StoryOptionTests.Triggers.cs](../../../Scripts/Tests/StoryOptionTests.Triggers.cs) 验收。

### 5. 谁能抽，什么时候扣周

[TrainMgr](../../../Scripts/Game/Domain/Object/Train/TrainMgr.cs) 按培养编号与修士编号登记每轮培养。新游戏选择[开局定义](../../../Data/TrainDefines.json) `opening`，由其起始周和首遇配置启动个人有限池。`default` 不注入狼妖。查询和提交使用本轮实例，与客户端正在查看谁无关。

[StoryMgr](../../../Scripts/Game/Domain/Story/StoryMgr.cs) 按修士查询其是否正在培养。培养中的修士只参与主动劫缘抽取，其他人继续周期检查。宿命按原时间线触发。有限池按本轮、本人记录已抽故事，结束时移除未抽中的首遇，保留后来追加的普通事件。

[Train.Explore](../../../Scripts/Game/Domain/Object/Train/Train.Exploration.cs) 接收行为卡实例 ID 和预期培养日期，复用 `BehaviorMgr.GetCard` 验持有与类型。核对空闲和日期，确认有候选后按配置的 `DurationWeeks = 4` 提交个人时间，逐周调用日常练功，选中卡实例的 `UsageCount` 只加一。无主功法也能探索。无可抽条目时不扣周，保留条件暂未满足的条目。新手池抽空不会自动补回。

大世界 `TryStartExplore` 仍走一周本格遭遇。培养期探索不调用 `WorldMgr.AdvanceWeek`、秒制 `UseCard` 或闭关运转。两者不共享地形命中率。

### 6. 界面和背包各自只执行一件事

[探索会话](../../../../scripts/client/exploration/ExplorationSession.cs) 提交当前快照和卡实例，成功后刷新培养日期。界面收到 `story.show` 时按本次身份读取最新待选内容，使用同一个窗口绘制标题、正文和选项。等待答复时阻断底层行程和再次出牌。重建窗口先查待选，退出时撤销监听。按钮只传选项身份，不能用「迎战」文案或故事 ID 硬编码开战。

`Behavior_explore` 作为局内卡沿用主动卡的普通支付与发动顺序。配表使用 `SizeShape = "3"`、`Keywords = ["Active", "Behavior"]`、`ManaCost = {"None": 3}`。独立的卡牌 Lua 依序调用以下两个已有动作。

```lua
Deploy(ctx, "Random", "Item", "Random")
Recall(ctx, "Self", "Any", self.m_Self)
```

不增加 `ScanCondition`，不按部署结果决定召回。[部署](../../../Scripts/Game/Domain/!Global/API/Stage/Action/StageReserveAction.cs)使用当前 SP 和可用落点，不能先借召回后腾出的 3 格。局内发动既不遇狼也不消耗培养时间。

## Risks / Trade-offs

| 风险 | 处理 |
|---|---|
| 选项只剩一个就被自动执行 | 用真实单选弹窗验证停留时请求数为零，连点后最多接收一次。 |
| 旧的金乌样例混有 `func`、复合参数和未实现动作 | [事件原稿](../../../Data/Story/Sun/sunpath_stories.json.draft)和[选项原稿](../../../Data/Story/Sun/sunpath_options.json.draft)保留在 Sun 目录，使用 `.json.draft` 后缀，递归加载只收 `.json`。 |
| Lua 函数是动态的，结构检查不能证明所有分支都能运行 | 用真实脚本和不同主体覆盖有效、失效、嵌套和错误路径。不要把未接入的世界查询当成恒真。 |
| 并行工作影响同一入口 | 交接双方核对原修士、探索卡 ID、对手模板、返回的对手及接收结果。动手前重读工作树差异，保留培养、回放和战斗方已提交或在做的修改。 |

## Migration Plan

1. 先接通 JSON、可选的同 ID 脚本和选择执行，用独立夹具验证，不依赖游戏窗口。用已有文件原地改造旧执行路径，不删除 C# 文件，不保留数据迁移分支。
2. 一起交付定义表和世界 API 包装，再接新手入池、培养耗时、人物格及地图弹窗。探索卡局内效果可以单独验收。
3. 与战斗方对接前仅证明选择能发出正确请求。正式验收以同一新局收到一次真实交接为准。若需撤回，按本变更的代码、配置和脚本一起恢复，保留其他工作。没有存档格式迁移。

现有 [add-tutorial-cultivation](../add-tutorial-cultivation/proposal.md) 已描述开局持卡、培养日期和非闭关收益，部分内容尚未归档。本变更在相应能力下追加探索场景，不覆盖它已有的修炼要求。同步规格时保留两个变更的场景，旧主规格中「没有修炼卡」的描述不能用来否定当前真实持卡。

同步时另核对[教程遭遇的过渡约束](../add-tutorial-cultivation/specs/tutorial-encounters/spec.md)。6.1 的固定遭遇、零探索耗周和战后计次仅供事件池接入前独立开发。本变更接替这三点，保留战前整备、战斗零额外耗时及真实结算规则。`tutorial-encounters` 尚未成为主规格。合并两个变更时只保留一份首遇规则，核对触发方式、计时和计次，防止后归档的临时流程覆盖正式入口。
