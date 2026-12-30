# 两侧各自持有 BackpackData，入场后共同运转

## Context

地标持有建筑背包，主卡决定背包形状与扫法。换修士时读取同一份建筑装配，换建筑主卡时在原地标上重新确定空间和扫法。动机与验收见 [提案](proposal.md) 和 [能力规格](specs/stage-backpack-composition/spec.md)。

| 现有基础 | 代码已负责的事 | 需要补的能力 |
| --- | --- | --- |
| [NpcBackpackData](../../../Scripts/Game/Domain/Object/Npc/Data/NpcBackpackData.cs) 与 [NpcSystemBackpack](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBackpack.cs) | 布局字段与道途、待装配伤口放在一起，由修士系统登记 | 将通用布局放进内层，修士专属状态留在外层 |
| [LandMark](../../../Scripts/Game/Domain/Object/LandMark/LandMark.cs) 与 [LandMarkMgr](../../../Scripts/Game/Domain/Object/LandMark/LandMarkMgr.cs) | 按实例 Id 登记、定位和移除地标 | 按地标实例管理建筑主卡、附件与摆位，跨活动保留装配 |
| [功法布局](../../../Scripts/Game/Data/Defines/Practice/CultivationDefine.cs) 与 [形状定义](../../../Scripts/Game/Data/Defines/ShapeDefine.cs) | 主功法引用背包形状和扫法，卡本体与背包分别按形状解析 | 让建筑装配按当前主卡取得同样的布局信息 |
| [StageBackpack.FromNpc](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpack.cs) 与 [BuildScanBatches](../../../Scripts/Game/Domain/Stage/StageBackpack/StageBackpackScan.cs) | 复制修士的装配和选牌，直接按主功法排格 | 在生成扫描表之前接入地标装配，按本场选出的主导背包排格 |

## Goals / Non-Goals

**本次实现**　支持一名修士使用一座已装配的建筑。两份世界装配各自存在，局内只有一个 `StageNpc`、一张 `StageBackpack` 和一份扫描进度。普通战斗、闭关继续沿用原有入场方式。

**玩法边界**　具体活动可以像 [PracticeStage](../../../Scripts/Game/Domain/Practice/PracticeStage.cs) 一样继承 `Stage`。使用条件、主导权判定、专属卡牌属性、耗时、产物和正式提交由具体活动负责。建筑装配界面与建筑装配的正式存档接入留给后续玩法。

**讨论例子**　把「宗门丹炉」代入地标、丹炉卡代入建筑主卡、火盘代入附件，就能解释原来的构想。这个例子只说明三者的关系。开发和验收均使用通用背包与测试卡。

## Decisions

### 1. 两个外层 Data 各自包含一份 BackpackData

```mermaid
flowchart TD
    N["Npc"] --> NS["NpcSystemBackpack"]
    L["LandMark"] --> LS["LandMarkSystemBackpack"]
    NS -->|"按 Npc.Id 管理"| ND["NpcBackpackData<br/>Path、PendingWounds"]
    LS -->|"按 LandMark.Id 管理"| LD["LandMarkBackpackData<br/>建筑专属装配信息"]
    ND -->|"包含"| A["BackpackData<br/>修士自己的实例"]
    LD -->|"包含"| B["BackpackData<br/>地标自己的实例"]
    A -->|"修士布局快照"| S["StageBackpack<br/>一张盘、一份格序、一套轮次"]
    B -->|"建筑布局快照"| S
    D["本场主导背包"] -->|"扫描中心与扫法"| S
    R["StageNpc"] -->|"修士的 MP、亲和与补灵"| S
```

这两条关系采用组合。建议两个外层 Data 都通过 `Layout` 成员持有一份 `BackpackData`，由各自的 System 随宿主创建、复制、更新和清理。共享的是类型和摆放算法，每个宿主独占自己的格子表、摆放条目和占格列表。通用数据随外层存在，无需单独分配背包实例 Id 或注册管理器。下文新增成员均为建议名。

