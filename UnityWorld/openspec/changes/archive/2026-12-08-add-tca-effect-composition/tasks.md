# TCA 手动制卡首版实施任务

策划要先抽一批卡，读完整效果，只换一个槽或一个参数，再把满意的样本送进 `NewCard.json`。命令行试抽与游戏首页的制卡工作台共用一个玩法管理器。回退后的工作区已有模式表、模板、工作台和样本存储。界面仍在调用已撤回的 `TcaComposer`，部分暂存 Lua 包装也没有对应的 C# 方法。下面从实际调用重新接线。[行为规格](specs/combat-tca-effect-composition/spec.md) · [模式表、评分公式与原始例子](../../../../Docs/战斗/TCA工作区/单条效果模式与抽取权重.md)

## 实现边界

**玩法入口定为 `TcaEffectMgr : IGameplayMgrBase`。** 拼装算法、前后槽相容规则、权重与评分的 C# 定义集中在 `UnityWorld/Scripts/Game/Domain/GamePlay/TcaEffect/`。模式整行与槽位先抽权重配在 `Data/GlobalSetting.json`。模板和各参数档位的数值随素材配置。工作台用素材的原始描述和标签组装文案。世界按现有 `_gameplays` 生命周期管理它。工具宿主也能独立使用同一个类。[现有玩法管理器](../../../../Scripts/Game/Domain/GamePlay/Fate/FateMgr.cs) · [玩法接口](../../../../Scripts/Core/Base/Interface/IGameplayMgrBase.cs) · [世界注册位置](../../../../Scripts/Game/World/WorldMgr.cs)

| 拟公开的业务方法 | 调用者能做什么 |
|---|---|
| `IReadOnlyList<TcaEffectResult> Draw(int count, Rng rng)` | 工作台传 1，控制台传批量张数。每张返回实际草稿、完整效果、当前分或缺口 |
| `TcaEffectResult DrawSlot(TcaTemplate template, int effectIndex, int slotIndex, Rng rng, string? slotTemplateId = null)` | 重抽第几条效果的第几个槽。传入槽素材的 ID 表示直选，其自由参数照常填写 |
| `TcaEffectResult Evaluate(TcaTemplate template)` | 重新打开样本、手改参数、刷新评分时用现行配置核算，不消耗随机数。返回各槽相容候选、可用参数原值、问题和分数 |

**一张卡的效果结构。** `TcaTemplate.Effects` 按顺序保存一条或两条 `TcaEffect`。每条 `TcaEffect.Mode` 保存一个 `TcaMode` 枚举，`TcaEffect.Slots` 保存该模式的有序 `APIType` 槽位，槽位引用现有的触发、条件或动作等素材定义。例如已配权重的 `A。T+c+A` 有两条效果。第一条 A 在本卡结算时执行，第二条的 T 和 c 只管第二个 A。单槽素材可被不同的效果链复用。

编辑中的草稿就是这份 `TcaTemplate`。`TcaEffectResult` 是一次操作的只读结果。候选过滤、取权重和算分都在模块内部。界面和 CLI 通过上表使用结构化结果。工作台保存样本及卡牌 JSON，单卡牌效由独立 Lua 制卡流程实现。

**模板文案可以改。** 动作、条件的 `Desc` 和触发表的 `desc` 有些是临时文字。拼成整句时遇到歧义、时机重复或没说清目标，可以直接改对应 JSON 的措辞、语序和标点。按已确认的玩法和实际 Lua 结算核对触发时机、条件、对象、数值与持续时间。`{参数名}` 绑定 `ParamDefs.Name`，可以随语序移动。抽取、端口匹配和算分都读结构化字段，文案验收看玩家能否从完整效果读出实际结果。

**拼装配置的归属。** `ActionDefine` 和 `ConditionDefine` 直接继承 `DefineBase`，分别持有一份 `TcaAssemblyConfig Tca`。`Desc/ParamDefs/LuaTemplate` 描述素材本身。动作接收的目标类型写在 `ParamDefs[].Type`，接口调用写在 `LuaTemplate`。槽位类型、模板权重、模板分和倍率、事件名单、选区目标类型、缩放参数与光环回调通过 `Tca` 读取。`TriggerDefine.Tca` 使用 `TcaTriggerConfig`，保存整数 `Score/Weight` 和浮点 `Multiplier`。素材 JSON 与 C# 使用相同层级。涉及共用签名语义、Lua 导出器或战斗属性读取流程的项目标 **〔需确认〕**，先说明原调用者、最小差异和老用例，再由负责人确认。[动作与条件拼装配置](../../../../Scripts/Game/Domain/GamePlay/TcaEffect/TcaAssemblyConfig.cs) · [触发拼装配置](../../../../Scripts/Game/Domain/GamePlay/TcaEffect/TcaTriggerConfig.cs)

**逐条实现，按大组验收。** 一行交付一个行为。先读该行点名的文件和上游调用，做完最小改动就汇报并接着做下一条。新提议若与现行任务或设计冲突，先说明差异，请负责人确认，随后同步更新相关任务、设计和规格。每个编号大组完成后，统一编译并跑该组各行的验收例子一次，再记录验收结果。文中“加字段”沿用原类的自动属性、JSON 键名和 `<summary>` 注释。缺素材保留现场，禁止按卡名或模板 ID 补手写筛卡规则、暗中改权重、绕过战斗保护或整包恢复旧代码。

