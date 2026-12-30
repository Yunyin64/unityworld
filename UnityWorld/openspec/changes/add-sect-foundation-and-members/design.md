# Design

## Context

[新局入口](../../../../scripts/client/exploration/ExplorationSession.cs)已经创建玩家组织并接收首位修士。[存档头](../../../Scripts/Game/Save/SaveModel.cs)分别记录玩家组织、当前修士和培养轮次。下一步让其他组织和独立人物按地图配置入世，沿用现有位置、名册和存读流程。

[筑基探索与内容解锁](../../../Docs/世界/筑基探索与内容解锁.md)区分了修士占据和宗门占领。双主视角沿用这一划分。山门视角管理人物与生产，世界视角管理地格与调度，培养界面只操作一名成员。三者共用同一个玩家组织。

## Goals / Non-Goals

- **目标**　按[领域对象约定](../../../Docs/核心/对象结构与CSharp写法.md)让组织先于首位修士独立存在。即使没有当前培养，组织仍能接收成员、查看名册、安排培养和存读档。
- **创世增量**　按模板安置中立组织和指定人物。独立散修与组织随机成员共用空构筑出生流程，直接给定初始境界。按地格查询在场人物和组织归属。
- **边界**　组织仍只登记基础资料、成员两组系统，其余 11 组保持空类。暂不实现随机培养、突破、建宗触发、领地、内容解锁及新界面，不改仙苗招募、个人培养或战斗结算。

## Decisions

### 1. 组织和修士平级，管理器只装配两张系统表

以下为新增类型。配置位于 `Scripts/Game/Data/`，运行时位于 `Scripts/Game/Domain/Object/Sect/`。每个类各用同名文件。

```text
配置
├── Defines/SectDefine.cs
└── Mgr/SectDefineMgr.cs

Object/Sect/
├── Sect.cs                          单个组织的身份和调用入口
├── SectMgr.cs                       创建、登记、查询、注销、存读
├── Data/
│   ├── SectBaseData.cs              基础资料
│   └── SectMemberData.cs            成员编号
└── Systems/
    ├── SectSystemBase.cs            共享登记、查询、注销和存档表接入
    ├── SectSystemData.cs            管理 SectBaseData
    └── SectSystemMember.cs          管理 SectMemberData
```

`SectMgr : DomainMgrBase<Sect>, ISoulBase` 持有 `DataSystem` 与 `MemberSystem`。沿用 [NpcSystemBase<T>](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBase.cs) 的登记模式，用 [CardSystemData](../../../Scripts/Game/Domain/Object/Card/Systems/CardSystemData.cs) 的命名区分泛型基类和基础资料系统。

- `SectSystemBase<T>` 实现 `ISystemBase<Sect>` 和 `ISaveTable`，按 `Sect.Id` 登记、查询和注销数据。
- `DataSystem` 的类型为 `SectSystemData : SectSystemBase<SectBaseData>`，`MemberSystem` 的类型为 `SectSystemMember : SectSystemBase<SectMemberData>`。
- 两份数据均实现 `IDomainDataBase`。在对应的 Data 文件末尾用 `partial class Sect` 提供只读入口，在 System 文件末尾转发写入操作。

| 归属 | 本轮数据 | 来源 |
| --- | --- | --- |
| `SectDefine` | 继承 `ID`、`DisplayName`，增加 `string Description` | `Data/SectDefines.json`。开局定义由 `GlobalSetting.json` 中新增的 `OpeningSectId` 指定 |
| `Sect : GameEntityBase` | `int Id`、`string DefineId`、继承的 `Stats` | 管理器用 `Soul.NewId()` 发号，保存定义 ID，沿用 `StatMgr` 登记实例属性块。本轮不配置新属性 |
| `SectBaseData` | `string Name`、`string Description`、`long CreatedWeek`、`long? FoundedWeek` | 名称、介绍取定义初值。创建周取 `WorldTime.CurrentDate.ElapsedWeeks`，建宗周初始为 `null`，读档分别恢复原值 |
| `SectMemberData` | `NpcIds`，内容为 `int` 类型的修士实例编号 | 从空名册开始。只保存关系，不复制个人数据或培养记录 |

