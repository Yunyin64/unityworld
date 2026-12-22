# 战斗背包改动清单与规则图解

[提案](proposal.md) · [扫描顺序](#scan) · [卡形与坐标](#shape) · [六向与上下](#directions) · [改动位置](#modules) · [功法分配与数据问题](#data-check) · [验收任务](tasks.md)

## Context

本次核对以 `11f3767` 的工作区为准。下文是实施前设计。图里的访问顺序、批次和时间是按规则推演的预期值。

| 评审状态 | 具体内容 |
| --- | --- |
| 已确认 | 六边格与六档旋转。扫法属于出战主功法。逐列从上到下。每批先比 X+Y，再比 X，均取小。多格功法先整张独扫，再绕指定格顺时针扩圈，没有剩余有效格的圈跳过 |
| 已确认 | 共边、光环、召回、定向部署和随机滑移用六个固定邻向。部署另有随机。只有显式滑移可以指定上、下，同层两条路都能走时取 X 小的 |
| 本提案给出的方案 | 保留现有逻辑宽高与固定格约束，用错行绘制六边格。新字段命名、内部坐标换算、预览方式、35 份功法的具体分配均为实施建议 |
| 2026-12-21 确认 | [三种异形](#shape-options)保留原坐标和权重，斜三格由横三格转出。模板缺功法和旧审计脚本报错已在第 1 节单列 |

**最关键的改动是拆开三件事。** 盘面决定哪些格相邻。出战主功法决定一轮如何访问这些格。战斗时钟决定哪一批何时结算。玩家转动一张卡，会改变它的末格和相邻对象。只换扫法，则可以保留同样的占格，改变连招先后。

现行 [CombatNpc.ScanRow](../../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpc.cs#L187) 逐列访问当前行，[战斗背包构造](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpack.cs) 把本体按 Y、X 排序，[末格判断](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpackData.cs) 直接取列表末尾。[场景调度](../../../../Scripts/Game/Domain/Combat/CombatScene/CombatSceneFunc.cs) 与[背包时钟](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpackScan.cs) 都以高度判轮末。所以仅替换遍历循环，会留下提前发动、跨线补扫和轮末错位三种问题。

## Goals / Non-Goals

- 让配装预览、模板预检、NPC 装配、战斗、观战和重开对同一张牌给出相同的实际格、圆心、朝向与扫描先后。保留核心独立于 Godot 的边界。
- 本次改变战斗盘每一格的几何、卡形和扫法。原主包仍沿用功法的逻辑宽高。5×5 仍有 25 格，本命物可以扩出不规则边界。本次不额外开放任意缺格的主包编辑器。
- 沿用既有草稿提交、持有关系、装备绑定、战后伤口、SP 与费用、主词生命周期、对拼胜负和随机源。保留主功法固定占格、普通副功法可自由摆放的区别。现有可旋转对象变为六档，不给锁定的卡开放战中旋转。
- 出战前确定扫法，战中没有自由切换开关。三种扫法不强制等时。练功选择、周行动、世界地图、其他背包玩法均不变。

## Decisions

<a id="scan"></a>

### 1. 一批给一次机会，一轮按实际批数计时

每名角色从自己的出战主功法读扫法。一个批次是该角色的一行、一列、功法本体或一圈。达到基准间隔才逐格结算这批，**一批至多成功主动发动一次**。被动响应不占名额。常速默认每批 10 Tick，局内进度、充能余量及加减速仍按原规则结算。

| 主功法扫法 | 批次怎么排 | 同批怎么走 |
| --- | --- | --- |
| 从上到下 | 逻辑 Y 从小到大 | 同行从左到右 |
| 从左到右 | 逻辑 X 从小到大 | 同列从上到下，按逻辑列包含错开的格子 |
| 从功法格扩圈 | 首批扫整张功法，此后按唯一圆心的六边格距由近到远 | 每圈取起点后按画面顺时针走，走完剩余有效格 |

**每批先找起点。** 只看这一批将要访问的实际格，按合成盘内部坐标取 `(X+Y, X)` 字典序最小的一个。行列天然从最左、最上开始。圈内只有第一格按此规则选，其余绕圆心走。距离、角度和坐标和各有用途，不能互换。比如第二圈的 (0,1) 与 (1,0) 都得 1，先取 (0,1)。

![同盘三种扫法。颜色表示批次，序号表示整轮访问顺序](figures/scan-modes.svg)

**同一手牌换扫法。** 假定图中 A 放 (1,2)，B 放 (2,1)，都为单格主动牌、满灵、合法且没有其他竞争。向下扫，B 在 20 Tick、A 在 30 Tick 发动。向右扫，A 在 20 Tick、B 在 30 Tick 发动。扩圈时，B 和 A 的全轮序号为 3 和 7，均在 20 Tick 的第一圈。B 成功就占掉 A 的名额。如果把 A 向左挪一格，扩圈时它进入下一批，可以接在 B 之后。

**轮次差异按原机制兑现。** 同图两种直扫常速每轮 50 Tick，扩圈每轮 40 Tick。在持续至第 200 Tick 且无干扰的例子中，两者各完成 4、5 轮。两边都执行 20 批。被动单格功法如果每次独占扩圈首批，普通牌只有 15 批可以竞争。到各自轮首才按计划量、空位、软尘和 MP 实际补灵，开场各另有一次。不能用轮数直接推算实际获得的灵元。轮末强制结算、按轮持续状态、法宝续期和本轮蓄力也会受到轮长影响。

### 2. 多格功法采用指定圆心

已选图 B。主功法可以占多格。**本体是首批，圆心是本体里标出的一个格。** 两格、折角形或不对称形状不从外接框猜圆心。全部本体只检查一次真实末格。被动功法也占用首批时间。其余批次排除本体所有格，按离圆心的六边格距分圈。

![横三格主功法整张首扫，中格为圆心。第一圈只剩四格](figures/chosen-center.svg)

- 以图为例，本体占 (1,2)、(2,2)、(3,2)，中格为圆心。四批格数是 3、4、12、6。首批 10 Tick，剩余第一圈 20 Tick，功法两端外侧的 (0,2)、(4,2) 到 30 Tick 才扫到。
- 如果本体连第一圈六格都占满，第一圈没有剩余有效格，直接跳过。10 Tick 扫七格本体，20 Tick 扫第二圈。**无有效格和有效格上没卡是两回事。** 后一种情况仍然要访问，可能分灵或清尘。
- 同一圈即使被边界截成数段，也只占一批。无效格不挡圈、不转成最短寻路。某一圈扫完后才到下一圈。几何圈号和执行批号分开记录。
- 逐行、逐列没有额外的本体批。多格功法与其他卡一样，按实际末格竞争该批额度。

### 3. 从空间算出格序，再用格序判定末格

建议在战斗开始时，按最终有效格生成每批的有序坐标和每个坐标的反向索引。配装与模板预览复用这一步，输入变了才重算。角色当前进度、已访问位置和本轮越线记录只属于战斗副本。预先排卡名会在位移、部署、伤口入场后失效，故这里只排格。

| 执行点 | 依据 | 反例 |
| --- | --- | --- |
| 逐格访问 | 先推进游标，再清尘或分灵，再读取此刻占用它的卡 | 清尘监听原格补入的灵元，本次不能再分配 |
| 判断末格 | 取卡当前全部占格中全轮序号最大的格。存储格序仍可按 Y、X 稳定排列 | 横牌 (0,2)、(1,2) 在直扫时末格是 (1,2)，在扩圈时是 (0,2) |
| 位移与部署 | 比较全部新占格与已访问游标，包含当前格。任何一格已过，本次摆放不能补扫。后续移到全未扫位置时按现有规则重查 | 覆盖当前圈第 2 和 5 格，位移时已扫第 4 格，不能在第 5 格补发 |
| 额度已用 | 仍分灵、清尘、解冻、到期。失败保留蓄灵。成功先交资源与额度，再走主词与使用事件 | 已激活法宝后扫且额度被占，到期关闭旧激活，保留下一份蓄灵 |
| 同 Tick 多批 | 到期的每人各扫一批。先配旧待发，再处理射击、后招交接，再按各自末批强制收尾、结伤、派发轮末和新轮首 | A 一次充能够两批，B 够一批。先结算双方第一批，战斗继续时才执行 A 的第二批 |

以下按无额外速度效果或充能计算。第 40 Tick 的 5×5 例子中，扩圈方换轮，逐列方还有第 5 列。对手未到扫描时刻时，已有待发仍可参与配对。任何一次已完成的配对或直击都不能在换轮时重复。轮首仍先发 `OnRoundStart`，再做状态回调和基础补灵。一个逻辑 Tick 可以涵盖多个扫描批次，一个 Tick 仍只有一份观察终态。

<a id="shape"></a>

### 4. 六边格的坐标和 Shape

**盘面仍有行、列和公开锚点。** 内部 `BackpackCell` 的 (0,0) 是最终外接框左上，可能是无效格。X 向右，Y 向下。上场公开 `BackpackPosition` 从 (1,1) 起。外沿备战、拼接候选和形状扩展可出现零或负值，不经过拒绝非正坐标的上场入口。锚点继续取摆放后本体外接框左上角，空角也能当锚点。选卡、碰撞、装备生效与圆心只能认真实格。

**推荐实现。** 沿用 [BackpackCoordinates](../../../../Scripts/Game/Data/Defines/BackpackDefine.cs) 集中处理格间换算。盘面保存行列，形状局部计算和方向平移使用整数轴坐标。世界已有 [TileId](../../../../Scripts/Game/Domain/Object/Tile/Data/TileId.cs) 的六邻与格距公式可参考。背包不引入世界地块身份或探索地图的纵向压缩。直接把平面旋转后的像素坐标取整，会在奇偶行和负坐标处改变占格。

**坐标输入约定。** 提案保留 `ShapeDefine.Cells` 与 `ExpansionCells` 的两分量表达。形状文件内用局部两轴步数，第一轴向右，第二轴向右下。它们与背包最终的逻辑列、行要在放置时换算。例子中同一张沿右下的两格牌，起格为内部 (1,0) 时第二格是 (1,1)，起格改为 (1,1) 时第二格是 (2,2)。两次共边关系相同。存档和模板中的摆放位置仍是行列锚点，不用屏幕位置反推原形。

| 操作 | 算法与约束 |
| --- | --- |
| 行列转换 | 先减去原主包在合成盘上的 `MainOrigin` 得 `u,v`。取 `q = u − floor(v/2)`，`r = v`。逆变换得 `u = q + floor(r/2)`，`v = r`，再加回原点。负奇数取向下整除 |
| 真实距离 | 两格轴差为 `dq,dr` 时，格距取 `max(abs(dq), abs(dr), abs(dq+dr))`。圈号用圆心到格子的距离，引灵用灵元到目标最近本体格的距离。两者都不使用起点的加法排序 |
| 旋转 | 以抓取格为原点，局部轴差每右转一次从 `(q,r)` 变成 `(−r,q+r)`。对本体、扩展、抓取标识执行同一变换。用目标行奇偶投回行列，最后仅按本体求公开锚点。六次复原，禁止扩展区单独归零 |
| 锚点反解 | 从已知锚点放置时先对齐本体最小行，再按落点行的奇偶关系投影每一格，平移至本体最小列对齐锚点。抓取时直接用被抓格与指针格的轴差，求出整牌和新锚点 |
| 向上扩包 | 先在原主包坐标中求原包、本命物和扩展格的并集，再一次平移到合成外框。以原主包起始行定错行基准。向上增加奇数行后也不能翻转原主包斜邻。屏幕平移、丹田居中或镜像观看不改变核心坐标 |
| 顺时针 | 对每个非空外圈，在完整六边环上取顺时针边序，滤掉无效格和已扫本体，再将首格旋到序列开头。也可用等价的整数环序排序，避免依赖浮点角度、集合枚举或屏幕比例 |

![抓取格固定时，三格本体与三个扩展格顺时针旋转的六个方向](figures/six-rotations.svg)

图中金格也属于本体。一张本体 3 格、扩展 3 格的牌，转完仍只计 3 SP。扩展区重叠只计一份空间。能贴在本命物扩展区外沿的备战卡，不能据此把该扩展区当成新本命物的原主包。

<a id="directions"></a>

### 5. 六个方向与上、下各用在哪里

![六向邻格，以及显式上滑遇到两条路和左侧被堵的走法](figures/directions.svg)

| 操作 | 固定六向 | 显式上、下 | 随机或其他范围 |
| --- | --- | --- | --- |
| 滑移 | 沿所选轴走到底 | 沿出发中线逐层选路 | 只在能走第一步的固定方向中等概率抽，每方向一票 |
| 共边选卡、计数、邻卡使用、入阵、免冻光环 | 左、左上、右上、右、右下、左下 | 不提供 | 原本支持的任意共边、全场、关键词等仍保留。按实例去重 |
| 召回 | 当下指定侧共边牌 | 不提供 | 自身、事件来源、随机场上卡按原有资格筛选 |
| 部署 | 沿六向找最近整牌落点 | 不提供 | 保留随机落点，先挑能放的候补卡，再选锚点 |
| 扫描、拖动旋转 | 扫描由主功法决定，拖动每次右转 60° | 扫描方向和滑移参数分开 | 不引入随机扫法 |

**固定滑移遇阻停，部署可以找更远的空位。** 六向部署可将参照牌和候选牌旋到“向右”的局部轴。保留方向侧约束及至少一条平行格线重叠，以整牌在该方向上的最近合法间隔选位。左右沿用已有同距离从上到下的确定顺序，斜向在对应局部格线中同样比较。随机部署去重合法锚点，不按触边数或方向重复加权。

**方向值建议。** 现有 `Left`、`Right` 继续表示左右固定方向，四个斜向拟用 `UpLeft`、`UpRight`、`DownLeft`、`DownRight`。既有 `Up`、`Down` 用于显式滑移，`Random` 按具体动作的候选集合解释。同一个动作的目标范围与滑移方向必须分开配置。例如先选右下共边的法术，再让它向上滑，两个参数可以同时成立。

**上滑与下滑都有一条固定中线。** 对原位置使用轴差平移。跨过奇数层，整张牌仅有偏左半格、偏右半格两种候选。偶数层必须回到原中线。两处都能放选 X 较小的，只有一处能放选它，两处都不能放就停止。每次只从原摆放推候选，不能以刚到的左邻重新开一条中线。多格牌所有本体格用同一个平移量。沿途普通灵元不变，终点普通灵元让位，滑移允许软尘在牌下保留。部署、入场的资源清除沿用各自规则。

例子取内部 (2,0) 的单格牌向下。若前两层畅通，经过 (1,1) 到 (2,2)。若 (1,1) 阻塞，经过 (2,1) 回到 (2,2)。若 (2,2) 阻塞，停在第一层。现有[流动](../../../../Data/Card/Lua/card_shui_displace.lua)保留 `TargetRandom` 与 `Down`，随机的是符合条件的敌卡，实际路径无须再抽签。

<a id="modules"></a>

### 6. 改动位置与分工

下面按写入、读取和验证顺序列出入口。表中代码链接指向核对时的文件。**拟新增的名字**仅用于本提案，具体实现沿用现有文件与对象生命周期。

| 数据放在哪里 | 需要表达什么 | 选择理由 |
| --- | --- | --- |
| [CultivationDefine](../../../../Scripts/Game/Data/Defines/Practice/CultivationDefine.cs) | 拟增 `ScanMode`，类型拟为 `BackpackScanMode`。取值拟为 `TopDown`、`LeftToRight`、`Outward`。定义显式填写，缺失或未知报出 ID | 同门功法跨等级共用扫法，不让玩家模板、战斗案例、修炼选择各写一份 |
| [BackpackLevelDefine](../../../../Scripts/Game/Data/Defines/BackpackDefine.cs) | 拟增 `ScanCenter`，类型为可空的 `BackpackCell`，以原主包内部坐标记录。单格扩圈唯一确定，多格扩圈每级须明确属于 `MainCardCells` 的一格 | 不同等级占位可变。多个同 Shape 功法可以选不同圆心 |
| [NpcBackpackData](../../../../Scripts/Game/Domain/Object/Npc/Data/NpcBackpackData.cs) | 扫法直接读出战主功法的 `CultivationDefine.ScanMode`。背包不保存功法布局。需要合成盘圆心时，取该级的 `ScanCenter` 加上 `MainOrigin` | 原包圆心 (3,1) 向右、向下各平移一格后，合成盘圆心为 (4,2) |
| [CombatBackpack](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpack.cs) | 本场保存只读的批次表和反查索引，以及本方批号、已访问序位、轮次与进度。拟增只读 `BatchIndex`、`BatchCount`、`ScanBatches` | 真实末格和移动越线比较可复用同一序位。批号从 0 起，界面从 1 起 |
| [BattleContracts](../../../../../scripts/client/battle/BattleContracts.cs) | 值快照交付合成有效格、错行基准、本体、圆心、扫法、批次表、当前批号与间隔。批次应含实际行号、列号或圈号及有序格。卡的六档朝向随快照和表现事件传递 | 圆心和光效随实例走。多次刷新和重开不执行玩法。静态表可按布局共用只读副本 |

#### 核心与内容

| 板块 | 代码核对点 | 需要一起处理的行为 |
| --- | --- | --- |
| 几何与定义 | [BackpackDefine](../../../../Scripts/Game/Data/Defines/BackpackDefine.cs)、[EnumTypes](../../../../Scripts/Game/Data/Enum/EnumTypes.cs)、[ShapeDefine](../../../../Scripts/Game/Data/Defines/ShapeDefine.cs)、[CardDefine](../../../../Scripts/Game/Data/Defines/CardDefine.cs)、[CardBaseData](../../../../Scripts/Game/Domain/Object/Card/Data/CardBaseData.cs) | 替换外接框直角旋转与普通向量相加。校验本体非空、局部格不重复、扩展可负且不与本体重复，按实际占格计数。未定价形状仍可用于布局 |
| 装配与合成 | [NpcSystemBackpack](../../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBackpack.cs)、[NpcBackpackValidation](../../../../Scripts/Game/Domain/!Global/Validation/NpcBackpackValidation.cs)、[NpcSystemCard](../../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemCard.cs) | 检查 `CellsFromPosition`、`JoinVitalItem`、`ComposeSpace`、`SetPosition`、`CheckFixedCards`、`SaveDraft`。共边从四邻改六邻。主包拼接、最终盘备战、出战 SP、固定、常驻、装备格及父装备绑定分别校验 |
| 角色与模板 | [NpcDefine](../../../../Scripts/Game/Data/Defines/NpcDefine.cs)、[NpcMgr](../../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs)、[NpcCardData](../../../../Scripts/Game/Domain/Object/Npc/Data/NpcCardData.cs) | `ResolveTemplateSpace` 与 `SelectMainGongFa` 都能建立同一份扫法与圆心。`AssembleTemplateBackpack` 的四档上限要改。避免只在真人玩家出战时生效 |
| 战斗时钟 | [CombatBackpackScan](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpackScan.cs)、[CombatScene](../../../../Scripts/Game/Domain/Combat/CombatScene/CombatScene.cs)、[CombatSceneFunc](../../../../Scripts/Game/Domain/Combat/CombatScene/CombatSceneFunc.cs)、[CombatSceneLog](../../../../Scripts/Game/Domain/Combat/CombatScene/CombatSceneLog.cs) | `TryTakeRow`、`AdvanceTick`、`FinishRow` 与 `ScanReadyRows`、`FinishScanRows` 共用批次进度和最后一批判断。保留已有调用入口与基准间隔，禁止一个按批数、另一个按高度换轮。日志能区分角色、轮、批、圈或行列 |
| 逐格与费用 | [CombatNpc](../../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpc.cs)、[CombatCardScan](../../../../Scripts/Game/Domain/Combat/CombatCard/CombatCardScan.cs)、[CombatCard](../../../../Scripts/Game/Domain/Combat/CombatCard/CombatCard.cs)、[主词脚本](../../../../Data/LuaScripts/Keywords/) | `ScanRow` 使用本批格序，`ResolveScanEnd` 继续判断资格、成功提交和失败处理。保留 `CanCommitScan`、`OnScanCommitted`、`OnScanEnd` 与 `OnUse` 先后。不能将自定义 Main 限死为法术和招式 |
| 灵元、软尘与轮首 | [CombatBackpackManaFunc](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpackManaFunc.cs)、[CombatNpcManaFunc](../../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpcManaFunc.cs)、[CombatNpcRoundFunc](../../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpcRoundFunc.cs) | `ManaTargetDistance` 使用最近本体六边格距。指定色优先，再比距离、最大 Y 降序、最小 X 升序、实例 Id。保留随机补灵的稳定候选序、扣 MP、软尘及耗灵伤。维持候选列表的稳定排序，使相同种子的差异可解释 |
| 位移、部署与伤口 | [CombatBackpackFunc](../../../../Scripts/Game/Domain/Combat/CombatBackpack/CombatBackpackFunc.cs)、[CombatNpcCardFunc](../../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpcCardFunc.cs)、[CombatResult](../../../../Scripts/Game/Domain/Combat/CombatResult.cs) | 除滑移外，查 `FindPlacement`、`InsertAt`、`FindPlacementAnchors`、`TryInsertDeployed`、`RemoveCard`。外接宽高不足以证明能放。伤口仍先找纯空位，再允许资源让位。战后按相对原主包位置回填，不能沿用偏移前的绝对坐标 |
| 选卡、位移事件、光环 | [Enum_Combat](../../../../Scripts/Game/Domain/Combat/Enum_Combat.cs)、[APIDomainFunc](../../../../Scripts/Game/Domain/!Global/API/APIDomainFunc.cs)、[CombatBaseCondition](../../../../Scripts/Game/Domain/!Global/API/Combat/Condition/CombatBaseCondition.cs)、[免冻光环](../../../../Scripts/Game/Domain/!Global/API/Combat/Aura/CombatBaseAura.cs)、[CombatCardData](../../../../Scripts/Game/Domain/Combat/CombatCard/CombatCardData.cs)、[APIContext](../../../../Scripts/Game/Domain/!Global/API/APIContext.cs) | 核对方向注册、免冻白名单、任意共边去重、成功使用与入阵。当前 `WasCardMovedIntoSide` 用新格加锚点差倒推旧格，跨错行会失真。位移提交时保留新旧两组真实格，原有锚点与方向仍可供 Lua 读 |
| TCA 与 Lua | [CombatBaseAction](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatBaseAction.cs)、[CombatReserveAction](../../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatReserveAction.cs)、[导出入口](../../../../Scripts/Game/Domain/!Global/API/APIMgr.Export.cs)、[TCA 预算](../../../../Scripts/Game/Domain/GamePlay/TcaEffect/TcaEffectMgr.Budget.cs) | `SlideCard`、`Deploy`、`Recall` 分别校验用途，保留随机、指定、条件选区。同步参数标签、评分与倍率。方位与关键词过滤照常组合，不给未完工条目加运行时过滤 |

#### 玩家、编辑器与战斗表现

| 板块 | 代码核对点 | 需要一起处理的行为 |
| --- | --- | --- |
| 共用投影 | [拖动预览](../../../../../scripts/client/ui/BackpackDragPreview.cs)、[玩家格盘](../../../../../scripts/client/ui/loadout/PlayerLoadoutGrid.cs)、[模板格盘](../../../../../scripts/client/ui/templates/TemplateBackpackView.cs)、[观战格盘](../../../../../scripts/client/ui/ObserverBackpackView.cs) | 三个格盘共用同一套背包格心、六角顶点、逆向命中与边界归属。替换方格除法取整、矩形命中、四边描线和 `π/2` 旋转。可借鉴[地图投影](../../../../../scripts/client/exploration/ExplorationHexProjection.cs)的逆变换方法，地图朝向和压缩比例不直接套用 |
| 玩家配装 | [PlayerLoadoutView](../../../../../scripts/client/ui/loadout/PlayerLoadoutView.cs)、[PlayerLoadoutEditing](../../../../../scripts/client/ui/loadout/PlayerLoadoutEditing.cs)、[PlayerCardLoadout](../../../../../scripts/client/ui/loadout/PlayerCardLoadout.cs) | 丹田是显示定位，不能替代扩圈圆心。检查持有栏相对形状、备战区、丹田偏移、候选拼接、武修自动排招、固定卡、撤销与保存。预览不登记正式新卡。提交失败不污染已保存布局 |
| 人物模板 | [TemplateDraft](../../../../../scripts/client/templates/TemplateDraft.cs)、[TemplateDocumentConverter](../../../../../scripts/client/templates/TemplateDocumentConverter.cs)、[TemplateEditorValidator](../../../../../scripts/client/templates/TemplateEditorValidator.cs)、[TemplateTrialService](../../../../../scripts/client/templates/TemplateTrialService.cs) | 统一拖动、换功法、导入导出与冻结试战案例。保留同名多实例和父条目绑定。人物模板的试战使用所冻结的编辑状态。玩家正式出战读取已提交布局 |
| 制卡与功法 | [TemplateCardStore](../../../../../scripts/client/templates/TemplateCardStore.cs)、[CultivationAuthoringFields](../../../../../scripts/client/ui/templates/CultivationAuthoringFields.cs)、[制卡入口](../../../../../scripts/client/ui/templates/TemplateEditorView.CardAuthoring.cs)、[卡库](../../../../../scripts/client/ui/templates/TemplateCardLibraryPanel.cs) | `BuildCultivationLayout` 当前按宽高求中心并逐格相加，需按实际目标行生成固定格。新建和编辑的保存路径不同，`SaveCultivationDefinition` 的显式字段列表、尺寸不变分支也要保存扫法与圆心。保留其他等级、奖励和装备格 |
| TCA 工作台 | [预算页](../../../../../scripts/client/ui/tca/TcaEditorView.Budget.cs)、[组合样本](../../../../../scripts/client/ui/tca/TcaEditorView.Samples.cs)、[批量变体](../../../../../scripts/client/ui/tca/TcaEditorView.Variants.cs)、[辅助填写](../../../../../scripts/client/templates/TcaCardAutofill.cs)、[回包校验](../../../../../scripts/client/templates/TcaCardAutofill.Reply.cs) | 原提示写死功法六个字段。同步示例、输入、回复、预览、样本采用和形状缩略图。换形状后重新校验圆心。只填草稿，不自动入库 |
| 卡牌详情 | [CardTip](../../../../../scripts/client/ui/CardTip.cs)、[提示场景](../../../../../scenes/ui/CardTip.tscn)、[卡库卡面](../../../../../scripts/client/ui/templates/TemplateCardTile.cs) | `PaintGrid`、`ShapeGrid`、`ShapeIcon` 改绘真实六边格。详情缓存比较要包含扫法、圆心及朝向。保持主功法、装备格与修炼奖励显示 |
| 回放与快照 | [CombatPresentationEvent](../../../../Scripts/Game/Domain/Combat/CombatPresentationEvent.cs)、[CombatScenePresentation](../../../../Scripts/Game/Domain/Combat/CombatScene/CombatScenePresentation.cs)、[BattleSnapshotProjector](../../../../../scripts/client/battle/BattleSnapshotProjector.cs)、[BattlePresentationState](../../../../../scripts/client/battle/BattlePresentationState.cs) | 当前整帧卡快照带朝向，事件卡只有形状与占格。补齐朝向值，防止旋转对称牌在回放中回零。观战、试战、同窗/新窗重开使用相同数据。表现不能消费随机数 |
| 格盘与动效 | [ObserverBattleLayout](../../../../../scripts/client/ui/ObserverBattleLayout.cs)、[卡面区域](../../../../../scripts/client/ui/ObserverCardSurface.cs)、[卡面绘制](../../../../../scripts/client/ui/ObserverCardPainter.cs)、[灵元光晕](../../../../../scripts/client/ui/ObserverManaAuraLayer.cs)、[飞行与入包](../../../../../scripts/client/ui/ObserverPresentationLayer.cs) | 卡面按六边格并集裁切，去内部边、保留缺角。点亮取费用份数。进度光效表示下一批，不能假造格与格之间额外 Tick。切换对手后重新绑定扫法与格盘，暂停和动画积压不拖住核心 |
| 观察工具 | [BattleCase](../../../../../scripts/client/battle/cases/BattleCase.cs)、[BattleObserverSession](../../../../../scripts/client/battle/BattleObserverSession.cs)、[观察器 CLI](../../../../../tools/client-observer/Program.cs)、[观战验证](../../../../../scripts/client/ui/ObserverVerificationDriver.cs) | 案例仍可指定基准间隔，不能指定另一套扫法。CLI 目前用轮差乘高度加行差算推进量，改按实际批次数。快照、战报、步进、播放和进程间重开分别比对 |

<a id="data-check"></a>

### 7. 内容分配与实际阻塞

**功法分配。** 项目允许自行分配，要求三种都有。建议如下按 ID 显式写入，表中用文件和卡名定位，实施时不按名字、文件顺序或随机数推断。让已有同 ID 卡的功法每种 5 份，其中木桩保留逐行节奏。此表是拟议配表，当前 JSON 还没有改动。

| 功法文件 | 从上到下 | 从左到右 | 从功法格扩圈 |
| --- | --- | --- | --- |
| [LingBase.json](../../../../Data/Practice/GongFa/LingBase.json) | 择元经、纳气经、护身经、化伤经 | 御气诀、藏锋蓄气诀、破法经、破障诀 | 五行轮转功、归元诀、灵罡诀、生息诀 |
| [NewGongFa.json](../../../../Data/Practice/GongFa/NewGongFa.json) | — | 离火诀 | 天海锻体决 |
| [TrainingDummy.json](../../../../Data/Practice/GongFa/TrainingDummy.json) | 木桩功法 | — | — |
| [LingHuo.json](../../../../Data/Practice/GongFa/LingHuo.json) | 炎攻诀、火御诀 | 火元诀 | 火煞诀 |
| [LingJin.json](../../../../Data/Practice/GongFa/LingJin.json) | 锋锐诀 | 金罡诀、金元诀 | 金煞诀 |
| [LingMu.json](../../../../Data/Practice/GongFa/LingMu.json) | 生发诀 | 青木诀 | 木元诀、木灵诀 |
| [LingShui.json](../../../../Data/Practice/GongFa/LingShui.json) | 流变诀、水御诀 | 水元诀 | 水灵诀 |
| [LingTu.json](../../../../Data/Practice/GongFa/LingTu.json) | 厚重诀 | 地载诀、土元诀 | 土灵诀 |
| **合计** | **12** | **12** | **11** |

**原始数据核对。** 2026-12-21 直接读取仓库源表，按 ID 精确匹配。当前 35 份功法定义均写 5×5。卡表共 196 个 ID，带 `GongFa` 的 33 张卡均为单格。两表交集是 15 个 ID。配对能验证扫法引用，不能单凭此判断实战或卡效可用。

| 现状 | 影响及处理边界 |
| --- | --- |
| 20 份功法定义缺同 ID 卡，18 张功法卡缺同 ID 功法定义 | 两份内容清单分开报告。前者可填定义属性但不能充当已配对实战样本，后者不能猜造功法定义。配对 15 项中未发现同 ID 的 `Data/Card/Lua/<ID>.lua`，所以不把卡面增益描述当作已验证效果。关键词本身的执行另计 |
| [Test.json](../../../../Data/Npc/Test.json) 的 `test_npc_a`、`test_npc_b` 和 [Monster.json](../../../../Data/Npc/Monster.json) 的 `monster_wolf_0` 分别引用 `wu_stone_body`、`huo_fa`、`jin_fa` | 上述 3 个 ID 有卡无功法。[模板装配](../../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs#L125) 首先查询功法定义。三套原模板在当前源表下不能作为成功试战证据。记录基线，单独确认正式内容来源，禁止自动换主功法或添加占位定义 |
| [旧审计脚本](../../../../tools/audit_backpack_content.py) 实际运行在第 25 行报 `兼容状态缺失: card_huo_shot` | 之后还写死 5×5、中心 (3,3)、横条和费用等于体量。校验工具要按当前 C# 规则接入真实卡形与配置，不能靠补旧字段消错。控制台复制到构建目录的 Data 与客户端源目录要分别核实 |

**2.4 核对结果。** [形状库](../../../../Data/Shape/Basic.json) 现有 8 个定义。作者移除 `Vertical3` 后，[三格蓄灵](../../../../Data/Card/BackpackTest.json#L5) 引用横三格 `3`，跨行用例显式右转 60°。196 张卡均能解析到形状。制卡按初始形状抽取，三格候选 `3` 和 `L3` 的权重比为 6 比 1。

[滑移](../../../../Data/Action/Action_Hun_Slide.json)、[部署与召回](../../../../Data/Action/Action_Hun_Reserve.json)、[空间判断](../../../../Data/Condition/ConditionTemplate_Spatial.json)、[入阵](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)、[位移触发](../../../../Data/Trigger/TriggerTemplate_Card.json) 逐项同步参数值、标签、评分、倍率和说明。核查 [动作包装](../../../../Data/LuaScripts/CombatCard_Action.lua)、[条件包装](../../../../Data/LuaScripts/CombatCard_Condition.lua)、[光环包装](../../../../Data/LuaScripts/CombatCard_Aura.lua)、[共边辅助](../../../../Data/LuaScripts/Init.lua)、[引魂换阵](../../../../Data/Card/Lua/bp_soul_exchange.lua)、[流动说明](../../../../Data/Card/CardBaseShui.json) 及 [物品邻接](../../../../Data/Card/Item_Ordinary.json)。`Affinity` 的增减方向、对拼双方的 Left/Right 和地图方向不在替换范围。

<a id="shape-options"></a>

![横三格右转与三种异形](figures/shape-options.svg)

**作者已确认。** 左图是横三格右转后的摆放。右侧三种异形保留原坐标、评分和权重。六个朝向的抓取格坐标见[现行设计](../../../../Docs/战斗/背包战斗现行设计.md#六边格与转向)。

| 形状 ID | 本体格 | 扩展格 | 评分 | 权重 | 引用卡数 |
| --- | --- | --- | --- | --- | --- |
| `1` | 1 | 0 | 2 | 1 | 177 |
| `2` | 2 | 0 | 5 | 1 | 18 |
| `3` | 3 | 0 | 9 | 6 | 1 |
| `4` | 4 | 0 | 14 | 1 | 0 |
| `5` | 5 | 0 | 20 | 1 | 0 |
| `L3` | 3 | 3 | 9 | 1 | 0 |
| `Square4` | 4 | 0 | 14 | 1 | 0 |
| `L5` | 5 | 0 | 20 | 1 | 0 |

## Risks / Trade-offs

| 风险 | 处置和复验 |
| --- | --- |
| 老主规格与当前行为冲突 | [原背包规格](../../../specs/combat-backpack/spec.md) 还保留按 Size 生成横条的描述。实际 [CardDefine](../../../../Scripts/Game/Data/Defines/CardDefine.cs) 要求 SizeShape。[制卡预算增量](../../add-tca-card-budget/specs/combat-backpack/spec.md)允许费用与体量分离。以当前数据与 C# 校验为基线 |
| 多个变更尚未归档 | 合并时对照[原旋转](../../add-backpack-card-rotation/design.md)、[三道装配](../../add-cultivation-path-mechanics/design.md)、[常驻与固定卡](../../add-resident-and-fixed-cards/specs/combat-backpack/spec.md)、[软尘](../../add-soft-mana-dust/design.md)、[叠放卡主词](../../add-stackable-item-cards/specs/combat-backpack-scan/spec.md)、[射击与后招](../../separate-shots-and-advance-pending-attacks/specs/combat-contest-scheduling/spec.md)。不能恢复四向、仅横条、空槽才准发动或一律以高度换轮的原文 |
| 玩家配装、制卡、辅助填写仅有活动规格 | 保留[玩家配装](../../add-player-card-loadout/specs/player-card-loadout/spec.md)、[制卡](../../add-template-card-authoring/specs/card-definition-authoring/spec.md)、[辅助填写](../../add-tca-ai-card-autofill/specs/tca-card-property-assistance/spec.md)原目录名。归档前按条款核对重叠项，特别是原 90° 与四次复原的场景。不能把前后相斥的规格同时当成验收标准 |
| 位移和自动入包仍在用旧格序 | 从战斗构造、战中滑移、部署、移除、插入、伤口回填逐个核对。检查真实占格相等、六转闭合、全轮无遗漏和无重复。兵器带招式、候补、固定重伤各走一次 |
| 扩圈强化轮首收益，改变原有平衡 | 同一布局、同种子取首动 Tick、实际完成轮次、每批发动、实际补灵、耗灵伤与轮末出手。报告差异，不用改速度、补免费额度或暗调消耗抵消 |
| 回放显示错位但战斗计算正确 | 对同一记录核对最终快照和历史事件。再单独做 Godot 操作检查，覆盖跨行拖动、窄窗口、切换目标、暂停、单步和同 Tick 跨轮。静态校验与实机验收分别记录 |

## Migration Plan

1. 记录现有数据阻塞、当前配置和可通过的基线。为三种扫法、斜邻、空圈、上下窄带各准备固定输入与逐格预期，复用现有测试构造独立验证规则。
2. 先统一核心几何和数据约束，再调整内容、装配和战斗时钟，最后接通编辑器与观战。每一段都以同一套坐标、卡形与预期格序对照，详见[任务单](tasks.md)。
3. 配置、模板、Lua 和测试数据一次更新到当前规则。没有旧存档迁移、双格式读取或用旧四向模拟六向的分支。公开方法和仍被使用的进度入口保留，内部统一访问批次状态，不维护两套时钟。涉及外部内容的语义变化在配置说明里列清。
4. 在同一版本上验证源数据、控制台、模板检查、观察器和 Godot。若必须回滚，整体恢复对应版本的代码、数据和宿主，不能把六档数据交给四档读取方。正式模板未修复或未获得替代验收范围时，单列阻塞，不以纯测试夹具替代真实模板结果。

实施状态见[任务单](tasks.md)。[基线](baseline.md)记录第 1 节改动前的数据和测试结果。第 2 节核对背包几何和形状引用，Godot 窗口实机验收在后续任务中进行。
