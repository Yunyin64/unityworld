# 实施清单：首位修士的第一次装配

路径以 `UnityWorld/` 为起点，`../scripts/` 和 `../scenes/` 属于同一仓库的 Godot 客户端。先交付「生成灵元」和开局人物模板，再接首页、人物格和紫府。下文标为新增的名称是本次计划使用的名称。运行验收由用户操作，秒数只作体验参考。

## 1. 新增「生成灵元」Action，接入万用转化

- [x] 1.1 在 `Scripts/Game/Domain/Combat/CombatNpc/CombatNpcManaFunc.cs` 新增 `CombatNpc.GenerateMana`，接收五行和数量，返回实际生成数。复用 `CombatBackpack.EmptyCells()` 和 `PlaceMana`，用 `Scene.Soul` 从有效空格不放回选位。0 MP、2 个空格、请求 3 枚时应落下 2 枚，MP 仍为 0，卡牌、伤势、软尘和原有灵元均不被覆盖。
- [x] 1.2 在同一文件复用 `DrawMana` 的按亲和取色逻辑。随机模式按目标当前五行权重逐枚取色，负权重归零，全零均匀取色。指定色直接生成。五项各 100 时每色 20%，仅木有权重时随机只得木，指定土仍得到土。保持原抽灵选格与取色的随机调用顺序。
- [x] 1.3 在 `Scripts/Game/Domain/!Global/API/Combat/Action/CombatManaAction.cs` 的 `CombatBaseFunc` 新增并注册 `GenerateMana`，类型 `APIType.Action`，作用域 `Scope.CombatNpc`。按 `Domain:NpcDomain`、`Element:String`、`Amount:Int` 接参，用 `APIMgr.Instance.GetTargetNpc` 解析目标并按角色 ID 去重。仅 `None` 表示随机，定向接受 `Jin/Mu/Shui/Huo/Tu`。未知元素、软尘、非正数量、无有效目标时生成 0 枚。
- [x] 1.4 在生成路径记录请求量、实际落格数、坐标和元素。生成不调用 `DrawMana`、`Convert`、`ChangeMP` 或直接充卡，不产生耗灵伤，不派发 `OnBaseManaDraw`、`OnManaDraw`。后续扫描真正充卡时才派发 `OnManaCharged`。对照同一角色 1 MP 先生成 1 枚再正常抽取 1 枚，MP 依次为 1、0，只有后者触发成功抽灵。
- [x] 1.5 在 `Data/Action/Action_Ling_Mana.json` 新增 `action_generate_mana`「生成灵元」，沿用相邻条目的 `Tca`、`ParamDefs`、评分和目标倍率结构，填写随机及五种指定色标签、数量选项、说明与 `LuaTemplate`。制卡时可选自己或对手、随机或指定五行、生成数量。保留原有 `action_draw`、`action_convert` 和 `action_reduce_mana`。
- [x] 1.6 通过 `Scripts/Game/Domain/!Global/API/APIMgr.Export.cs` 的 `APIMgr.ExportLua` 同步 `Data/LuaScripts/CombatNpc_Action.lua`。导出的 `GenerateMana(ctx, Domain, Element, Amount)` 参数顺序与制卡模板一致，已有 `Draw` 包装与耗蓝行为保持原样。
- [x] 1.7 在 `Data/Card/CardBaseLing.json` 新增「万用转化」，用 `Active`、`FaShu`、单格形状和 `ManaCost` 中的 `None = 1`。在 `Data/Card/Lua/` 新增同 ID 的脚本，`Apply` 仅调用一次 `GenerateMana(ctx, "Self", "None", 1)`。卡面写明支付 1 枚任意灵元、随机生成 1 枚、不耗 MP。已蓄满且有空格时，0 MP 也能换回 1 枚，允许同色，不重复扣费。
- [x] 1.8 在 `Data/Practice/GongFa/LingBase.json` 给 `Ling_WuXinLunZhuan` 增加 `Threshold = 0`、`Type = Card` 的固定奖励，`RefId` 指向万用转化。保留 5×5 一级布局、扩圈扫法和后续配置。玩家拿到 0/150 的书时只有一份待领，包里还没有法术。

## 2. 用人物模板创建首位修士，按玩家身份入世

