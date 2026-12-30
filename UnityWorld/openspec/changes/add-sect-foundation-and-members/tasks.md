# Tasks

路径相对 `UnityWorld/`。文件与接口见[设计](design.md)，验收依据为[组织基础结构](specs/sect-runtime/spec.md)、[成员系统](specs/sect-membership/spec.md)和[新局](specs/new-game-opening/spec.md)。下列测试随实现维护，编译、运行及客户端验收按用户授权执行。

## 1. 组织定义与对象

- [x] 1.1 新增 `Scripts/Game/Data/Defines/SectDefine.cs` 和 `Mgr/SectDefineMgr.cs`，继承现有定义基类，接入 `GameDataMgr`。新增 `Data/SectDefines.json` 与 `Data/GlobalSetting.json` 的 `OpeningSectId`，核对该键能找到唯一的开局定义，`OpeningNpcId` 仍指向原修士模板。
- [x] 1.2 在 `Scripts/Game/Domain/Object/Sect/` 新建 `Sect.cs`、`SectMgr.cs`、`Systems/SectSystemBase.cs`。按 `NpcSystemBase<T>` 提供 `Register`、`GetData`、`Unregister` 和 `ISaveTable` 接入。核对实例号由管理器发放，定义号与实例号分开，`ToString()`、`LogAllInfo()` 能标识具体组织。
- [x] 1.3 实现 `SectBaseData`、`SectMemberData` 及其 `Log()`、`Clone()`。分别由 `SectSystemData`、`SectSystemMember` 按组织编号管理。`long CreatedWeek` 取创建时的世界累计周，`long? FoundedWeek` 初始为 `null`。检查复制后两项各保留原值，改动名册副本不会影响原集合。
- [x] 1.4 在 `WorldMgr.Assemble` 中于 `NpcMgr` 之后注册 `SectMgr`。让 `Create`、`Add` 和读档接入共用完整登记流程，配对调用 `StatMgr.CreateBlock`、`RemoveBlock`。在 `Remove` 和 `End` 清理两表与实例。用同一定义创建两个空组织，核对登记互相独立，移除一方不影响另一方，重建世界后名册为空。
- [x] 1.5 按[设计第 5 节](design.md)逐一创建 11 组共 22 个同名文件和空类。原有仓库、传承、领地、特质、行为、故事六组，补入 `Unlock`、`Assignment`、`Building`、`Production`、`Research` 五组。逐项核对文件名、类名、命名空间和用途注释。预留类均无字段、方法或运行时登记，`SectMgr` 只持有 `DataSystem` 与 `MemberSystem` 两个业务系统。

## 2. 成员与培养入口

- [x] 2.1 在 `SectMemberData.cs` 和 `SectSystemMember.cs` 用 `partial class Sect` 提供 `MemberCount`、`GetMemberIds()`、`HasMember`、`TryAddMember`、`RemoveMember`。核对重复加入、移出非成员和加入未登记临时角色均失败，查询结果不能修改原名册。
- [x] 2.2 在 `NpcMgr.RemoveCore` 注销实例前清除成员引用，兼顾世界逆序清理。检查注销甲后名册只剩乙，移出乙后组织仍存在，乙的世界位置与个人持卡不变。
- [x] 2.3 在 `SectSystemMember` 实现 `StartTraining` 并由 `Sect` 转发。先判断成员资格，再委托 `TrainMgr.Create`。核对拒绝非成员不创建培养，重复请求同一成员返回原轮次，另一个成员的日期不变。
- [x] 2.4 在 `Scripts/Tests/SectTests.cs` 补齐第 1、2 组的对象与成员用例，从现有 `TemplateBackpackTests.Run` 接入并清理独立夹具。覆盖开局模板修士与 `TalentMgr.Recruit` 产生的修士，断言入册不重复生成角色、不再次扣减仙苗库存，组织名册与招募记录可分别查询。检查成员加入和个人培养耗周都不会写入建宗周。

## 3. 新局与培养绑定

- [x] 3.1 调整 `../scripts/client/exploration/ExplorationSession.cs` 的正式新局分支。先创建并绑定玩家组织，再调用 `SpawnPlayer()`、`TryAddMember(actor)` 和 `StartTraining(actor.Id, "opening")`。检查每一步的实际结果，失败沿用会话清理。核对成功时只有一名成员、一轮开局培养，世界和培养日期均未推进，建宗周为空。
- [x] 3.2 在 `ExplorationSession` 分开保存本局玩家组织与可解除的当前成员、培养引用。保留 `CurrentPlayer()` 作为培养界面的修士查询。核对重新进入同一成员时取得原轮次，未绑定时不自动选取名册首位。
- [x] 3.3 在 `../scripts/client/GameBootstrap.cs`、`../scripts/client/ui/exploration/ExplorationView.cs` 和 `ExplorationSession.cs` 区分解除培养绑定与退出整局。检查仅解除绑定时不调用 `TrainMgr.Finish`、`WorldMgr.End`，返回首页和加载失败仍完整清理，测试入口仍独立管理自己的世界。
- [x] 3.4 在 `../scripts/client/ui/PlayerLoadoutHostCheck.TutorialCombat.cs` 的新局检查中核对组织、成员、培养引用一致，地图、人物信息和紫府仍显示同一人。通过会话入口验证解除再绑定后，组织、个人日期和故事进度不变。无需新增山门或世界界面。

## 4. 存档与恢复