`SectMgr.Create(defineId)` 解析定义后创建实例。新建、`Add` 接入及读档共用内部登记过程，先确认实例编号可用，再登记属性块、两份数据和本体。新建取配置初值，读档传入已保存的资料。移除按相反职责释放名册、基础资料和属性块，最后注销本体。批量清理用编号快照。

**创建与建宗分开。** `CreatedWeek` 记录组织初次创建，`FoundedWeek` 记录正式建宗的世界累计周。空值表示尚未建宗，世界第 0 周也是合法时间。两者不取个人培养日期。建宗沿用原组织编号和名册，不重建组织。本轮只支持字段、复制、诊断和存读，已有建宗记录由独立夹具验证。

### 2. 名册有唯一写入入口

[Sect 成员规格](specs/sect-membership/spec.md)中的操作均从组织实例发起，由 `SectSystemMember` 执行。

| 新增入口 | 结果 |
| --- | --- |
| `bool TryAddMember(Npc npc)` | 确认传入对象就是 `NpcMgr.Instance.GetById(npc.Id)` 登记的实例。首次加入成功，同一名册重复加入返回 `false`。是否落地由地图入口判断 |
| `bool RemoveMember(int npcId)` | 只删除本组织名册中的编号，未命中返回 `false` |
| `bool HasMember(int npcId)`、`IReadOnlyList<int> GetMemberIds()`、`int MemberCount` | 从同一份数据读取。返回的快照不暴露可写的内部集合，人数从集合计算 |
| `Train? StartTraining(int npcId, string defineId = "default")` | 非成员返回 `null`。成员从 `NpcMgr` 取本人，委托 [TrainMgr.Create](../../../Scripts/Game/Domain/Object/Train/TrainMgr.cs) 创建或取得当前轮次 |

[位面名单](../../../Scripts/Game/Domain/Object/Plane/Data/PlaneNpcData.cs)决定谁参与位面模拟，仙苗记录保留招募来源，两者都不能推导当前组织成员。组织也不在 `NpcFactionData` 中复制一份归属。世界通过 [NpcMgr.RemoveCore](../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs) 注销修士时，成员系统从已登记名册中移除这个编号。这里只改各名册内容，不增删正在遍历的组织。移出组织不调用 NPC 的注销流程。

### 3. 玩家控制组织，培养界面操作当前成员

```text
正式新局
  ├─ 创建并绑定玩家 Sect，名册为空
  ├─ 复用主位面 SpawnPlayer()，按 OpeningNpcId 生成首位修士
  ├─ sect.TryAddMember(actor)
  ├─ 按创世配置安置中立组织与独立人物（新增）
  └─ sect.StartTraining(actor.Id, "opening") → 现有培养界面
```

`SpawnPlayer()` 在这条链中只负责开局模板、出生与落位。把组织创建放进它会让单独出生、试战和工具流程误建组织。正式新局由 `ExplorationSession.Open` 的 `newGame` 分支串联，任一步失败沿用原会话退出清理，不发布半成品。地图和收徒测试入口不自动获得玩家组织。

**视角开放顺序仅说明身份边界。** 本轮不根据下表制作解锁判断或界面。

| 已确定的时点 | 玩家看到什么 | 数据含义 |
| --- | --- | --- |
| 散修阶段 | 进入成员培养 | 已有玩家组织，建宗周为空 |
| 本组织首次有人筑基 | 通过培养探索认识周边地块，修士占据第一格 | 个人占据不产生宗门地权。甲完成挖矿教程后，乙在另一处灵矿可直接挖矿，解锁属于同一组织 |
| 本组织首次有人结丹 | 正式建宗，开放山门视角 | 原组织获得建宗记录。山门位置留给领地系统 |
| 金丹首次为宗门正式占领一格 | 展开完整世界视角 | 正式占领与筑基时个人占据分别判断，建宗周本身不能证明已经占领 |

山门与世界共用人物、建筑、资源和世界时间。缩放、图层和鼠标选中对象留在客户端。组织名册不另存修士位置、工作或驻守状态。进入培养才使用该轮个人日期，切换视角不结算时间。

**本局与当前培养分开。** [GameBootstrap](../../../../scripts/client/GameBootstrap.cs) 负责正式游戏会话的接手与释放。[ExplorationSession](../../../../scripts/client/exploration/ExplorationSession.cs) 持有本局玩家组织，将当前修士与培养作为可解除的绑定。保留 `CurrentPlayer()` 作为现有培养界面的角色查询，绑定时核对组织成员和实际轮次。没有绑定时不从名册首位或进行中的培养推选一人。

