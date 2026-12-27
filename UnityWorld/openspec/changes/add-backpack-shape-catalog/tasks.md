# Tasks

路径以仓库根为基准。核心文件在 `UnityWorld/Scripts/`，客户端在 `scripts/client/`。新增文件与类型均为本提案建议。[数据示例与三种扫描预期](design.md)用于核对结果。维护测试与执行测试分开，构建、测试、模拟和 Godot 实窗按用户明确授权执行，未运行的验收项保持未勾选。

## 1. 共用形状表和功法引用

- [x] 1.1 记录 `UnityWorld/Data/Practice/GongFa/*.json` 各功法 ID、等级、有效格、固定格、装备格、圆心和扫法，用同 ID 卡的 `SizeShape` 核对初始本体。与设计中的 45、10、1 三组逐条对照，新增或变化的条目单独核实。
- [x] 1.2 在 `Game/Data/Defines/ShapeDefine.cs` 增加 `ShapeType Type`，区分 `Card`、`Backpack`，漏填无效。`Cells` 只列实际格，保留卡牌 `ExpansionCells`，背包复用 `List<BackpackCellDefine> CellOverrides`。不新增可配置的 `Center`、`MainCardCells` 或 `ScanCenter`。核对默认 JSON、运行时和模板目录可读取两种类型。
- [x] 1.3 调整 `ShapeDefine.HasValidBody`，保留非空与去重，去掉非负和最小值归零要求。`ShapeDefineMgr.OnLoaded` 按用途检查扩展与装备标记，`CardDefine.ResolveShape` 拒绝误引。给独立数据及坏配置夹具补类型，断言负偏移、原点未占、全在一侧合法，空表、重格、错误标记、跨文件重名和类型错误被拒绝。
- [x] 1.4 修改 `Game/Data/Defines/Practice/CultivationDefine.cs`，移除 `BackpackWidth`、`BackpackHeight`，增加 `string BackpackShape`。将额外等级改成 `List<BackpackShapeLevel>`，在同目录新增 `BackpackShapeLevel.cs`，只保存 `int Level`、`string BackpackShape`。断言一级缺失、额外一级、重复等级、未知 ID 与未配等级都不会回落到默认形状。
- [x] 1.5 改造 `BackpackDefine.cs` 的 `BackpackCoordinates.GetCells`、`Rotate` 与 `RotateShape`。局部偏移直接绕零点旋转，去掉重新归零和按外框角点对齐。实例中心转到轴坐标后再加偏移。用 `Tests/BackpackModelTests.cs` 核对居中、偏心、空心卡和负偏移扩展在奇偶行转六次复原，中心不动。
- [x] 1.6 改写 `CultivationDefine.GetBackpackDefinition`，让 `CultivationDefineMgr.OnLoaded`、模板与制卡共用当前卡牌和形状目录。按设计第 4 节整体投影背包，推导宽高、原点及装备格。将初始主卡与背包原点对齐，派生 `BackpackLevelDefine` 的固定格与扩圈圆心。调整 `GetValidCells`，验证一个背包可适配不同主卡，任一级本体越界或压装备格均定位报错。
- [x] 1.7 新建 `UnityWorld/Data/Shape/gongfa.json`，录入 `Rect5`、`Wu5`、`Beast4`。把每格旧内部位置和原主卡中心分别转为轴坐标，再相减得到本地偏移。九份功法表改引 ID。逐项对照 1.1，三组的原盘占格、装备标记、主卡固定格、扫法与其余功法数据不变。
- [x] 1.8 将 `UnityWorld/Data/Shape/Basic.json` 的 8 个卡形显式标为 `Card`。按设计的取点方案同步平移本体和扩展。核对 `Data/Npc/` 中受影响的 `InitCardPlacements`，把各旋转实例的位置改写为旧盘面上选定中心的位置。逐实例对照实际占格、扩展格、朝向、绑定关系、SP、评分和权重，保留无关内容与已有草稿。
- [x] 1.9 在 `Tests/BackpackModelTests.cs` 的 `CreateNpc`、`RegisterGongFa` 及 `TemplateBackpackTests.ConfiguredShapes` 里注册独立形状。将原有矩形与手填圆心断言改成显式方盘、缺 ID、缺角、原点对齐和误填字段检查。更新 `UnityWorld/Docs/战斗/背包战斗现行设计.md`，用同一张横三格图标明局部偏移、内部坐标及公开中心。

## 2. 装配、拼接与扫描

