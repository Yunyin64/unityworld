# 培养期探索实施清单

优先交付 [Story–Options 执行](specs/story-option-execution/spec.md)。第 1～3 组先让一份故事和选项在后端独立工作，再接人物、劫缘池和弹窗。第 7 组的卡牌效果可独立完成。路径以 `UnityWorld/` 为基准，客户端在上一级。下列新增名称按[技术设计](design.md)拟定，遇到战斗侧已提供的入口以实际签名为准。

## 1. 让一条故事和它的选项按 ID 加载

- [x] 1.1 在 `Scripts/Game/Data/Defines/StoryBaseDefine.cs` 支持 `Conditions` 和 `Actions` 命名调用，保留身份和展示关联，撤下旧效果格式和脚本路径。用定义样例确认只有 `StoryDefine` 提供标题与显示开关，选项可以单独定义文本和反向关联。
- [x] 1.2 在 `GameDataMgr.cs` 仅注册 `StoryDefineMgr`。递归读取 `Data/Story` 的 JSON 数组，按每条定义的首字段 `Type` 分表。用独立目录覆盖混写、跨目录引用、重载、缺失或未知类型、缺失 ID、重号、旧 `Effects` 或 `LuaScript` 和缺失展示文字。金乌旧稿以 `.json.draft` 保留。
- [x] 1.3 让每个有效选项只出现一次。修正 `StoryDefineMgr.BuildMergedOptions`，按先正向再反向合并，跳过孤立引用。用正向甲乙甲及反向乙丙验证两次构建均为甲乙丙，且结果未被人物条件污染。
- [x] 1.4 建立独立的叙事验收入口。新增 `Scripts/Tests/StoryOptionTests.cs`，在 `Program.cs` 接入拟新增的 `--story-option-tests`。以隔离夹具加载定义并验证 1.1～1.3，在 `Docs/叙事/叙事_三池架构.txt` 对齐定义结构、关联方向和剧情目录。

## 2. JSON 和同 ID Lua 共用世界 API

- [x] 2.1 按需加载同 ID 脚本。在 `LuaMgr.cs` 复用 `LoadScriptTable`，从每条定义所在目录定位 `Lua/<ID>.lua`。在 `StoryMgr.Begin` 检查纯 JSON、纯脚本、两者共用和纯展示故事。空选项不能静默通过，加载或函数类型错误在读取处直接报错，预检不执行动作。
- [x] 2.2 让 JSON 和脚本保留原来的修士。改造 `StoryContext.cs` 以使用 `ContextBase`，提供主体、来源、故事、选项、触发时刻与 `Rng`。核对 `StoryBaseFunc.TriggerStory` 和 `AddToKarmaPool` 的实参。验证追加另一条故事后原 ID 不变，嵌套触发不重置随机序列。
- [x] 2.3 取消独立效果分发。原地改造 `StoryEffectFunc.cs`、`StoryEffectEntry.cs` 与调用方，撤下旧注册表、`funcName/args` 和 `ExecuteAll`，不删除 C# 文件。校验 JSON 的接口类别、具名输入参数和类型，修士作用域默认使用本次修士。验证 JSON 条件全通过后再判断 Lua，JSON 动作完成后再执行 `Apply`。
- [x] 2.4 让条件使用真实属性和特质。在 `Domain/!Global/API/Story` 按需提供世界侧 `[APIFunc]` 查询，使用 `Npc.GetStat` 与 `Npc.HasTrait`。验证有无特质、属性临界值、缺省条件及漏写布尔返回值，重复判断不改池、不耗随机数。提供 `AddGongFaProgress` 动作，核对主功法实增、解锁和境界上限。
- [x] 2.5 保证作者可以直接在 Lua 调用这些接口。按 `APIMgr.ExportLua` 生成规则仅同步相关世界包装，核对 `Init.lua` 能加载，真实脚本能读到 true 和 false。补充 `Docs/lua-runtime.md` 的脚本生命周期与独立实例示例，不修改制卡评分或局内动作语义。

## 3. 事件触发与玩家答复分开提交

