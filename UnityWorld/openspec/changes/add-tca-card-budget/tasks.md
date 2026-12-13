# 实施任务 · TCA 制卡前置预算

下文路径从 `UnityWorld/` 算起，`../` 指向仓库根。新增名称均为拟议实现。TCA 目录指 `Scripts/Game/Domain/GamePlay/TcaEffect/`。各组按 [设计](design.md) 的试验口径验证，不把样例分数写入算法。

## 1. 空间分写入形状定义

- [x] 1.1 在 `Scripts/Game/Data/Defines/ShapeDefine.cs` 新增带说明的 `double? Score` 和 `float Weight`（默认 1），同步为 `Data/Shape/Basic.json` 的九个形状填写试验分与抽取权重。验证负数和非有限权重可定位到形状 ID。按 `Cells.Count` 分组核对 1～5 格递增、增量整体上升、同格同分，确认 `L3` 只算三个本体格。
- [x] 1.2 在 TCA 目录新增 `TcaEffectMgr.Budget.cs`，通过 `CardDefine.GetSize` 和形状目录筛选规格。测试横三格、竖三格和 L 形均可入选，缺形状或缺分可定位，单独修改竖三格分数只影响它。
- [x] 1.3 新增 `Scripts/Tests/TcaAlignmentTests.Budget.cs`，从 `TcaAlignmentTests.Run` 接入预算用例。更新 `Docs/战斗/TCA工作区/资料/数值设计原则.md` 的等量约定与空间分来源，核对两格一费、一格二费和等量卡的 SP 均只取本体格数。

## 2. 生成和保存费用结构

- [x] 2.1 在 `Scripts/Game/Data/Defines/` 新增 `TcaCostDefine.cs`，由 `Data/Mgr/TcaCostDefineMgr.cs` 登记并接入 `GameDataMgr`，用 `DefineBase.ID` 标识，拟设 `List<int> Specified`、`int Generic`、`bool Enabled`、`float Weight`（默认 1）、`double? Score`。实现结构校验，用例覆盖重复 ID、重复分布、非正指定量、负通用量、超过五色、费档不符、负数和非有限权重，错误包含文件和行标识。
- [x] 2.2 新增 `TcaCostCatalog.cs`，实现 `GeneratePatterns(int total)`。按通用量和指定量分拆生成稳定的结构顺序与 ID。核对 1～6 费各产生 2、4、7、12、19、29 行，重复执行结果一致。
- [x] 2.3 为 `../tools/tca-sampler/Program.cs` 增加按总费用输出新表的入口，生成 `Data/TcaCost/Cost1.json` 至 `Cost6.json`，填试验修正分、权重和开关。验证写入新目录可重现 73 行，重复输出到已有文件不覆盖已调的分数和权重，原 `--count`、`--seed` 抽样仍可用。
- [x] 2.4 在 TCA 目录新增 `TcaCost.cs` 表示有值相等语义的六个整数分量。实现展开、按分布反查和 `ManaCost` 往返。用例验证零项省略、通用写 `None`、金火互换数量不误合并、相同数量不重复、未知扩展键不丢失或冒充通用。
- [x] 2.5 在 `TcaCostCatalog` 分开实现 `EnumerateCosts` 与 `GetScore`。以测试副本全开得到 923 个向量，三费 56 个。六费只启用至多两色后得 181 个，再开 `[2,2,2]` 得 191 个。验证改分、零分、缺分均不改变枚举集合。
- [x] 2.6 在 `Docs/战斗/TCA工作区/资料/玩法与接口索引.md` 补生成命令、三费七行表、结构权重与启用方式。用文中命令在临时目录生成三费文件，核对 `[2,1]` 只需一行且可展开 20 个向量。

## 3. 接入预算与抽取

- [x] 3.1 扩展 `TcaEffectMgr.cs` 的 `ReadCatalogSources`、`CurrentCatalog` 和 `CatalogSnapshot`，纳入形状与费用目录。复用制卡读取方式，不覆盖运行中的全局定义管理器。测试冷开、同批快照、修改一行后刷新和配置错误定位，确保形状及费用不会进入素材槽。
- [x] 3.2 在 `TcaEffectMgr.Budget.cs` 提供 `CalculateBudget`，返回形状分、费用修正、总分或具体问题。覆盖等量与指定总费集合、普通被动零费、主动零费拒绝、分布不同的四费和三格二费。验证 9 加 2 等于 11，不叠加第二份 Size 分。
- [x] 3.3 在 `TcaEffectMgr.Budget.cs` 实现 `DrawShape` 和 `DrawCost`，复用 `TryPickWeighted` 与 `Rng`。按允许范围、主关键词和锁定项筛选，先按形状权重抽，再按费用行权重抽，最后等概率选具体向量。测试同种子重放、只抽一项、被动零费、全零时保留原草稿。
- [x] 3.4 在 `TcaAlignmentTests.Budget.cs` 验证形状 6∶3∶1、跨费档 3∶7 和纯通用对 2+1 混色等权时的候选权重区间。确认两个形状不会因可选费用行数不同而改变等权概率，每个混色向量占 1/40，零权重仍可手选与枚举，停用行不可选。
- [x] 3.5 在 `TcaEffectMgr.Preview.cs` 复用 `NodeScore` 与 `EffectScore`，保留 `TcaEffectResult.Score` 的实际效果分含义。测试负分、参数倍率、段倍率、缺槽与两段合计。记录当前敌方破甲的负分方向供调表复核，不在算法中改符号。
- [x] 3.6 在 `TcaEffectMgr.Candidates.cs` 增加按已选槽、锁定参数及剩余可行档位判定整卡能否完成的逻辑。在 `TcaAlignmentTests.Budget.cs` 验证预算 5 可接受 6 分动作加 −1 分条件，预算 7 的两段不会选到 6 加 3，原目标域、事件名单、缩放和互斥规则仍通过。
- [x] 3.7 在 `TcaEffectMgr.Draw.cs` 为 `Draw` 与 `DrawSlot` 接入预算上下文，在模式、素材及参数选择前筛选，沿用 `Rng` 和相对权重，完成后调用 `Evaluate`。固定种子验证可重放、零权重不混入、无解可解释、换槽失败不改草稿，保留独立素材抽样用途。
- [x] 3.8 在 TCA 目录实现 `DrawVariants`，复用 `TcaTemplate` 和槽参数记录锁定内容，按形状 ID 与具体费用分别返回最接近上限的合法结果或失败原因。验证固定 `action_atk` 的 `Jin`、`Zhan` 后两形三费得到六行，预算 11 只出 10 点并余 1，一行失败不影响其他行。