- [x] 2.1 调整 `NpcSystemBackpack.HasLevel`、`SelectMainGongFa`、`CellsFromPosition`、`SetPosition`、`MatchesSpace` 和 `NpcMgr.ResolveTemplateSpace`。`NpcBackpackEntry.Position` 对应卡牌中心，模板用一级。验证主卡固定在背包原点、装配失败保留原状态、副功法不换盘，怪物与生成角色正确使用所选形状。
- [x] 2.2 把 `JoinVitalItem` 的矩形判断换成相对 `MainOrigin` 的原包有效格查询。`ComposeSpace` 合并后同步平移中心、实际占格和标记，不能用新外框重新选中心。在 `TemplateBackpackTests.MartialAndVitalItems.cs` 覆盖填缺口、只贴空外框、扩展重叠去重、上扩一行、拆除失去支撑及装备覆盖。
- [x] 2.3 核对 `NpcBackpackValidation`、`NpcSystemBackpack.ApplyPlacement` 与 `PlacePendingWounds`。由有效格和实际本体偏移反推候选中心，检查整牌，不能把 `default` 或非正中心当成失败。用 `BackpackModelTests.PlayerLoadout.cs` 覆盖空心不冲突、中心相同的独立实例、贴边备战、招式自动寻位与伤口恢复。
- [x] 2.4 修改 `StageBackpackFunc.cs` 的 `TrySlide`、`LegalPlacements`、`Insert`、`TryInsertDeployed`，连同 `StageBackpackData.GetCardPosition` 和相关调用方按中心读写。滑移按位移更新中心，部署不漏掉中心不在有效格上的合法位置。补 `BackpackCombatTests.Deployment.cs`、伤口和位移断言，核对共边、碰撞、落灵和资源替代仍按真实本体。
- [x] 2.5 在 `NpcBackpackData.ToLevelDefinition` 与 `StageBackpack.BuildScanBatches` 中使用投影后的原点和最终有效格。更新 `BackpackTimingTests.cs`，对方盘、六瓣莲、双锋剑核对三种扫法的批数、顺序、真实末格与空批跳过，逐列不得把 5×5 错行盘扫成七批。
- [x] 2.6 修改 `StageBackpack.cs` 与 `StageBackpackManaFunc.cs` 的 `ManaTargetDistance` 和 `SelectManaTarget`，让距离与等距位置都可读取实例中心。更新现有距离替换夹具，保留费用优先级。断言长牌边近但中心远时，中心更近的同档牌接收灵元，等距按中心下、左、实例 ID 排序。
- [x] 2.7 在 `UnityWorld/Docs/战斗/TCA工作区/资料/玩法与接口索引.md` 更新位置、距离和读格说明。以相邻长牌为例，核对 `GetCardPosition` 返回中心，`GetCardCells`、装备和相邻效果仍按所有本体格判断。

## 3. 模板预检、紫府与显示

- [x] 3.1 复用 `templates/TemplateCatalog.cs` 和 `ITemplateEditorDefinitions.GetShape`，提供按 `Type` 过滤的候选。调整 `tools/template-editor/TemplateEditorValidationChecks.cs`，按用途审计，不再把全部记录视为卡形。工具沙箱同时加载 `Basic.json` 和 `gongfa.json`，断言两套独立内容中同 ID 的不同轮廓均能离线正确解析。
- [x] 3.2 修改 `TemplateDraft.SetMainCard`、`GetLayout`、`PreviewVital` 与 `TemplateEditorValidator.Validate`，从当前目录传入中心对齐后的结果。同步模板条目读写、`TemplateBackpackView.cs` 和 `TemplateLoadoutPanel.cs`。在 `tools/template-editor/Program.cs` 核对中心导出重开、缺格诊断、失效条目保留和正式导出拦截。
- [x] 3.3 调整 `BackpackDragPreview.GrabAnchor`、`SetRotation`、`PlayerLoadoutGrid.cs`、`TemplateBackpackView.cs` 与制卡拖动。起拖记录指针到中心的偏移，右击只改朝向。更新 `PlayerLoadoutHostCheck.Hex.cs` 及 `PlayerLoadoutHostCheck.DragDrop.cs`，核对抓末端旋转中心不跳、六转复原、非法松手和取消不改旧摆放。
- [x] 3.4 调整 `PlayerLoadoutView.MainAnchor`、`PlayerLoadoutEditing.RebuildDraftSpace`、`RefreshDraftEquipment` 和 `CardTip.cs`、`BackpackScanPreview.cs`。用 `PrepareHexPaths` 的独立样卡核对丹田位置、形状负偏移、实际命中、贴边范围及武修招式与后端一致，直扫不显示扩圈标记。
- [x] 3.5 在 `StagePresentationEvent.cs` 的 `StagePresentationCard` 及 `battle/BattleContracts.cs` 的 `CardSnapshot` 中明确当时的中心位置。由 `StagePresentation.PresentationCard`、`BattleSnapshotProjector.cs` 复制。补 `tools/client-observer/PresentationCoreChecks.cs`，核对移动前后、同一步内离场、同中心不同实例与未落位候补的历史记录。
- [x] 3.6 修改 `ObserverPresentationLayer.cs` 中依赖 `ObserverCardSurface.Anchor` 的引灵、出牌和入场表现。按记录的中心定位，卡面按实际格绘制。更新 `ObserverPresentationFixture.cs` 与播放检查，验证空心卡的动画落点在中心、点亮仅覆盖目标本体、缩放与重播不漂移。
- [x] 3.7 更新 `UnityWorld/Docs/template-editor/QUICKSTART.md` 的中心摆放与转向示例，在 `README_GODOT.md` 写明抓末端转向和回放的验收方法。核对示例能区分中心与鼠标、卡面和外框。

