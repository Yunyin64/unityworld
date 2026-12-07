# TCA 手动制卡首版实施任务

策划要先抽一批卡，读完整效果，只换一个槽或一个参数，再把满意的样本送进 `NewCard.json`。命令行试抽与游戏首页的制卡工作台共用一个玩法管理器。回退后的工作区已有模式表、模板、工作台和样本存储。界面仍在调用已撤回的 `TcaComposer`，部分暂存 Lua 包装也没有对应的 C# 方法。下面从实际调用重新接线。[行为规格](specs/combat-tca-effect-composition/spec.md) · [模式表、评分公式与原始例子](../../../Docs/战斗/TCA工作区/单条效果模式与抽取权重.md)

## 实现边界

**玩法入口定为 `TcaEffectMgr : IGameplayMgrBase`。** 拼装算法、前后槽相容规则、权重与评分的 C# 定义集中在 `UnityWorld/Scripts/Game/Domain/GamePlay/TcaEffect/`。沿用现有 `Data/TcaComposition.json` 和模板 JSON 配数值。世界按现有 `_gameplays` 生命周期管理它。工具宿主也能独立使用同一个类。[现有玩法管理器](../../../Scripts/Game/Domain/GamePlay/Fate/FateMgr.cs) · [玩法接口](../../../Scripts/Core/Base/Interface/IGameplayMgrBase.cs) · [世界注册位置](../../../Scripts/Game/World/WorldMgr.cs)

| 拟公开的业务方法 | 调用者能做什么 |
|---|---|
| `IReadOnlyList<TcaEffectResult> Draw(int count, Rng rng)` | 工作台传 1，控制台传批量张数。每张返回实际草稿、完整效果、当前分或缺口 |
| `TcaEffectResult DrawSlot(TcaTemplate template, int effectIndex, int slotIndex, Rng rng, string? slotTemplateId = null)` | 重抽第几条效果的第几个槽。传入槽素材的 ID 表示直选，其自由参数照常填写 |
| `TcaEffectResult Preview(TcaTemplate template)` | 重新打开样本、手改参数、刷新评分时用现行配置核算，不消耗随机数。返回各槽可选项、文案、分数及整组效果对应的 Lua |

**一张卡的效果结构。** `TcaTemplate.Effects` 按顺序保存一条或两条 `TcaEffect`。每条 `TcaEffect.Slots` 表示一个句号内的链，槽位引用现有的触发、条件或动作等素材定义。例如已配权重的 `A。T+c+A` 有两条效果。第一条 A 在本卡结算时执行，第二条的 T 和 c 只管第二个 A。单槽素材可被不同的效果链复用。

编辑中的草稿就是这份 `TcaTemplate`。`TcaEffectResult` 是一次操作的只读结果。候选过滤、取权重、算分和 `BuildLua` 都在模块内部。界面和 CLI 只用上表的业务方法。保存样本、正式卡事务及控件生命周期仍由各自的现有代码负责。

**模板文案可以改。** 动作、条件的 `Desc` 和触发表的 `desc` 有些是临时文字。拼成整句时遇到歧义、时机重复或没说清目标，可以直接改对应 JSON 的措辞、语序和标点。按已确认的玩法和实际 Lua 结算核对触发时机、条件、对象、数值与持续时间。`{参数名}` 绑定 `ParamDefs.Name`，可以随语序移动。抽取、端口匹配和算分都读结构化字段，文案验收看玩家能否从完整效果读出实际结果。

**改字段的尺度。** 有已有成员就直接用。确实需要的数据可以在所属定义加带默认值的字段。例如 `TriggerDefine.Score` 已有，`Multiplier` 加在它旁边即可。保持三个原 Define 直接继承 `DefineBase`，保持原 JSON 层级、管理器、原调用语义。第 3 组逐项列出可加字段和消费者。涉及改继承、改共用签名语义、改导出器或战斗属性读取流程的项目单独标 **〔需确认〕**。执行到那里先给出原签名、实际调用者、为何现有入口做不到、最小差异和老用例，再由负责人确认。[原有定义](../../../Scripts/Game/Data/Defines/ActionDefine.cs) · [原有参数结构](../../../Scripts/Core/Base/DefineBase.cs)

**怎样完成一个勾。** 一行只交付一个行为。先读该行点名的文件和上游调用，再做该处最小差异，用行末的例子验收，汇报改过的成员与结果。已有代码满足就验现状。文中“加字段”沿用原类的自动属性、JSON 键名和 `<summary>` 注释。缺素材保留现场，禁止按卡名或模板 ID 补手写筛卡规则、暗中改权重、绕过战斗保护或整包恢复旧代码。

**文件定位。** 下文的 `TcaEffectMgr*.cs`、`TcaCompositionDefine.cs`、`TcaTemplate.cs`、`TcaEffect.cs`、`TcaSlotCatalog.cs`、`TcaSlot.cs`、`TcaEffectResult.cs` 均指上述新玩法目录。玩法代码用 `UnityWorld.Game.Domain`，配置映射类可用 `UnityWorld.Game.Data` 并与算法同目录。`Defines/` 指 `UnityWorld/Scripts/Game/Data/Defines/`，`API/` 指 `UnityWorld/Scripts/Game/Domain/!Global/API/`，`Combat/` 指 `UnityWorld/Scripts/Game/Domain/Combat/`，`Tests/` 指 `UnityWorld/Scripts/Tests/`，`Data/` 指 `UnityWorld/Data/`。`TcaEditorView*.cs` 在 `scripts/client/ui/tca/`，`TcaSampleStore.cs`、`TemplateCardStore.cs` 在 `scripts/client/templates/`。小写 `tools/` 与 `scenes/` 相对仓库根。

## 1. 建立玩法入口和草稿边界

