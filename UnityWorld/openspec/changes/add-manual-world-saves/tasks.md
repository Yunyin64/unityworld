# 手动存读档实施清单

[设计与 NpcMgr 示例](design.md) · [世界存读](specs/world-save/spec.md) · [探索保存](specs/exploration-ui/spec.md) · [首页读取](specs/client-test-home/spec.md)

路径默认从 `UnityWorld/` 起算，`../` 指向仓库根目录。下列新增文件、字段和方法为拟议实现。验收步骤列出预期结果，尚未执行。

## 1. 让两组管理器共同读写一份档案

- [x] 1.1 在 `Scripts/Game/Save/SaveModel.cs` 定义当前格式标识、世界记录和各管理器记录。给 `SaveMgr.cs` 增加一次操作内的具名读写，按管理器与成员区分记录。用两个同类型表和一个空表验证读回原键，重复写同一表和缺少必需表都能定位。
- [x] 1.2 在 `Scripts/Core/Base/Interface/IDomainMgrBase.cs` 保留 `IEnumerator Save()/Load()`，给 `IGameplayMgrBase.cs` 补齐存读入口，两组增加 `AfterLoad()`。分离 `LogMgr.cs` 的日志导出。用各一名领域和玩法管理器确认均可参与且没有额外日志文件进入档案。
- [x] 1.3 在 `Scripts/Game/World/WorldMgr.cs` 统一驱动两组枚举器到结束，隔离存读期间的行动、周推进和 `Tick`。用跨两次迭代的记录验证最后一条也已写入，所有 `Load()` 结束前没有任何 `AfterLoad()`，成功和中断后均可再次发起操作。
- [x] 1.4 由 `SaveMgr` 使用 `System.Text.Json` 和调用方提供的目录，先写同目录临时文件，再替换指定档。用隔离目录验证首次写入、覆盖、写入中断、替换失败和截断文件。失败不改变原档，临时文件不进入读取列表。
- [x] 1.5 在 `Scripts/Tests/WorldSaveTests.cs` 新增核心存读用例入口，在 `Program.cs` 接入独立的 `--world-save-tests` 参数。按当前 Console 工程编译范围检查用例可发现，所有测试读写均指向独立目录。

## 2. 让正式系统表可自动收集

- [x] 2.1 在 `NpcSystemBase<T>`、`CardSystemBase<T>` 提供按原键导出和接收待恢复数据的能力。在 `SaveMgr.WriteAllTables/ReadAllTables` 按传入管理器发现系统，缓存访问方式。用新增测试系统验证无须修改管理器的表清单，第二局取到新系统实例。
- [x] 2.2 区分正式表、显式处理的特殊表和可推导表。用 `NpcCardData` 草稿、`NpcInventoryData`、嵌套的 `NpcPracticeData` 和临时 `ContestData` 验证无重复记录，普通持久化属性可随表往返。
- [x] 2.3 在存档序列化规则中处理字段、私有写入、坐标键、保序列表和专用实例编号。以 `NpcAppearanceData.Height`、`NpcPositionData.BirthOrder` 和六边形坐标验证值不丢失。确认对象引用、计算属性和事件委托没有进入文件。
- [x] 2.4 给 `SaveMgr` 补充必需数据、定义、编号及引用检查。在核心用例中分别准备不支持的格式、重复编号、缺失定义及悬空持卡。每种失败均指出对应数据，后续有效档仍可读。

## 3. 分开新局创建和旧世界恢复

- [x] 3.1 拆分 `WorldMgr.Initialize()` 中的公共装配与创世逻辑，给读档提供只装配服务、定义和空管理器的入口。核对新局仍创建一次主大陆，读档不调用 `CreateMainPlane()`，失败能清理并再次开局。
- [x] 3.2 在 `WorldTime.cs` 恢复世界种子、已过周数、物理时钟，用 `WorldCalendar(long)` 恢复日期。用已有世界周历用例的年界日期验证读取不触发周与节气通知，下一周才正常跨年。
- [x] 3.3 在 `Core/Utils/Math/Rng.cs`、`PlaneIdGenerator`、`RegionMgr` 等编号分配处按世界恢复需避开的编号与计数。用离开过角色、失去过奖励卡、重复读档的世界验证后续发号安全，且前一局静态记录不污染本局。
- [x] 3.4 处理 `ISoulBase.cs` 中的 `SoulData` 和各模块读档后随机源。保留原身份及已生成字段，为未决探索、修炼、战斗、疗伤和掉落重新取得随机源。用可区分的测试随机输入验证新结果可变、已抽候选不变，固定种子出生规则保持原样。
- [x] 3.5 为 `PlaneMgr`、`PlaneSystemTile`、`RegionMgr`、`LandMarkMgr` 接入原编号地图恢复。用主大陆和副位面核对地形、水文、通行、区域占地、多地标顺序与状态，重建的查询索引均指向原记录。
- [x] 3.6 在 `AuraDaoMgr` 和地块数据中分别还原原初快照、当前元气、修正来源和剩余时间。用原初 10、当前 7 的地块验证偏差为 −3，继续一次时步只应用一次修正。

## 4. 恢复持有物、功法和角色

