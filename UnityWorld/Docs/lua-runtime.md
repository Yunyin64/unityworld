# Lua 公共执行层与游戏适配层

规则：Core 只执行 Lua、注册调用方提供的绑定；Game 决定脚本路径、API、Hook 和玩法。每个宿主持有自己的运行环境，同一脚本的可变实例 table 不缓存复用。例如，同一脚本创建两张卡，第一张的计数变成 3，第二张仍为 0。

## 代码归属

- `Scripts/Core/Lua/LuaRuntime.cs`：UTF-8 文件执行、模块搜索路径、显式全局/枚举注册、函数扫描与调用、环境释放。没有 Game 类型依赖，不持有静态 Lua 环境。
- `Scripts/Core/Base/Interface/ILuaBindable.cs`：保留原绑定数据接口与缓存开关，不引用游戏对象。
- `Scripts/Game/Domain/!Global/Lua/LuaMgr.cs`：原 LuaMgr 迁移到 Game，仍使用 `UnityWorld.Game.Domain` 命名空间；持有 LuaRuntime，组织卡牌、Modifier、故事、选项、游戏枚举和 Hook 映射。
- `Scripts/Game/Domain/!Global/Lua/LuaBindableExtensions.cs`：保留原扩展类型及调用入口，游戏对象识别、日志与致命战斗错误传播留在 Game。

## 关键词加载

`KeywordMgr` 与编辑器共用 `Data/KeywordDefines.json`。新增普通词时，在词表里填写 ID 和相对于 `Data/LuaScripts/Keywords/` 的脚本路径，让脚本返回行为表。例如，`Shield` 对应 `Equip_Shield.lua`。Lua 使用 `KeywordMgr:GetKeyword(id)` 查询当前行为。

世界初始化时先由 `LuaMgr` 建立执行环境并加载 `Init.lua`，再由 `KeywordMgr` 绑定行为。结束时按相反顺序清理。游戏枚举仍由 Game 选择原游戏程序集中的 public enum。

## 事件和选项

`StoryDefineMgr` 递归读取 `Data/Story` 下的 JSON 数组。每条定义把 `Type` 放在首位，取值为 `Story` 或 `Option`，可在同一文件混写。文件全部读完后再合并双向关联。世界启动时，`StoryMgr.Begin` 按已注册的世界 API 校验 JSON 的函数名、类别及具名参数，并检查已有的同 ID Lua 文件。脚本顶层只定义函数和局部数据。

固定效果只需 JSON。下面的选项要求机缘大于 10，选中后给本次修士已保存的主功法增加 20 点进度。按功法剩余容量截断，跨过的节点照常解锁，境界修为按实际增量和自己的上限结算。没有主功法时增量为 0。

```json
{
    "Type": "Option",
    "ID": "study_fragment",
    "Text": "参悟残卷",
    "Conditions": [{ "Condition": "NpcStatAbove", "StatId": "JiYuan", "Threshold": 10 }],
    "Actions": [{ "Action": "AddGongFaProgress", "Amount": 20 }]
}
```

条件按数组顺序检查，全部通过后才检查脚本条件。动作依次执行，再调用脚本的 `Apply`。两步使用同一次遭遇，Lua 能读到 JSON 已经改变的世界状态。修士动作如 `GiveTrait` 可省略目标编号，默认作用于本次修士。`Result` 是输出，无需填写。要根据实际增量分支时，可以在 Lua 中调用 `local gained = AddGongFaProgress(ctx, 20)`，此时从 JSON 移除同一个加点动作，避免发两次。

脚本随定义所在的 JSON 存放。例如 `Data/Story/Cave/study.json` 里的选项可用 `Data/Story/Cave/Lua/study_fragment.lua` 补充逻辑。其他目录的故事引用它时也读取这个脚本。

| 相对定义所在目录的脚本 | 可选条件 | 动作时机 |
|---|---|---|
| `Lua/<StoryId>.lua` | `CanTrigger` | 显示故事轮到当前才执行效果，排队不重判触发条件。隐形事件立即执行。纯展示故事可省略动作和脚本 |
| `Lua/<OptionId>.lua` | `CanChoose` | 展示时和提交前判断条件，确认后执行效果。至少配置一个动作或提供 `Apply` |

有脚本时，每次遭遇创建独立表。两位修士看到同一个选项时，各有自己的选项实例。局部计数放在表上，不写全局变量。未选中的故事、已结束的选择、离开的角色和关闭的世界都释放各自的表。条件缺省通过，写了条件必须返回布尔值。条件只读，不用随机数，也不能执行 Action。

```lua
local option = {}

function option:CanChoose(ctx)
    return NpcStatAbove(ctx, "JiYuan", 10) and NpcHasTrait(ctx, "story_mark")
end

function option:Apply(ctx)
    AddToKarmaPool(ctx, ctx.SubjectId, "later", 1)
    TriggerStory(ctx, "next")
end

return option
```

以上 ID 来自叙事测试夹具。世界函数由 `APIMgr` 注册，`Init.lua` 加载 `Global_Action`、`Npc_Action`、`Npc_Condition` 等包装。每次调用有独立参数，`StoryContext` 的 Subject、StoryId、OptionId、SourcePool、EncounterId、CurrentTime、CardId 不被临时参数覆盖。链式触发沿用主体和随机序列。无效脚本或执行错误直接报出，不重跑。

`--story-option-tests` 还会把 `APIMgr.ExportLua` 的这三个输出与正式包装逐一对照。

## 验证

- `dotnet run --project tools/lua-runtime/LuaRuntime.Checks.csproj`：不引用后端 DLL，直接编译 Core 源文件，验证 UTF-8、显式绑定、独立状态、独立 require 缓存、异常传播与释放。
- 使用 `tools/client-observer/ClientObserver.csproj` 分别记录改动前后战斗逐 Tick 数据，并通过其 `compare` 入口检查一致性。
- 运行现有 Console 冒烟、背包战斗、时序、效果、激活、模板检查，以及表现层与属性只读检查。

此前公共 Lua 迁移的结果（不含叙事变更）　后端、Godot 客户端、观察工具和独立 Core Lua 检查均编译/运行通过；上述 8 组既有检查全部通过，激活回归也覆盖 Lua 事件循环和预算超限的明确中止。

同一固定输入下，改动前后 5,001 帧战斗验证记录逐字节相同；输入仅程序集版本标识不同，表现批次在仅排除每次新建的 `sessionId` 后逐字段相同。原比较工具的 `compare` 会先拒绝不同 `coreVersion`，故另外执行严格核对：输入只排除版本号，表现只排除会话 ID，实际战斗记录不排除任何字段。该案例在两次运行中均于 Tick 5,000 达到回合上限。

UTF-8 检查针对脚本内容；本次不扩展 Windows 原生 `require` 对非 ASCII 模块目录的支持。