- [ ] 1.1 新增 `TcaEffectMgr.cs`，定义 `public sealed partial class TcaEffectMgr : IGameplayMgrBase`、`Name`、`Desc` 和 `TcaEffectMgr(string dataRoot)`。按接口实现 `Init/Begin/Tick/Update/Render/End/Log`，构造只记目录。核心库可单独编译，空闲 Tick 不抽卡、不读盘。
- [ ] 1.2 在 `TcaEffectMgr.Init/End` 管理 `static TcaEffectMgr? Instance` 的归属，结束时清理本实例的目录快照。验收连续开关两次，旧实例的 End 不会清掉后来建立的实例。
- [ ] 1.3 在 `UnityWorld/Scripts/Game/World/WorldMgr.cs` 的 `Initialize` 向 `_gameplays` 加入 `new TcaEffectMgr(baseDir)` 一次。沿用既有 Init、Begin、逆序 End。启动世界后恰好一项，结束世界后实例释放。这一项只接玩法注册。
- [ ] 1.4 新增 `TcaSlot.cs`，一个槽保存 `string Kind`、`string TemplateId`、`Dictionary<string, JsonElement> Parameters`。`TemplateId` 是这个槽选中的素材定义 ID。用同一灼烧定义创建两个 A，分别填入 1 层与 3 层，修改其中一个时检查另一个的实际值。
- [ ] 1.5 新增 `TcaEffect.cs`，用 `List<TcaSlot> Slots` 表示单条有序效果链。用 `T+c+A` 验收三槽同属一条效果，只有一个结尾 A。允许的单条模式按 2.2 校验。
- [ ] 1.6 新增 `TcaTemplate.cs`，用 `string Mode` 记录抽到的完整模式，用 `List<TcaEffect> Effects` 保存有序的效果链。首版允许一条或两条。将 `T+A。c+A` 序列化后读回，应得到两条效果，T 仅属于第一条，只修改第二个 A 时第一条逐值相同。逐段抽取见 6.4。
- [ ] 1.7 新增 `TcaEffectResult.cs`。结果保存 `TcaTemplate Template`、`bool Complete`、`string Text`、`double? Score`、`string? Lua` 和按效果顺序分组的 `TcaSlotPreview`。同文件的只读槽结果保存 `Kind/Name`、按原句排序的 `TextParts`、`TemplateChoices`（ID、名称、说明）、`ParameterChoices`（参数名、实际值、显示文字、是否绑定）、`NodeScore`、`Multiplier` 和 `Message`。用缺 A 的草稿验收能定位效果和槽，总分和 Lua 均空。
- [ ] 1.8 在 `TcaEffectMgr.cs` 建立 `CurrentCatalog()` 与私有目录快照。首次业务调用才载入，同一批次共用一个快照。刷新时检查来源文件，完整读好再替换。用损坏的临时 JSON 验收返回文件错误、保有上一份好快照，世界初始化本身不依赖工作台素材齐全。

## 2. 读取可配的模式和权重

- [ ] 2.1 新增 `TcaCompositionDefine.cs` 的 `Load(string dataRoot)`。`Single / Double / SlotOrder` 使用 `Dictionary<string,float>`，`ValueLabels` 使用 `Dictionary<string,string>`，对应现有模式文件的四个键。读取实际配置应得 `Single["A"] == 50`。
- [ ] 2.2 在该类增 `IsSingleMode(string mode)`。一个结尾、至多一个 c／s／sc，T 只能修饰 A。当前 16 种都能解析，`T+Au` 与 `c+s+A` 均不合法。
- [ ] 2.3 在 `BuildModes()` 还原完整单条与有序双条权重表，未配置的双条取 0。验收单条 16 行中 14 行为正、合计 650。双条 256 行中 41 行为正、合计 410。`T+A。c+A` 为 20，`A。T+c+A` 为 12。
- [ ] 2.4 在 `BuildModes()` 拦住双 T 配置。给 `T+A。T+c+A` 填 8 须报该行名，现表全部 16 个双 T 排列为 0。
- [ ] 2.5 在 `BuildModes()` 拦住双 Co 配置。`c+Co。sc+Co` 填正值须报错，合法的 `A。Co` 与 `Co。A` 仍各有一行。
- [ ] 2.6 在 `TcaCompositionDefine` 读取位置顺序权重。确认 `T=30、A=20、c=20、s=10、sc=10、Au=15、Co=30`，相同位置出现在第二段时仍有自己的抽取机会。
- [ ] 2.7 在 `TcaCompositionDefine.Load` 校验未知键、负数及非有限权重。用一份改坏的临时表核对错误定位到字段与模式，正常配 0 的行能加载。

## 3. 就地补齐模板确实要表达的字段

