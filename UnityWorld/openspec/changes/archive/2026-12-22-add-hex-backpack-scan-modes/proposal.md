# 六边形战斗背包与主功法扫描

[设计与改动清单](design.md) · [实施与验收任务](tasks.md) · [三种扫描顺序](figures/scan-modes.svg) · [多格圆心](figures/chosen-center.svg) · [六向旋转](figures/six-rotations.svg) · [上下滑移](figures/directions.svg)

## Why

玩家换一门主功法，应当能改变同一套牌的起手、连招和补灵节奏。现在背包按方格算共边，按行决定出手和换轮，卡形、扫描、配装预览和战斗表现需要一起调整。

## What Changes

- **BREAKING** 战斗背包改用六边格。Shape 本体、扩展格和抓取格一起转，每次顺时针 60°，六次回到原位。占格数仍决定 SP，灵元费用独立计算。
- 出战主功法决定扫法。从上到下逐行扫，行内从左到右。从左到右逐列扫，列内从上到下。扩圈时整张主功法独占首批，随后围绕它标出的一格，逐圈顺时针扫，跳过已无有效格的空圈。副功法和战外修炼选择不改扫法。
- 每批从有效格中取 `X+Y` 最小者起扫，并列取 `X` 小者。按本轮实际访问顺序判定多格卡的末格。每批至多成功主动发动一次，保留不同轮长、轮首补灵频率和轮末待发结算时机。
- **BREAKING** 共边选卡、位移、入阵、免冻光环、召回和定向部署采用六向。保留随机部署。仅显式滑移另有「上、下」两条纵向窄带，随机滑移只抽能走的固定方向。灵元按六边格距找目标。
- 玩家配装、人物模板、制卡、TCA 工作台、提示和观战都读取同套几何与扫描规则。正式功法配置覆盖三种方式。

![单格主功法固定在中间时，三种扫描顺序和分批](figures/scan-modes.svg)

按图中 5×5 盘面，常速每批 10 Tick。向下和向右各 50 Tick 一轮，扩圈 40 Tick 一轮。被动功法独占首批时，这 10 Tick 仍会过去。图中的序号表示先后，同批各格在同一次逻辑结算中访问。

## Capabilities

### New Capabilities

以下目录已在活动变更中使用，尚未同步到主规格。本提案沿用原名，补充六边格相关行为。

- [`player-card-loadout`](specs/player-card-loadout/spec.md)　玩家拖放、六档朝向、备战区和扫描预览。
- [`card-definition-authoring`](specs/card-definition-authoring/spec.md)　制卡时预览 Shape，编辑功法的扫法与圆心。
- [`tca-card-property-assistance`](specs/tca-card-property-assistance/spec.md)　功法属性回填与手工制卡共用校验。

### Modified Capabilities

- [`combat-backpack`](specs/combat-backpack/spec.md)　六边格、真实占格、扩包、位移与部署。
- [`combat-backpack-scan`](specs/combat-backpack-scan/spec.md)　分批、起点、逐格执行、末格、引灵与独立轮次。
- [`combat-contest-scheduling`](specs/combat-contest-scheduling/spec.md)　异步扫描时的对拼、射击和轮末。
- [`combat-status-effects`](specs/combat-status-effects/spec.md)　冻结、光环、充能跨批。
- [`keyword-system`](specs/keyword-system/spec.md)　主词的成功提交、法宝续期与招式共用批次额度。
- [`card-target-domain`](specs/card-target-domain/spec.md)　方向域、按实例去重和位移选卡。
- [`combat-tca-catalog`](specs/combat-tca-catalog/spec.md)　六向参数、事件及 Lua 调用。
- [`npc-template-backpack`](specs/npc-template-backpack/spec.md)　模板装配、预检和实例隔离。
- [`character-template-editor`](specs/character-template-editor/spec.md)　模板重排、导出与试战。
- [`client-detail-tips`](specs/client-detail-tips/spec.md)　真实卡形与功法布局提示。
- [`battle-observer-session`](specs/battle-observer-session/spec.md)　每名角色的扫描状态快照。
- [`battle-observer-ui`](specs/battle-observer-ui/spec.md)　六边格命中、扫行、扫列与扩圈表现。
- [`battle-presentation-playback`](specs/battle-presentation-playback/spec.md)　卡面裁切、灵元轨迹与真实进度。
- [`battle-presentation-stream`](specs/battle-presentation-stream/spec.md)　保留事件发生时的实际朝向和占格，区分扫描批次与逻辑步。

## Impact

**形状已确认**　[横三格转向与三种异形](design.md#shape-options)按现有 8 个定义执行。横三格可以直接转到右下方，L3、Square4、L5 保留作者的坐标和权重。

核心涉及配置、NPC 装配、战斗副本和事件。Godot 涉及配装、模板、制卡、悬浮详情和观察器。同步调整 JSON、Lua、测试夹具、控制台及观察器检查。沿用现有 .NET 与 Godot 工程，不改变世界地图、修炼收益、卡牌预算或拼点胜负公式。

**验收前要处理的现状**　仓库 3 个 NPC 模板引用的主功法定义缺失，旧审计脚本仍检查旧字段。详见[设计文档中的数据核对和验证边界](design.md#data-check)。这些是本次改动前已经存在的问题。