**文件定位。** 下文的 `TcaEffectMgr*.cs`、`TcaCompositionDefine.cs`、`TcaAssemblyConfig.cs`、`TcaTriggerConfig.cs`、`TcaTemplate.cs`、`TcaEffect.cs`、`TcaMode.cs`、`TcaSlotCatalog.cs`、`TcaSlot.cs`、`TcaEffectResult.cs` 均指上述新玩法目录。玩法代码用 `UnityWorld.Game.Domain`，配置映射类可用 `UnityWorld.Game.Data` 并与算法同目录。`Defines/` 指 `UnityWorld/Scripts/Game/Data/Defines/`，`API/` 指 `UnityWorld/Scripts/Game/Domain/!Global/API/`，`Combat/` 指 `UnityWorld/Scripts/Game/Domain/Combat/`，`Tests/` 指 `UnityWorld/Scripts/Tests/`，`Data/` 指 `UnityWorld/Data/`。`TcaEditorView*.cs` 在 `scripts/client/ui/tca/`，`TcaSampleStore.cs`、`TemplateCardStore.cs` 在 `scripts/client/templates/`。小写 `tools/` 与 `scenes/` 相对仓库根。

## 1. 建立玩法入口和草稿边界

- [x] 1.1 新增 `TcaEffectMgr.cs`，定义 `public sealed partial class TcaEffectMgr : IGameplayMgrBase`、`Name`、`Desc` 和 `TcaEffectMgr(string dataRoot)`。按接口实现 `Init/Begin/Tick/Update/Render/End/Log`，构造只记目录。核心库可单独编译，空闲 Tick 不抽卡、不读盘。
- [x] 1.2 在 `TcaEffectMgr.Init/End` 管理 `static TcaEffectMgr? Instance` 的归属，结束时清理本实例的目录快照。验收连续开关两次，旧实例的 End 不会清掉后来建立的实例。
- [x] 1.3 在 `UnityWorld/Scripts/Game/World/WorldMgr.cs` 的 `Initialize` 向 `_gameplays` 加入 `new TcaEffectMgr(baseDir)` 一次。沿用既有 Init、Begin、逆序 End。启动世界后恰好一项，结束世界后实例释放。这一项只接玩法注册。
- [x] 1.4 新增 `TcaSlot.cs`，一个槽保存 `APIType Kind`、`string TemplateId`、`Dictionary<string, JsonElement> Parameters`。在既有 `APIType` 末尾追加 `Trigger`，触发槽引用 `TriggerDefine`。运行时使用枚举，讨论简写记在对应枚举成员的注释。`TemplateId` 是这个槽选中的素材定义 ID。用同一灼烧定义创建两个动作槽，分别填入 1 层与 3 层，修改其中一个时检查另一个的实际值。
- [x] 1.5 在 `TcaMode.cs` 定义 16 种单条枚举，在 `TcaEffect.cs` 保存必填的 `TcaMode Mode` 与 `List<TcaSlot> Slots`。`TriggerConditionAction` 对应 Trigger、Condition、Action 三槽，最后一槽为 A。
- [x] 1.6 `TcaTemplate.Effects` 保存一条或两条有序 `TcaEffect`。将 `T+A。c+A` 序列化后读回，两个 `Mode` 依次为 `TriggerAction`、`ConditionAction`；只修改第二个 A 时第一条逐值相同。逐段抽取见 6.4。
- [x] 1.7 在 `TcaEffectResult.cs` 保存 `Template/Complete/Score/SlotResults/StructureIssue`。槽结果返回相容候选、可用参数原值、节点分、倍率和缺口，并传递素材原始描述和参数标签。缺 A 的草稿能定位到具体槽位，当前总分留空。
- [x] 1.8 在 `TcaEffectMgr.cs` 建立 `CurrentCatalog()` 与私有目录快照。首次业务调用才载入，同一批次共用一个快照。刷新时检查来源文件，完整读好再替换。用损坏的临时 JSON 验收返回文件错误、保有上一份好快照，世界初始化本身不依赖工作台素材齐全。

## 2. 读取可配的模式和权重