- [ ] 3.1 在 `Defines/TriggerDefine.cs` 保留原 `int Score` 和 JSON `score`，只新增 `[JsonPropertyName("multiplier")] public float Multiplier { get; set; } = 1f;`。`TriggerDefineMgr` 照原方式读取。试配 `score=2, multiplier=3` 两值均可取到，省略倍率读到 1。
- [ ] 3.2 在 `Defines/ActionDefine.cs` 补模板级 `float Score = 0`、`float Multiplier = 1` 属性。原有 `Weight` 管出现概率。给固定动作配 8 分、×1.5，查看该动作的筛选权重仍为原值。
- [ ] 3.3 在 `Defines/ConditionDefine.cs` 同样补模板级 `Score / Multiplier`。c、s、sc 来源模板都能给本段加分与乘倍。用一个没有可选参数的 c 配 −1、×2 验收。
- [ ] 3.4 给 `ActionDefine` 与 `ConditionDefine` 补只描述本行用途的 `APIType` 属性，复用 `API/APIAttribute.cs` 的现有枚举，默认 `None`。用同一条件目录中的 `cond_select_directional_cards`、`cond_count_directional_cards` 验收读成 Scope 和 Scale。
- [ ] 3.5 给 `ConditionDefine` 补 `string FuncName = ""`。A 沿用原 `ActionDefine.FuncName`。`ConditionTemplate_Contest.json` 已有的 `FuncName` 应直接读出 `CheckContestOutcome`，不靠拆 Lua 字符串猜函数名。
- [ ] 3.6 在 A、c 两个模板类中各加 `List<string> AllowedTriggers`、`List<string> BlockedTriggers`，默认空。它们属于具体模板，同一函数可有不同限制。用两个调用同一函数的模板读出两份不同名单。
- [ ] 3.7 在 `ActionDefine` 补 `string ScaleParam = ""`。把已有缩放灼烧行读出 `Count`，普通灼烧读出空值。Co、Au 存在动作目录时也用这一字段，不给每种结尾再造基类。
- [ ] 3.8 在 `ActionDefine` 补 `string Hook = ""`，供光环声明实际查询入口。原冻结免疫模板能读出 `PreStart`，普通灼烧没有光环回调。
- [ ] 3.9 在 `UnityWorld/Scripts/Core/Base/DefineBase.cs` 的 `APIParamDef` 补可选 `List<float> Weight = []`。它只控制这一参数各档的抽中概率。三档只配 `[3,2]` 时，拼装器对第三档取 1。原 `Score`、`Multiplier` 的读取照常。
- [ ] 3.10 在同一 `APIParamDef` 补可选 `List<string> Labels = []`。`ActionTemplate_Reserve.json` 已把 `Landing=Left` 配成“向左找落点”。验收原值仍是 `Left`，界面能取到该模板自己的文字。
- [ ] 3.11 在 `TriggerDefine` 接现有 JSON 的 `bool OwnerOnly` 与 `bool Implicit`，默认 `false`。验收 `OnRoundStart` 只属于本方，`trigger_none` 表示隐式无触发。两个标记不改变模板权重。
- [ ] 3.12 令三种模板定义能读取同一行已有的 `string Status`，缺省 `Ready`。验证 `OnTick` 虽有正权重，状态仍为 `Pending`。事先核查已有字段，避免另起通用父类。
- [ ] 3.13 为有自由参数的模板提供可选的本行互斥档位声明 `ExcludedParameterCombinations`，类型为 `List<Dictionary<string,JsonElement>>`、缺省空。字段随 A／c 模板读取。用“Gate=1 时 Value=2 不可选”验收只影响该模板，现有模板无需补空数组。

## 4. 从正式数据和签名建立候选目录

- [ ] 4.1 在新文件 `TcaSlotCatalog.cs` 内定义模块内部只读目录项 `TcaSlotCatalog.Entry`，引用该槽的原 Define 与原 `IReadOnlyList<APIParamDef>`，统一读取素材 ID、说明、评分及 Lua。验收两个效果的槽可引用同一条 `ActionDefine` 又各存各的参数，原 Define 仍直接继承 `DefineBase`。
- [ ] 4.2 在 `TcaSlotCatalog.cs` 实现 `ReadDefinitions<T>(path)`，复用 `DefineMgrBase<T>.Load()/GetAll()` 与已经声明的属性。工具本地读取用无单例副作用的私有子类。以真实 Action、Condition、Trigger 文件对照各正式管理器，ID、层数、权重一致，原 `Instance` 引用仍相同。
- [ ] 4.3 在 `TcaSlotCatalog.ReadSignatures(...)` 从已初始化的 `APIMgr.GetAll()` 取快照，查 `API.ParamsList` 和 `API.Method` 上的 `APIFuncAttribute`。对比 `APIMgr.Get("SlideCard")` 的参数顺序与类型，禁止另扫一遍 `CombatBaseFunc`。
- [ ] 4.4 在 `TcaSlotCatalog` 接独立工具冷启动路径。无现成注册表时使用项目 `LogMgr.Init()`、`APIMgr.Init()` 获取相同签名快照，取完只释放本次创建的实例。分别从命令行和运行中的世界取 `SlideCard`，前者不用启动整场游戏，后者仍可执行原函数。
- [ ] 4.5 在 `TcaSlotCatalog` 按模板 `APIType` 将六类模板归入 c、s、sc、A、Au、Co，T 只收显式触发。验证 `Implicit`、空效果占位和 `Pending` 记录可诊断且不进随机池，新增 Mod 动作只改配置就能被发现。
- [ ] 4.6 在 `TcaSlotCatalog` 记录内部 `IReadOnlyDictionary<string,string> UnavailableReasons`，键为模板 ID。有 `FuncName` 时核实正式注册。模板直接写 Lua 表达式时，按声明的 c／sc 返回类型或 Au 的 Hook 用实际 Lua 用例验证。没有 C# 注册的 `SelectNpcs` 即便有生成包装也应报缺函数，模式权重照原表。
- [ ] 4.7 在目录读取时校验模板 ID、占位参数名和档位数组长度。重复 ID、`ScaleParam` 指向不存在的字段、标签或权重超出实际档位均能定位到文件、模板和参数。缺省档仍采用约定默认值。
- [ ] 4.8 在 `Tests/TcaAlignmentTests.Composition.cs` 核对指定部署的 `CardDefineId.Value` 与 `ActionDefineMgr.Get("action_deploy_specific")` 实际读值。当前管理器没有展开全卡池的 `OnLoaded()`。只配一张就应只得到该张，禁止为满足旧断言改管理器。

## 5. 用模板声明匹配前后槽