## 4. 绘制形状与制卡保存

- [x] 4.1 在 `ui/templates/` 新增共用的 `BackpackShapeEditor.cs`，接入制卡器和 `ui/tca/TcaEditorView.cs`。固定显示局部 (0,0)，可增减实际格、编辑装备标记、叠加主卡占格。验证七格示例的装备位置，擦除原点格、增删边格和保存重开都不改变其余局部偏移。
- [x] 4.2 在 `templates/` 新增背包形状写入逻辑，沿用共享目录来源与文件保护。新建与另存默认写 `Shape/gongfa.json` 并显式保存 `Type = Backpack`。原地编辑按记录来源写回。列出引用功法和等级，检查目录内全部 ID、关联功法、目录指纹。用另存、误用卡形 ID、取消及磁盘变化验证原文件与其他记录不被意外修改。
- [x] 4.3 修改 `CultivationAuthoringFields.cs` 与 `TemplateEditorView.CardAuthoring.cs`，把宽高框、一级尺寸回填和功法内点圆心替换为每级形状选择、编辑入口和批次预览。在 `TemplateEditorView.cs` 和 `TemplateCardLibraryPanel.ShowShapeLibrary` 核对卡牌库只展示 `Card`，背包选择只展示 `Backpack`。核对只改扫法时各级 ID 不变，改卡形立即提示不符等级，撤销还原原选择。
- [x] 4.4 更新 `TemplateCardStore.ValidateCultivationDefinition`、`BuildCultivationLayout`、`PrepareNewCultivation`、`SaveCultivationDefinition`，去掉自动居中、手选圆心和存储固定格的路径。改写 `tools/template-editor/Program.cs` 的 `VerifyScanAuthoring` 及保存夹具。核对卡与功法同 ID、其他等级、奖励节点和 Mod 附加字段保留，校验失败不产生部分写入。
- [x] 4.5 在制卡说明中补“共用形状修改”和“只改这门功法”的两条操作路径。用甲乙共用后给甲另存缺角盘的例子核对，重开甲为 24 格、乙为 25 格。

## 5. TCA 读表、预算和辅助填写

- [x] 5.1 修改 `templates/TcaCardAutofill.cs` 的提示与 `BuildUserMessage`。把 `catalog.Shapes` 按类型分成卡形和背包候选，改写功法示例与草稿字段。按投影后的最小和最大值计算预览跨度，保留所有负偏移。核对提示里的可写字段仅引用背包 ID 和扫法，不再要求计算居中位置、回填宽高或圆心。
- [x] 5.2 更新 `TcaCardAutofill.Reply.cs` 的 `Prepare` 与功法读取逻辑，以及 `TcaSampleStore.Adopt`。核对合法回复只更新当前草稿，旧字段、错误 ID、类型交叉、中心对齐后越界、过时目录或失效样本均不覆盖手填内容、不改正式文件。
- [x] 5.3 在 `tools/template-editor/TcaCardAutofillChecks.cs` 与样本夹具补充卡形和背包互相误引、空心与有符号偏移、拒绝另填圆心、异步换形、重新打开和正式采用的断言。更新 `README_GODOT.md` 中制卡与扫法操作说明，明确两类用途和保存边界。
- [x] 5.4 调整 `Game/Domain/GamePlay/TcaEffect/TcaEffectMgr.cs` 的 `CurrentCatalog`。独立快照先检查所有形状的 ID、类型与重复记录，再取卡牌候选。核对默认 `Deserialize<ShapeDefine>()` 能读取字符串类型，不能通过先过滤背包绕过重复 ID 检查，不能替换世界目录。
- [x] 5.5 核对 `TcaEffectMgr.Budget.cs` 的 `GetShapes`、`Price`、组合枚举和 `DrawCost` 的固定及随机分支。在 `Tests/TcaAlignmentTests.Budget.cs` 的独立目录加入带正分和权重的三格背包。验证卡形列表、原卡价格、组合与同种子序列不变，锁定背包 ID 抽卡或报价失败。在 `UnityWorld/Docs/战斗/TCA工作区/资料/玩法与接口索引.md` 补充类型与预算的关系。

## 6. 跨入口验收

- [ ] 6.1 获得相应测试授权后，用 `UnityWorld/Console/UnityWorld.Console.csproj` 分别执行 `--backpack-tests`、`--backpack-timing-tests`、`--template-tests`、`--tca-tests`。用 `tools/template-editor/TemplateEditor.Checks.csproj` 分别执行常规检查和 `--audit-backpack-content`。记录各入口结果，区分原有数据问题与本次引用或几何问题。
- [ ] 6.2 获得实窗验收授权后，按更新的快速开始和 `--check-hex-backpack` 入口，用独立内容目录走一遍绘制、另存、两门功法复用、模板重开、紫府装配、闭关与试战回放。核对相同配装下各入口的中心、有效格、批次与末格一致，灵元飞向本次选中实例的中心，确认现有《五行轮转功》和《凡兽诀》仍是原盘面。