- [x] 2.1 用 `TcaCompositionDefine.Load(string dataRoot)` 读取 `Data/GlobalSetting.json` 里的 `TcaModeWeights` 与 `TcaSlotOrderWeights` 两项 `ListValue`。模式行用 `First`、可选 `Second` 与 `Weight`，槽位行用 `Kind/Weight`。`Modes[(TcaMode.Action, null)]` 应为 50。
- [x] 2.2 用 `TcaEffect.ModeSlots` 将每种 `TcaMode` 映射为唯一的有序 `APIType` 槽序。16 种模式各有一个结尾、至多一个 c／s／sc，T 只可修饰 A。`T+Au`、`c+s+A` 都没有对应枚举。
- [x] 2.3 在 `BuildModes()` 按 `(TcaMode First, TcaMode? Second)` 展开单条与有序双条权重表，未配置的双条取 0。验收单条 16 行中 14 行为正、合计 650。双条 256 行中 41 行为正、合计 410。`T+A。c+A` 为 20，`A。T+c+A` 为 12。
- [x] 2.4 在 `BuildModes()` 拦住双 T 配置。给 `T+A。T+c+A` 填 8 须报该行名，现表全部 16 个双 T 排列为 0。
- [x] 2.5 在 `BuildModes()` 拦住双 Co 配置。`c+Co。sc+Co` 填正值须报错，合法的 `A。Co` 与 `Co。A` 仍各有一行。
- [x] 2.6 在 `TcaCompositionDefine` 从全局 `TcaSlotOrderWeights` 按 `APIType` 读取位置顺序权重。确认 `T=30、A=20、c=20、s=10、sc=10、Au=15、Co=30`，相同位置出现在第二段时仍有自己的抽取机会。
- [x] 2.7 在 `TcaCompositionDefine.Load` 校验未知模式、未知槽位、重复行、负数及非有限权重。用一份改坏的临时表核对错误定位到字段与模式，正常配 0 的行能加载。

## 3. 给素材挂接拼装配置

- [x] 3.1 在 `TriggerDefine` 加 `TcaTriggerConfig Tca`。`Tca.Score`、`Tca.Weight` 用整数，缺省为 0。`Tca.Multiplier` 用 `float`，缺省为 1。将触发 JSON 的评分和权重归组，`APIMgr.ExportDoc` 读取同一份值。试配 2 分、×3，核对管理器的读取与导出的分数。
- [x] 3.2 在 `ActionDefine` 加 `TcaAssemblyConfig Tca`，动作 JSON 将模板 `Weight/Score/Multiplier` 放入 `Tca`。三项均为 `float`，默认依次为 1、0、1。给固定动作配 8 分、×1.5，核对原有抽取权重。
- [x] 3.3 在 `ConditionDefine` 加 `TcaAssemblyConfig Tca`。c、s、sc 的每条素材独立配置权重和评分。用无自由参数的条件配 `Tca.Score=-1`、`Tca.Multiplier=2`。
- [x] 3.4 由动作和条件的 `Tca.APIType` 说明本行可填的槽，复用已有 `APIType` 枚举，缺省 `None`。读取真实 `cond_select_directional_cards` 和 `cond_count_directional_cards`，分别得到 `Scope` 和 `Scale`。
- [x] 3.5 条件和缩放通过 `TcaAssemblyConfig.APIType` 声明输出，`Condition` 返回真假，`Scale` 返回数值。用对拼胜负按事件名单接合相容触发、共边卡数接缩放灼烧验收。
- [x] 3.6 将 `AllowedTriggers`、`BlockedTriggers` 放入 `TcaAssemblyConfig`，两项都是缺省为空的 `List<string>`。用调用同一函数的两条素材分别配不同名单，核对各自的 `Tca`。
- [x] 3.7 在 `TcaAssemblyConfig` 用 `string ScaleParam = ""` 表示接收倍率的参数。缩放灼烧的 `Tca.ScaleParam` 为 `Count`，普通灼烧取空值。Co 和 Au 使用同一字段。
- [x] 3.8 在 `TcaAssemblyConfig` 用 `string Hook = ""` 表示光环绑定的战斗回调。冻结免疫的 `Tca.Hook` 为 `PreStart`，普通灼烧取空值。
- [x] 3.9 在 `UnityWorld/Scripts/Core/Base/DefineBase.cs` 的 `APIParamDef` 补可选 `List<float> Weight = []`。它只控制这一参数各档的抽中概率。三档只配 `[3,2]` 时，拼装器对第三档取 1。原 `Score`、`Multiplier` 的读取照常。
- [x] 3.10 在同一 `APIParamDef` 补可选 `List<string> Labels = []`。`ActionTemplate_Reserve.json` 已把 `Landing=Left` 配成“向左找落点”。验收原值仍是 `Left`，界面能取到该模板自己的文字。
- [x] 3.11 每段的模式决定是否填写 Trigger。移除 `TriggerDefine.Implicit`、正式触发表的 `trigger_none` 以及目录和 Lua Hook 映射为其设置的分支。核对全部正式触发 ID 与 Hook 映射一致。旧 Python 模拟在脚本内保留“无额外触发”的 34 份。所属角色筛选见 8.6。
- [x] 3.12 素材缺少实际入口时直接告知负责人。既有的全场时步和敌方死亡触发保留在目录，在各自条目上方写明 TODO。生成机会使用素材已有的权重配置。
- [x] 3.13 为有自由参数的模板提供可选的本行互斥档位声明 `ExcludedParameterCombinations`，类型为 `List<Dictionary<string,JsonElement>>`、缺省空。字段放入 `TcaAssemblyConfig`，由每条素材的 `Tca` 配置。用“Gate=1 时 Value=2 不可选”验收只影响该模板，现有模板无需补空数组。
- [x] 3.14 在 `TriggerDefine` 加与动作、条件同层的 `List<APIParamDef> ParamDefs`，由 `TcaSlotCatalog` 和其他素材一起读取。移除 `OwnerOnly` 和 `EnemyOnly`，把既有固定范围迁到顶层 `ParamDefs.Subject`。轮开始和治疗的范围通过同一套档位抽取和编辑。
- [x] 3.15 在 `TcaAssemblyConfig.cs` 加 `string ScopeDomain = ""`。五条 Scope 在 `Tca` 声明 `CardDomain` 或 `NpcDomain`。`TcaSlotCatalog` 校验字段，`TcaEffectMgr.Candidates.cs` 匹配接收参数。验收选卡接滑移、选人接灼烧、交叉接线和缺少类型。