- [ ] 5.1 新增 `TcaEffectMgr.Candidates.cs` 的私有 `Candidates(TcaEffect effect, int slotIndex)`。挖空待选槽，只看同段其他内容，候选按模板 ID 稳定排序。对同一草稿查询两次，候选顺序和原参数应相同。
- [ ] 5.2 在该文件实现 `AllowsTrigger(template, eventId)`。白名单允许命中的事件，黑名单排除命中的事件，两者均空表示无限制，同时填写报模板名。用同一事件验证三种配置，游戏 Tags 不参与事件判断。
- [ ] 5.3 在 `Candidates` 接“已有 T，选 c 或 A”的条件。`cond_check_contest_outcome` 已配 `AllowedTriggers=["OnContestOverflow"]`。选轮首时看不到它，选对拼结算时能看到。给测试 A 配同样的名单应得到同样结果。
- [ ] 5.4 在 `Candidates` 接“已有 c 或 A，选 T”的反向过滤。本段已填模板的允许事件取交集。先定己方对拼获胜再挑 T，只剩实际的 `OnContestOverflow`，另一段的名单不参与。
- [ ] 5.5 在 `NativeHook(...)` 解析无显式 T 的时机，A 用 `Apply`、Co 用 `Contest`、Au 用其 `Hook`。只允许对拼结算后的 c 不能搭裸 `c+A`，允许 Apply 的测试 c 可以。
- [ ] 5.6 在 `FindSelectionParameter(...)` 匹配 s 的 `Result:List<CombatCard>`／`List<CombatNpc>` 与下游具体参数的 `CardDomain`／`NpcDomain`，再查该参数是否允许 `Selected`。有 C# 函数时读其真实签名。纯 Lua 光环从自身 `ParamDefs[].Type` 声明输入。用签名夹具验收卡接卡、角色接角色、混接失败。只有 `Domain:String` 时报告缺声明，真实滑移见 9.1。
- [ ] 5.7 在 `Candidates` 完成先抽 A 的 s+A。模式中已有 s 位时，先抽到的 A 把目标留给 `Selected`，随后只接受产物类型相容的选区。拿滑移先抽 A、再选共边卡，结果仍绑定这批卡。
- [ ] 5.8 在私有 `ParameterChoices(...)` 处理裸 A 的目标选项。普通滑移保留自身可用的 `TargetRandom` 等选法，并排除依赖本段 s 的 `Selected`。同一个动作模板可同时服务 A 和 s+A。
- [ ] 5.9 在 `CanBindScale(...)` 验证 `ScaleParam` 指向本模板的数值参数。带 sc 只选缩放专用模板，普通段只选普通模板。用同一 `AddElementBuff` 的两条灼烧配置正反验证，标记误指向字符串 `Domain` 时要报原因。
- [ ] 5.10 在 `ParameterChoices` 按已选参数检查本行互斥声明，只提供仍有合法填法的档位。先定 `Gate=1`，让三档中的中档被排除，候选应为原来的第一和第三档。存在几种填法不改变模板在候选池中的份数。

## 6. 四层抽取与局部编辑

- [ ] 6.1 新增 `TcaEffectMgr.Draw.cs` 的私有 `TryPickWeighted<T>(..., Rng rng, out T picked)`。正权重累加取区间，零总量返回无候选。用同种子复算 `[0,3,1]`，零权重项从未入选。
- [ ] 6.2 在私有 `DrawOne(...)` 中用同一个池抽完整模式。正式配置裸 A 占 50/1060，单条总量 650、双条总量 410，不能先各给单、双条一半概率。
- [ ] 6.3 在私有 `CreateTemplate(mode)` 按句号创建各条 `TcaEffect`，按各链的书写顺序建立槽与独立的参数字典。即使两槽都为 A，也能单独修改第二个。非法双 T、双 Co 从预览入口传入也不能生成 Lua。
- [ ] 6.4 在 `PickNextSlot(...)` 只对当前段尚未尝试的槽使用顺序权重。固定种子验证 `T+c+A` 填完 c 后 T 与 A 为 60%／40%，在 `T+A。c+A` 中第二段从自己的 20∶20 重新算。
- [ ] 6.5 在 `DrawTemplate(...)` 中每个相容模板 ID 只取一次顶层 `Weight`。灼烧、盾为 3∶1，给灼烧增加层数档后，选模板的区间仍为 3∶1。
- [ ] 6.6 在 `FillParameters(...)` 按 `ParamDefs` 的顺序抽自由参数。用当前可用档位的原始下标取权重，`[3,2,1]` 排除中档后按 3∶1 抽，绑定值和手选值不多消耗一次随机数。
- [ ] 6.7 在 `DrawOne` 处理零候选。保留该模式和已经填完的槽，标记缺口后退出对该槽的尝试。用只有 T 的小素材池抽 `T+A` 应返回 T 与空 A。补一个相容 A 后重试该模式可完成。
- [ ] 6.8 实现公开 `Draw(int count, Rng rng)`。本批只取一次目录快照和同一个随机流，逐次调用 `DrawOne`。给定同一配置和种子，抽 10 张应与连续抽 10 次一张逐项一致。
- [ ] 6.9 实现公开 `DrawSlot` 的随机替换路径。锁定段号、槽号及其他已填值，排除原模板，新槽完整后才交付。`T+c+A` 只有原 A 时返回原稿与“没有其他相容动作”，首次为空则提示“没有相容动作”。
- [ ] 6.10 在 `DrawSlot` 接可选 `slotTemplateId` 的直选路径。先复用相容检查，再只填该模板的自由参数。直选一个合法 A 可以替换，选一个不相容 ID 应保留原 A、T、c 和第二段。
- [ ] 6.11 在内部 `ValidateTemplate(TcaTemplate template)` 校验 `Mode` 与有序效果链一致，再逐槽校验素材和实际参数值，供 `Preview` 及生成 Lua 共用。试验未知模板、缺少参数、越界档位三个草稿，分别返回段号与槽号。调整权重后已保存的合法原值仍可读。
- [ ] 6.12 在 `Tests/TcaAlignmentTests.Composition.cs` 的 `VerifyCompositionWeights` 用实际形状的临时配置和 `Rng` 核对四层区间。分别检验增加模板档数、排除中档、两段重复 A 三种变化。淘汰旧测试对可写模板副本和“每个正权重模式永远能填满”的假设，保留素材齐全的正例。