## 4. 工作台编辑与采用

- [x] 4.1 在 `../scenes/tca/tca_editor.tscn` 和 `../scripts/client/ui/tca/TcaEditorView.cs` 接入占格、形状、总费范围、结构和具体费用选择，提供「抽形状」「抽费用」「抽取成本」及独立锁定，调整 `_Ready` 与 `DrawEffects` 的先后顺序。验证重抽成本只更新未锁定项并重算预算，重抽效果保留费用与形状。
- [x] 4.2 统一接入属性编辑、改参数、重抽单槽、重载、`TcaEditorView.Ai.cs` 回填及 `TcaEditorView.Samples.cs` 回选。验证实际 8 分从预算 9 改到 6 后显示超出 2，保留效果和人工建议分，缺槽显示待补。
- [x] 4.3 增加锁定端口、参数和批量结果选择，复用 `TcaEffectText.Describe` 与 `TcaCardProperties.Prepare` 生成独立草稿。验证横竖三格、纯金与混色逐行可回选，切换或编辑一行不会改写其他行，预览不动正式卡表。
- [x] 4.4 在 `ConfirmSample` 与 `AdoptSample` 区分保存校准样本和正式采用，采用前复核最新配置，沿用 `TcaSampleStore.Adopt` 的防重逻辑。在 `../tools/template-editor/Program.cs` 的隔离目录验证超支样本可存但不能采用、同文案不同费用可分别采用、重复采用不增行，正式定义无预算字段且不改 Lua。
- [x] 4.5 更新工作台使用说明和 `Docs/战斗/TCA工作区/单条效果模式与抽取权重.md`，说明 Shape 与 Cost 的独立抽取、结构内配色、预算筛选、余分、无解与建议分。按说明在实际 1920×1080 渲染尺寸检查三栏、长列表和超支提示，记录单卡及批量操作结果。

## 5. 联合验收

- [x] 5.1 在 `UnityWorld/` 分别执行 `dotnet run --project Console/UnityWorld.Console.csproj -- --tca-tests` 与 `dotnet run --project Console/UnityWorld.Console.csproj -- --backpack-tests`，核对退出码和断言，确认预算未改变指定色优先、通用实付、扫描和 SP。
- [x] 5.2 在仓库根执行 `dotnet build Xianxia.Client.csproj` 和 `dotnet run --project tools/template-editor/TemplateEditor.Checks.csproj -- .`。用隔离数据复走金系斩击批量预览、确定、刷新、采用与读回，分别记录编译、测试和界面结果。卡定义通过不等于单卡 Lua 已生效或平衡已验证。

## 本轮验证记录

| 范围 | 结果 |
| --- | --- |
| TCA 与背包 | Console 的 `--tca-tests` 退出 0，2,767 条断言。独立 `--backpack-tests` 退出 0，194 条断言，输出 `COMBAT_MANA_RULES_OK`。 |
| 客户端 | `dotnet build Xianxia.Client.csproj` 退出 0。NuGet 对已有 NCalcSync 5.12.0 依赖报告 NU1902 警告。 |
| 制卡专项 | 仓库根执行 `dotnet run --project tools/template-editor/TemplateEditor.Checks.csproj -- . --tca-budget-only` 退出 0，六项检查通过。隔离数据中两张同文案斩击分别采用并读回，重定价和超支均被拦截，没有写入单卡 Lua。 |
| 完整模板编辑器 | 已运行，未通过。制卡专项通过后，原有 `TemplateEditorValidationChecks.cs` 第 43 行「默认装配可预检」失败。用例第 18 行指定 `jin_fa`，当前 `Data/Practice/GongFa/*.json` 缺少同 ID 功法定义。未改动原用例及正式功法表。 |
| Godot 4.7.2 | 实际截图 1920×1080。核对单卡形状栏、菜单、批量选形和结果格图。单卡三费显示 56 项，选中 2 金 1 火后锁费用重抽形状，费用保留。批量鼠标点选三费两项，再全选二费 21 项，切回三费勾选仍在。单独清空三费后，二费仍为 21 项。 |
| 批量和编辑 | 二费 21 种加试验六费 181 种，配九个形状，共 1,818 行。改成单格后 10 分斩击超支 3 分，可存校准样本，采用按钮禁用。改到 6 分后可采用，刷新后仍余 1 分。未请求外部 AI 服务，未进行平衡对战。 |