## 4. 从正式数据建立候选目录

- [x] 4.1 在 `TcaSlotCatalog.cs` 定义模块内部只读目录项 `TcaSlotCatalog.Entry`，引用原定义与 `IReadOnlyList<APIParamDef>`，读取 ID、说明、权重、评分和连接规则。验收两个槽能引用同一条 `ActionDefine` 且各存自己的参数。
- [x] 4.2 在 `TcaSlotCatalog.cs` 实现 `ReadDefinitions<T>(path)`，复用 `DefineMgrBase<T>.Load()/GetAll()` 与已经声明的属性。工具本地读取用无单例副作用的私有子类。以真实 Action、Condition、Trigger 文件对照各正式管理器，ID、层数、权重一致，原 `Instance` 引用仍相同。
- [x] 4.3 在 `Tests/TcaAlignmentTests.Catalog.cs` 填写动作参数并执行官方 `LuaTemplate`，核对接口包装参数及光环的返回值。
- [x] 4.4 命令行抽样器直接读取素材 JSON。以独立启动的 `tca-sampler` 验证素材和抽取流程无需战斗 API 注册表。
- [x] 4.5 在 `TcaSlotCatalog` 按模板 `Tca.APIType` 将六类模板归到对应槽位，触发表的条目归入 `APIType.Trigger`。空效果占位可诊断，零权重不参加随机抽取。新增 Mod 动作只改配置就能被发现。
- [x] 4.6 在 `TcaSlotCatalog` 记录内部 `IReadOnlyDictionary<string,string> UnavailableReasons`，键为模板 ID。选区校验 `Tca.ScopeDomain`，条件和缩放从 `Tca.APIType` 读取类别。实际战斗接口通过 Lua 用例验证。
- [x] 4.7 在目录读取时校验模板 ID、参数类型和数值档位数组长度。重复 ID、`Tca.ScaleParam` 指向不存在的字段、权重超出实际档位均能定位到文件、模板和参数。缺省档仍采用约定默认值。
- [x] 4.8 在 `Tests/TcaAlignmentTests.Composition.cs` 核对指定部署的 `CardDefineId.Value` 与 `ActionDefineMgr.Get("action_deploy_specific")` 实际读值。当前管理器没有展开全卡池的 `OnLoaded()`。只配一张就应只得到该张，禁止为满足旧断言改管理器。

## 5. 用模板声明匹配前后槽

- [x] 5.1 新增 `TcaEffectMgr.Candidates.cs` 的私有 `Candidates(TcaEffect effect, int slotIndex)`。挖空待选槽，只看同段其他内容，候选按模板 ID 稳定排序。对同一草稿查询两次，候选顺序和原参数应相同。
- [x] 5.2 在该文件实现 `AllowsTrigger(template, eventId)`。`Tca.AllowedTriggers` 允许命中的事件，`Tca.BlockedTriggers` 排除命中的事件，两者均空表示无限制，同时填写报模板名。用同一事件验证三种配置，游戏 Tags 不参与事件判断。
- [x] 5.3 在 `Candidates` 接“已有 T，选 c 或 A”的条件。`cond_check_contest_outcome` 已配 `Tca.AllowedTriggers=["OnContestOverflow"]`。选轮首时看不到它，选对拼结算时能看到。给测试 A 配同样的名单应得到同样结果。
- [x] 5.4 在 `Candidates` 接“已有 c 或 A，选 T”的反向过滤。本段已填模板的允许事件取交集。先定己方对拼获胜再挑 T，只剩实际的 `OnContestOverflow`，另一段的名单不参与。
- [x] 5.5 在 `NativeHook(...)` 解析无显式 T 的时机，A 用 `Apply`、Co 用 `Contest`、Au 用其 `Tca.Hook`。只允许对拼结算后的 c 不能搭裸 `c+A`，允许 Apply 的测试 c 可以。
- [x] 5.6 在 `FindSelectionParameter(...)` 将 Scope 的 `Tca.ScopeDomain` 与下游允许 `Selected` 的 `ParamDefs[].Type` 直接比较。接收端须声明 `CardDomain` 或 `NpcDomain`。验收卡接卡、角色接角色、混接失败，真实滑移见 9.1。
- [x] 5.7 在 `Candidates` 完成先抽 A 的 s+A。模式中已有 s 位时，先抽到的 A 把目标留给 `Selected`，随后只接受产物类型相容的选区。拿滑移先抽 A、再选共边卡，结果仍绑定这批卡。
- [x] 5.8 在私有 `ParameterChoices(...)` 处理裸 A 的目标选项。普通滑移保留自身可用的 `TargetRandom` 等选法，并排除依赖本段 s 的 `Selected`。同一个动作模板可同时服务 A 和 s+A。
- [x] 5.9 在 `CanBindScale(...)` 验证 `Tca.ScaleParam` 指向本模板的数值参数。带 sc 只选缩放专用模板，普通段只选普通模板。用同一 `AddElementBuff` 的两条灼烧配置正反验证，标记误指向字符串 `Domain` 时要报原因。
- [x] 5.10 在 `ParameterChoices` 按已选参数检查本行互斥声明，只提供仍有合法填法的档位。先定 `Gate=1`，让三档中的中档被排除，候选应为原来的第一和第三档。存在几种填法不改变模板在候选池中的份数。