## 7. 生成完整文案、当前分和独立抽样报告

- [ ] 7.1 新增 `TcaEffectMgr.Preview.cs` 的私有 `TextParts(slot)`。按当前 JSON 文案的占位顺序组织文字，每个占位按参数名绑定。用两份仅 `Desc` 语序不同的灼烧测试配置，把 `{Count}` 从 `{Domain}` 后移到它前面，验证层数下拉仍改 `Count`。同一占位出现两次时，两处同步更新。
- [ ] 7.2 在 `ParameterText(...)` 实现逐档标签 → `ValueLabels` → 实际值的显示顺序。验收对拼 `Draw` 的显示表达平局、期限档表达持续到战斗结束，具体措辞取当前配置。数字 3 保留为数值传给 Lua。
- [ ] 7.3 在 `Describe(TcaTemplate template)` 按 `template.Effects` 的顺序展示两段全文。用 `A。Co` 和 `Co。A` 核对读者能分别看出动作在结算时生效、点数在生成拼点时确定。更新 `Tests/TcaAlignmentTests.Composition.cs` 里 `Describe(...).StartsWith("本卡结算时")` 的断言，分别核对两段的时机及所选参数，再用文案改写的配置复跑。段数取效果链，即使某段 `Desc` 内有句号也仍是一条效果。
- [ ] 7.4 在 `NodeScore(slot)` 计算「模板分 + 参数分之和 × 参数倍率之积」，同时给出独立的模板倍率。模板分 1，参数分别 +1／×2 与 +2／×1，节点贡献应为 7。
- [ ] 7.5 在 `EffectScore(TcaEffect effect)` 将节点贡献相加，再乘所有本段模板倍率。用 `TriggerDefine.Score=2、Multiplier=3` 加 4 分 A 验收得 18。T 和 c 各 ×2 时，本段倍率为 4。
- [ ] 7.6 在 `Score(TcaTemplate template)` 按 `template.Effects` 相加各条效果的分数。第一段的 T 为 +1／×3、c 为 −1／×2、A 为 +4，第二段独立得 5，整卡应为 29。光环例中范围 ×1.5、攻击 +2 得节点 3、sc 模板 ×2 得整段 6，战斗中的灵元数量不参与估分。
- [ ] 7.7 实现公开 `Preview(TcaTemplate template)`，一次返回 `TcaEffectResult`。对手动改的草稿用当前目录校验并生成槽选项、全文与分数。输入对象在前后逐值一致。相容性失败时也能看到待修的位置。
- [ ] 7.8 新增独立 `tools/tca-sampler/TcaSampler.csproj` 和 `tools/tca-sampler/Program.cs`，只引用 `UnityWorld/UnityWorld.csproj`。解析 `--count`、`--seed`、`--data-root`，调用 `TcaEffectMgr.Draw`。从仓库根用 `dotnet run --project tools/tca-sampler/TcaSampler.csproj -- --data-root UnityWorld --count 3 --seed 715` 应得到三条完整或缺口记录。
- [ ] 7.9 在抽样工具 `Program.cs` 输出种子、逐张模式、效果、当前分及批末计数。相同配置与种子连跑两次输出一致。移走测试目录内所有 A 后，按段和槽归类的缺口数加完整数应等于请求张数。此命令不启动 Godot，也不写评审样本。
- [ ] 7.10 用试抽的完整句子校对 `Data/Action/*.json`、`Data/Condition/*.json` 和 `Data/TriggerDefines.json`，直接改需要适配的 `Desc` 或 `desc`。例如 `ActionTemplate_Workbench.json` 的 `contest_shot_scaled` 自带“生成拼点时”，若整段已交代时机，就在 JSON 中改为“打出一道 {AttackValue} 点的 {Element} 射击”。同一草稿取基础 3 点、实战倍率 2，改写前后均应生成一道 6 点射击，当前分与生成的 Lua 一致。样本列表仍展示当初保存的全文。

## 8. 按段生成卡牌 Lua

