# 六向选卡与纵向滑移

## MODIFIED Requirements

### Requirement: APIDomainFunc 提供完整的 Card Domain 选卡能力

卡牌选区 SHALL 保留自身、己方、对方、随机、所选目标等既有范围与返回约定。相对来源卡选邻居时支持左、左上、右上、右、右下、左下六个固定方向及其并集 Adjacent。上和下仅作为显式滑移方向，不能当成选卡范围。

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
- **WHEN** 使用六个固定邻向之一或 `Adjacent` 选卡，且来源卡有有效背包占格
- **THEN** 六个方向分别返回与来源卡对应侧共边的己方场上卡，`Adjacent` 返回六向共边卡的并集，每个实例只返回一次

#### Scenario: Domain "Self" 返回自身卡牌
- **WHEN** 调用 `GetTargetCard("Self", ctx)` 且 ctx.SourceCard 不为 null
- **THEN** 返回仅包含 ctx.SourceCard 的列表

#### Scenario: SourceCard 为 null 时 fallback
- **WHEN** 任何相对位置 Domain（六向、Adjacent、Self）被调用且 ctx.SourceCard 为 null
- **THEN** 返回空列表

### Requirement: 二维方位选择、匹配与计数使用实际共边

选卡、存在判断与计数 SHALL 以来源卡和候选卡的实际本体格判断同包共边，排除自身和候补。每个指定方向至少有一对格符合该邻向就命中。任意共边取六向并集，按实例去重，保持锚点行、列、实例编号的稳定顺序。支持关键词过滤。无来源或无候选时分别返回空集合、假、零。

#### Scenario: 一张横卡接触多个格

- **WHEN** 按内部坐标，A 占 (2,2)、(3,2)，B 占 (2,1)、(3,1)，C 占 (4,2)，D 在 (0,0)
- **THEN** A 的左上、右上都能匹配 B，右方匹配 C。任意共边只计 B、C 两个实例，D 不计入

#### Scenario: 错行另一侧的两个上邻
- **WHEN** 内部 (2,2) 的来源卡周围有左上 (1,1)、右上 (2,1) 和再上一层的 (2,0)
- **THEN** 左上与右上分别只选对应共边卡。最上面的卡不属于任意共边。切换逐列或扩圈不改变选区

### Requirement: 位置规则可限定动作和邻卡成功发动监听

TCA SHALL 允许以六向共边选择结果作为动作目标，并以监听卡为参考判断实际使用卡是否位于指定方向。成功发动的监听 SHALL 使用本次提交时的占格，按一次成功 Use 派发一次。仅点亮、位置移动和失败扫描均不触发使用。

#### Scenario: 发动过程中移动

- **WHEN** A 的右邻 B 成功发动，B 的效果把自己移到 A 左边
- **THEN** A 的右侧使用条件对这次事件成立。下一次发动按当时布局重新判断

#### Scenario: 斜邻移动后仍按提交时位置判断
- **WHEN** B 在 A 的右下共边格成功使用，随后滑离，其他监听才读取这次使用
- **THEN** 本次右下邻卡使用仍命中一次。新布局只用于后续动作或事件

### Requirement: 流动随机下滑一张可移动敌卡

流动 SHALL 保留占 2 格、消耗 2 水。结算时从对手场上可按显式下滑规则走出第一步的卡中随机选一张，按出发中线向下逐层移动至阻挡或边界前。固定卡、主功法、本命物、定身、待发及第一层没有整牌落点的卡都不参与。随机只用于选卡，同层两个合法落点按 X 小的优先。

#### Scenario: 随机选择能下滑的牌

- **WHEN** 敌方有一张被挡住的卡和两张能下滑的卡
- **THEN** 随机使两张可移动卡中的一张向下滑动并派发一次位移事件

#### Scenario: 没有卡可以下滑

- **WHEN** 对方场上没有能下滑的卡
- **THEN** 场上卡的位置保持原样

#### Scenario: 下滑不等于随机斜滑
- **WHEN** 一张合法单格敌卡在内部 (2,0)，下一层 (1,1)、(2,1) 都可走，第二层 (2,2) 也可走，第三层被挡
- **THEN** 经 (1,1) 到 (2,2)，只提交一次方向为下的移动。如果 (1,1) 被挡则先经 (2,1)，仍回到 (2,2)

#### Scenario: 不跳过被堵的中线
- **WHEN** 两个下邻只有右下能走，第二层中线被阻挡，继续右下的斜格畅通
- **THEN** 停在右下邻格，不偏离起始中线继续右下，也不越过第二层