- [x] 3.1 让触发顺序可检验。改造 `StoryMgr.TriggerStory`，直接触发检查 JSON 与 Lua 条件，池中已筛选的条目沿用同次结果。只执行一次 Story 的动作。用条件失败、隐形双动作、显示故事授予特质三个夹具验证动作次数和先后。
- [x] 3.2 让玩家只看见自己可以选的内容。对合并列表检查各自的 `Conditions` 和可选 `CanChoose`，按主体保留一次待答及只读展示数据，沿用 `story.show` 通知。验证两位修士共享定义但看到不同结果，重读不重复发奖，无可用选项时可定位原因且不弹空窗。
- [x] 3.3 让按钮无法替其他人或旧遭遇作答。新增 `StoryMgr.TryChooseOption`，用原修士、本次身份和选项 ID 核对归属及实时条件。覆盖跨人、旧局、未展示选项和条件变化，确认无效提交不执行任何选项动作。
- [x] 3.4 让一次有效选择只生效一次。执行选项的首个动作前占用本次答复，提交完成时只结束原记录。用双击、同步重入、选项触发下一条故事和脚本异常验证不重放、不误清新遭遇、异常原样传播。
- [x] 3.5 让脚本状态随本次遭遇结束。释放未命中候选及已处理事件的 Lua 引用，角色移除和世界结束清理对应记录。将两人共用一个 Option、重新开局复用编号和读写隔离加入 `StoryOptionTests`，在 `Docs/叙事/叙事_执行与行为卡.txt` 更新时序、失败规则和真实脚本示例。

- [x] 3.6 由 `NpcSystemStory` 随修士登记和注销 `NpcStoryData`。每次触发获得独立 `Story`，轮到当前才执行动作和筛选选项。在 `StoryOptionTests.Queue.cs` 覆盖三次同名来访、先后顺序、条件变化、嵌套触发和退出培养。

## 4. 让首位修士花 4 周探索一次

- [x] 4.1 让主动调用无需等第一次定时检查。整理 `KarmaPool.TryTrigger` 与 `StoryMgr.Tick`，复用一次条件筛选和加权抽取，向调用者返回本次命中。验证条目条件、Lua 条件各淘汰一个候选，剩余权重 1 和 3 对应的抽取区间正确，没有额外命中判定。
- [x] 4.2 让培养状态只影响对应修士。由 `TrainMgr` 提供本人是否在培养的判断，周期检查跳过该人，保留其他人和宿命池。验证同时存在培养内外两人时只有后者周期抽取，退出不追补。
- [x] 4.3 让狼妖只在新局进入个人池一次。由 `TrainMgr.Create` 根据 `opening` 定义调用 `KarmaPool.BeginTraining`，按人记录本轮已抽 Story ID，结束时清理。验证等待、闭关、视角切换和整备不抽不补，抽过后再次登记不重复，追加其他故事可继续抽，新局重置。
- [x] 4.4 让探索只消耗本人的时间。在 `Data/BehaviorCardDefines.json` 将 `Behavior_explore.DurationWeeks` 设为 4。由 `Train.Explore` 提交，核对本人、所持卡实例、日期、空闲与待选状态，调用本人的主动抽取，按实际周数复用 `SettleWeek` 并只增加一次 `UsageCount`。验证失败或无候选时不前进，成功时世界日期不变。
- [x] 4.5 补齐培养时间和新手池的回归。在 `Scripts/Tests/NpcWeeklyEncounterTests.cs` 对照首次未装书、每周 5 点连续 4 周、独立 2 周封顶夹具、同名卡和过期快照，确认原本格判定与秒制行为仍然独立。同步 `Docs/角色/开局体验与五行轮转功.md` 与 `战外修炼.md` 中「只选中」「伤愈后首次探索」等旧时点。

## 5. 从「迎战」交给战斗方

