# 攻击、直击与射击的事件和配卡说明

## MODIFIED Requirements

### Requirement: 触发目录匹配战斗广播

触发目录 SHALL 对每个公开战斗广播以实际事件名登记一次，并描述真实发生时机。局部 Hook SHALL 在接口说明中记录各自的调用阶段。

#### Scenario: 查询公开广播

- **WHEN** 查询现行战斗触发配置
- **THEN** 收录下表中的广播。由生命周期直接调用的 `Contest`、`Tick`、`OnPassiveActivated`、`OnPassiveDeactivated`、`OnBeforePairedContest` 在接口说明中查阅

| 广播 | 发生时机 |
| --- | --- |
| OnUse | 满足末格资格且提交资源和行额度后 |
| OnApply | 卡牌的结算及对应词条调用后 |
| OnStraight | 对有效目标，待发因合法占槽后招或本方轮末进入单方结算，含旧防御收招 |
| OnAttack | 非平局正式对拼的攻击侧（含被防招接下的箭）、攻击待发直击、未配对射击，各一次 |
| OnDefend | 非平局正式对拼的防御侧，含格、挡、闪接箭 |
| OnPreContest | 尝试拼点时。双方候选已知、尚未认领或取槽，每次尝试公开广播一次。监听者可通过事件上下文取消本对 |
| OnContest | 实际配对成立后、比较最终点数前，含射击对防御 |
| OnContestOverflow | 每次实际对拼确定最终结果后、两张卡 Apply 前 |
| OnRoundStart | 参战者本轮开始，供能和基础补灵前 |
| OnRoundEnd | 参战者本轮扫描、拼点和伤害结算结束后 |
| OnBaseManaDraw | 开场和本方轮末，基础放灵元前 |
| OnManaDraw | 成功放置至少一个灵元并扣 MP 后 |
| OnMPChanged | MP 实际发生变化后 |
| OnDamage | 护盾处理后实际扣 HP 时 |
| OnHeal | 实际增加 HP 后 |
| OnExhausted | 消耗次数从正数扣至零后 |
| OnCardLeave | 卡从场地或候补离开后 |
| OnCardDisplaced | 四向位移实际提交后，事件主语为被移动牌的主人 |
| OnDisplaceOtherCard | 四向位移实际提交且移的是其他角色的牌后，事件主语为位移发起者 |
| OnArtifactActivated | 法宝开启被动时 |
| OnArtifactRenewed | 已激活法宝成功续期时 |
| OnArtifactDeactivated | 战斗中法宝停止被动时 |
| OnManaCharged | 成功提交每枚蓄灵时 |
| OnWoundGained | 新伤势实际落格后 |
| OnWoundHealed | 伤势因治疗实际离场后 |
| OnManaUsed | 一次发动的实付灵元提交后 |
| OnElementStackChanged | 指定的五行状态实际增减层后 |
| OnShieldExhausted | 额外灵盾由正数降至零后 |
| OnShieldChargeReady | 本方扫描轮的实际灵盾吸收达到蓄力阈值时 |

#### Scenario: 需要判断胜负的监听

- **WHEN** 两张攻击卡以 4 和 5 点对拼，或攻击直接结算直击
- **THEN** 先收到一次 `OnPreContest`，获准后收到一次 `OnContest`。对拼的两个攻击侧和直击的攻击侧分别产生 `OnAttack`。对拼的 `OnContestOverflow` 带双方最终点数、`IsDraw = false`、`Overflow = 1` 和胜负方信息。直击只走直击流程

#### Scenario: 卡牌在同一事件链中遇到重复内容

- **WHEN** 一条事件链重复产生事件名、主语、来源和参数均相同的事件
- **THEN** 每张卡的 Lua 回调最多执行一次。同一 Tick 内独立事件链各自结算，参数不同的事件也分别执行。

#### Scenario: 无人接箭时射击走攻击广播
- **WHEN** 一张 5 点火射击没有任何配对候选，打在有效目标的 6 点灵盾上
- **THEN** 该牌有一次成功使用、一次生效、一次 `OnAttack`。没有 `OnStraight`、配对、溢出或胜负广播。灵盾实际吸收 5，HP 未变，因而没有 `OnDamage`

#### Scenario: 接箭派发正式对拼广播
- **WHEN** 7 点格接 5 点箭，防守方有卸力 3 和一个监听正式对拼胜利的效果，无其他修正
- **THEN** 该对各发一次 `OnPreContest`、`OnContest`、`OnContestOverflow`。格与经卸力修正后的箭以 7 对 2 结算，`Overflow = 5`；射手发一次 `OnAttack`、防守者发一次 `OnDefend`，胜方监听一次，卸力消费，格得 +5。没有 `OnStraight`

#### Scenario: 接箭平局
- **WHEN** 5 点格和 5 点箭通过配对尝试，最终平点
- **THEN** 尝试与正式拼点各一次，`OnContestOverflow` 带 `IsDraw = true` 和差值 0。没有胜方、格闪奖励或攻防侧广播，两张来源各完成一次生效

#### Scenario: 已取消的候选只留下尝试
- **WHEN** 监听者在 `OnPreContest` 取消箭与防招，随后另一监听者允许，本批再无其他候选
- **THEN** 本次尝试可见，取消仍有效。该对不产生 `OnContest`、`OnContestOverflow` 或 `OnDefend`。防招与卸力保留，箭单独结算一次 `OnAttack`，没有 `OnStraight`

#### Scenario: 出旧招才能触发待发直击广播
- **WHEN** 6 点斩被合格后招催出，且普通行内没有敌方待发接招，随后后招留在槽中
- **THEN** 旧斩以自身为来源各发一次 `OnStraight` 和 `OnAttack`，新招入槽不会重复触发。相同场景换成旧防御收招，只发既有的 `OnStraight`，不发攻击或防御胜利

### Requirement: 可选模板能调用现行 Lua 接口

状态为 `Ready` 的 TCA 选择和动作模板 SHALL 使用已发布 Lua 入口的参数顺序和类型，描述执行阶段、目标和数量规则。已接入的选择模板 SHALL 使用现行 Domain 或已发布的二维选择。独立 CD、旧线性位移和候补部署及召回保留为 `Pending`。旧 Lua 兼容接口沿用既有行为，其中既有攻击入口的射击参数依新规则提交射伤。

#### Scenario: 直接增减 MP 和格上操作

- **WHEN** 展开直接增减 MP、抽取或回收灵元模板
- **THEN** 直接增减 MP 使用 `RecoverMP(ctx, Domain, Amount)` 与 `ReduceMP(ctx, Domain, Amount)`，并受 MP 上下限约束。抽取只对成功放置的灵元扣 MP，回收按 MP 空缺与未分配灵元计算

#### Scenario: 结算量和模板描述一致

- **WHEN** 展开攻击拼点、冻结或移除伤势模板
- **THEN** 斩、刺、打参数生成拼点，射击参数按对应元素与攻击值开火，并说明目标格、挡、闪可接箭以及漏伤再过灵盾，冻结生效到下次完整扫描，移除伤势按 `Exact=true` 等于体量或 `Exact=false` 至多该体量选择

#### Scenario: 旧射击配方可以按新规则使用
- **WHEN** 配卡工具读取已有 `action_atk` 配方，其攻击参数依次是火、`SheJi`、5
- **THEN** 预览显示 5 点火系射击、出手不占槽且防招可接。正常扫描时无合格防招全额射伤；对手有 3 点挡则漏 2 点火系射伤。射手满槽也能开火，不催出自己的旧招。合法旧 Lua 调用与新配方走同一规则