| 操作 | 保留或释放的内容 |
| --- | --- |
| 进入某成员的培养 | 校验成员，取得或创建本人轮次，再生成个人快照 |
| 离开培养或改看另一名成员 | 解除原来的界面绑定，保留世界、组织和各轮培养。只离开界面不调用 `TrainMgr.Finish` 或 `WorldMgr.End` |
| 真正结束一轮培养 | 沿用 `TrainMgr.Finish` 结束指定轮次，解除对该轮的当前绑定，保留组织及其他轮次 |
| 退出整局 | 由持有本局的会话释放世界一次。独立地图、收徒测试仍按原入口管理各自的世界 |

正式游戏将离开[培养页面](../../../../scripts/client/ui/exploration/ExplorationView.cs)与退出整局分开，保留返回首页、载入失败和启动失败的清理。不另建一套按视角划分的组织管理器。

### 4. 存档以玩家组织为必填身份

[组织存读规格](specs/sect-runtime/spec.md)沿用现有手动保存时机。以下字段属于 `SaveModel.WorldRecord`，不写入组织基础资料。同步更新 `WorldMgr.Save` 和调用方。

| 字段 | 必填性 | 恢复与校验 |
| --- | --- | --- |
| `int PlayerSectId` | 必填 | 引用本局实际登记的组织，即使当前无人培养也要恢复 |
| `int? ActiveNpcId` | 可空，替换旧 `PlayerId` | 有值时必须是该组织内的真实修士。仅表示当前绑定，临时查看详情不写入 |
| `int? TrainId` | 可空 | 有值时要求 `ActiveNpcId` 已指定，且原轮次存在、`Train.NpcId == ActiveNpcId`。为空时不自动寻找或创建轮次 |

无绑定用 `null` 表示。即使没有当前修士和当前培养，世界中也可以有零轮、一轮或多轮未结束的培养。组织层存读走 `WorldMgr.Save/Load`，不要求提供个人地图快照。已有培养页的保存操作继续通过 `ExplorationSession.CanSave` 检查当前遭遇、战斗和行程。

1. 在 [WorldMgr.Assemble](../../../Scripts/Game/World/WorldMgr.cs) 中紧接 `NpcMgr` 登记 `SectMgr`。正式新局才创建玩家组织。世界结束按现有逆序先清组织，再清 NPC。
2. `SectMgr.Save` 保存发号数据、实例编号到定义编号的映射、已有属性块和两张系统表。按正式组织编号调用[通用表存取](../../../Scripts/Game/Save/SaveMgr.Tables.cs)。`SectMemberData` 内部维护成员列表，用有内部 setter 的公开 `int[] NpcIds` 复制出入，避免 [SaveJson](../../../Scripts/Game/Save/SaveJson.cs) 忽略纯 getter 或运行时对象引用。
3. `Load` 按实例映射读回两表，`AfterLoad` 在 NPC 登记后按原号恢复组织。校验定义、已发编号、系统表和成员引用。当前修士为空时不查其个人记录，仍须校验所有名册和玩家组织。
4. [ValidateTraining](../../../Scripts/Game/Save/SaveMgr.Stories.cs) 在保存或培养恢复时按上表核对当前绑定。未指定当前轮次时只略过这项匹配，继续逐轮检查实际修士、日期、故事池与未结束的战斗。原有待答故事和排队故事规则继续生效，不能靠清空绑定绕过保存限制。
5. 读档先恢复世界与组织，再按实际绑定接回当前修士和培养。只有明确恢复一轮培养时，才读取其个人快照与培养日期。无当前培养的存读在核心与会话层验收，不要求本轮先做山门界面，也不让培养页面读取空快照。继续沿用[手动存档提案](../add-manual-world-saves/specs/world-save/spec.md)的读档失败清理。

### 5. 十一组预留文件

在 `Object/Sect/` 下按表创建 22 个同名文件和空类，各写一句用途注释。暂不加字段、方法、可执行接口、管理器属性、注册、配置或存档表。仅基础资料与成员系统参与本次运行。