| 层次 | 持有的数据与操作 |
| --- | --- |
| `BackpackData` | 收拢 `Width`、`Height`、`Cells`、`MainOrigin`、`Center`、`PlacedCards`，提供当前主卡与扫法的统一读取。有效格、主卡占格等由布局派生。每条摆放记录含卡实例 Id、中心、朝向和实际占格 |
| `NpcBackpackData` | 持有 `Layout`，保留 `Path`、`PendingWounds`。修士侧的持卡、上场、候补、装备与主功法选择仍由 [NpcCardData](../../../Scripts/Game/Domain/Object/Npc/Data/NpcCardData.cs) 管理 |
| `LandMarkBackpackData` | 持有独立的 `Layout`，关联该地标装入的主卡和附件。位置和朝向统一从内层摆放读取。由新增的 `LandMarkSystemBackpack` 按地标实例管理 |
| `StageBackpack` | 读取两份内层布局快照以及相应的局内卡，持有合盘后的占格、来源索引、格上灵元、扫描进度和轮次 |

**主卡身份只从一处写入。** 修士仍通过 `NpcCardData.MainGongFaCardId` 和 `MainGongFaLevel` 选择主功法，地标在自己的装配中指定建筑主卡。两侧 System 解析各自主卡，将主卡实例 Id 与扫法作为当前布局的只读结果提供给共用逻辑。切换主卡或读档时重新解析，从而避免两处独立维护主卡选择和扫法配置。卡本体用 `SizeShape`，背包轮廓与扫法由主卡提供。

**通用规则只写一份。** 从 [NpcSystemBackpack](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBackpack.cs) 和 [NPC 装配校验](../../../Scripts/Game/Domain/!Global/Validation/NpcBackpackValidation.cs) 提取只需要布局和卡形的计算，复用 `BackpackCoordinates` 完成旋转、定位和占格。双方调用相同的越界、重叠与完整放置判断。修士侧另管主功法资格、SP、装备、本命物和伤口，建筑侧另管主卡与附件装配。共用逻辑接收已解析的布局和摆放，避免要求地标提供 NPC 持卡表、道途或功法定义。

换主卡时先在内层布局副本中重算有效格、中心和摆放。确认主卡及其余卡能按提交的位置完整放下，再由对应 System 一起提交主卡选择与布局。比如某座建筑从 16 格逐行换成 19 格扩圈，能放下的附件沿用原局部摆位。该地标的身份和其他宿主的装配均不受影响。

**现有 NPC 读写随字段调整。** [NpcBackpackData.Clone](../../../Scripts/Game/Domain/Object/Npc/Data/NpcBackpackData.cs) 和地标侧复制都要深复制内层，包含摆放记录与实际占格列表。现有 [SaveJson](../../../Scripts/Game/Save/SaveJson.cs) 直接检查修士摆放字段，调整为要求外层布局与内层摆放表完整，派生占格在 [RestorePlacements](../../../Scripts/Game/Save/SaveMgr.Actors.cs) 中按中心、朝向和原包基准重建。现有 [地标存档](../../../Scripts/Game/Save/SaveModel.cs) 只含地标 Id、定义 ID 和有效状态。本次地标装配验收同一世界内跨活动复用，建筑正式落盘留给后续玩法。

### 2. 先取得两份快照，再拼成局内盘

1. **取装配。** 建议用 `StageBackpackComposition` 传入地标实例、两包相对位置与朝向、主导侧，沿 `InitializeStage → InitParticipants → CreateFromValidatedNpc → FromNpc` 进入建盘流程。修士和地标分别从外层 Data 取得独立的 `Layout` 快照。修士侧沿用 `GetStageCardSnapshot`，建筑侧按地标装配读取主卡和附件。每张卡只创建一个 `StageCard`，场内只有一名修士。
2. **对齐坐标。** 两侧主卡分别对齐各自背包的局部原点。按 [形状目录](../add-backpack-shape-catalog/specs/backpack-shape-catalog/spec.md) 的实际 `Cells` 解析有效空间，主卡本体引用 Card 形状，建筑轮廓引用 Backpack 形状。建筑主卡、附件和轮廓按同一六档朝向旋转，投影到修士包的六边格坐标系。复用 [BackpackCoordinates](../../../Scripts/Game/Data/Defines/BackpackDefine.cs) 的旋转、转换与六邻计算。
3. **判断接壤。** 拼接算法输入为两份 `BackpackData` 快照及相对摆法。两侧实际有效格有一条共边即可。合盘沿用原包坐标基准，保留已有本命物及装备格。向上或向左扩展时同步平移 `MainOrigin`、两侧中心、卡位和占格。未接壤或卡位冲突沿用入场失败结果。第一版用共边布局验收。
4. **统一执行。** [StageNpc](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpc.cs) 的修士查询仍通过 `NpcBackpackData` 外层读取本场数据，外层的 `Layout` 指向本场合盘结果。`StageBackpack` 的空间操作只读写这一份局内布局。在 `InitDeck` 前将建筑卡快照加入局内在场列表，修士的候补仍按原选牌处理。现有 [StageCard.Owner](../../../Scripts/Game/Domain/Stage/StageCard/StageCard.cs) 用于局内施术、查场景与取背包，可以指向同一名操作修士。建筑卡附属数据随建筑侧复制，[装备快照](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcEquipmentFunc.cs) 目前只遍历修士持卡，应从地标装配取得建筑侧的卡牌快照。

