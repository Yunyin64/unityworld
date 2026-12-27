# Spec Delta

## MODIFIED Requirements

### Requirement: 触发目录匹配战斗广播

触发目录 SHALL 对每个公开战斗广播以实际事件名登记一次，并描述真实发生时机。局部 Hook SHALL 在接口说明中记录各自的调用阶段。本卡末格属于局部扫描流程，MUST NOT 作为可选 Trigger 或全场事件发布。

#### Scenario: 查询公开广播

- **WHEN** 查询现行战斗触发配置
- **THEN** 收录下表中的广播。由生命周期直接调用的 `Contest`、`Tick`、`OnPassiveActivated`、`OnPassiveDeactivated`、`OnBeforePairedContest` 在接口说明中查阅

| 广播 | 发生时机 |
| --- | --- |
| OnManaDustCreated | 扫描成功分配并在源格留下软尘后 |
| OnManaDustCleared | 软尘实际清除后 |
| OnAmmoExhausted | 弹药从正数扣到零时 |
| OnConsumed | 实际扣除物品份数后 |
| OnFlexible | 灵活促成本次实际离场后 |
| OnUse | 主动、法宝等成功提交扫描使用，或响应卡由指定事件成功提交使用后。均已提交资源和适用的额度，来源为本次发动卡 |
| OnApply | 卡牌的结算及对应词条调用后 |
| OnStraight | 对有效目标，待发因合法占槽后招或本方轮末进入单方结算，含旧防御收招 |
| OnAttack | 非平局正式对拼的攻击侧（含被防招接下的箭）、攻击待发直击、未配对射击，各一次 |
| OnDefend | 非平局正式对拼的防御侧，含格、挡、闪接箭 |
| OnPreContest | 尝试拼点时。双方候选已知、尚未认领或取槽，每次尝试公开广播一次。监听者可通过事件上下文取消本对 |
| OnContest | 实际配对成立后、比较最终点数前，含射击对防御 |
| OnContestOverflow | 每次实际对拼确定最终结果后、两张卡 Apply 前 |
| OnRoundStart | 参战者本轮开始，供能和基础补灵前 |
| OnRoundEnd | 参战者本轮扫描、拼点和伤害结算结束后 |
| OnBaseManaDraw | 开场及后续本方轮首，基础放灵元前 |
| OnManaDraw | 成功放置至少一个灵元并扣 MP 后 |
| OnMPChanged | MP 实际发生变化后 |
| OnDamage | 护盾处理后实际扣 HP 时 |
| OnHeal | 实际增加 HP 后 |
| OnExhausted | 消耗次数从正数扣至零后 |
| OnCardEnter | 卡牌获得场上占格并开始在场生命周期后，每张入场卡一次。Caster 为持有者，SourceCard 为入场卡 |
| OnBattleStart | 初始卡入场事件之后、首轮开始之前，全场一次，无角色主语和来源卡 |
| OnCardLeave | 卡从场地或候补离开后 |
| OnCardDisplaced | 六向或显式上下滑移实际提交后，事件主语为被移动牌的主人 |
| OnDisplaceOtherCard | 六向或显式上下滑移实际提交且移的是其他角色的牌后，事件主语为位移发起者 |
| OnArtifactActivated | 法宝开启被动时 |
| OnArtifactRenewed | 已激活法宝成功续期时 |
| OnArtifactDeactivated | 战斗中法宝停止被动时 |
| OnManaCharged | 每枚蓄灵实际充入后，携带接收卡实例、充入元素、当时数量和是否充满 |
| OnWoundGained | 新伤势实际落格后 |
| OnWoundHealed | 伤势因治疗实际离场后 |
| OnTick | 每个战斗 Tick 一次。角色局部更新后，伤害结算和扫描前。携带 Tick 编号 |
| OnDefeated | 角色因 SP 超限而败退时。整批状态提交后每名败退者各发一次，Caster 为败退者。TCA 筛选敌方败退 |
| OnManaUsed | 一次发动的实付灵元提交后 |
| OnElementStackChanged | 指定的五行状态实际增减层后 |
| OnShieldExhausted | 额外灵盾由正数降至零后 |
| OnShieldChargeReady | 本方扫描轮的实际灵盾吸收达到蓄力阈值时 |

#### Scenario: 初始阵容与后续入场

- **WHEN** 初始阵容就位，一张候补卡后来部署成功，又有一张伤势卡成功落格
- **THEN** 初始阵容的各张牌先广播入场，随后全场广播一次开战。部署和伤势落格各广播对应卡的入场事件

#### Scenario: 需要判断胜负的监听