- [ ] 8.1 新增 `TcaEffectMgr.Lua.cs` 的私有 `BuildLua(TcaTemplate template)`。可执行草稿才生成 `CardBase` 卡表并 `return card`，缺槽或接口缺失时结果里的 Lua 为空。用 NLua 载入一张完整卡验证拿到卡表。
- [ ] 8.2 在 `RenderLua(slot, ...)` 替换声明过的占位符。数字使用无地区差异的表示，布尔按 Lua 字面量，字符串按所在引号转义。含引号、反斜杠的测试参数经 NLua 传回后应与原值相等。
- [ ] 8.3 在 `BuildLua` 按 Hook 分组并保留段号。同一回调里的两段按原序执行，不同回调各就各位。`A。Co` 与 `Co。A` 都应从真实 `Contest` 生成拼点、从 `Apply` 结算动作，描述仍按成卡顺序。
- [ ] 8.4 在生成的段函数里为 c 输出局部条件。`c+A。A` 的首段条件失败只退出首段。战斗中验证末段灵盾照加，首段灼烧未施加。
- [ ] 8.5 将 5.2 的时机规则用于生成已选 T 的回调与事件名检查。由模板 ID 决定适用规则，结算用真实事件判断胜负。以 `CombatBaseFunc.CheckContestOutcome` 验收轮首即使塞了 Winner 也不算赢，真实 `OnContestOverflow` 分别核对胜、负、平。原 C# 保护条件保留。
- [ ] 8.6 在带 T 的段生成 `OwnerOnly` 判断。通过 `CombatScene.TriggerCombatEvent` 依次派发对方和本方轮首，只有本方轮首结算该段。没有 T 的另一段仍在自己的 Apply 时生效。
- [ ] 8.7 在 `TcaEffectMgr.Lua.cs` 给段函数分别传入原事件与本卡效果上下文。事件条件读原事件，本方资源显式读 `self.m_Owner`。普通动作可用 `APIContext.CreateContextFromCard` 建本段上下文。需要胜方的动作从原事件取 `Winner` 后交给本段执行。敌人扣血、只有己方有 3 火时盾加给己方，交换灵元后不加。
- [ ] 8.8 在同文件为每段保有独立的 `CardTargets/NpcTargets` 与中间结果。s 选空只影响本段。让另一张卡也响应同一事件，验证来源、目标和胜方信息在两张卡间不会串。若现有方法无法隔离并保留事件身份，按第 9 组的接口审查方式处理 `APIContext.CopyForEvent/CreateContextFromCard`。
- [ ] 8.9 在 `RenderLua` 仅对 `ScaleParam` 所指实参乘本次 sc，不增加 API 调用次数。普通 3 层灼烧仍为 3，缩放版基础 1 层在 4 火时为 4。基础 3 点射击、倍率 2 必须只生成一道 6 点拼点。

## 9. 核实已有战斗端口，缺哪一项才接哪一项

本组区分模板已经声明的意图与战斗当前能执行的能力。普通 A、已有条件和原生拼点可以先验。需要请示的共享改动只影响依赖它的那一项。

- [ ] 9.1 **〔需确认〕** `API/Combat/Action/CombatBaseAction.cs` 的 `SlideCard(APIContext)` 已调用 `GetTargetCard`，但注解是 `Domain:String`。拟只将该参数标为 `Domain:CardDomain`，Lua 仍传字符串。验证老 `TargetRandom` 滑移仍按原规则尝试，先选中被堵的甲卡再滑移只尝试甲。
- [ ] 9.2 **〔需确认〕** `API/Combat/Action/CombatManaAction.cs` 的 `AddElementBuff` 实际用 `GetTargetNpc`。拟将它的范围参数标为 `Domain:NpcDomain`，方法体沿用原逻辑。有明确角色 Selected 需求的其他 A 逐个核对真实调用。验收角色灼烧能接选人，不能接选卡，原 `Self/Target` 仍生效。
- [ ] 9.3 **〔需确认〕** `API/APIDomainFunc.cs` 的角色范围现只登记 `Self/Target`。在需要开放角色 Selected 时，拟增 `_npcFuncs["Selected"]`，取本段 `ctx.NpcTargets`。用两个不同角色和空列表验收，空选区不会转向默认目标。既有卡域 Selected 沿用原实现。
- [ ] 9.4 在 `Tests/TcaAlignmentTests.Composition.cs` 加“给本次拼点胜方施加效果”的测试模板，用动作自己的事件白名单和真实 `Winner`。用胜方是对手和实际平局两种事件验收，前者可伤对方，后者不选任何人。这条用例检验事件限定可属于 A。
- [ ] 9.5 在 `Data/Condition/ConditionTemplate_Workbench.json` 的数量模板先复用 `CombatNpcManaFunc.cs` 中公开的 `CombatNpc.GetManaCount(ElementType)`。在 `TcaEffectMgr.Lua.cs` 给同卡脚本提供一次绑定的 Lua 局部数量函数，按 `self.m_Owner` 与 `ElementType.GetElementType` 取盘面未充入的灵元。模板 `scale_backpack_mana` 用此表达式并去掉对缺失包装的引用。验收格上 2 火另有 1 枚已充入，sc 得 2。若当前 NLua 调不到已公开方法，提交最小的 `APIType.Scale / Result:Int` 接口方案确认。
- [ ] 9.6 在同一配置的 `cond_backpack_mana_at_least` 复用 9.5 的数值表达式，与 `Minimum` 比较并产生布尔值。用 2 火和 3 火分别验收假、真。模板可与 sc 区分，公共条件类无需为这次比较复制一套统计逻辑。
- [ ] 9.7 **〔需确认〕** 角色选区缺正式接口时，在现有 `API/Combat/Scope/CombatBaseScope.cs` 拟增 `static APIContext SelectNpcs(APIContext ctx)`，注解为 `APIType.Scope`、`Domain:NpcDomain`、`Result:List<CombatNpc>`，复用 `GetTargetNpc`，写入 `NpcTargets` 与 `Result`。从真实战斗执行它与 9.2 的 A 验收，不能为获得列表而标成 Condition。
- [ ] 9.8 在 `Tests/TcaAlignmentTests.Catalog.cs` 使用临时目录运行现有 `APIMgr.ExportLua`，对照注册签名、导出的 Lua 参数及实际返回值。覆盖已有 `CheckContestOutcome`、`SelectDirectionalCards`、`CountDirectionalCards` 和普通 A。写明目前跳过 Scale 且仅对 Condition 返回 Result 的具体影响。
- [ ] 9.9 **〔需确认〕** 仅在已选实现确实依赖新包装时，改 `API/APIMgr.cs` 中 `GenerateLuaFile` 由声明的 `Result:类型` 决定输出，`APIType` 负责分类。用相同输入对比改前与改后的 Bool、整数、对象列表、无返回四类调用及可选参数顺序，包含老 Lua 调用。
- [ ] 9.10 **〔需确认〕** 若需发布 Scope／Scale 新包装，`APIMgr.ExportLua` 按实际分类导出，`Data/LuaScripts/Init.lua` 注册需要的模块名。从临时输出核对后再同步受影响的生成文件。同名函数只有一份，`APIType.Scale` 可以返回数字。禁止手写假包装，也不借机重分类整个战斗目录。
- [ ] 9.11 在 `Tests/TcaAlignmentTests.Composition.cs` 联验已接入的外部战斗能力。若部署／召回所属变更已提供正式 API，验证“召回本卡。向左部署”使用同一次发动的原占格。若缺正式 API，验收应得到明确缺口，不在 TCA 中实现另一套部署或修改背包。