## 6. 四层抽取与局部编辑

- [x] 6.1 新增 `TcaEffectMgr.Draw.cs` 的私有 `TryPickWeighted<T>(..., Rng rng, out T picked)`。正权重累加取区间，零总量返回无候选。用同种子复算 `[0,3,1]`，零权重项从未入选。
- [x] 6.2 在私有 `DrawOne(...)` 中用同一个池抽完整模式。正式配置裸 A 占 50/1060，单条总量 650、双条总量 410，不能先各给单、双条一半概率。
- [x] 6.3 在私有 `CreateTemplate` 按抽中权重行的 `First/Second` 依次创建效果，用各自的 `ModeSlots` 建立有序槽和独立参数字典。复核两个 A 能分别修改，双 T 与双 Co 无法通过复核。
- [x] 6.4 在 `PickNextSlot(...)` 只对当前段尚未尝试的槽使用顺序权重。固定种子验证 `T+c+A` 填完 c 后 T 与 A 为 60%／40%，在 `T+A。c+A` 中第二段从自己的 20∶20 重新算。
- [x] 6.5 在 `DrawTemplate(...)` 中每个相容模板 ID 只取一次`Tca.Weight`。灼烧、盾为 3∶1，给灼烧增加层数档后，选模板的区间仍为 3∶1。
- [x] 6.6 在 `FillParameters(...)` 按 `ParamDefs` 的顺序抽自由参数。用当前可用档位的原始下标取权重，`[3,2,1]` 排除中档后按 3∶1 抽，绑定值和手选值不多消耗一次随机数。
- [x] 6.7 在 `DrawOne` 处理零候选。保留该模式和已经填完的槽，标记缺口后退出对该槽的尝试。用只有 T 的小素材池抽 `T+A` 应返回 T 与空 A。补一个相容 A 后重试该模式可完成。
- [x] 6.8 实现公开 `Draw(int count, Rng rng)`。本批只取一次目录快照和同一个随机流，逐次调用 `DrawOne`。给定同一配置和种子，抽 10 张应与连续抽 10 次一张逐项一致。
- [x] 6.9 实现公开 `DrawSlot` 的随机替换路径。锁定段号、槽号及其他已填值，排除原模板，新槽完整后才交付。`T+c+A` 只有原 A 时返回原稿与“没有其他相容动作”，首次为空则提示“没有相容动作”。
- [x] 6.10 在 `DrawSlot` 接可选 `slotTemplateId` 的直选路径。先复用相容检查，再只填该模板的自由参数。直选一个合法 A 可以替换，选一个不相容 ID 应保留原 A、T、c 和第二段。
- [x] 6.11 在 `ValidateTemplate` 校验模式与槽序、双条能否配对和每槽实际参数。试验未知模板、缺少参数和越界档位，结果定位到段和槽。调整权重后仍能读到样本保存的合法原值。
- [x] 6.12 在 `Tests/TcaAlignmentTests.Composition.cs` 的 `VerifyCompositionWeights` 用实际形状的临时配置和 `Rng` 核对四层区间。分别检验增加模板档数、排除中档、两段重复 A 三种变化。淘汰旧测试对可写模板副本和“每个正权重模式永远能填满”的假设，保留素材齐全的正例。

## 7. 生成完整文案、当前分和独立抽样报告

