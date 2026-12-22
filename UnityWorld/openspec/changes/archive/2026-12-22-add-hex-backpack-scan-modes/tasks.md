# 六边形战斗背包实施与验收

按 [设计与改动清单](design.md) 执行。第 1 节结果见[基线与扫描样本](baseline.md)。命令从仓库根目录运行，`UnityWorld/` 内的类按设计文档链接定位。下文提到的新增字段名均为提案命名。

## 1. 建立可复查的现状

- [x] 1.1 核对 `UnityWorld/Data/Practice/GongFa`、`Data/Card` 和 `Data/Npc` 的 ID 关系。输出缺失 ID、引用文件、是否有同名单卡脚本。将[现有 3 个模板阻塞](design.md#data-check)与新增问题分开，不能自动生成占位功法、脚本或换用同名卡。
- [x] 1.2 在相同源数据下记录 `--backpack-model-tests`、`--backpack-tests`、`--backpack-timing-tests`、`--template-tests`、`--tca-tests` 的基线。按组独立启动并核对实际执行到的断言，缺功法时记录第一处失败和受影响范围。
- [x] 1.3 在 `BackpackModelTests.RegisterGongFa` 及相邻测试夹具中准备无正式内容依赖的单格、横三格、七格本体、6×4 非方盘及向上扩包样本。按[顺序图](figures/scan-modes.svg)独立列出期望坐标，确认预期不从被测排序器生成。

## 2. 六边格、形状和坐标

- [x] 2.1 在 `BackpackDefine.cs` 的 `BackpackCoordinates` 集中处理错行坐标、原主包原点、轴坐标互转、六邻和格距。用 `BackpackModelTests.cs` 验证正负奇偶行往返、每个方向的反向、同格距 0、六邻距 1、首圈去重后 6 格。
- [x] 2.2 在 `EnumTypes.cs` 调整 `BackpackRotation` 的有效六档，在 `Rotate`、`RotateShape` 与 `GetCells` 处理本体、扩展、抓取格的同一变换。断言一次为 60°，六次精确复原，连续右转和直接指定结果相同，对称牌仍记朝向，无效值被拒。
- [x] 2.3 核对 `ShapeDefine`、`ShapeDefineMgr`、`CardDefine.GetShape`、`CardBaseData` 和 `NpcSystemCard.ValidateCard`。以初始形状为唯一来源，允许有空角、扩展负偏移。用合法本体、重复本体、空本体、重叠扩展、缺失引用和独立副本用例验证加载与诊断。
- [x] 2.4 按已确认的内容轮廓逐项更新 `Data/Shape/Basic.json` 与引用夹具。将未确认的轮廓单独报出，禁止替作者改变卡形。按作者移除 `Vertical3` 后的 8 个 ID 检查本体与扩展数量、评分、权重及所有引用。给 `Docs/战斗/背包战斗现行设计.md` 补一例实际坐标与六次转向，并对照 `BackpackModelTests.RotatedPlacements`。

## 3. 主功法、角色和模板装配

- [x] 3.1 在 `CultivationDefine` 增加拟议的 `ScanMode` 枚举属性，在 `BackpackLevelDefine` 增加拟议的 `BackpackCell? ScanCenter`。更新 `GetBackpackDefinition`、`GetValidCells` 与 `Clone`。验证等级变化、非方盘、唯一单格、两格选右、圆心落空角、缺失模式和非法枚举。
- [x] 3.2 依[35 份功法分配表](design.md#data-check)修改正式 JSON，显式配置三种方式，补全所需固定格、圆心和测试配置。统计三种数量分别为 12、12、11，当下能与卡配对的每种 5 份。使用名称相同但 ID 不同的用例验证不按名字猜测。
- [x] 3.3 在 `NpcBackpackData.Clone/ToLevelDefinition`、`NpcSystemBackpack.SelectMainGongFa`、`NpcMgr.ResolveTemplateSpace`、`AssembleTemplateBackpack` 传递并校验同一份扫法与本体。验证玩家、怪物、模板 NPC 和生成 NPC，副功法或修炼选择不覆盖出战设置。
- [x] 3.4 在 `CellsFromPosition`、`SetPosition`、`JoinVitalItem`、`ComposeSpace`、`RebuildSpace` 统一换算。验证向上扩出奇数行后斜邻不翻转，向左扩包后圆心仍对应原格。两件本命物互相重合的扩展格只算一次，脱离原主包时拒绝。
- [x] 3.5 在 `NpcBackpackValidation`、`CheckFixedCards`、`ResolveEquipment` 与 `SaveDraft` 复查六向贴边、备战区、装备覆盖、招式父绑定、常驻、固定、待放伤口及 SP。扩展 `BackpackModelTests.PlayerLoadout.cs` 与 `TemplateBackpackTests.MartialAndVitalItems.cs`，证明失败不污染已保存布局。
- [x] 3.6 对齐 `TemplateDraft`、`TemplateDocumentConverter`、`TemplateEditorValidator` 和 `TemplateTrialService.Freeze`。校验并导出同名不同朝向的卡、缺失引用及本命物原点。用 `--template-tests` 和 `tools/template-editor/Program.cs` 对照静态预检与生成，保留条目编号、父装备和功法绑定。
- [x] 3.7 更新 `UnityWorld/tools/audit_backpack_content.py` 对内容有效性的判断。移除对旧兼容标注、固定 (3,3)、宽高 5、横条和等费的误判，几何真值沿用核心。运行 `python UnityWorld/tools/audit_backpack_content.py`，确认缺引用仍能准确报出。记录配置字段、方向和合法示例。

## 4. 生成顺序并结算每批

- [x] 4.1 让核心根据最终有效格生成有序批次与格到序位的反查，供编辑预览和 `CombatBackpack` 共用。为 `BatchIndex`、`BatchCount`、`ScanBatches` 等拟增只读值写清编号。断言每个有效格只出现一次，外框空洞、备战卡不参与，卡牌变更不重排整盘。
- [x] 4.2 在 `BackpackTimingTests.cs` 锁定逐行、逐列、扩圈。5×5 分别为 5、5、4 批，6×4 的两种直扫为 4、6 批。核对第二圈 (0,1) 先于 (1,0)，多格本体 3/4/12/6，七格本体跳过空圈、只剩本体也有首批。
- [x] 4.3 修改 `CombatBackpack.cs`、`CombatBackpackData.cs` 的 `IsCardCompleteAt` 及 `CombatBackpackFunc.cs` 的滑移、部署、插入和移除路径。用序位判定当下末格与越线，去掉用占格数组最后一项和 Y/X 游标做时序判断的依赖。用同一横牌在两种扫法下末格相反、跨起点、移到已过格再移到全未扫格验证。
- [x] 4.4 让 `CombatBackpackScan.TryTakeRow/AdvanceTick/FinishRow`、`CombatNpc.ScanRow` 和 `CombatScene.ScanReadyRows/FinishScanRows` 使用批次。保留基准间隔和既有公开入口。验证 9 点不扫、10 点一批、25 点两批余 5、眩晕加充能、倍率独立计时、跨轮连扫、败退后停止与原有多批压力用例。
- [x] 4.5 对照 `CombatCardScan.ResolveScanEnd`、`CombatCard.Use` 及 `Active.lua`、`FaBao.lua` 的资格与提交顺序。扩展 `BackpackCombatTests.cs` 证明先扫资源可用、后扫不追认、失败不占名额、已用额度仍解冻和处理到期、灵石和自定义主词共用额度。验证没有额外回调或费用。
- [x] 4.6 调整 `CombatBackpackManaFunc.ManaTargetDistance`，复查 `SelectManaTarget`、`AssignManaAt`、`ClearManaDustAt`、`BeginBackpackRound` 和 `DoManaDraw`。用 `CombatManaRuleTests.cs` 覆盖指定色、等距下左、格上落尘、同格清尘回补、MP 耗尽伤。核对进度不改变随机候选枚举。
- [x] 4.7 复查 `ResolveBoundaryContests`、`ResolveRowContests`、`FinishScanRows`、轮末事件和 `CombatSceneLog.Trace`。用 `TcaAlignmentTests.ShotScheduling.cs` 和计时测试验证同 Tick 两侧到期、仅一侧到期、不同批数换轮、后招交接、配对取消、射击和末批各结一次。把逐格样例与事件顺序同步到现行战斗文档。

## 5. 方向、场上变化和 TCA

- [x] 5.1 在 `Enum_Combat.cs`、`CombatBackpackFunc.ReadSlideDirection/HasSharedEdge`、`APIDomainFunc.GetDirectionalCards` 与 `CombatCardData.GrantFreezeImmunityAura` 明确固定六向的共同集合。保留适用的 All、Adjacent、Selected，显式 Up、Down 只允许滑移。用 `TcaAlignmentTests.Spatial.cs` 验证六个单向、同实例多边去重、无来源与免冻进出。
- [x] 5.2 在 `TrySlide`、`CanPlace` 和 `CombatBaseAction.SlideCard` 按整张卡逐步检查。验证六向直滑、可走方向等概率、定身、固定、待发和无路失败。对照[方向图](figures/directions.svg)验证显式上下的左优先、左堵走右、偶数层回原中线、双堵停止以及多格卡不可拆分。
- [x] 5.3 在 `APIContext`、`CombatCard.Use` 和 `CombatBaseCondition.WasCardMovedIntoSide/WasCardUsedOnSide` 保留事件当时的真实布局。用一张跨奇偶行的异形卡移动后再移动的事件链断言入阵只命中第一次，位移主语、旧新锚点和最终方向正确。整条窄带只提交一次。
- [x] 5.4 修改 `CombatReserveAction.Deploy/Recall`、`FindPlacementAnchors`、`CombatNpc.TryDeploy/TryRecall`。覆盖随机和指定候补的六向找位、近处被挡时的远处落点、无参照失败、SP 不足、候补只抽一次与原朝向清理。运行 `BackpackCombatTests.Deployment.cs`、`BackpackCombatTests.Reserve.cs` 所在套件。
- [x] 5.5 在 `FindPlacement`、`Insert`、`CollectCardSettlement`、`CombatResult.cs` 和 `PlacePendingWounds` 对齐六边格。用战后用例验证纯空位优先、普通灵元或软尘让位、相对主包原位回填、满盘保留待放、临时伤口不带回，以及试战不回写。
- [x] 5.6 逐条对照 `Action_Hun_Slide.json`、`Action_Hun_Reserve.json`、`ConditionTemplate_Spatial.json`、`ConditionTemplate_TcaExtension.json`、`TriggerTemplate_Card.json`。检查值、标签、分数、倍率、权重长度和展开脚本。通过真实 Lua 验证「流动」继续明确向下、「引魂换阵」先召回再向左部署，通用随机不选上下。
- [x] 5.7 对照 `APIMgr.Export.cs`、`CombatCard_Action.lua`、`CombatCard_Condition.lua`、`CombatCard_Aura.lua` 与 `Init.lua` 的辅助查询，检查生成说明和调用参数。同步 `Docs/战斗/TCA工作区/资料/玩法与接口索引.md` 和现有 TCA 表。运行 `--tca-tests` 确认候选、抽取与预算保持原有用途，未完成内容不被删除或运行时屏蔽。

## 6. 编辑器和玩家窗口

- [x] 6.1 在 Godot 客户端提取共用的六边格投影与逆向命中。替换 `PlayerLoadoutGrid`、`TemplateBackpackView`、`ObserverBackpackView` 的格宽取整。以格心、六边两侧、空角、孔洞、奇偶行和窗口缩放验证绘制与命中一致。
- [x] 6.2 调整 `BackpackDragPreview.SetRotation/_Input`、`PlayerLoadoutView`、`PlayerLoadoutEditing` 与 `PlayerCardLoadout`。核对本体及扩展格按同一抓取点六转，还原持有栏与备战朝向，空闲右键仍取下或拆分。使用 `PlayerLoadoutHostCheck.DragDrop.cs` 检查保存、取消、覆盖装备格和拆除本命物的失败恢复。
- [x] 6.3 在 `TemplateBackpackView`、`TemplateCardTile`、`TemplateCardLibraryPanel` 与 `TemplateEditorView.CardAuthoring.cs` 打通卡库、已有条目与形状库。用两个同名不同朝向实例验证重新拖起、冲突撤销、导出导入及试战。模板和配装预览均核对批次、起点与实际末格。
- [x] 6.4 在 `CultivationAuthoringFields`、`TemplateCardStore.BuildCultivationLayout/PrepareNewCultivation/SaveCultivationDefinition` 提供扫法与圆心点选。更新 `tools/template-editor/Program.cs`，检查尺寸不变只改圆心、改变卡形使圆心失效、保留其他等级和奖励、保存失败不写半份文件。
- [x] 6.5 在 `TcaCardAutofill.cs`、`TcaCardAutofill.Reply.cs`、`TcaEditorView.Samples.cs` 对齐功法新字段。扩展 `TcaCardAutofillChecks.cs` 的固定回复用例，检查非法方向、无效圆心、普通卡、过期回包、取消与样本重开，确认未直接写入正式数据。
- [x] 6.6 调整 `CardTip.cs`、`CardTip.tscn`、形状库及 TCA 预算和变体页的缩略图。验证同名异向卡、只换圆心、主功法与副功法、装备格、进度及下一奖励。运行 `--check-card-tip-loadout` 与 `--check-player-loadout-host`，记录真实窗口命中和重开结果，补录配装操作说明。

## 7. 战斗快照、扫光和回放

- [x] 7.1 在 `BattleContracts.cs`、`BattleSnapshotProjector` 和 `BattleObserverSession` 输出角色级静态格序、动态批次、进度、时钟与六档朝向。更新 `BattleCase.cs` 和 `tools/client-observer/Program.cs` 的间隔语义与批数统计，确保非方盘、空圈跳过、跨轮、重复读取及无事件步正确。
- [x] 7.2 在 `CombatPresentationEvent.cs`、`CombatScenePresentation.PresentationCard` 与 `BattlePresentationState.Copy` 保留事件当时的朝向、形状和占格。扩展 `PresentationCoreChecks.cs` 与 `PresentationPlayerChecks`，对照 0° 和 180° 占格相同的实例，确认同 Tick 召回、离场后仍能回放原朝向。
- [x] 7.3 修改 `ObserverBattleLayout` 与 `ObserverBackpackView.Submit/DrawManaAndScan`。验证蓝白横线、逻辑列扫光、完整功法首批与不连续圈段，切换对手时清理旧状态。暂停和充能跨轮以最新提交进度为准。更新 `ObserverVerificationDriver` 和观战视觉样例。
- [x] 7.4 调整 `ObserverCardSurface`、`ObserverCardPainter`、`ObserverManaAuraLayer`、`ObserverPresentationLayer` 的裁切、受光和事件落点。验证六向不留内部缝、缺角不遮邻牌、非等费卡按费用点亮、软尘消散和灵元飞行对齐。更新 `tools/client-observer/UI_PRESENTATION.md` 并附不同窗口宽度的验证记录。

## 8. 联合验收

- [x] 8.1 运行 `dotnet build UnityWorld/UnityWorld.csproj`、`dotnet build Xianxia.Client.csproj`。用 `dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --backpack-tests` 运行模型、战斗和灵元用例，再分别替换末项运行 `--backpack-timing-tests`、`--template-tests`、`--tca-tests`。逐组记录与基线的差异。
- [x] 8.2 运行 `dotnet run --project tools/template-editor/TemplateEditor.Checks.csproj -- .` 及 `tools/client-observer/verify.ps1`。以同一正式数据版本逐 Tick 对照无观察、高频读取、播放、单步和新进程重开。三个缺定义的模板仍未解决时单列失败，禁止用测试功法覆盖源表制造通过。
- [x] 8.3 用三种扫法互相对战，固定种子和牌位。长轮对照将上限设为超过 200 Tick，确保双方持续在场并排除额外速度影响。记录每人每轮批数、前两轮首次主动、待发交接、轮首补灵与 MP、失败原因。额外设置充能越轮、眩晕、卡移动、备战部署与成员退场。断言常速标准盘 50/50/40 Tick，A、B 顺序和 200 Tick 推演与设计图相符。
- [x] 8.4 在实际 Godot 窗口完成拖动转向、模板试战、配装保存重开、观察器切换目标、暂停和单步。用宽窗和窄窗核对同一格的视觉与命中。保存截图与同 Tick 快照，分开记录逻辑测试、窗口验收和未验证的具体牌效。
- [x] 8.5 运行 `openspec.cmd validate add-hex-backpack-scan-modes --strict`，检查 17 个规格与实际改动，核对活动变更中同名条款的差异。确保记录中不同时保留四向邻接、90° 旋转或固定逐行这几条过时的验收结论。