| 方向 | 目录 `Data/` | 目录 `Systems/` |
| --- | --- | --- |
| 内容解锁 | `SectUnlockData.cs` | `SectSystemUnlock.cs` |
| 人物调度 | `SectAssignmentData.cs` | `SectSystemAssignment.cs` |
| 领地 | `SectTerritoryData.cs` | `SectSystemTerritory.cs` |
| 建筑 | `SectBuildingData.cs` | `SectSystemBuilding.cs` |
| 生产 | `SectProductionData.cs` | `SectSystemProduction.cs` |
| 仓库 | `SectInventoryData.cs` | `SectSystemInventory.cs` |
| 传承 | `SectInheritanceData.cs` | `SectSystemInheritance.cs` |
| 研究 | `SectResearchData.cs` | `SectSystemResearch.cs` |
| 特质 | `SectTraitData.cs` | `SectSystemTrait.cs` |
| 行为 | `SectBehaviorData.cs` | `SectSystemBehavior.cs` |
| 故事 | `SectStoryData.cs` | `SectSystemStory.cs` |

## Risks / Trade-offs

- **名册被错误地当作仙苗清单** → 验收同时覆盖开局模板成员和通过仙苗生成后再加入的成员，分别检查来源和归属。
- **误把当前培养当作全部培养** → 分别核对无人培养、有培养但未进入、有明确当前培养三种存档。恢复时只接回档中指定的成员与轮次。
- **关闭培养页面导致世界退出** → 由本局会话持有玩家组织，单独验证解除培养绑定后仍能从原名册继续原轮次。
- **开局规格仍把首位修士称作玩家** → 在同一增量中重命名并完整更新这条要求，保留原有落地、初始状态和失败场景。其他开局条目沿用[教程培养变更](../add-tutorial-cultivation/specs/new-game-opening/spec.md)。

## Migration Plan

实施时将核心库、正式开局调用方与存档夹具一起更新。旧档缺少组织身份，按现有规则拒绝读取，不新增兼容分支。验收使用独立新档，回退时同步回退调用方与核心库，不覆盖现有玩家存档。

## 创世分布与人物入世

本节对应[实施任务](tasks.md)第 5～7 组。玩法示例与暂缓的培养方向见[创世势力与人物分布](../../../Docs/世界/创世势力与人物分布.md)。本阶段的结果是能在地图上查到真实人物及其组织。

### 1. 模板与数量

| 配置增量 | 用途 |
| --- | --- |
| `SectDefine.InitialPlacement`、`NpcDefine.InitialPlacement` | 复用 [InitialPlacement](../../../Scripts/Game/Data/Defines/LandMarkDefine.cs) 分别安排组织中心、独立指定人物。省略时不独立散布，仍可被地区、成员配置或开局引用 |
| `RegionDefine.SectLayout`、`RegionDefine.NpcLayout` | 沿用 [LandMarkLayout](../../../Scripts/Game/Data/Defines/RegionDefine.cs) 的相对六边形坐标，分别引用组织定义和独立人物模板。随实际落地的地区实例换算位置 |
| `SectDefine.FixedMembers[]` | `NpcDefineId` 引用指定模板，`Count` 默认 1，`Radius` 默认 0。按每个组织实例分别生成 |
| `SectDefine.RandomMembers[]` | 按每个组织的每一组在 `MinCount` 到 `MaxCount` 闭区间抽取人数。每人使用该组的 `NpcType`、`RealmId`，按 `Radius` 落位，并加入该组织 |
| 独立散修分布 | [GlobalSetting.json](../../../Data/GlobalSetting.json) 的 `IndependentNpcs` 列表。每行复用种族、境界、初始年龄、可选标签和 `InitialPlacement`，每个入选位置生成一人。按行统计全图数量，不套用组织人数或半径 |

独立散修与组织随机成员共用一组出生条件。`InitAge` 默认 18 岁，个人偏好取自所在条目的 `Tags`，写入 `NpcCultivationData.TrainingTags` 随人存读。组织偏好保留在 `SectDefine.Tags`，按当前归属查询。偏好暂不发放功法、装备或法术。`InitialPlacement.TagConditions` 只匹配地块。人数与位置由调用方提供，单人出生不需要知道所属组织。独立散修不要求 `NpcDefineId`，不增设 `RandomNpcDefine`。

### 2. 先规划落点

