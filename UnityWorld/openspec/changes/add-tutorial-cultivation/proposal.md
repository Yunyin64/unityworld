# 新手教程培养 · 第一次闭关后的成长与领奖

## Why

玩家已经能点「修炼」、整备、观看背包运转并收功。第一次回紫府时，属性奖励还不能领，同一个进度的攻防法术要点两次，满级抽选也只能看到两张。日常练功与闭关还会把同一段时间算出不同的基础收益。

## What Changes

沿用 `add-tutorial-cultivation` 的七节顺序，在「3. 单人背包与生成事件」之后细化「4. 闭关收功与节点奖励」。本轮的九项决定分阶段实施，各段可以单独验收。

- 玩家过线先取得领取资格。点击《五行轮转功》的属性节点后，修士永久获得 `Modifier`。换书保留，下次运转才用新属性。
- **BREAKING** 同一册、同一进度只显示一个节点。紫府一次点击依次领取所有待领的固定奖励，后端仍按原序号分开记账。抽选只给玩家点中的一张。
- **BREAKING** 由修士的基础候选数和悟性加值共同决定抽几张。默认基础为 3，候选在解锁时锁定。功法配置决定池子。
- **BREAKING** 日常和闭关都练已保存的主功法，保留独立选书的底层能力。统一悟性加值与两处封顶，去除旧闭关公式。修士的境界及修为上限不随配装道途变化。
- 培养期间按实际耗周发一次基础收益，闭关只额外计背包运转。教程独立记时，培养完成的角色立即可用。普通培养结束后才进入大世界成道期。
- 同步初始行为卡、空丹田、同册领奖和新局日期的旧规格。现有准备页、单人舞台和卡牌脚本作为接入基础。

## Capabilities

### New Capabilities

- [tutorial-cultivation](specs/tutorial-cultivation/spec.md) 规定教程时间与大世界的边界。
- [seclusion-backpack](specs/seclusion-backpack/spec.md) 规定单人背包连续运转、收益来源及一次收功。
- [cultivation-progress](specs/cultivation-progress/spec.md) 规定按册成长、境界上限、属性发放和悟性抽选。
- [tutorial-encounters](specs/tutorial-encounters/spec.md) 规定教程后续行动接入同一套修炼收益时的边界。

### Modified Capabilities

- [action-card](specs/action-card/spec.md) 明确持有、选卡、装配与实际使用的区别。
- [new-game-opening](specs/new-game-opening/spec.md) 对齐出生持卡、初始进度和零耗时整备。
- [player-card-loadout](specs/player-card-loadout/spec.md) 对齐主功法、同点合领、候选选择和总修为。
- [exploration-ui](specs/exploration-ui/spec.md) 区分教程日期与普通探索日期。
- [combat-mana-manipulation](specs/combat-mana-manipulation/spec.md) 明确生成动作提供的实际落格数量。
- [npc-template-backpack](specs/npc-template-backpack/spec.md) 保留玩家、自动 NPC、模板三种来源各自的奖励规则。

## Impact

后端集中在 `Domain/Practice`、`Object/GongFa`、`Object/Npc` 及现有属性系统。Godot 侧涉及紫府、修炼与探索会话。配置、夹具和手动验收随各阶段更新。

当前范围到《五行轮转功》的完整成长与领奖。第 5～7 节保留后续顺序，暂不启动配装预设、狼妖战、收徒或正式成道调度。未来「龙血之术」可授予「龙族血脉」这类 `Trait`，本轮不实现该奖励类型。