- [x] 7.1 在 `scripts/client/templates/TcaEffectText.cs` 用 `TextParts` 按素材原句的占位顺序组织文字和控件绑定。同一占位出现两次时，两处引用同一个参数。
- [x] 7.2 在制卡端用 `ParameterText` 优先显示素材 `ParamDefs[].Labels`，省略时显示原值。从旧总表使用的标签补入各个素材的档位后，移除旧总表及其加载。实选 `Huo` 在工作台显示为「火」，结构化草稿保留 `Huo`。
- [x] 7.3 在制卡端用 `TcaEffectText.Describe(result)` 按效果顺序生成完整文案和逐段结尾。无 Trigger 的段由制卡端补上时机提示。段数取效果链，即使某段 `Desc` 内有句号也仍是一条效果。
- [x] 7.4 在 `NodeScore(slot)` 计算「Tca.Score + 参数分之和 × 参数倍率之积」，同时给出独立的模板倍率。模板分 1，参数分别 +1／×2 与 +2／×1，节点贡献应为 7。
- [x] 7.5 在 `EffectScore(TcaEffect effect)` 将节点贡献相加，再乘所有本段模板倍率。用 `trigger.Tca.Score=2`、`trigger.Tca.Multiplier=3` 加 4 分 A 验收得 18。T 和 c 各 ×2 时，本段倍率为 4。
- [x] 7.6 在 `Score(TcaTemplate template)` 按 `template.Effects` 相加各条效果的分数。第一段的 T 为 +1／×3、c 为 −1／×2、A 为 +4，第二段独立得 5，整卡应为 29。光环例中范围 ×1.5、攻击 +2 得节点 3、sc 模板 ×2 得整段 6，战斗中的灵元数量不参与估分。
- [x] 7.7 在 `TcaEffectMgr.Preview.cs` 提供 `Evaluate(TcaTemplate template)`。对手动改的草稿用当前目录校验并返回槽选项、结构问题和分数。输入对象在前后逐值一致。相容性失败时也能看到待修的位置。
- [x] 7.8 新增独立 `tools/tca-sampler/TcaSampler.csproj` 和 `tools/tca-sampler/Program.cs`，引用 `UnityWorld/UnityWorld.csproj` 并共用制卡端 `TcaEffectText.cs`。解析 `--count`、`--seed`、`--data-root`，调用 `TcaEffectMgr.Draw`。从仓库根用 `dotnet run --project tools/tca-sampler/TcaSampler.csproj -- --data-root UnityWorld --count 3 --seed 715` 应得到三条完整或缺口记录。
- [x] 7.9 在抽样工具 `Program.cs` 输出种子、逐张模式、效果、当前分及批末计数，模式和槽位类型用枚举全名。相同配置与种子连跑两次输出一致。移走测试目录内所有动作后，按段和槽归类的缺口数加完整数应等于请求张数。此命令不启动 Godot，也不写评审样本。
- [x] 7.10 用试抽全文校对 `Data/Action/*.json`、`Data/Condition/*.json` 和 `Data/TriggerDefines.json` 的措辞。把射击句改为『打出一道 {AttackValue} 点的 {Element} 射击』时，用固定草稿核对实际参数和评分。样本列表仍显示当初保存的全文。

## 8. 拼装结果与战斗事件

- [x] 8.1 移除 TCA 内的单卡脚本生成，用 `Evaluate` 根据拼装结构、参数和评分判断草稿是否完成。用仅配置素材声明及参数的临时动作完成拼装。独立 Lua 制卡流程可按卡牌 ID 查样本。
- [x] 8.6 在样本中记录 Trigger 槽选中的 `Subject`。通过同一份草稿改 Self、Ally、Enemy、Target、All，检查参数和文案对应，动作数值照旧。另核对固定敌方败退和全场事件的参数档。
- [x] 8.10 在 `CombatScene.Start` 先广播初始阵容中各张卡的 `OnCardEnter`，再于首轮前广播一次全场 `OnBattleStart`。在 `CombatNpcCardFunc.cs` 的成功部署与战中新卡落格路径复用入场广播。触发表分别登记两项。回归核对初始蛇皮加盾一次、候补狼牙部署不补发开战强化、战中新伤势也带实际入场卡。
- [x] 8.11 在 `Passive.lua` 去掉入场转发 `Start` 及自动 `Apply`，保留被动激活。狼牙、兽皮、鹰眼、兽肉和蛇皮的 Lua 改用 `OnBattleStart`，效果加给各自的主人。工作台确认样本时要求被动动作段填显式触发。

## 9. 核实已有战斗端口，缺哪一项才接哪一项

本组区分模板已经声明的意图与战斗当前能执行的能力。普通 A、已有条件和原生拼点可以先验。需要请示的共享改动只影响依赖它的那一项。

- [x] 9.1 在 `API/Combat/Action/CombatBaseAction.cs` 把 `SlideCard` 的范围参数标为 `Domain:CardDomain`，在 `Data/Action/ActionTemplate_Spatial.json` 的 `Domain.Type` 同步写明 `CardDomain`。验证选区能绑定滑移的 `Selected`，敌方随机滑移和对已选卡的滑移都沿用原有执行规则。
- [x] 9.2 在 `API/Combat/Action/CombatManaAction.cs` 把 `AddElementBuff` 的范围参数标为 `Domain:NpcDomain`。用测试模板验证选人能接灼烧、选卡不能接灼烧，并复跑原有 `Self/Target` 用例。
- [x] 9.3 在 `API/APIDomainFunc.cs` 登记角色域 `Selected`，返回本段选出的 `NpcTargets`。用两个角色和空列表验收，核对目标身份及空选区。
- [x] 9.4 用『给本次拼点胜方施加效果』的测试素材核对事件名单。该动作与实际对拼结果事件相容，轮首组合由动作的 `AllowedTriggers` 排除。
- [x] 9.7 在 `API/Combat/Scope/CombatBaseScope.cs` 登记 `SelectNpcs`，分类为 `APIType.Scope`，输入 `Domain:NpcDomain`，输出 `Result:List<CombatNpc>`。复用 `GetTargetNpc`，将结果交给本段后续动作。代码用 TODO 说明正式角色选区当前只配自身和对手，其它选法等实际玩法确定。
- [x] 9.8 在 `Tests/TcaAlignmentTests.Catalog.cs` 使用临时目录运行现有 `APIMgr.ExportLua`，对照注册签名、导出的 Lua 参数及实际返回值。覆盖已有 `CheckContestOutcome`、`SelectDirectionalCards`、`CountDirectionalCards` 和普通 A。写明目前跳过 Scale 且仅对 Condition 返回 Result 的具体影响。
- [x] 9.9 在 `API/APIMgr.cs` 的 `GenerateLuaFile` 按签名声明的 `Result:类型` 生成 Lua 返回值，其余参数保留原调用顺序。`APIType` 决定模块。用全新导出的包装验证布尔、整数、对象列表、无返回动作及可选参数的原有签名。
- [x] 9.10 将正确的 `SelectNpcs(ctx, Domain)` 随 `CombatCard_Scope.lua` 发布，条件模块中的同名包装移除。独立回归核对角色选区与空列表。