- [x] 4.1 在 `CardMgr.cs` 提供原编号装配路径并接入各卡牌系统表，恢复 `DefineId`、`ParentCardId`、堆数和独立变化。用两张同名卡、一件装备及其招式验证身份不合并，卡的主关键词仍通过现行校验。
- [x] 4.2 在 `GongFaMgr`、`BehaviorCardMgr` 下用各自的 Data 持有每册进度和每张行为卡次数，保留 `GongFa.CurrentPoint`、`BehaviorCard.UsageCount` 访问入口。与 `EquipMgr`、`ItemMgr` 一起核对附属实例沿用卡号，读档不重复生成物品或扣减堆叠数量。
- [x] 4.3 在 `GongFaSystemReward.cs` 和 `GongFaRewardData.cs` 恢复候选顺序、属性条目、选择结果与实际发卡编号。用已领、待领、同一门槛多项和奖励卡已离手四种记录验证不重抽、不补发。
- [x] 4.4 在 `NpcMgr.Save()/Load()` 处理管理器自身状态及正式角色灵魂记录，调用通用表读写。按旧编号准备本次角色，用生理、基础外观、性格、先天亲和和修为检查读回值。不得重跑出生或套用开局模板。
- [x] 4.5 在 `NpcMgr.AfterLoad()` 按 `AllCardIds` 重建 `AllCards`，经 `NpcSystemBackpack.Commit` 接回持卡与摆位，重建物品查询。验证主功法、候补、转向、中心与扩展格、待腾位伤势、行为卡持有者均与原局一致。
- [x] 4.6 按 `StatMgr`、`StatBlock`、`NpcSystemTrait.Register` 和 `TraitMgr` 的职责恢复基础属性、特质及授卡关系和独立永久修正。用机缘 10 加 1、限时特质和换书后保留的属性验证连续存读两轮仍只生效一次。
- [x] 4.7 由 `NpcMgr` 完成实例接入，经 `NpcSystemPosition`、`PlaneSystemNpc` 恢复成员和 `NextBirthOrder`，经 `NpcSystemBehavior` 恢复行动类型、计时与进度。验证未落地者不入位面，50/100 行程可继续，最大序号 2 的角色离开后下一个序号仍为 3。

## 5. 接回培养、叙事与仙苗

- [x] 5.1 在 `TrainMgr` 下以培养 Data 保存每轮身份、定义、原修士和起止周，读档后恢复 `byId` 与 `byNpcId`。验证两种查询返回同一轮，世界周与个人日期分离，恢复不调用 `Create()` 初始化狼妖池。
- [x] 5.2 在 `StoryMgr` 自身的 Data 保存叙事时钟、周期累计、遭遇计数。在 `NpcStoryData`、`FatePool`、`KarmaPool` 保留到期顺序、条件和已抽集合。验证池空不重新注入狼妖，同刻宿命只按原顺序触发一次。
- [x] 5.3 在 `Story.cs`、`StoryMgr.Options.cs`、`NpcSystemStory.cs` 按编号和执行阶段恢复其他人物的当前故事与队列。用 `StoryOptionTests.Queue.cs` 同类独立夹具验证待答和排队分别恢复，不重放脚本动作或战果，监听只登记一次。
- [x] 5.4 在 `TalentMgr.cs`、`TalentCandidate.cs` 还原当前名册、投放与加赠、已招来源。分开开榜和 `EraMgr` 换代监听。验证已招者不会回到待选列表，库存一致，正式换代仍只生成一次名册。

## 6. 接入正式游戏

- [x] 6.1 在 `../scripts/client/GameBootstrap.cs`、`exploration/ExplorationSession.cs` 增加首页读档交接和世界保存入口，解析 `user://Saves`。恢复玩家与原培养，核对 `CurrentPlayer()`、日期和位置后才生成首帧。失败释放本次会话，下一次可正常进入。
- [x] 6.2 在 `../scenes/home/test_home.tscn` 和 `../scripts/client/ui/TestHome.cs` 增加「读取游戏」及空档、失败反馈。验证初始首页不创建世界、连点只进一次、配装测试会话会先释放，另开新局不覆盖手动档。
- [x] 6.3 在 `../scenes/exploration/exploration_view.tscn`、`ExplorationView.cs` 和 `ExplorationHud.cs` 给人物格和地图共用「保存游戏」。核对读档和新局两种入口均能保存，测试工具没有正式写档入口，紫府的保存仍只确认配装。
- [x] 6.4 将保存限制接入 `characterWindow`、`_submitting`、待答故事、临时对手和演出状态。核对事件、整备、战斗、修炼和疗伤演出期间无写档和延迟补写。保存期间不会自动推进下一周，写入失败可重试。
- [x] 6.5 在 `../README_GODOT.md` 补充保存位置、手动存读步骤和预计现象。以 `PlayerLoadoutHostCheck.TutorialCombat.cs` 为现有操作参考，用独立的验收档核对说明能区分探索前、战后及疗伤后状态。

## 7. 跨系统验收

- [ ] 7.1 核心往返验收覆盖完整地图、视野外角色、名册、原编号和已结算结果。以存前领域查询为基准核对读档、再存再读和下一次有效行动，记录整份文件大小、读写耗时与峰值占用。
- [ ] 7.2 跨进程验收从首页新游戏开始，装书、领「万用转化」、摆位并确认，在人物格手动保存。探索打狼后不再保存，退出重开读档。预期回到探索前，卡牌不重复，狼妖机会还在。
- [ ] 7.3 读档后再次探索并打完狼妖，从地图手动保存并重启。预期探索的 4 周只计一次，战果、伤势、掉落均不重放。用有伤势的角色完成一次有效疗伤后再保存和读取，核对耗周、次数与已治疗的伤势。
- [ ] 7.4 分别覆盖中途写入失败、损坏文件、读档装配中断和重复切换首页。确认原档可用、无半个世界残留、无旧回调，新游戏及原有工具仍能进入。