- [x] 2.1 在 `Data/Trait/` 新增出身词条「农户之子」，按已有特质结构配置 `Type = Npc` 和一条 `StatModifiers`，属性 `JiYuan`、类型 `flat`、数值 1。初始仅由模板指定，常规人才池份数为 0，不附赠卡。基础机缘 10 时显示 11，基础 8 时显示 9，重复开关紫府不叠加。
- [x] 2.2 在 `Data/Trait/SpiritRoot.json` 增加独立的「地灵根」，沿用 `spirit_root` 分类和互斥组，`Numbers` 记录修炼速度加成 100%，常规人才池份数设为 0。保留「土灵根」原定义，两者 ID 相异。地灵根不偏向土、不附赠卡。
- [x] 2.3 在 `Data/Npc/` 新增一份 `NpcDefine` 人物模板。`InitCultivationLevel = 1`，`InitialTraits` 指向「农户之子」「勤勉」和「地灵根」。`InitStat` 内 `JiYuan = 10`，`AffinityJin`、`AffinityMu`、`AffinityShui`、`AffinityHuo`、`AffinityTu` 各填 100。模板只填基础值，机缘的第 11 点由词条提供。
- [x] 2.4 同一模板只配置一本 `Ling_WuXinLunZhuan`，`InitGongFa` 明确 `CurrentPoint = 0`。按模板格式让 `MainGongFaId`、`InitCardPlacements` 和功法绑定指向同一册，试战固定在 (3,3)，不预放法术或装备。模板编辑器可正常读取与导出，原试战所需的主功法检查继续有效。
- [x] 2.5 在 `Data/GlobalSetting.json` 只增加开局人物模板 ID 引用，使用 `StringValue`。从 `GlobalSettingMgr.GetString` 读取该 ID，经 `NpcDefineMgr.Instance.Get` 查模板。换引用即可更换模板，无需维护第二份人物属性表。缺少模板、功法、奖励或特质时指出具体 ID。
- [x] 2.6 经 `NpcDefineMgr.ToBirthContext` 取得模板出生参数，在调用 `NpcMgr.Birth` 前设置 `AssemblySource = NpcAssemblySource.Player`。由 `InitGongFa` 授书，不调用试战用的 `NpcMgr.Assemble`，不套用模板战斗摆位，不修改模板原件。新局持有 1 本 0 点功法，丹田为空，法术、行为卡和已占格均为 0。
- [x] 2.7 在 `NpcSystemCultivation.OnEntityBorn` 中逐项合并灵魂初值和模板 `InitStat`，将同一组基础值写入属性系统与 `NpcCultivationData.Affinity`。开局 `GetAffinity()` 读出五项 100，`CultivationMgr.SettleWeek` 读取的先天平均值为 100。未配置的项保留原生成值，战斗临时加成不回写。
- [x] 2.8 在 `Plane.cs` 与 `PlaneSystemNpc.cs` 给玩家提供入世入口，复用已有落点筛选、种子和出生顺序，经 `NpcMgr.Birth`、`NpcSystemPosition.TryPlace` 完成登记。角色 ID 能同时查询到真实位置和主位面成员。原 `Spawn` 对普通生成来源的限制保持不变。
- [x] 2.9 处理无落点、配置引用无效及创建中断，复用 `CleanupFailedWorldBirth` 等现有清理流程。失败可返回首页，已有角色不受影响，重开不继承失败局的卡和奖励。
- [x] 2.10 沿用 `CultivationMgr.AddCultivation` 和 `GongFaSystemReward`，区分三种来源。玩家的 0 点奖励待领，普通生成角色自动领，试战模板只装显式条目。对照 `Scripts/Tests/CultivationRewardTests.Birth.cs` 的固定节点示例，保留按册去重及持有者检查。

## 3. 从首页进入真实人物格

- [x] 3.1 在 `../scenes/home/test_home.tscn` 和 `../scripts/client/ui/TestHome.cs` 增加「开始新游戏」。在 `GameBootstrap.cs` 的 `ClientHostMode` 和 `Navigate` 中区分新局与地图测试，复用 2D 探索场景。连续点击只切换一次，原工具和直接启动入口仍可用。
- [x] 3.2 在 `ExplorationSession.cs`、`ExplorationView.cs` 接入玩家出生，成功落地后绑定 `_npcId`，再读取首帧。新局不调用演示角色创建流程，不显示收徒测试入口。退出时释放所持世界、窗口、订阅和待执行的计时回调，返回首页可再次开局。 由探索界面统一接收组件信号，退出时释放人物格、共享卡组与本局窗口。
- [x] 3.3 建立独立的人物格 `.tscn`，在 Godot 中可单独打开、调整构图和预览。将修士做成 `Character.tscn` 实例，预留人物菜单挂载位置。沿用 `ExplorationArt.cs` 和共享资源入口，准备草原近景、左下盘坐人物与独立图标，记录来源、路径和用途。远景保留灰雾，无专属近景时用真实地形和名称回退，修士仍可交互。
- [x] 3.4 在 `ExplorationMap.ZoomAround` 和 `exploration_view.tscn` 接入可逆渐变。新局直接显示人物格，缩小返回地图，再推近取 `ExplorationSnapshot.Position`。只选中邻格再推近时，近景依旧属于当前修士脚下地块，日期和位置不变。 探索场景负责挂载独立人物格和切换输入，过渡时不重复创建修士。
- [x] 3.5 在 `ExplorationHud.cs` 按当前修士读取 `BehaviorCardMgr.GetCards`。用 `BehaviorCard.tscn` 显示单张牌的内容、耗时周数和可用状态，点击发出选择信号。`BehaviorCardGroup.tscn` 负责增减、排列和转发选择。两个视角共用同一个卡组实例，从地图底部移到人物格中右侧横排，缩回时保留单卡实例、顺序和状态。无牌不显示空框，不发放「修炼」。

