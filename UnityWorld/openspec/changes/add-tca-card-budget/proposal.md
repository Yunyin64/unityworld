# TCA 制卡工作台 · Size、Cost 与分数预算前置

## Why

策划想做一批金系斩击，比较同一招在不同占格、形状和五行费用下能给多少拼点。现有工作台先抽完整效果，再填卡牌属性，改成三格或把通用费换成指定色都不会改变可选的效果数值。

## What Changes

- 用 Size 筛选合法形状，可手选或按 `ShapeDefine.Weight` 抽取。空间基础分直接填在 `ShapeDefine.Score`，首批同格数形状同分，随格数非线性递增，不另设 Size 分表。
- 用 `Data/TcaCost/Cost3.json` 这样的分费表保存程序生成的费用结构。三费存 7 行，展开为 56 个具体向量。每行的 `Enabled` 管合法性，`Weight` 管随机出现机会，`Score` 管分数修正。
- Shape 和 Cost 可以分别手选、重抽，也可以一并抽取。Cost 先按权重抽一行，再在该行的合法配色中等概率选一个向量。两项确定后再算预算、抽牌效。纯通用、纯指定色和混色都可配置，费用颜色不替代效果五行。
- 随机拼装时用预算约束模式、素材和数值候选。局部换槽保留其余内容，手动改动后显示实得分与差额，继续保留人工建议分。
- 支持锁定一个基础效果及部分参数，遍历所选规格批量生成卡牌定义草稿。每种形状和费用都可独立采用，候选数量和机制重复均不构成淘汰条件。
- 将工作台出卡时的等量配表约定放到生成规则中。等量和非等量都可以试验，本轮不决定正式卡池长期使用哪套规则。

## Capabilities

### New Capabilities

- `tca-card-budget` 负责按占格选形、六维费用枚举、形状与费用加权抽取、费用评分和可追溯的总预算。[预算规格](specs/tca-card-budget/spec.md)

### Modified Capabilities

- `combat-tca-effect-composition` 把预算接入现有抽取、编辑与评分流程，支持锁定效果批量出卡。[拼装规格](specs/combat-tca-effect-composition/spec.md)
- `combat-backpack` 仅调整「卡牌占格与激活费用分别计量」中的正式配表约定，保留原有 SP、蓄灵和发动语义。[配表规格](specs/combat-backpack/spec.md)

## Impact

- 配置与后端涉及 `ShapeDefine`、`Data/Shape/`、拟新增的 `Data/TcaCost/` 与 `Scripts/Game/Domain/GamePlay/TcaEffect/`。复用现有模式权重、素材评分、`CardDefine.SizeShape` 和 `ManaCost`。
- 制卡界面涉及仓库根的 `scenes/tca/tca_editor.tscn`、`scripts/client/ui/tca/` 和 `scripts/client/templates/` 的样本、属性回填与采用流程。
- 本轮交付到卡牌定义。战斗脚本仍走现有独立流程。预算不进入存档，不改灵元分配、装备取色、卡牌投放或战斗结算。

[设计与金系斩击示例](design.md) · [实施任务](tasks.md)