- **WHEN** 两张攻击卡以 4 和 5 点对拼，或攻击直接结算直击
- **THEN** 配对时先收到一次 `OnContest`。对拼的两个攻击侧和直击的攻击侧分别产生 `OnAttack`。对拼的 `OnContestOverflow` 带双方最终点数、`IsDraw = false`、`Overflow = 1` 和胜负方信息。直击只走直击流程

#### Scenario: 卡牌在同一事件链中遇到重复内容

- **WHEN** 一条事件链重复产生事件名、主语、来源和参数均相同的事件
- **THEN** 每张卡的 Lua 回调最多执行一次。同一 Tick 内独立事件链各自结算，参数不同的事件也分别执行。

#### Scenario: 无人接箭时射击走攻击广播
- **WHEN** 一张 5 点火射击没有任何配对候选，打在有效目标的 6 点灵盾上
- **THEN** 该牌有一次成功使用、一次生效、一次 `OnAttack`。没有 `OnStraight`、配对、溢出或胜负广播。灵盾实际吸收 5，HP 未变，因而没有 `OnDamage`

#### Scenario: 接箭派发正式对拼广播
- **WHEN** 7 点格接 5 点箭，防守方有卸力 3 和一个监听正式对拼胜利的效果，无其他修正
- **THEN** 该对各发一次 `OnPreContest`、`OnContest`、`OnContestOverflow`。格与经卸力修正后的箭以 7 对 2 结算，`Overflow = 5`。射手发一次 `OnAttack`、防守者发一次 `OnDefend`，胜方监听一次，卸力消费，格得 +5。没有 `OnStraight`

#### Scenario: 接箭平局
- **WHEN** 5 点格和 5 点箭通过配对尝试，最终平点
- **THEN** 尝试与正式拼点各一次，`OnContestOverflow` 带 `IsDraw = true` 和差值 0。没有胜方、格闪奖励或攻防侧广播，两张来源各完成一次生效

#### Scenario: 已取消的候选只留下尝试
- **WHEN** 监听者在 `OnPreContest` 取消箭与防招，随后另一监听者允许，本批再无其他候选
- **THEN** 本次尝试可见，取消仍有效。该对不产生 `OnContest`、`OnContestOverflow` 或 `OnDefend`。防招与卸力保留，箭单独结算一次 `OnAttack`，没有 `OnStraight`

#### Scenario: 出旧招才能触发待发直击广播
- **WHEN** 6 点斩被合格后招催出，且普通批次内没有敌方待发接招，随后后招留在槽中
- **THEN** 旧斩以自身为来源各发一次 `OnStraight` 和 `OnAttack`，新招入槽不会重复触发。相同场景换成旧防御收招，只发既有的 `OnStraight`，不发攻击或防御胜利

#### Scenario: 上下滑移的事件主语
- **WHEN** A 让 B 的一张牌沿下方窄带连续前进三层
- **THEN** 被移动事件以 B 为主语，移动他人事件以 A 为主语，各发一次。方向是下，回调可以区分显式下滑与固定右下滑移

#### Scenario: 末格没有单独广播
- **WHEN** 查询触发素材目录并实际扫描主动牌、被动牌、响应牌和法宝的末格
- **THEN** 目录没有用于发动的「扫描到末格」触发素材，全场监听也不会得到末格广播。正常使用、充入等真实事件照常派发

#### Scenario: 同一局面中的两次真实用卡
- **WHEN** 主动法术成功使用，另一张已满灵的响应法术由这次使用发动，另有一张被动仅监听法术使用
- **THEN** 依次可观察到两张不同卡各自的耗灵、使用与结算记录，监听被动可以识别两次法术发动，普通被动本身不新增第三次用卡

## ADDED Requirements

### Requirement: 本卡本次充满可作为响应条件

制卡目录 SHALL 能在真实灵元充入事件上表达「本次接收卡就是这张牌，且这一枚使它充满」。判定使用本次事件的接收实例与充满标志，不得以持有者相同、定义相同、关键词相同或读取时已经满灵代替。

#### Scenario: 己方两张同定义法术
- **WHEN** 甲与乙同名，各需两枚灵元。甲收到第一枚，乙随后收到最后一枚，两张牌均只响应本卡充满
- **THEN** 甲不因自己的第一枚或乙的最后一枚发动。乙在满足其余条件时仅发动一次

#### Scenario: 生成、充入与耗灵
- **WHEN** 背包先生成一枚火灵，稍后的扫描才把这枚火灵分给仅缺一火的响应卡
- **THEN** 落格时没有本卡充入事件。分灵使本卡实际满灵时才有一次充满机会，支付这枚火灵本身不会构成第二次充满