在主地图地形、地区和地标确定后，按世界种子规划组织中心和独立人物位置。复用[地标选址和计数规则](../../../Docs/世界/创世地标生成需求.md)，人物可以和地标同格。选址不会写入地标槽，也不会授予个人占据、宗门地权或建宗记录。

1. 按定义清点地区预摆和 `ForcedPositions` 指定的落点。地区坐标随地区平移，绝对坐标沿用 Offset。两者都计入全图总数。
2. 从可步行地格按地形、地块标签、同格或邻近地标筛选。按 `PerTileChance` 抽选，用 `MinSpacing` 检查同模板间距。普通生成超过 `MaxCount` 时按已有数量和 `MinCount` 确定抽取下界。
3. `NeedCount` 只补总数差额。沿用先按条件补、再放宽普通选址条件的顺序，保留可步行、间距与上限约束。无法满足保底时指出定义和缺口。

### 3. 复用仙苗的常规生成规则

从[仙苗生成](../../../Scripts/Game/Domain/GamePlay/Talent/TalentMgr.Generation.cs)中提取性格、常规禀赋数量、品质分配、同色加权抽取和互斥检查，供仙苗和创世共同调用。创世使用世界种子派生的独立随机序列，按所有独立散修与组织随机成员的合计人数分配一次常规禀赋，避免每组重复计算整批配额。小池的 `Population`、时代加赠和候选预览仍归仙苗名册。

- [TalentMgr](../../../Scripts/Game/Domain/GamePlay/Talent/TalentMgr.cs) 在开局生成首榜。创世以现有 `Stock.Available` 的口径分配常规份额，扣除已持有与当期候选预留，同批已分配的份额不再抽取。入世后由真实持有记录计数，沿用原规则处理候选不足。
- 排除 `Cards` 非空的随机特质，然后再抽取。保留性格和无附卡禀赋，不修改[特质授卡](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemTrait.cs)本身。已选性格随 `InitTraits` 带入，由出生配额补缺，不重复加一条性格。
- 创世不构造上榜的 `TalentCandidate`，不设置 `BirthContext.Applicant`，也不走 `Recruit`。这些步骤会涉及候选身份、预留释放和招募来源。创世只需要普通出生和已规划的地格。

### 4. 正式入世与空构筑

1. 首位成员由 `OpeningNpcId` 创建一次，保留原功法和教程。玩家首位成员入册后、开局培养前安置其他人物，读档与纯地图预览不执行。
2. 先创建空组织，安排独立指定人物和固定成员。指定身份、特质和已有配装按模板保留。没有主功法与摆位的空模板也能正式入世。普通出生会随机取名，试战 `Assemble` 又要求主功法且只生成临时对象，须区分模板资料初始化与完整战斗装配。
3. 固定人物占用的禀赋计入在世持有。为随机修士抽取先天特质，再用 [BirthContext](../../../Scripts/Game/Domain/Object/Npc/BirthContext.cs) 和 [NpcMgr.Birth](../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs) 正式出生。把配置的 `RealmId` 作为 `InitRealmId`，连同 `NpcType`、`InitAge`、`InitTraits` 传入。沿用正常出生的姓名、外貌、五行亲和与属性生成。境界修为从 0 起，不补修炼经历。
4. [持卡初始化](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemCard.cs) 只发一份 `InitialCardIds`。随机人物不授功法、装备或额外战斗牌，主功法为空，上场、备战与摆位均为空。空构筑可按[现有规则读档](../../../Scripts/Game/Save/SaveMgr.Actors.cs)，闭关和进战仍使用原有校验。
5. 复用[正式出生落位流程](../../../Scripts/Game/Domain/Object/Plane/System/PlaneSystemNpc.cs)，对计划落点直接调用[位置系统](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemPosition.cs)，不再全图随机选格。两类组织成员都在中心或半径内可达地格落位，半径为 0 时留在中心，允许同格。落位后逐个调用 `TryAddMember`。独立人物不入册。失败沿用新局清理流程。
6. `Plane.GetNpcIdsAt` 从位面成员和 `NpcPositionData` 查地格上的人物，`SectMgr.GetByMember` 按现存名册查归属。[创世安置](../../../Scripts/Game/World/WorldPopulation.cs)只发生在新局。中心和落点计划用完即丢，存读沿用原有实例表，保留人物、位置、行程、持卡、特质及名册，不重新抽人或重发行为卡。