## 10. 沿用 Modifier 实现实时光环

- [x] 10.1 在 `Data/Action/ActionTemplate_Workbench.json` 的体魄光环把 `Tca.Hook` 对准 `OnModifierStatTiPo`。现有 `Combat/CombatScene/CombatSceneData.cs` 的 `CollectModifierStat(caller, statId)` 已调用具体属性 Hook。用 `CombatNpc.GetStat("TiPo")` 从正常入口验收该 Hook 能被查询。
- [x] 10.2 体魄光环沿用 `CardStatAura` 和 `OnModifierStatTiPo` 的 Modifier 汇总入口。
- [x] 10.6 工作台给带常驻光环的主动卡写入既有 `SubPassive` 标记。
- [x] 10.7 在 `ReadBattleEquipment` 合并限时修正后、攻击取整前，向 `CollectModifierStat(query, "EquipmentAttack")` 提供持有者、父卡 ID 和装备定义。回归父武器的限时修正与绑定招式读取。
- [x] 10.8 装备攻击光环的素材声明 `Hook=OnModifierStatEquipmentAttack` 和 `Domain.Type=CardDomain`。
- [x] 10.9 在 `Tests/TcaAlignmentTests.Composition.cs` 用 `ScopeAura` 草稿验收选卡型 Scope 向装备攻击光环绑定 `Selected`。

## 11. 将现有三栏工作台改接玩法接口

从 Godot 首页来回进入工作台，并以 `--tca-editor` 冷启动。两段效果用一张三列网格对齐，段标题各占一行，少槽的一段在右侧留空。工作台和原模板编辑器各在数据副本写入一份卡牌定义，核对名称、稀有度、灵元消耗和关键词。

- [x] 11.1 在 `TcaEditorView.cs` 把旧 `TcaComposer` 换为 `TcaEffectMgr`，用 `TcaEffectResult?` 保存当前操作结果。`TcaSampleStore.cs` 中的 `TcaCardSample.Effects` 同步改为 `TcaTemplate`，保留字段名。`_Ready` 借用现有实例，冷开工具时建立并初始化本页拥有的玩法实例，`_ExitTree` 只结束自己创建的实例。用首页往返和 `--tca-editor` 冷启动分别验收。
- [x] 11.2 在 `DrawEffects` 调用 `Draw(1, rng)` 并保存当前 `TcaEffectResult`。场景已有的 `%DrawEffects` 按钮沿用。验收点击后能换整组，仅在尚未手改属性时套用单格与主动卡默认一枚任意灵元。
- [x] 11.3 在 `RenderEffects/RenderSlot`、默认主动卡判断及 `HasContest` 中，将 `Segments` 替换为 `result.Template.Effects` 与每条的 `Slots`。渲染时按相同下标取 `result.SlotResults[effectIndex][slotIndex]`，工作台调用 `TcaEffectText.Describe` 拼接全文，总分读 `result.Score`。每个槽标题显示 `Kind` 的枚举全名，段标题形如 `Trigger → Scale → Action`。用一段三个槽、另一段两个槽的草稿核对两行对齐，中栏下部留白。
- [x] 11.4 在 `TcaEditorView.TemplatePicker.cs` 的 `OpenTemplatePicker` 用槽结果里的候选 ID、名称、说明。保留小“换”按钮和锚定搜索浮框，点条目走 `DrawSlot(..., slotTemplateId)`。按中文名与 ID 各搜一次，只换选中的 A。
- [x] 11.5 在 `TcaEditorView.cs` 的单槽重抽按钮改接 `DrawSlot`，按返回的槽提示显示“没有相容动作”或“没有其他相容动作”。在只有一个合法 A 的草稿上点击，原值、已填条件和右栏属性完整保留。
- [x] 11.6 在 `RenderSlot` 用 `TcaEffectText.TextParts` 决定参数控件的位置。`ParameterPicker` 从该槽 `ParameterChoices` 取实际值、素材档位标签和 `IsBound`，并在制卡端决定显示文字。从草稿副本只改所点值，送 `Evaluate` 复核，校验通过再显示新稿。验收 2 层调到 3 层全文和分数立即更新，绑定为 Selected 的参数不能被改成另一个目标。
- [x] 11.7 在 `RenderProperties` 共用 `scripts/client/ui/templates/CardAuthoringFields.cs` 的 `AddName/AddProperties` 和已有形状选择。用原模板编辑器与 TCA 编辑器各改一次名称、稀有度、灵元与关键词，校验两边保存同一格式的 `CardDefine`。
- [x] 11.8 在 `TcaEditorView.Samples.cs` 将 `OpenSample` 接到 `Evaluate`。`ConfirmSample` 调用和预览相同的 `TcaEffectText.Describe`，把完整文案填入 `Card.Desc`，并保存逐段结尾供样本列表加粗。在临时数据副本验收档位更新、样本保存和采用后的全文一致。
- [x] 11.9 在 `TcaEditorView.cs` 的刷新按钮重读已有属性目录并调用 `Evaluate` 取当前玩法配置。用仅变动评分文件的例子验收下一张显示新分，旧样本保存时的分数、手填建议分及权重分别保留。