## 10. 沿用 Modifier 实现实时光环

- [ ] 10.1 在 `Data/Action/ActionTemplate_Workbench.json` 的体魄光环把 Hook 对准 `OnModifierStatTiPo`。现有 `Combat/CombatScene/CombatSceneData.cs` 的 `CollectModifierStat(caller, statId)` 已调用具体属性 Hook。用 `CombatNpc.GetStat("TiPo")` 从正常入口验收该 Hook 能被查询。
- [ ] 10.2 在 `Data/Modifier/CombatModifierDefines/Lua/CardStatAura.lua` 实现 `OnModifierStatTiPo(caller)`，从持有者 `GetField()` 汇总有效来源卡 Lua 的本项贡献，沿用已有 `CardStatAura.json`。验收两张来源各 +1 时只合计 +2，不依赖已撤回的 `ReadCardAuraStat` 或公共双重汇总。
- [ ] 10.3 在 `TcaEffectMgr.Lua.cs` 为同卡 Au 段生成按属性求贡献的 Lua 函数。每次查询重新执行本段 c／s／sc，只返回本次贡献。火灵元从 4 减为 2，体魄从 +4 变 +2，重复读取结果稳定。
- [ ] 10.4 在 `TcaEffectMgr.Lua.cs` 为来源卡生成幂等挂载逻辑。通过既有 `CombatNpc.GetAllModifiers()/AddModifier` 检查持有者的 Modifier，来源卡独立记录自身有效期。以两张被动卡先后入场验收只有一份持有者 Modifier，两张来源各自生效。
- [ ] 10.5 在 `Tests/TcaAlignmentTests.Composition.cs` 用 `Data/LuaScripts/Keywords/FaBao.lua` 的真实 `OnPassiveActivated/OnPassiveDeactivated` 路径验收法宝光环。只放一张法宝，激活、续期、失活应得 +1、+1、0。旧测试直接调 `PreStart` 的做法不能证明法宝生效。
- [ ] 10.6 用 `Tests/TcaAlignmentTests.Composition.cs` 覆盖正权重 `A。Au`／`Co。Au` 的实际主关键词。让卡按正常流程发动、入场或离场，分别记录动作和光环的有效期。若某主词本身没有定义这种光环有效期，先给出样本确认玩法，禁止为了跑绿而改主词或偷偷清零模式。
- [ ] 10.7 **〔需确认〕** 装备攻击当前由 `Combat/CombatNpc/CombatNpcEquipmentFunc.cs` 的 `ReadBattleEquipment(int id)` 单独读取。拟只在合并限时修正后、攻击取整前，构造既有 `ContextBase` 查询值（持有者、装备父卡 ID、装备定义 ID），调用原签名 `CollectModifierStat(query, "EquipmentAttack")`。测无光环时原值与限时修正照常，另有 +1 光环时恰好加一次。
- [ ] 10.8 在 `CardStatAura.lua` 接 `OnModifierStatEquipmentAttack(query)`。将 `ActionTemplate_Workbench.json` 的 `aura_weapon_attack` 接到该 Hook，去掉其对缺失函数 `MatchWeaponAuraTarget` 的引用，用现有 `Domain` 参数的 `Type=CardDomain` 声明该 Lua 光环接卡。比较所选卡的持有者与装备父卡 ID，从装备定义读武器标签。用被选中和未选中的两把武器验收 +1 与 0，避免递归读取最终攻击，也无需在 `CombatBaseAura.cs` 添加 Condition。
- [ ] 10.9 在 `Tests/TcaAlignmentTests.RoundAndEquipment.cs` 与 `BindScopedWeaponAura` 用实际读装备入口验收 `s+Au`。两把共边剑各 +1，移走一把后只有另一把 +1。招式按 `ParentCardId` 读父装备，邻接的非武器无加成。用合法测试草稿，正式 `s+Au` 权重仍为 0。

## 11. 将现有三栏工作台改接玩法接口