- [x] 4.1 实现 `SectMgr.Save/Load/AfterLoad`。保存管理器发号数据、组织编号到定义编号的映射、属性块和两张系统表。在 `SaveMgr.Tables.cs` 沿用正式实例编号筛选，使用 `WriteAllTables`、`ReadAllTables` 和 `PendingData`。检查基础资料、名册均按原号恢复，11 组预留类均不参与序列化。
- [x] 4.2 在 `SaveModel.WorldRecord`、`WorldMgr.Save` 与 `ExplorationSession.Save/Load` 统一使用必填的 `int PlayerSectId`、可空的 `int? ActiveNpcId` 和 `int? TrainId`，替换原修士字段 `PlayerId`。核对先恢复组织，有当前培养才生成个人培养快照。无当前培养时不取名册首人、不补开轮次。
- [x] 4.3 调整 `SaveMgr.Validation.cs`、`SaveMgr.Actors.cs` 和 `SaveMgr.Stories.cs`。存档头检查组织号及可选编号，正式接入后核对组织、所有成员引用和各轮培养。`ValidateTraining` 仅在指定当前轮次时检查它与当前成员的匹配，始终执行整张培养表和故事队列的原有校验。用缺失组织、非成员或轮次不匹配的档案确认读取失败并指出相应编号。
- [x] 4.4 更新 `WorldSaveTests.cs`、`WorldSaveTests.Tables.cs`、`WorldSaveTests.World.cs` 和 `HealthGameplayTests.RoundTrip` 中直接受影响的调用与夹具。保留独立管理器用例及原有位置、伤势和培养断言。完整世界用例让当前修士排在第二位，存读后核对原组织、名册、轮次、日期和招募来源。
- [x] 4.5 在 `WorldSaveTests` 中分别准备无人培养、有两轮培养但未绑定当前轮次的独立存档。核对读档时两项可选引用仍为空，未结束的轮次按原号完整保留。用未建宗与已记录建宗周的夹具核对创建周和建宗周分别往返，不引入建宗玩法。

## 5. 创世配置与地区预摆

第 5～7 组对应[创世分布与人物入世](design.md#创世分布与人物入世)。保留第 1～4 组的完成记录。独立散修和组织随机成员都直接生成，培养推演、自动配卡和背包数学模型暂缓。

- [x] 5.1 为 `SectDefine` 和独立人物的 `NpcDefine` 接入可选 `InitialPlacement`，为组织分开读取 `FixedMembers` 和 `RandomMembers`。在定义测试中核对固定组的模板引用和数量、半径默认值，随机组的种族、境界、人数范围、半径和标签。确认现有 `opening` 仍可加载，错误引用和无效范围能定位到定义。
- [x] 5.2 在 `RegionDefine` 支持 `SectLayout`、`NpcLayout`，沿用地区相对坐标。补地区布局样例和地图数据测试，核对同一地区摆两次时各自平移，预摆组织和独立人物分别计数，已有地标保留。
- [x] 5.3 在主地图地形、地区与地标确定后规划出生位置。补选址测试，覆盖固定坐标、地形与标签筛选、地标条件、逐格概率、同模板间距和全图数量。验证同种子落点一致，预摆两处且保底三处时只补缺额，达到上限不再追加，保底失败指出缺口。
- [x] 5.4 在 `Data/GlobalSetting.json` 增加独立散修分布列表 `IndependentNpcs`，接入种族、初始境界、可选标签和选址规则。用两处独立落点和一个三人随机组核对散修人数只取本组入选落点数，不占成员配额，无需指定 NPC 模板。

## 6. 空构筑入世与组织名册

- [x] 6.1 接通指定人物的正式登记与计划落位。用空构筑和完整配装两种模板验证身份、境界、特质与已有内容均保留。空模板不要求主功法或摆位，完整模板仍校验原配装，临时试战角色仍不能入册。
- [x] 6.2 从 `TalentMgr.Generation.cs` 复用性格、常规禀赋抽选及互斥规则。创世批次只用可用库存，排除附卡特质，不消耗候选或重复加赠。在 `TalentPoolTests` 覆盖已持有、候选预留和同批分配，核对性格不重复、名册不变、原招募仍可授卡。
- [x] 6.3 为独立散修和 `RandomMembers` 共用正式出生流程，直接传入种族、初始年龄、境界和先天特质。覆盖两种来源，验证身份、外貌、性格、亲和与指定境界已生成，修为为零，只有一份 `InitialCardIds`，无额外卡牌、装备、功法或摆位。核对没有培养轮次，空构筑仍受闭关和进战校验。
- [x] 6.4 在选中的地格安置独立散修。用相同种子与配置验证人物资料及落点可复现，散修已经正式登记、可以移动、没有所属组织，不会再次全图随机选格。
- [x] 6.5 每个组织实例先建空名册，按固定数量和随机组人数范围逐人落地后调用 `TryAddMember`。在 `SectTests` 覆盖同模板不同组织、半径为零同格和正半径可达范围。验证一名固定金丹加三名随机筑基共四个独立编号，组外散修不入册，不自动建宗、占地或开始培养。
- [x] 6.6 按位面和地格查询在场人物，按人物查询所属组织。补同格独立人物、异地同门的用例，核对移动后原格和新格的名单，退会只改变归属，注销后不再返回该人物。

## 7. 正式新局与读档

- [x] 7.1 在正式新局接入一次创世安置，补含独立散修、独立指定人物及固定和随机成员混合组织的配置与用例。核对玩家首位修士仍按原规则落地且只入册一次，保留开局功法与教程，只有他进入培养。确认世界日期和仙苗名册未改变，纯地图预览不创建世界人物，重开不遗留实例。
- [x] 7.2 在 `WorldSaveTests.Sects.cs` 覆盖空构筑散修和混合名册存读。移动一人、移出另一人后存读，核对玩家组织、各人编号、境界、禀赋、位置、归属和基础行为卡实例不变，未重抽人物、重发卡牌、重复占用库存或推进时间。