## 12. 保存独立样本与正式卡

- [x] 12.1 在 `ConfirmSample` 深拷贝效果和卡牌属性，通过 `TcaSampleStore` 保存有序效果、全文和当前分，分配新 ID，建议分为空。同一组效果两次确定应得到两个独立样本。
- [x] 12.2 在 `OpenSample` 用 `TemplateJson.Clone` 复制已存 `Card` 与 `sample.Effects`，用 `Evaluate` 复核整份模板。回选原 2 层样本，改 3 层并确定。重开后两行可分别查到各自真实参数、卡属性与保存时分数。
- [x] 12.3 在 `SetSuggestion` 验证 `double? SuggestedScore` 的空白、0 和普通数值。只替换对应样本的人工分。重新打开仍可区别未评与已评 0 分。使用现有 `TcaSampleStore.Save(..., replace: true)`。
- [x] 12.4 在 `TcaSampleStore.cs` 的 `Load/Save` 用临时目录验证独立文件写入。写失败或读取损坏 JSON 时错误含样本名，已保存样本仍可复查。优先沿用已有临时文件再移动的写法。
- [x] 12.5 在 `AdoptSample/UpdateAdopt` 接左栏底部红色“采用为正式卡”。以已经保存并选中的样本为输入。未确定的草稿修改不能悄悄覆盖刚选中的样本或正式卡。
- [x] 12.6 在 `AdoptSample` 复用 `TemplateCardStore.Save` 将已保存的卡牌定义写入 `Data/Card/NewCard.json`。在数据副本验收只追加这个定义及已有 Lua 文件内容保持一致。
- [x] 12.7 在 `AdoptSample` 按 NewCard.json 中的卡牌定义区分已采用与 ID 冲突。重复采用同一张卡只提示已采用，冲突时保留原卡。
- [x] 12.8 在 `tools/template-editor/Program.cs` 阻断 `NewCard.json` 的提交，检查原表仍可读，解除阻碍后可以采用同一个样本。

## 13. 从实际入口收尾

本组收尾复跑 9.9、9.10 的导出回归。在空临时目录运行 `APIMgr.ExportLua`，用新 Lua 环境只加载本次生成的包装。给上下文指定本卡主人，按两个实参调用 `SelectNpcs(ctx, "Self")`，Lua 应收到恰含该主人的列表。再调用一个普通无返回动作，确认其原有调用方式。独立 Lua 制卡流程交付牌效后再验证实际结算。

后续若要整份发布重新生成的 Action 模块，先核对部署与召回各自的缺省参数和成功返回值。[公共导出任务 3.1](../../api-lua-auto-export/tasks.md)

- [x] 13.1 在 `Tests/TcaAlignmentTests.cs`、`TcaAlignmentTests.Catalog.cs` 与 `TcaAlignmentTests.Composition.cs` 把旧 `TcaComposer.Load`、公开模板查询和直接修改对象的测试入口换成玩法入口及临时配置。旧试验夹具的模式与槽位输入分别改用 `TcaMode`、`APIType` 枚举。旧卡的 API、目标和拼点回归仍要执行。运行 `dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --tca-tests`。
- [x] 13.2 从仓库根验证两个构建边界。`dotnet build UnityWorld/UnityWorld.csproj` 通过，且核心不依赖 Godot。`dotnet build Xianxia.Client.csproj` 通过，客户端只使用三项业务方法与结果数据。用既有 `tools/template-editor/TemplateEditor.Checks.csproj` 复跑手写制卡入口。
- [x] 13.3 运行第 7 组独立命令抽 100 张、固定种子 715，交付实际模式计数、缺口和几张完整样例。本轮实抽完整 98 张，待补 2 张，两处都是第 2 段第 2 槽 Aura 缺相容模板。单条 Trigger → Action 有 13 张，单条 Condition → Action 有 11 张，单条 Trigger → Condition → Action 有 8 张。完整模式分布和逐张全文见本轮抽样报告。
- [x] 13.4 从 Godot 首页实际走一次『抽卡 → 只换 A → 改层数 → 填属性 → 确定 → 评 0 分 → 重开 → 采用』，在数据副本核对样本的槽位、实际参数、文案与 NewCard.json 的卡牌定义。验收同一草稿两次确认、零分恢复、未确认时禁用采用，以及重复采用。

自动拟合参数分、历史样本版本对照和 AI 起名，等手工样本足够后另定。合法零权重素材在手选框中的展示方式也留待体验决定。双 T、双 Co 属于结构禁令。
