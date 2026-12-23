# 设计：从人物格打开同一名修士的紫府

## Context

[开局原稿](../../../Docs/角色/开局体验与五行轮转功.md#前-30-秒从高亮人物到装好第一张法术)给出了六次操作。当前有两个互相独立的入口。[探索会话](../../../../scripts/client/exploration/ExplorationSession.cs)使用普通 NPC 出生，[测试首页](../../../../scripts/client/ui/TestHome.cs)里的配装演示另建世界和测试人物。两者都能单独工作，直接串接会让持卡人或领奖方式发生变化。

| 玩家要做的事 | 已有能力 | 这次补什么 |
|---|---|---|
| 进入世界 | 人物模板、出生、放置、查询所在格 | 从人物模板按玩家身份出生，落地后把同一角色交给探索会话 |
| 找到紫府 | 2D 地图缩放、人物外观、已有配装窗口 | 格内镜头、人物高亮、悬停菜单、同一人物的窗口入口 |
| 拖书展开格子 | 空丹田剪影、功法布局、配装草稿 | 空丹田时让整个人物图接收合法功法 |
| 领牌再摆牌 | 按册登记奖励、点击节点、持卡与占格校验 | 补 0 点内容、显示新法术、保持摆位草稿 |
| 发动万用转化 | 支付通用费用、空格查询、灵元落格 | 增加可按亲和随机或指定五行的「生成灵元」Action，0 MP 也能使用 |

## Goals / Non-Goals

- 从点击开始到第一张法术落位，全程共用一个世界、一个修士实例、一册功法的奖励记录。玩家可以中断操作再回来。
- 范围限于 2D 新游戏入口。保留测试首页、原地图测试、配装测试和 3D 探索。沿用现有背包布局、角色系统、世界历和卡牌结算。
- 本次不决定修炼行为卡的首次出现时机、周收益算法、后续节点的具体点数、实战修为加成、狼妖和收徒。配装保存只覆盖本局，未引入跨局读档。

## Decisions

### 1. 复用探索会话，单独传入开局意图

在现有首页增加「开始新游戏」，由 `GameBootstrap` 区分新游戏和地图测试，两者复用 2D 探索场景。新局直接进入人物格，玩家第一眼就能看到高亮修士。若先要求玩家自己把地图滚到上限，会在第一次悬停前多出一个未提示的操作。

`ExplorationSession` 负责世界的创建和释放。沿用 `TestHome.OpenTool` 结束原演示会话的流程。新局不调用 `CreateLoadoutActor`。关闭紫府只释放窗口及其订阅，退出新局才释放世界。已有地图测试的随机出生、独立工具和收徒测试保留原入口。

### 2. 后端负责创建玩家并完成落位

[当前随机出生](../../../Scripts/Game/Domain/Object/Plane/System/PlaneSystemNpc.cs)只接受 `Generated`，而[功法奖励](../../../Scripts/Game/Domain/Object/GongFa/GongFaSystemReward.cs)依据出生来源决定是否代领。先生成普通 NPC 再切换界面身份，0 点奖励可能已被代领。人物模板可以同时供试战和开局读取，两种入口按各自用途装配。

在位面既有出生流程中复用选格、创建、放置和失败清理，给玩家保留独立入口，原随机生成入口继续校验来源。先选真实可步行格，再带 `NpcAssemblySource.Player` 调用 `NpcMgr.Birth`，用 `NpcSystemPosition.TryPlace` 落地。成功后才绑定 `_npcId`、读取首帧。失败按已有清理流程释放本次登记，返回可重试的首页。草原是构图示例，落点仍取世界实际地块。

### 3. 同一份人物模板，试战和新游戏分别装配

开局人物放在 [Data/Npc](../../../Data/Npc/) 中，用现有 `NpcDefine` 描述。[GlobalSetting.json](../../../Data/GlobalSetting.json) 只用 `StringValue` 指定开局人物模板 ID，通过 `GlobalSettingMgr.GetString` 和 `NpcDefineMgr.Instance.Get` 解析。模板是境界、特质、亲和与功法的唯一配置来源，换人物只需更换引用。

| 入口 | 读取同一个模板后的处理 | 第一次看见这本书时 |
|---|---|---|
| 模板编辑器与试战 | 保留 `MainGongFaId`、`InitCardPlacements` 及同一条目的功法绑定，试战沿用 `NpcMgr.Assemble` | 书已摆在丹田，满足模板预检 |
| 开始新游戏 | 由 `NpcDefineMgr.ToBirthContext` 取得出生数据，在出生前设为 `NpcAssemblySource.Player`，经 `NpcMgr.Birth` 按 `InitGongFa` 授书 | 书在持有栏，丹田空，法术待领 |

参考 [TestHome.CreateLoadoutActor](../../../../scripts/client/ui/TestHome.cs#L102) 的模板转出生方式。保留模板原件，玩家出生不应用试战的主功法和位置，也不复制首页演示角色的额外卡牌。只授一册 `Ling_WuXinLunZhuan`，显式写 `CurrentPoint = 0`。省略 `AddCultivation` 的点数参数会给满级。进世界前核对模板、特质、功法、同 ID 功法卡和 0 点奖励引用。

**出身由词条表达。** 模板的 `InitCultivationLevel` 为 1，`InitialTraits` 指定「农户之子」、现有性格 `diligent` 和新特质「地灵根」。人物信息按所持出身词条显示，不再向 `NpcBioData` 加一份出身文本。「农户之子」通过 `StatModifiers` 向 `JiYuan` 提供 `flat` 加值 1，模板基础值 10，实得 11。两项新特质均不附赠卡，首版不占常规仙苗池份数。

**地灵根与土灵根分开。** 保留原 `root_earth` 的土亲和加成。地灵根沿用 `spirit_root` 分类及互斥组，不偏向任何一行，`Numbers` 记录修炼速度 +100%。周收益算法仍在本次范围外。

**五行各 100。** 在 `InitStat` 分别填写 `AffinityJin`、`AffinityMu`、`AffinityShui`、`AffinityHuo`、`AffinityTu`。在 `NpcSystemCultivation.OnEntityBorn` 中先取灵魂生成值，再逐项采用模板提供的基础值。将同一组结果写入 `NpcCultivationData.Affinity` 与五项属性基础值，后续通用属性写入避免重复处理。这样 `CultivationMgr.SettleWeek` 取到的先天均值为 100，`GetAffinity()` 在无修正时读到五个 100。战斗临时增减只影响当场权重。未指定的项继续沿用灵魂生成值。

### 4. 一册功法，一次领取，两种生效时机

| 操作后 | 真实持有 | 当前窗口 | 该册 0 点奖励 |
|---|---|---|---|
| 首次进入紫府 | 书 1，术 0 | 人物图，0 格 | 已登记，待领 |
| 拖书到人物 | 书 1，术 0 | 展开 25 格，中心放书 | 下方节点可点 |
| 点领取 | 书 1，术 1 | 书不动，法术栏定位新牌 | 已领 |
| 拖术入空格 | 书 1，术 1 | 书和法术都在草稿中 | 已领 |
| 保存后重开 | 书 1，术 1 | 还原两张卡的落点 | 已领 |

只给[五行轮转功](../../../Data/Practice/GongFa/LingBase.json)补固定的 0 点节点，后续旧节点暂存，待后续设计统一更新。首张法术采用单格主动法术，通用费用 1。领取和摆放都不触发法术。

沿用 `PlayerCardLoadout.Open`、`OpenRewardNode`、`ClaimRewardCard` 和 `SyncOwnedCards`。领取后保留当前草稿，切到法术页并滚到新卡。功法详情原有领取入口仍共用该册账本，若已提前领过，展开主盘后直接指向已持有法术。不会另建一次性教学奖励。

[保存配装](../../../Scripts/Game/Domain/Object/Npc/Systems/NpcSystemBackpack.cs)沿用 `SaveDraft`。未保存退出按原规则放弃摆位，领奖保留。保存时原有的默认修炼功法选择可以保留，选择本身不发行为卡、不执行修炼、不调用 `AdvanceWeek`。

### 5. 新增「生成灵元」Action

拟新增 `GenerateMana(ctx, Domain, Element, Amount)`，在 [CombatManaAction.cs](../../../Scripts/Game/Domain/!Global/API/Combat/Action/CombatManaAction.cs) 注册到 `Scope.CombatNpc`。由 `APIMgr.Instance.GetTargetNpc` 解析目标。每个有效目标只结算一次，按目标背包空格数和目标自身当前亲和计算。新动作只管生成，法术费用仍由出牌流程支付。

| 卡牌用法 | 调用示意 | 结果 |
|---|---|---|
| 万用转化 | `GenerateMana(ctx, "Self", "None", 1)` | 先由卡牌支付 1 枚任意灵元，再在己方空格随机生成 1 枚，允许同色 |
| 指定五行，以火生土为例 | `GenerateMana(ctx, "Self", "Tu", 1)` | 卡牌支付 1 火，空格生成 1 土，无视土亲和权重 |

在 [CombatNpcManaFunc.cs](../../../Scripts/Game/Domain/Combat/CombatNpc/CombatNpcManaFunc.cs) 复用按格选位和按五行权重取色的逻辑。只允许显式的 `None` 表示随机，指定色接受 `Jin/Mu/Shui/Huo/Tu`。先筛掉无效值，防止未知名字被当成随机。每次从 `EmptyCells()` 取可用格，通过 `Scene.Soul` 不放回选位并调用 `PlaceMana`。随机取色时五项各 100 即每项 20%，全部权重为零则均匀选择。指定色直接落格。

请求 3 枚、只有 2 格空位时只生成 2 枚。没有空位时实际生成 0 枚，已支付的出牌费用不退。保留实际落格数、位置和元素供战斗记录使用。`GenerateMana` 不经过 MP 结算，不产生耗灵伤，不调用 `Convert` 或 `TryChargeMana`，不派发 `OnBaseManaDraw` 或 `OnManaDraw`。后续正常扫描成功充入时才派发 `OnManaCharged`。

原 `Draw` 仍按实际抽取量扣 MP。把生成混入它会让 0 MP 时的转化失效，也会误触发监听抽灵的牌。将新动作同步到 [Action_Ling_Mana.json](../../../Data/Action/Action_Ling_Mana.json) 和 Lua 导出。首个接入者为「万用转化」。五张相生法术可复用指定五行参数，本次不调整其奖励投放。生成是否为《五行轮转功》增加修为，留在后续功法效果设计中。

### 6. 人物格与七个交互组件

人物格单独保存为可编辑、可预览的 `.tscn`。下面的树表示运行时归属。窗口按需实例化，已有紫府场景沿用原路径。画面素材的拆分不由这棵树决定。

```text
exploration_view.tscn（探索会话与视角切换）
├── 六边格地图
├── 人物格场景（独立 .tscn）
│   └── Character.tscn（修士）
│       └── CharacterMenu.tscn（人物菜单）
│           ├── CharacterMenuButton.tscn（信息）
│           └── CharacterMenuButton.tscn（紫府）
├── BehaviorCardGroup.tscn（两个视角共用一个实例）
│   └── BehaviorCard.tscn（每张持有的行为卡一个实例）
└── 按需打开的窗口
    ├── CharacterInfo.tscn（人物信息）
    └── player_card_loadout.tscn（已有紫府窗口）
```

| 场景 | 自己处理 | 交给外层 |
|---|---|---|
| `Character.tscn` | 显示当前修士、高亮、人物命中和悬停 | 转发菜单发出的功能请求 |
| `CharacterMenu.tscn` | 管理右侧按钮，维持人物至菜单的连续悬停区域 | 转发所选功能 |
| `CharacterMenuButton.tscn` | 显示单个圆形图标，处理悬停和点击 | 每次点击只发一次对应功能信号 |
| `BehaviorCard.tscn` | 显示一张牌的内容、耗时周数和可用状态 | 发出本次选择，不自行推进世界周 |
| `BehaviorCardGroup.tscn` | 按持卡顺序增减和排列单卡，随镜头移动整组 | 转发单卡选择，缩放时不重建牌 |
| `CharacterInfo.tscn` | 显示当前修士的信息 | 通知关闭 |
| `player_card_loadout.tscn` | 沿用已有 `PlayerCardLoadout` 的装书、领奖、摆放与保存 | 通知关闭 |

探索界面持有会话，按当前 `NpcId` 分发数据、接收组件信号并管理窗口。反复悬停及切换视角不会重复绑定信号。退出新局时解除订阅并释放本局实例。行为卡选择与实际执行分开，首次修炼出现时机仍待定。

### 7. 镜头和输入只改变呈现

从 `ExplorationSnapshot.Position` 读取本人所在格，保留临时选中的邻格供地图查看。地图达到常规放大上限后，继续滚动驱动格内景色和人物构图的过渡。反向滚动原路退回。行为卡由同一组实例换位置，空列表不生成占位。

人物与圆形按钮共用连续悬停范围。信息取本人数据，未装主功法时也能显示练气期。紫府以当前会话的 `NpcId` 查询有效角色，传入已有装配窗口。沿用 `ExplorationView.OpenRecruitment` 的暂停办法隔离地图输入和续行计时，关闭时恢复视角，不通过换人或重建会话刷新。空丹田时放宽人物图命中，放下后仍吸附丹田。已有主功法时恢复原有格子命中，避免人物图截住法术拖放。

## Risks / Trade-offs

- 主规格仍有「玩家自动获卡」旧表述 → 依照已完成的[手动领奖变更](../add-backpack-cultivation-reward-claim/specs/npc-template-backpack/spec.md)与当前代码处理，归档时先合并该项。这里不另改模板装配或生成 NPC 的发牌规则。
- 地图原先要求留白、使用灰雾 → 仅在新游戏的人物格和实际交互控件处放开，原地图远景与测试入口不变。角色、景色、图标分别加载，缺近景时显示实际地形。
- [客户端界面统一](../unify-client-ui/proposal.md)也在调整配装窗口 → 沿用现有主题和卡面，只接输入、领取后定位及宿主，避免覆盖其他界面改动。
- 功法进度条显示后续旧节点 → 本次只验收 0 点奖励，后续点数与旧功法本体效果尚未定案，不用旧配置反推开局规则。