## 4. 从高亮人物进入紫府

- [x] 4.1 `Character.tscn` 负责高亮与悬停，内挂 `CharacterMenu.tscn` 管理菜单。用两个 `CharacterMenuButton.tscn` 实例分别显示「信息」「紫府」。从人物移到按钮时菜单保持可用，移开重入不重复创建。每次点击只向 `ExplorationView.cs` 转发一次功能请求，不选中底层地块。
- [x] 4.2 在独立的 `CharacterInfo.tscn` 中显示当前修士的出身、性格、灵根和属性，关闭时由宿主恢复人物格。「信息」读取「农户之子」「勤勉」「地灵根」，通过 `GetJiYuan()` 和 `GetAffinity()` 展示机缘 11、金木水火土各 100。出身显示「农户之子 · 机缘 +1」，紫府属性栏同样显示机缘 11。不在 `NpcBioData` 重复存出身或由界面再次加点。
- [x] 4.3 从当前会话的 `NpcId` 取回已登记角色，打开 `../scenes/loadout/player_card_loadout.tscn` 并调用 `PlayerCardLoadout.Open`。参考 `OpenRecruitment` 暂停地图输入和续行。关闭只返回人物格，角色失效时不打开其他人的背包。 由探索界面接收「紫府」信号并管理窗口，按钮不自行创建角色或会话。
- [x] 4.4 在 `PlayerLoadoutAttributes.ShowCharacter` 中补齐未装主功法时的境界显示依据。开局按首位修士的境界等级和初始功法道途解析名称，人物信息与紫府在空丹田时都显示练气期，不提前设置出战主功法。

## 5. 装书、点领、摆放和保存

- [x] 5.1 在 `PlayerLoadoutGrid.cs` 让 `_Draw`、`ReadDrop`、`PreviewDrop` 和 `_DropData` 共用人物图落点范围。仅在空丹田且拖入合法功法时放宽命中。松在人物上身和丹田都能吸附中心，松在图外或取消仍为空丹田。
- [x] 5.2 复用 `PlayerLoadoutEditing.cs` 中的 `ApplyPlacement` 与 `RebuildDraftSpace`。装书后在属性栏下方绑定该册 `CultivationRewardMilestones`。未保存时即显示 25 个有效格、居中的功法和可点击的 0 点节点。
- [x] 5.3 在 `PlayerCardLoadout.ClaimRewardCard` 成功后，沿用 `SyncOwnedCards` 和 `Refresh`，定位实际新增的法术实例，切到法术栏并滚入可见范围。保留主功法草稿，重复点击或从详情提前领过都只有一张，不能覆盖旧领取记录。
- [x] 5.4 保持 `PlayerLoadoutEditing.Save` 与 `NpcSystemBackpack.SaveDraft` 的手动提交。拖到中心占用格时拒绝落位，拖到合法空格时显示未保存。交付说明列出未保存退出与保存后重开的差别，两条路径都保留已经领取的法术。
- [x] 5.5 在 `../README_GODOT.md` 补充新游戏操作路径与预期画面，在 `Docs/角色/开局体验与五行轮转功.md` 同步人物模板、农户之子、五行各 100 和万用转化的生成规则。保留后续修为计数的待定项。交付时列明原文件改动，附上下方手动验收路线。

## 手动验收路线

**看场景和信号。** 在 Godot 单独打开人物格，展开修士、菜单和两个按钮实例。进入新局后连续悬停、移开、再点信息，确认只开一个窗口。用已有行为卡的修士往返缩放，观察远程场景树中卡组和单卡仍是原实例，顺序、周数和可用状态不变。

**看人物。** 在 Godot 按 F5，点「开始新游戏」。鼠标移到高亮修士，点「信息」。应看到练气期、农户之子、勤勉、地灵根。机缘 10 加 1 等于 11，五项亲和各 100。再点「紫府」，属性栏仍显示机缘 11，丹田为空。

**第一次装配。** 将唯一一本《五行轮转功》拖到人物上身，背包展开 25 格。点下方 0 点节点，法术栏显示一张「万用转化」。重复点击仍然只有一张。把它拖进空格，停留超过 30 秒，日期仍为开局日期，功法仍是 0/150。

**退出与重开。** 先不保存就关闭紫府，重新打开应仍持有书和法术，摆位回到空丹田。重新装书，确认 0 点无法重复领取。将法术放进空格并保存，再次打开应保留两张卡的位置。缩回地图、选中邻格、推近回到修士所在格。最后返回首页另开新局，恢复到只有一本书的状态。

**单独看战斗效果。** 从角色模板编辑器进入试战，让已蓄满的「万用转化」在己方 MP 为 0 且有空格时发动。观察原有 1 枚灵元被支付，格上随机生成 1 枚，MP 仍为 0。再对照指定土灵元、仅余 2 格时请求 3 枚，以及正常「汲灵」扣 MP 三种情况。试战不属于开局前 30 秒的必经步骤。