- [x] 5.1 世界动作 `RequestBattle` 从探索选项上下文找到修士的培养实例，将对手模板 ID 交给 `Train.PrepareCombat`。按 `Result:Bool` 反馈接收结果，保留真实对手或拒绝原因。同步 Lua 包装。用测试接收方验证参数、明确拒绝和抛错三种结果可区分，无接收方时不报成功。
- [x] 5.2 交付第一对纯 JSON 定义。在 `Data/Story/Tutorial/wolf.json` 的同一个数组中提供 `tutorial_wolf` 与 `tutorial_wolf_fight`。确认显示故事只有「迎战」，仅选项的 `Actions` 请求 `monster_wolf_0`，未设置装书、领牌或疗伤门槛。
- [x] 5.3 让失败和重复提交都可以验证。在 `StoryOptionTests` 记录展示前后、拒绝后再提交、成功后重复提交的请求和接收次数。确认明确拒绝时原遭遇仍可继续，接收只有一次，不重抽、不再扣周。
- [x] 5.4 对齐并行的[教程 6.1](../add-tutorial-cultivation/tasks.md)。由培养实例保留选项指定的临时对手，整备、开战和结束后总计仍只用卡一次。正式战斗由 `CombatMgr.ResolveCombat` 结算，`Train` 在回放前释放对手。
- [x] 5.5 支持 `StoryDefine.Triggers` 监听本人事件，战斗结算后将胜负或平局交还本次故事。新增独立的 `StoryOptionTests.Triggers.cs` 夹具，覆盖三次来访在前、分支在后、已取消和旧场通知失效。正式狼妖不增加后续。

## 6. 在地图和人物格中展示同一套选项

- [x] 6.1 让两种视角使用相同入口。在 `../scripts/client/ui/exploration/ExplorationView.cs` 的 `SelectBehaviorCard` 识别基础探索，用 `ExplorationSession` 提交本人、卡和快照，替换 6.1 临时的固定灰狼直连。核对卡面显示 4 周，成功后刷新日期和真实状态，受阻显示原因，地图坐标不变。
- [x] 6.2 让弹窗只负责显示和答复。新增 `../scenes/exploration/StoryDialog.tscn` 和对应脚本，沿用现有窗口输入隔离、九宫格底板和资源约定。从当前遭遇生成正文和按钮，按遭遇与选项身份提交。对照单选、多选、隐藏和长正文四种输入，确认无硬编码选项和输入穿透。
- [x] 6.3 让原遭遇在界面恢复后仍可提交。订阅和解除 `story.show`，重建时读取待答，处理尚未接收时的拒绝提示。成功后让 `ExplorationView.Combat.cs` 中的 `OpenCombat` 直接使用已接收的对手，移除重复的准备调用。从紫府返回时不得重复提交「迎战」或再建对手。补客户端检查与 `../README_GODOT.md` 手动路径，覆盖重复通知、重新开局、地图及人物格，验收时核对实际渲染为 1920×1080。

## 7. 让背包中的探索卡独立生效

- [x] 7.1 将 `Data/Card/Behavior.json` 的 `Behavior_explore` 改成 3 格、主动、行为、3 任意灵元。新增 `Data/Card/Lua/Behavior_explore.lua`，先 `Deploy` 随机可放置的 `Item`，随后无条件 `Recall` 自身。检查文本使用「随后」且脚本没有部署前置或成功分支。
- [x] 7.2 在 `Scripts/Tests/BackpackCombatTests.Deployment.cs` 覆盖两件物品的可用落点数不同、非物品、无候补、SP 不足和只有先腾位才能部署的情况。核对每次正常发动都支付 3 枚并召回，未动培养日期与劫缘池。同步行为卡的局内说明和牌面示例。

## 8. 验收整个首遇流程

- [ ] 8.1 核对各模块的联合结果。按授权运行新增的 `--story-option-tests` 和已有的 `--npc-movement-tests`、`--backpack-tests`、`--tca-tests`，分别记录实际覆盖和失败原因。未运行的项保留未验收状态。
- [ ] 8.2 在游戏内从正式新局交接一次。按授权从两种视角分别确认「探索 → 培养日期加 4 周 → 狼妖单选 → 点击迎战 → 战斗侧接收」。核对同一修士、同一卡实例、同一对手、接收次数、日常收益和世界日期。进入准备后仍需玩家点「开战」，探索侧不代点。单独列出测试替身与正式联调结果，不将胜负、演出或掉落算入本次验收。
