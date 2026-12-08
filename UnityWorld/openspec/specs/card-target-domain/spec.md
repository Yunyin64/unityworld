# card-target-domain Specification

## Purpose

规定战斗效果通过 Domain 字符串选择卡牌或角色的统一入口，明确空目标、随机候选与空间选择的行为，并明确背包扫描机制和二维占格规则。

## Requirements

### Requirement: APIDomainFunc 提供完整的 Card Domain 选卡能力
APIDomainFunc SHALL 支持以下 Domain key，按施放者、对手或来源卡选择目标并返回 `List<CombatCard>`。五个方位范围均按背包二维占格判定。

#### Scenario: Domain "All" 返回 caster 所有场上卡
- **WHEN** 调用 `GetTargetCard("All", ctx)` 且 ctx.Caster 不为 null
- **THEN** 返回 `caster.GetField()` 的全部卡牌

#### Scenario: Domain "Random" 返回一张随机场上卡
- **WHEN** 调用 `GetTargetCard("Random", ctx)` 且 caster 有场上卡
- **THEN** 按实例 ID 稳定排序候选后，返回包含 1 张随机场上卡的列表，使用 `Scene.Soul.Random()` 确定性随机，不要求 InCD 状态

#### Scenario: Domain "Random" 无场上卡时返回空
- **WHEN** 调用 `GetTargetCard("Random", ctx)` 且 caster 无场上卡
- **THEN** 返回空列表

#### Scenario: 方位范围按实际占格选取
- **WHEN** 使用 `Up`、`Down`、`Left`、`Right` 或 `Adjacent` 选卡，且来源卡有有效背包占格
- **THEN** 四个方向分别返回与来源卡对应侧共边的己方场上卡，`Adjacent` 返回四向共边卡的并集，每个实例只返回一次

#### Scenario: Domain "Self" 返回自身卡牌
- **WHEN** 调用 `GetTargetCard("Self", ctx)` 且 ctx.SourceCard 不为 null
- **THEN** 返回仅包含 ctx.SourceCard 的列表

#### Scenario: SourceCard 为 null 时 fallback
- **WHEN** 任何相对位置 Domain（Up/Down/Left/Right/Adjacent/Self）被调用且 ctx.SourceCard 为 null
- **THEN** 返回空列表

### Requirement: Lua Action 包装函数接收 Domain 字符串参数
Lua Action 包装函数 SHALL 接收 Domain 字符串，通过 `ctx:Set("Domain", Domain)` 传入 C#。Charge、Haste、Slow 和 Stun 的 Self/Target 选择角色。ProgressTicks 表示正常速度下的扫描进度。

#### Scenario: Charge Lua 包装函数签名
- **WHEN** Lua 调用 `Charge(ctx, "Self", 10)`
- **THEN** ctx 中设置 Domain="Self"、ProgressTicks=10，C# Charge 对本方背包增加 10 个基准 Tick 进度，不受加减速倍率影响

#### Scenario: LuaTemplate 展开为正确调用
- **WHEN** ActionTemplate 中 `Charge(ctx, "{Domain}", {ProgressTicks})` 选择 Domain 为 Target，ProgressTicks 为 10
- **THEN** Lua 调用为 `Charge(ctx, "Target", 10)`，为施放者的当前对手增加 10 个基准 Tick 进度

### Requirement: 选卡使用已注册的目标范围

场上全选、随机选卡与几何邻接 SHALL 使用 APIMgr 注册的选卡范围。Lua 选择结果写入 CardTargets 供后续动作复用。

### Requirement: Lua 选择模板返回统一的卡牌列表

`SelectCards(ctx, Domain)` SHALL 使用 `APIDomainFunc`，返回独立的 `List<CombatCard>`。找不到符合条件的卡时返回空列表。目录 SHALL 使用 `All`、`TargetAll`、`Random` 和 `TargetRandom` 提供全场和随机选卡模板，按方向选卡由方位模板提供。随机选择至多一张，采用本场随机数生成器。

#### Scenario: 选取对手场上卡牌

- **WHEN** Lua 调用 `SelectCards(ctx, "TargetAll")`
- **THEN** 返回实际对手的场上卡牌列表，本方卡和候补卡不进入结果，无对手时返回空列表

#### Scenario: 选取来源卡的共边卡

- **WHEN** Lua 调用 `SelectCards(ctx, "Adjacent")` 且来源卡有有效背包占格
- **THEN** 返回任何一侧与来源卡共边的己方场上卡，只接触角的卡不计入

### Requirement: 二维方位选择、匹配与计数使用实际共边

系统 SHALL 从来源卡占格按上、下、左、右、邻选择同一背包场上卡。上、下、左、右要求指定方向上有至少一对占格正交共边，邻取四向并集。结果每卡只出现一次，按行、列、实例排序。选择、存在判断和计数 SHALL 支持按 Keyword 过滤。空来源或空候选返回空集合、假及零。

#### Scenario: 一张横卡接触多个格

- **WHEN** A 占 (2,2)(3,2)，B 占 (2,1)(3,1)，C 占 (4,2)，D 只与 A 的角相接
- **THEN** A 的上方匹配 B，右方匹配 C，邻居数为 2，D 不计入

### Requirement: 位置规则可限定动作和邻卡成功发动监听

TCA SHALL 允许以二维选择结果作为动作目标，并以监听卡为参考判断实际使用卡是否位于指定方向。成功发动的监听 SHALL 使用本次提交时的占格，按一次成功 Use 派发一次。仅点亮、位置移动和失败扫描均不触发使用。

#### Scenario: 发动过程中移动

- **WHEN** A 的右邻 B 成功发动，B 的效果把自己移到 A 左边
- **THEN** A 的右侧使用条件对这次事件成立。下一次发动按当时布局重新判断

### Requirement: 流动随机下滑一张可移动敌卡

流动 SHALL 占 2 格并消耗 2 水。结算时从当前对手场上能向下滑动的卡中随机选一张，按既有滑移规则移动至障碍或边界前。主功法、定身、待发以及下方被阻挡的牌 SHALL 不参与选择。

#### Scenario: 随机选择能下滑的牌

- **WHEN** 敌方有一张被挡住的卡和两张能下滑的卡
- **THEN** 随机使两张可移动卡中的一张向下滑动并派发一次位移事件

#### Scenario: 没有卡可以下滑

- **WHEN** 对方场上没有能下滑的卡
- **THEN** 场上卡的位置保持原样