**卡从哪里来、现在在哪里，分别查询。** 两侧来源用「修士或地标＋对应实例 Id」表达。建议用 `GetCellSource` 查格子所属背包，配合 `GetCardCells` 判断卡当前覆盖的区域。另按卡实例 Id 记录入场来源。修士的卡被推入建筑背包后，查落点得到地标，查入场来源仍得到修士。

[CollectSettlement](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcSettlement.cs) 目前会汇总初始消耗卡，[PrepareBackpacks](../../../Scripts/Game/Domain/Stage/StageSettlement.cs) 随后用修士持卡核对。合盘时按入场来源区分消耗，建筑侧变化按地标交给玩法，修士清单只收本人的卡。局内移动和试运行结束都不改写两份世界装配。

### 3. 两张主卡各管一个包，全盘只选一方主导

玩法在本场选择修士背包或建筑背包。框架直接使用选择结果，主导方的决定条件由调用方掌握。

`BuildScanBatches` 的共用排格逻辑读取合盘的有效格与原包基准，再读取主导包的扫法、投影后的中心和主卡本体格。两个背包各自的形状在选择主导之前已经确定。

- 逐行、逐列按合盘后的实际行列访问。直扫没有额外的本体批。
- 扩圈沿用「本体首批」规则。修士主导就先扫整张主功法，建筑主导就先扫整张建筑主卡，再围绕所选中心逐圈访问剩余有效格。只改圆心会让原主功法仍抢占首批。
- `MainGongFaCardId`、`MainCardId`、`IsMainCard` 保留修士主功法含义。[五行轮转功监听](../../../Data/Card/Lua/Ling_WuXinLunZhuan.lua) 和修士收尾依赖这层身份。建筑主卡由地标装配识别，切换主导只影响全盘格序。

### 4. 跨接缝位移，按修士的规则供灵

共边查询和 `TrySlide` 读取合成后的有效格。成功后由 `Occupy` 根据 `ScanOrder` 更新卡的末格与可触发轮次。跨界时沿用同一实例的蓄灵、监听和位移事件。

```text
格序示例     功   推   甲  │ 空   主   乙
轴坐标 q      0    1    2  │  3    4    5      r 均为 0
修士扩圈      1    2    3  │  4    5    6      数字为访问批次
建筑扩圈      5    4    3  │  2    1    2
```

「功」为主功法，「主」为建筑主卡。两场都在扫到「推」时让单格卡甲向右滑移，甲从 `q=2` 进入 `q=3`。修士主导时第 2 批移动，第 4 批才扫落点。建筑主导时第 4 批移动，落点在第 2 批已经扫过。此时不补扫，甲在原位经历的第 3 批仍然算数。

每轮只走一次 [BeginBackpackRound](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcRoundFunc.cs) 和 [DoManaDraw](../../../Scripts/Game/Domain/Stage/StageNpc/StageNpcManaFunc.cs)。修士的 `ManaDrawCost` 决定计划量，空格和 MP 限制实际落格数。沿用现有整盘空格与分灵候选。各卡照常按自身费用蓄灵。换扫法可能改变换轮间隔，补灵参数仍来自同一修士。

## Risks / Trade-offs

- **转动一张卡连带改变另一侧布局** → 核对两侧内层实例和快照的集合相互独立，尤其是每条摆放里的占格列表。
- **换修士后读到另一套装配** → 用地标实例 Id 查装配。分别核对同一建筑换人使用和同类建筑独立装配。
- **局内执行者被误当成世界持有者** → 对照一张跨界卡和一张建筑消耗卡，核对当前落点、入场来源与结算清单三者的区别。
- **共边正确但滑移走偏** → 六边格错行以原包为基准，向上拼接后复核斜向路径和两个中心的相对距离。
- **两份装配触发两次轮首** → [StageScan](../../../Scripts/Game/Domain/Stage/StageScan.cs) 只调度一名修士，核对轮首事件、实际补灵量和 MP 扣费。
