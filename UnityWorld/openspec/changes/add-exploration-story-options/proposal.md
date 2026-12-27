# 培养期探索与 Story–Options 执行

## Why

首位修士开局就持有「探索」，目前点牌只能选中。狼妖首遇需要打通一条可复用的叙事流程，让玩家看到遭遇、亲自选择「迎战」，再由选项发起一次战斗。

## What Changes

- **优先完成 Story 与 Option 的执行。** 同一修士的显示事件按发生顺序排队，轮到当前故事才执行自身动作并等待玩家选择，有效答复只执行玩家选中的那一项。隐形事件无需弹窗。先用独立的故事和选项验证时序，再接探索入口和界面。
- **BREAKING** Story 与 Option 可直接在 JSON 配置 `Conditions` 和 `Actions`，复杂逻辑可用同 ID Lua 补充。先检查所有 JSON 条件，通过后再检查脚本条件。执行时按配置顺序结算 JSON 动作，再调用可选的 `Apply`。两种写法共用 `APIMgr` 的世界接口，移除 `StoryEffectFunc` 独立注册表和旧 `Effects` 格式。
- **BREAKING** 正在培养的修士只在探索等行为明确请求时抽本人的劫缘池。培养期外保留周期抽取。新局由代码加入一次狼妖事件，新手抽中后不放回，抽空不自动补回。
- 接通地图和人物格的「探索」。一次有效探索按卡牌配置消耗培养周数，首版为 **4 周**，对应一个普通月。按实际经过的周数结算日常练功。探索本身不运行背包舞台。
- Godot 用通用事件窗口显示「遭遇狼妖」，唯一选项为「迎战」。点击后由选项 Action 将当前修士、探索卡实例和对手模板交给同窗战前准备。原来的「点探索直接见灰狼」为过渡入口，正式接入时撤下。
- 把「探索」本体改为 3 格主动行为卡。局内支付 3 枚任意灵元，随机部署一张可放置的候补物品，随后独立召回自身，部署落空也执行召回。

## Capabilities

### New Capabilities

- [story-option-execution](specs/story-option-execution/spec.md) 规定事件触发、选项筛选、提交、效果执行、重复操作与战斗交接，是本次变更的核心。

### Modified Capabilities

- [story-define](specs/story-define/spec.md) 递归加载 `Data/Story`，按每条 JSON 的 `Type` 区分事件和选项，合并正向引用与反向注入。同一剧情可混写在一个文件中，可选的同 ID Lua 跟随各自的定义目录。
- [story-effect](specs/story-effect/spec.md) 规定 JSON 与 Lua 的执行顺序、世界 API 和错误处理，支持给主功法加进度。
- [story-pool](specs/story-pool/spec.md) 区分培养期主动抽取和培养期外周期抽取，定义新手不放回规则。
- [new-game-opening](specs/new-game-opening/spec.md) 新局只为首位修士放入狼妖事件，沿用本局角色。
- [action-card](specs/action-card/spec.md) 分开规定「探索」作为培养行为和局内卡牌的两个用途。
- [exploration-ui](specs/exploration-ui/spec.md) 接通两个视角的入口、通用弹窗和选项提交。

## Impact

核心涉及 `GameDataMgr`、`Domain/Story`、`LuaMgr`、世界 API、`CultivationMgr` 和行为卡配置。客户端涉及 `ExplorationSession`、`ExplorationView` 及事件窗口。沿用[教程培养时间](../add-tutorial-cultivation/specs/tutorial-cultivation/spec.md)和[非闭关收益边界](../add-tutorial-cultivation/specs/tutorial-encounters/spec.md)。

沿用[教程 6.1 的准备和战斗](../add-tutorial-cultivation/specs/tutorial-encounters/spec.md)，「迎战」进入准备，「开战」才运行战斗。用卡次数随探索结算一次。战斗结果交还发起故事，可由 `Triggers` 将对应的后续故事放到本人队尾。用独立故事验证分支，正式狼妖保留原有掉落与战后提示，不新增弹窗或奖励。本轮不做故事分类和优先级。
