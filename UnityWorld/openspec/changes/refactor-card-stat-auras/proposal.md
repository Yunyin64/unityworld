# 卡牌属性光环重构与战前试装

## Why

镇元印需要在法宝激活且 MP 低于一半时显示一个同名 Buff，同时提供土系强化和基础抽灵修正，条件失效时整枚消失。现有属性光环在读取时遍历卡牌并执行 Lua，无法直接提供这样的状态，也难以在紫府安全试装。

## What Changes

- 卡牌 Lua 通过通用 Condition 判断资格，通过通用 C# Action 把属性修正和持续数值效果组装进同一个动态 Buff。沿用单卡 Lua 入口，`CardDefine` 和卡牌 JSON 结构不变，免配逐卡 Buff 定义或 Buff 脚本。
- 复用 `FlushChanges()` 统一检查光环。条件满足时挂载，失效时整枚移除，仍有效时按需更新。若下一次清算前就要使用新结果，显式补调同一刷新函数。不新增资源监听、依赖追踪或单卡 Tick 回调。
- 加入自身或对手的 HP、MP、SP 严格低于一半的通用 Condition。镇元印提供土系攻击拼点 +1、基础抽灵 −1。灵修基础抽灵 3、加成 100% 时从 6 枚降至 4 枚，恰好半蓝时恢复 6 枚。
- 光环与普通 Buff 共用现有属性修正。固定加值参与百分比计算，直接读取局内属性、派生公式和只读预览都计入已挂载的光环。紫府草稿和战斗准备页展示变化、来源与尚未满足的条件。
- **BREAKING** 首批迁移 23 张角色属性光环卡的 Lua 实现，移除同一效果的旧读取回调。保留现有 TCA 采用流程、普通状态、逐段伤害、装备选区和冻结免疫规则。

## Capabilities

### New Capabilities

无。沿用已有的战斗状态、TCA 和配装规格。

### Modified Capabilities

- `combat-status-effects` — 明确整枚 Buff 的来源、挂撤、统一刷新和属性顺序。
- `combat-tca-effect-composition` — 增加资源条件及同一光环组合多项效果的规则，区分统一刷新与按次结算。
- `player-card-loadout` — 规定草稿试装、双方开场预览、条件说明和只读隔离。

## Impact

涉及单卡 Lua、TCA 素材与通用 API、`Stage` 和战斗清算、`StageNpcModifier`、`StatBlock`、状态显示与回放、紫府和战斗准备页。镇元印作为验收样本，不加入正式卡池。保留世界角色的持久属性、装配资格、存档格式和独立 Lua 制卡流程。

[技术设计](design.md) · [动态 Buff](specs/combat-status-effects/spec.md) · [制卡与拼装](specs/combat-tca-effect-composition/spec.md) · [战前试装](specs/player-card-loadout/spec.md) · [实施任务](tasks.md)