- [ ] 11.1 在 `TcaEditorView.cs` 把旧 `composer` 引用替换为 `TcaEffectMgr`。`_Ready` 借用现有实例，冷开工具时建立本页拥有的玩法实例，`_ExitTree` 只结束自己创建的实例。用首页往返和 `--tca-editor` 冷启动分别验收。
- [ ] 11.2 在 `DrawEffects` 调用 `Draw(1, rng)` 并保存当前 `TcaEffectResult`。场景已有的 `%DrawEffects` 按钮沿用。验收点击后能换整组，仅在尚未手改属性时套用单格与主动卡默认一枚任意灵元。
- [ ] 11.3 在 `RenderEffects/RenderSlot` 按 `result.Template.Effects` 的顺序，每条效果的槽对应该行的预览结果。每段一行，句中参数、节点分、最终全文和总分同步显示。用一段三个槽、另一段两个槽的草稿核对两行对齐，中栏下部留白。
- [ ] 11.4 在 `TcaEditorView.TemplatePicker.cs` 的 `OpenTemplatePicker` 用槽结果里的候选 ID、名称、说明。保留小“换”按钮和锚定搜索浮框，点条目走 `DrawSlot(..., slotTemplateId)`。按中文名与 ID 各搜一次，只换选中的 A。
- [ ] 11.5 在 `TcaEditorView.cs` 的单槽重抽按钮改接 `DrawSlot`，按返回的槽提示显示“没有相容动作”或“没有其他相容动作”。在只有一个合法 A 的草稿上点击，原值、已填条件和右栏属性完整保留。
- [ ] 11.6 在 `ParameterPicker` 用结果里的参数选项取代旧 `TcaParameter`。从草稿副本只改所点值，送 `Preview` 复核，校验通过再显示新稿。验收 2 层调到 3 层全文和分数立即更新，绑定为 Selected 的参数不能被改成另一个目标。
- [ ] 11.7 在 `RenderProperties` 共用 `scripts/client/ui/templates/CardAuthoringFields.cs` 的 `AddName/AddProperties` 和已有形状选择。用原模板编辑器与 TCA 编辑器各改一次名称、稀有度、灵元与关键词，校验两边保存同一格式的 `CardDefine`。
- [ ] 11.8 在 `TcaEditorView.Samples.cs` 的 `AddSampleEffects` 显示保存的整句，按段换行，结尾结算文字加粗。通过 `Preview` 结果或已存原文定位，移除 UI 对内部 `TextParts` 的调用。拿长双条缩窄列表，卡名可以收小、效果不能截成摘要。
- [ ] 11.9 在 `TcaEditorView.cs` 的刷新按钮重读已有属性目录并调用 `Preview` 取当前玩法配置。用仅变动评分文件的例子验收下一张显示新分，旧样本保存时的分数、手填建议分及权重分别保留。

## 12. 保存独立样本与正式卡

- [ ] 12.1 在 `TcaSampleStore.cs` 将 `TcaCardSample.Effects` 的类型对齐为 `TcaTemplate`，沿用已有样本字段名。在 `TcaEditorView.Samples.cs` 的 `ConfirmSample` 深拷贝 `result.Template` 与卡属性，保存有序效果、当前分和 Lua，分配新 ID，建议分为空。同一组效果确定两次得到两个独立样本。
- [ ] 12.2 在 `OpenSample` 用 `TemplateJson.Clone` 复制已存 `Card` 与 `sample.Effects`，用 `Preview` 打开整份模板。回选原 2 层样本，改 3 层并确定。重开后两行可分别查到各自真实参数、卡属性与保存时分数。
- [ ] 12.3 在 `SetSuggestion` 验证 `double? SuggestedScore` 的空白、0 和普通数值。只替换对应样本的人工分。重新打开仍可区别未评与已评 0 分。使用现有 `TcaSampleStore.Save(..., replace: true)`。
- [ ] 12.4 在 `TcaSampleStore.cs` 的 `Load/Save` 用临时目录验证独立文件写入。写失败或读取损坏 JSON 时错误含样本名，已保存样本仍可复查。优先沿用已有临时文件再移动的写法。
- [ ] 12.5 在 `AdoptSample/UpdateAdopt` 接左栏底部红色“采用为正式卡”。以已经保存并选中的样本为输入。未确定的草稿修改不能悄悄覆盖刚选中的样本或正式卡。
- [ ] 12.6 在 `AdoptSample` 复用 `TemplateCardStore.Save(..., newCardLua: sample.Lua)` 与现有校验，事务同时提交卡定义和同 ID 脚本。用有其他卡的临时目录验收 `Data/Card/NewCard.json` 只追加一行，`Data/Card/Lua/<卡ID>.lua` 与样本内容相同。
- [ ] 12.7 在 `AdoptSample` 区分已采用与 ID 冲突。相同已存定义和脚本再次采用只提示已采用。若同 ID 内容不同或缺脚本则显示真实原因。用临时目录双击重复采用，原卡与评分保留。
- [ ] 12.8 在 `tools/template-editor/Program.cs` 复用既有制卡事务夹具检验失败路径。令脚本提交或 NewCard 写入受阻，核对失败后文件对不残缺、原记录可读。修复阻碍后能重试成功。

## 13. 从实际入口收尾

- [ ] 13.1 在 `Tests/TcaAlignmentTests.cs`、`TcaAlignmentTests.Catalog.cs` 与 `TcaAlignmentTests.Composition.cs` 把旧 `TcaComposer.Load`、公开模板查询和直接修改对象的测试入口换成玩法入口及临时配置。旧卡的 API、目标和拼点回归仍要执行。运行 `dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --tca-tests`。
- [ ] 13.2 从仓库根验证两个构建边界。`dotnet build UnityWorld/UnityWorld.csproj` 通过，且核心不依赖 Godot。`dotnet build Xianxia.Client.csproj` 通过，客户端只使用三项业务方法与结果数据。用既有 `tools/template-editor/TemplateEditor.Checks.csproj` 复跑手写制卡入口。
- [ ] 13.3 运行第 7 组独立命令抽 100 张、固定种子 715，交付实际模式计数、缺口和几张完整样例。不能拿上次构建的 DLL 或一份回归断言计数当成本轮抽样。
- [ ] 13.4 从 Godot 首页实际走一次“抽卡 → 只换 A → 改层数 → 填属性 → 确定 → 评 0 分 → 重开 → 采用”，在数据副本加载导出的正式卡打一场，逐项对照保存的文字、Lua 与结算。跨框架确认项仍有缺口时，明确记录是哪张卡、哪一段和哪个入口未通。

自动拟合参数分、历史样本版本对照和 AI 起名，等手工样本足够后另定。合法零权重素材在手选框中的展示方式也留待体验决定。双 T、双 Co 属于结构禁令。
