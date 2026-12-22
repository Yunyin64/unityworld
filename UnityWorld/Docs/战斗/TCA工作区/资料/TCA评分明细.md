# TCA 评分明细

2026-12-13 · [回到基础模型与攻击曲线](TCA评分方案.md) · “已配”按本次 JSON 记录。单击名称可打开对应配置。

按本地 41 份配置逐项核对。动作目录 81 项，含 73 个动作、5 个拼点和 3 个光环。触发目录 39 项。条件目录 22 项，含 16 个条件、4 个选区和 2 个缩放。合计 **142 项**。无条件时省去条件槽，按 ×1 处理。

[攻防拼点](#攻防拼点) · [生命与防护](#生命与防护) · [时序与控场](#时序与控场) · [灵元与属性](#灵元与属性) · [弹药、装备与候补](#弹药、装备与候补) · [五行状态](#五行状态)

[拼点与伤害修正](#拼点与伤害修正) · [恢复与获盾修正](#恢复与获盾修正) · [常驻光环](#常驻光环) · [触发时机](#触发时机) · [条件筛选](#条件筛选) · [选区与缩放](#选区与缩放)

## 查表约定

- “调整前”按本次配表前的 JSON 取值顺序。等值指选几就记几分，反号指选几就记负几分。全部省略的分数为 0，倍率为 1。
- “已配字段”列出当前生效的非默认分值和倍率。基础指 `Tca.Score`，整段指 `Tca.Multiplier`，其余数字与同名参数的 `Value` 一一对应。JSON 中分数最多一位小数，倍率最多两位。界面四舍五入到两位，后端预算判断保留原值。
- 目标为 Self、Target 时，获益类依次 ×1、×−1，受损类相反。减灵元保留负金额再乘目标倍率。多目标的数字已包含范围。
- 触发、条件、选区、缩放的基础分都取 0。每个模板使用一个整段倍率。“细分参考”仅供人工评卡，当前 JSON 不对条件参数逐个乘倍率。Selected 无法继承另一个槽的敌我方向，见文末。
- 带“零权重”的素材保留估值，不增加随机权重。查到评分不能证明动作在某张具体卡上一定能生效。

## 攻防拼点

一般攻击按 1～10 攻排。缩放射击按每份 1～3 攻排。防御类别顺序为格挡、招架、闪避。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [攻击](../../../../Data/Action/Action_Base_Attack_Contest.json)<br>`action_atk` | 攻击等值 | 1～10 攻依次 2、2.5、3、4、5、6、7.5、9、11、13 | AttackValue 分 2、2.5、3、4、5、6、7.5、9、11、13 | 斩、刺、打共价。小招能催出前招、消耗护甲，大招更容易赢拼点。 |
| [射击](../../../../Data/Action/Action_Base_Attack_Contest.json)<br>`action_atk_sheji` | 攻击等值 | 1～10 攻依次 2、2.5、3、4、5、6、7.5、9、11、13 | AttackValue 分 2、2.5、3、4、5、6、7.5、9、11、13 | 射击本行出手、不占待发，也不能靠与攻击配对抵消来招。首轮与同点近战同价。 |
| [射击（可缩放）](../../../../Data/Action/Action_Base_Attack_Contest.json)<br>`contest_sheji_scaled` | 攻击等值 | 3 份合为 3／6／9 攻，计 3／6／11.1 分 | AttackValue 分 1、2、3.7 | 第三档 11/3 取 3.7，按三份计比直接 9 攻多 0.1 分。 |
| [防御](../../../../Data/Action/Action_Base_Defense_Contest.json)<br>`action_defend` | 防御等值 | 2～5 防一点一分，格挡／招架／闪避 ×1／1.25／1 | DefendType ×1、1.25、1，DefendValue 分 1.5、2、3、4、5、6.5、8、10、12、14.5 | 普通防御取高一档攻击价减 1。带词招架赢得差值奖励，闪避失败吃全额。 |
| [防御（可缩放）](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`contest_defend_scaled` | 防御等值 | 每份 1／2／3 防折为 1／2.2／4 分，再乘缩放和防御类别倍率 | DefendType ×1、1.25、1，DefendValue 分 1、2.2、4 | 按 3 份折算。基础分取一位小数，6 防的缩放价为 6.6，直接价为 6.5。 |

## 生命与防护

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [获得灵盾](../../../../Data/Action/Action_Base_Defense.json)<br>`action_gain_shield` | 目标 ×1、−1，数量等值 | 每盾 1 分 | Domain ×1、−1，Amount 分 1、2、3、4、5、6 | 先减伤再扣盾，能跨多次伤害吸收。 |
| [灵盾（可缩放）](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`action_shield_scaled` | 数量等值 | 每份每盾 1 分 | Amount 分 1、2 | 只给己方。由缩放槽带入份数。 |
| [破甲](../../../../Data/Action/Action_Base_Defense.json)<br>`action_armor_break` | 目标 ×1、−1，破盾等值 | 破己盾 −1，破敌盾 +1／点 | Domain ×−1、1，BreakValue 分 1、2、3、4、5、6 | 操作是移除，方向与获得灵盾相反。只消已有灵盾，不动护甲。 |
| [获得护甲](../../../../Data/Action/ActionTemplate_Defense.json)<br>`action_add_armor` | 目标 ×1、−1，数量等值 | 每点约 0.75 分，按档取一位小数 | Domain ×1、−1，Amount 分 0.8、1.5、2.3、3、3.8、4.5 | 一次受击就用掉整笔护甲，取值依次为 0.8、1.5、2.3、3、3.8、4.5。 |
| [获得坚甲](../../../../Data/Action/ActionTemplate_Defense.json)<br>`action_add_fortification` | 目标 ×1、−1，数量等值 | 每点 2 分 | Domain ×1、−1，Amount 分 2、4、6、8、10、12 | 本轮每次伤害都减，按还会受两次伤估价。晚到或只挨一击时会打折。 |
| [获得卸力](../../../../Data/Action/ActionTemplate_Defense.json)<br>`action_add_deflection` | 目标 ×1、−1，数量等值 | 每点 1 分 | Domain ×1、−1，Amount 分 1、2、3、4 | 下次与敌方攻击正式配对时减点，比挨打后扣盾更早介入。 |
| [治疗](../../../../Data/Action/Action_Base_HP_Heal.json)<br>`action_heal` | 目标 ×1、−1，回复等值 | 每 HP 1 分 | Domain ×1、−1，HealValue 分 1、2、3、5 | 按可恢复面值定价，过量治疗不进血条。 |
| [自伤（直接伤害）](../../../../Data/Action/Action_Base_HP.json)<br>`action_self_damage` | 自伤反号 | 每点 −1 分 | DamageValue 分 −1、−2、−3、−4、−5 | 只打自己。经受伤修正、坚甲和灵盾，实际扣血可低于面值。 |
| [移除指定体量伤势](../../../../Data/Action/Action_Base_Wound.json)<br>`action_remove_wound_exact` | 目标 ×1、−1，体量分 2、4 | 指定 1／2 格为 2／4 分 | Domain ×1、−1，Size 分 2、4 | 每释放一个已占用的格子和对应 SP 估 2 分。指定格数可能找不到。 |
| [疗伤](../../../../Data/Action/Action_Base_Wound.json)<br>`action_remove_wound` | 基础 1，目标 ×1、−1，体量分 2、4、6 | 至多 1／2／3 格为 2／5／5 分 | Domain ×1、−1，Size 分 2、5、5 | 至多 1 格和恰好 1 格同价。能兼治多档多收 1 分，现有伤势只有 1、2 格。固定基础分移入参数，敌我整笔反号。 |

## 时序与控场

冻结目标依次为本卡、己方随机、己方其他、己方全场、敌方全场、敌方随机。整牌滑移的目标依次为本卡、左、左上、右上、右、右下、左下、任意共边、所选、敌方随机。滑移方向依次为这六向、上、下、随机。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [充能](../../../../Data/Action/Action_Base_Speed.json)<br>`Charge` | 目标 ×1、−1，充能分 1、2、3、4 | 每 5 基准 Tick 1 分 | Domain ×1、−1，ProgressTicks 分 1、2、3、4 | 充能立刻推进整包，10 Tick 等于一行。 |
| [加速](../../../../Data/Action/Action_Base_Speed.json)<br>`action_haste` | 目标 ×1、−1，时间分 1、2、3 | 每 10 Tick 2 分 | Domain ×1、−1，DurationTicks 分 2、4、6 | 常速下双速 10 Tick 额外推进 10，与充能 10 等量。 |
| [减速](../../../../Data/Action/Action_Base_Speed.json)<br>`action_slow` | 目标 ×1、−1，时间分 1、2、3 | 敌方每 10 Tick +1，己方 −1 | Domain ×−1、1，DurationTicks 分 1、2、3 | 常速下半速 10 Tick 少走 5。 |
| [眩晕](../../../../Data/Action/Action_Base_Speed.json)<br>`action_stun` | 目标 ×1、−1，时间分 1 | 敌方停 5 Tick +1，己方 −1 | Domain ×−1、1，DurationTicks 分 1 | 停止自然推进，仍可充能。同类眩晕取更长的剩余时长。 |
| [冻结](../../../../Data/Action/Action_Base_Speed.json)<br>`action_freeze` | 目标分 1、2、2、4、5、4 | 本卡／己随／其他／己全／敌全／敌随为 −2／−2／−4／−6／6／2 | Domain 分 −2、−2、−4、−6、6、2 | 冻结使下一次完整扫描跳过。随机算一张，其他算两张，全场按三张可冻结的主动卡估。 |
| [整牌滑移](../../../../Data/Action/Action_Hun_Slide.json)<br>`action_slide_card` | 0 分 | 单侧 1，任意共边 2，随机方向 ×0.75 | Domain 分 1、1、1、1、1、1、1、2、1、1，Direction ×1、1、1、1、1、1、1、1、0.75 | 移自己可整阵，移敌方可打乱节奏，两边都有主动利用价值。Selected 只计一份，范围由选区给。 |

## 灵元与属性

亲和的 Delta 为 −5、−3、−1、1、3、5。法宝供能元素依次为通用、金、木、水、火、土。Rounds 为 0、1、2、3，0 表示持续到战斗结束。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [回复 MP](../../../../Data/Action/Action_Base_MP.json)<br>`action_recover_mp` | 目标 ×1、−1，数量等值 | 每 MP 4 分 | Domain ×1、−1，Amount 分 4、8、12、16、20 | 按一费攻击和格挡的平均出手机会定价，实际受缺蓝程度限制。 |
| [削减 MP](../../../../Data/Action/Action_Base_MP.json)<br>`action_reduce_mp` | 目标 ×−1、1，数量等值 | 扣己 −4，扣敌 +4／MP | Domain ×−1、1，Amount 分 4、8、12、16、20 | 扣除 MP 会影响后续供灵，按面值计，实际不超过目标余额。 |
| [汲灵](../../../../Data/Action/Action_Ling_Mana.json)<br>`action_draw` | 目标 ×1、−1，数量等值 | 每枚 1 分 | Domain ×1、−1，Amount 分 1、2、3、4 | 提前铺灵会扣实际 MP，价格买的是速度和供灵机会。 |
| [灵元转化](../../../../Data/Action/Action_Ling_Mana.json)<br>`action_convert` | 目标 ×1、−1，上限等值 | 每枚 0.5 分 | Domain ×1、−1，MaxAmount 分 0.5、1、1.5、2、2.5 | 回收盘面灵元换回 MP，失去一枚现货且受空缺限制。对手可能因此被拆供灵，列复验。 |
| [灵元消耗](../../../../Data/Action/Action_Ling_Mana.json)<br>`action_reduce_mana` | 目标 ×1、−1，数量反号 | 每枚 −1 分，给敌方反号 | Domain ×1、−1，Amount 分 −1、−2、−3、−4、−5 | 只移除未分配灵元。保留金额为负、敌方再反号的写法。 |
| [改变五行亲和](../../../../Data/Action/Action_Ling_Affinity.json)<br>`action_change_affinity` | 0 分 | 每点亲和约 0.25 分，整档取一位后乘持续轮数 | Domain ×1、−1，Delta 分 −1.3、−0.8、−0.3、0.3、0.8、1.3，Rounds ×4、1、2、3 | 只改颜色相对权重。0 轮按全场 4 轮估。 |
| [法宝供能](../../../../Data/Action/Action_Ling_Affinity.json)<br>`action_add_artifact_power` | 0 分 | 每层每场 3 分，通用 4 分 | Domain ×1、−1，Element ×4、3、3、3、3、3，Amount 分 1、2、3、4 | 层数决定全场法宝共享的轮首充灵量。按以后有三次有效供能估，通用能补更多缺色。 |
| [HP 上限](../../../../Data/Action/Action_Base_HP.json)<br>`action_add_HPMAX_buff` | 目标 ×1、−1，数值等值 | 每点上限 0.5 分 | Domain ×1、−1，Value 分 0.5、1、1.5、2.5 | 只提高可容纳的量，当前数值不会跟着补满。 |
| [MP 上限](../../../../Data/Action/Action_Base_HPMP_Modify.json)<br>`action_add_MPMAX_buff` | 目标 ×1、−1，数值等值 | 每点上限 2 分 | Domain ×1、−1，Value 分 2、4、6、10 | 上限取直接回蓝价值的一半，当前 MP 不跟着补满。 |
| [战斗基础属性](../../../../Data/Action/Action_Base_Stat_Modify.json)<br>`action_add_stat_buff` | 目标 ×1、−1，数值等值 | 气血／气感／神识／体魄每点 1／6／2／1 分 | Domain ×1、−1，StatId ×1、6、2、1，Value 分 1、2、3、5 | 气血按 2 HP 上限、气感按 3 MP 上限换算。神识增加 SP，体魄影响清血时的伤势。 |

## 弹药、装备与候补

| 模板 | 按原配置排列的目标或选择档 |
| --- | --- |
| 补充弹药 | 本卡、己方其他、任意共边、所选、己方全场、敌方随机 |
| 卡牌属性增益 | 本卡、己方随机、己方其他、任意共边、己方全场、敌方全场、敌方随机 |
| 改变装备数值 | 本卡、己方全场、敌方全场、任意共边、所选。Delta 为 −2、−1、1、2，Rounds 为 0、1、2、3 |
| 召回 | 本卡、事件来源、左、左上、右上、右、右下、左下、己方随机 |

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [补充弹药](../../../../Data/Action/Action_Base_Ammo.json)<br>`action_refill_ammo` | 0 分 | 每发 2 分，按有效目标数乘 | Domain ×1、2、2、1、2、−1，Amount 分 2、4、6 | 恢复一发能让耗尽的关键卡再获得一次发动机会，仍需满足费用和扫描。其他、全场、任意共边各估两张。 |
| [卡牌属性增益](../../../../Data/Action/Action_Base_Stat_Modify.json)<br>`action_add_card_stat_buff` | 目标分 1、2、2、3、4、5、4，数值等值 | 每点弹药容量 1 分，按目标数乘 | Domain ×1、1、2、2、2、−2、−1，Value 分 1、2、3、5 | 提高容量不会填充余弹。己方随机一张，己方其他、任意共边或全场两张。给敌方加容量为负。 |
| [改变装备数值](../../../../Data/Action/Action_Wu_Equipment.json)<br>`action_change_equipment_stat` | 0 分 | 攻防每点 1 分，乘生效轮数与装备数 | Domain ×1、2、−2、2、1，Delta 分 −2、−1、1、2，Rounds ×4、1、2、3 | 按独立父装备估，同源招式不重复累加。全场、任意共边两件，0 轮按全场 4 轮估。减敌方数值会再次反号。 |
| [随机部署](../../../../Data/Action/Action_Hun_Reserve.json)<br>`action_deploy` | 0 分 | 随机部署 2 分 | 基础 2，随机与六向落点均不加分 | 按多得到一张可运转的牌估，仍受候补、落位和 SP 约束。 |
| [指定部署](../../../../Data/Action/Action_Hun_Reserve.json)<br>`action_deploy_specific` | 0 分 | 指定部署 3 分 | 基础 3，随机与六向落点均不加分 | 比随机多一分确定性。当前仅金锋斩，卡种需匹配，法宝和丹药筛选不适用。 |
| [召回](../../../../Data/Action/Action_Hun_Reserve.json)<br>`action_recall` | 0 分 | 主动指定 1 分，随机 0.5 分 | Selection 分 1、1、1、1、1、1、1、1、0.5 | 按释放位置与重组阵型的价值计。事件来源档需有可召回的己方事件来源。 |

## 五行状态

IsDebuff 按 false、true 排。普通灼烧目标含第三档 Selected。当前固定分假定选对手，选己方需反号。所有固定五行变体均与同参通用附灵核过方向。见[状态定义](../../../../Data/Modifier/CombatModifierDefines/Element_Buff.json)和[各状态的轮首行为](../../../../Data/Modifier/CombatModifierDefines/Lua)。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [附灵](../../../../Data/Action/Action_Ling_ElementBuff_Common.json)<br>`action_add_element_buff` | 目标 ×1、−1，增／减 ×−1、1，层数等值 | 每层 2 分。增益 ×1，减益 ×−1 | Domain ×1、−1，IsDebuff ×1、−1，Count 分 2、4、6 | 状态能随基础补灵多次生效。用两次定价，统一模板与五行专用模板同价。 |
| [祛灵](../../../../Data/Action/Action_Ling_ElementBuff_Common.json)<br>`action_remove_element_buff` | 目标 ×1、−1，增／减 ×−1、1，层数分 1、2、3、5 | 1／2／3／全清为 1／2／3／5 分。去增益 ×−1，去减益 ×1 | Domain ×1、−1，IsDebuff ×−1、1，Count 分 1、2、3、5 | 保留 99 的全清价 5。受目标已有层数限制，按一次兑现机会估。 |
| [锐意](../../../../Data/Action/Action_Ling_ElementBuff_Jin.json)<br>`action_add_jin_buff` | 目标 ×1、−1，层数等值 | 每层给己 +2，给敌 −2 | Domain ×1、−1，Count 分 2、4、6 | 基础补灵前给自己增加随机正面状态，可能继续滚大。 |
| [出血](../../../../Data/Action/Action_Ling_ElementBuff_Jin.json)<br>`action_add_jin_debuff` | 目标 ×1、−1，层数等值 | 每层给己 −2，给敌 +2 | Domain ×−1、1，Count 分 2、4、6 | 基础补灵前对持有者造成直接伤害。 |
| [再生](../../../../Data/Action/Action_Ling_ElementBuff_Mu.json)<br>`action_add_mu_buff` | 目标 ×1、−1，层数等值 | 每层给己 +2，给敌 −2 | Domain ×1、−1，Count 分 2、4、6 | 基础补灵前给持有者回血，可能溢出。 |
| [中毒](../../../../Data/Action/Action_Ling_ElementBuff_Mu.json)<br>`action_add_mu_debuff` | 目标 ×1、−1，层数等值 | 每层给己 −2，给敌 +2 | Domain ×−1、1，Count 分 2、4、6 | 基础补灵前给持有者增加随机负面状态，可能连锁。 |
| [浩瀚](../../../../Data/Action/Action_Ling_ElementBuff_Shui.json)<br>`action_add_shui_buff` | 目标 ×1、−1，层数等值 | 每层给己 +2，给敌 −2 | Domain ×1、−1，Count 分 2、4、6 | 基础补灵前给持有者回 MP。 |
| [寒意](../../../../Data/Action/Action_Ling_ElementBuff_Shui.json)<br>`action_add_shui_debuff` | 目标 ×1、−1，层数等值 | 每层给己 −2，给敌 +2 | Domain ×−1、1，Count 分 2、4、6 | 基础补灵前令持有者背包半速，每层持续 10 Tick。 |
| [心火](../../../../Data/Action/Action_Ling_ElementBuff_Huo.json)<br>`action_add_huo_buff` | 目标 ×1、−1，层数等值 | 每层给己 +2，给敌 −2 | Domain ×1、−1，Count 分 2、4、6 | 基础补灵前令持有者背包双速，每层持续 10 Tick。 |
| [灼烧](../../../../Data/Action/Action_Ling_ElementBuff_Huo.json)<br>`action_add_huo_debuff` | 目标 ×1、−1、1，层数等值 | 每层给己 −2，给敌 +2 | Domain ×−1、1、1，Count 分 2、4、6 | 基础补灵前清除持有者的正面五行状态，不直接扣血。 |
| [载德](../../../../Data/Action/Action_Ling_ElementBuff_Tu.json)<br>`action_add_tu_buff` | 目标 ×1、−1，层数等值 | 每层给己 +2，给敌 −2 | Domain ×1、−1，Count 分 2、4、6 | 基础补灵前清除持有者的负面五行状态。 |
| [石化](../../../../Data/Action/Action_Ling_ElementBuff_Tu.json)<br>`action_add_tu_debuff` | 目标 ×1、−1，层数等值 | 每层给己 −2，给敌 +2 | Domain ×−1、1，Count 分 2、4、6 | 基础补灵前削减持有者 MP。 |
| [灼烧（可缩放）](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`action_burn_scaled` | 层数等值 | 每份给敌 +2 分 | Count 分 2 | 仅有对手档，与固定灼烧和通用附灵同价。 |

## 拼点与伤害修正

下次生效和持续生效是两套模板。Stacks 为 1、2、3。持续轮数为 1、2、3，原表把轮数和层数相加，本版让轮数乘在层数上。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [给自己持续攻击强化](../../../../Data/Action/Action_Base_Attack_Modify.json)<br>`action_self_attack_contest_boost` | 层数等值，轮数等值 | 1～3 层为 0.8、1.8、2.8 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 0.8、1.8、2.8，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [单次攻击强化](../../../../Data/Action/Action_Base_Attack_Modify.json)<br>`action_self_attack_contest_boost_once` | 层数等值 | 1～3 层为 0.8、1.8、2.8 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 0.8、1.8、2.8 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手持续攻击弱化](../../../../Data/Action/Action_Base_Attack_Modify.json)<br>`action_target_attack_contest_weaken` | 层数等值，轮数等值 | 1～3 层为 0.6、1、1.2 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 0.6、1、1.2，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手单次攻击弱化](../../../../Data/Action/Action_Base_Attack_Modify.json)<br>`action_target_attack_contest_weaken_once` | 层数等值 | 1～3 层为 0.6、1、1.2 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 0.6、1、1.2 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给自己持续伤害提高](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_self_damage_boost` | 层数等值，轮数等值 | 1～3 层为 1、2、3 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、2、3，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给自己单次伤害提高](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_self_damage_boost_once` | 层数等值 | 1～3 层为 1、2、3 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、2、3 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手持续出伤弱化](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_target_damage_weaken` | 层数等值，轮数等值 | 1～3 层为 1、1.5、2 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、1.5、2，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手单次出伤弱化](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_target_damage_weaken_once` | 层数等值 | 1～3 层为 1、1.5、2 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、1.5、2 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给自己持续伤害抗性](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_self_damage_resist` | 层数等值，轮数等值 | 1～3 层为 1、1.5、2 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、1.5、2，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给自己单次伤害抗性](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_self_damage_resist_once` | 层数等值 | 1～3 层为 1、1.5、2 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、1.5、2 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手持续易伤](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_target_damage_vulnerability` | 层数等值，轮数等值 | 1～3 层为 1、2、3 分，每轮按 1.5 次 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、2、3，DurationRounds ×1.5、3、4.5 | 按生效轮数乘预计次数。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给对手单次易伤](../../../../Data/Action/Action_Base_Damage_Modify.json)<br>`action_target_damage_vulnerability_once` | 层数等值 | 1～3 层为 1、2、3 分 | BuffId ×1、0.75、0.75、0.75、0.88、0.5、0.5、0.5、0.5、0.5，Stacks 分 1、2、3 | 下次匹配时生效。通用全价，斩刺打 ×0.75，射击 ×0.88，指定五行 ×0.5。 |
| [给自己持续防御强化](../../../../Data/Action/Action_Base_Defense_Modify.json)<br>`action_self_defense_contest_boost` | 层数等值，轮数等值 | 1～3 层为 0.6、1、1.2 分，每轮按 1 次 | BuffId ×1、0.75、0.88、0.63，Stacks 分 0.6、1、1.2，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。按通用、格挡、招架、闪避估覆盖范围。 |
| [给自己单次防御强化](../../../../Data/Action/Action_Base_Defense_Modify.json)<br>`action_self_defense_contest_boost_once` | 层数等值 | 1～3 层为 0.6、1、1.2 分 | BuffId ×1、0.75、0.88、0.63，Stacks 分 0.6、1、1.2 | 下次匹配时生效。按通用、格挡、招架、闪避估覆盖范围。 |
| [给对手持续防御弱化](../../../../Data/Action/Action_Base_Defense_Modify.json)<br>`action_target_defense_contest_weaken` | 层数等值，轮数等值 | 1～3 层为 0.8、1.8、2.5 分，每轮按 1 次 | BuffId ×1、0.75、0.88、0.63，Stacks 分 0.8、1.8、2.5，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。按通用、格挡、招架、闪避估覆盖范围。 |
| [给对手单次防御弱化](../../../../Data/Action/Action_Base_Defense_Modify.json)<br>`action_target_defense_contest_weaken_once` | 层数等值 | 1～3 层为 0.8、1.8、2.5 分 | BuffId ×1、0.75、0.88、0.63，Stacks 分 0.8、1.8、2.5 | 下次匹配时生效。按通用、格挡、招架、闪避估覆盖范围。 |

## 恢复与获盾修正

下次生效和持续生效是两套模板。Stacks 为 1、2、3。持续轮数为 1、2、3，原表把轮数和层数相加，本版让轮数乘在层数上。

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [持续提高自身治疗量](../../../../Data/Action/Action_Base_HP_Heal.json)<br>`action_self_heal_boost` | 层数等值，轮数等值 | 1～3 层为 1、1.8、2.3 分，每轮按 1 次 | Stacks 分 1、1.8、2.3，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。考虑过量治疗与低额治疗的损耗。 |
| [单次提高自身治疗量](../../../../Data/Action/Action_Base_HP_Heal.json)<br>`action_self_heal_boost_once` | 层数等值 | 1～3 层为 1、1.8、2.3 分 | Stacks 分 1、1.8、2.3 | 下次匹配时生效。考虑过量治疗与低额治疗的损耗。 |
| [持续降低对手受疗量](../../../../Data/Action/Action_Base_HP_Heal.json)<br>`action_target_heal_received_weaken` | 层数等值，轮数等值 | 1～3 层为 1、1.8、2.3 分，每轮按 1 次 | Stacks 分 1、1.8、2.3，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。考虑过量治疗与低额治疗的损耗。 |
| [单次降低对手受疗量](../../../../Data/Action/Action_Base_HP_Heal.json)<br>`action_target_heal_received_weaken_once` | 层数等值 | 1～3 层为 1、1.8、2.3 分 | Stacks 分 1、1.8、2.3 | 下次匹配时生效。考虑过量治疗与低额治疗的损耗。 |
| [持续提高自身直接 MP 回复量](../../../../Data/Action/Action_Base_HPMP_Modify.json)<br>`action_self_mp_recovery_boost` | 层数等值，轮数等值 | 1～3 层为 4、7、9 分，每轮按 1 次 | Stacks 分 4、7、9，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。只影响直接回蓝，不加成灵元回收。 |
| [单次提高自身直接 MP 回复量](../../../../Data/Action/Action_Base_HPMP_Modify.json)<br>`action_self_mp_recovery_boost_once` | 层数等值 | 1～3 层为 4、7、9 分 | Stacks 分 4、7、9 | 下次匹配时生效。只影响直接回蓝，不加成灵元回收。 |
| [持续降低对手直接 MP 回复量](../../../../Data/Action/Action_Base_HPMP_Modify.json)<br>`action_target_mp_recovery_weaken` | 层数等值，轮数等值 | 1～3 层为 4、7、9 分，每轮按 1 次 | Stacks 分 4、7、9，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。只影响直接回蓝，不加成灵元回收。 |
| [单次降低对手直接 MP 回复量](../../../../Data/Action/Action_Base_HPMP_Modify.json)<br>`action_target_mp_recovery_weaken_once` | 层数等值 | 1～3 层为 4、7、9 分 | Stacks 分 4、7、9 | 下次匹配时生效。只影响直接回蓝，不加成灵元回收。 |
| [持续提高自身获盾量](../../../../Data/Action/Action_Base_Shield_Modify.json)<br>`action_self_shield_gain_boost` | 层数等值，轮数等值 | 1～3 层为 1、2、3 分，每轮按 1 次 | Stacks 分 1、2、3，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。增盾按实际增量，削弱按可扣范围。 |
| [单次提高自身获盾量](../../../../Data/Action/Action_Base_Shield_Modify.json)<br>`action_self_shield_gain_boost_once` | 层数等值 | 1～3 层为 1、2、3 分 | Stacks 分 1、2、3 | 下次匹配时生效。增盾按实际增量，削弱按可扣范围。 |
| [持续降低对手获盾量](../../../../Data/Action/Action_Base_Shield_Modify.json)<br>`action_target_shield_gain_weaken` | 层数等值，轮数等值 | 1～3 层为 1、1.8、2.3 分，每轮按 1 次 | Stacks 分 1、1.8、2.3，DurationRounds ×1、2、3 | 按生效轮数乘预计次数。增盾按实际增量，削弱按可扣范围。 |
| [单次降低对手获盾量](../../../../Data/Action/Action_Base_Shield_Modify.json)<br>`action_target_shield_gain_weaken_once` | 层数等值 | 1～3 层为 1、1.8、2.3 分 | Stacks 分 1、1.8、2.3 | 下次匹配时生效。增盾按实际增量，削弱按可扣范围。 |

## 常驻光环

| 名称 | 调整前 | 已配规则 | 已配字段 | 判断依据 |
| --- | --- | --- | --- | --- |
| [体魄光环](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`aura_owner_physique` | 数量等值 | 每点常驻体魄 2 分 | Amount 分 2、4 | 常驻能覆盖首次受击。体魄只改变清血时的伤势档，暂以一格伤势的价值计。 |
| [体魄光环（可缩放）](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`aura_owner_physique_scaled` | 数量等值 | 每份每点 2 分 | Amount 分 2 | 和固定光环用同一单价，格上同色灵元常态按 3 份。 |
| [武器攻击光环](../../../../Data/Action/ActionTemplate_Workbench.json)<br>`aura_weapon_attack` | 数量等值 | 全场每点 7 分，所选单件 3.5 分 | Domain ×2、1，Amount 分 3.5 | 沿用磨刀石的手填建议。全场按两件有效武器折回单价，实际只有一件时需要复看。 |

## 触发时机

以一次主动结算为参照，听己方或对手的同一种事件先同价。原表 33 项有 Subject，Self、Target 抽取权重 9 比 1。其余 6 项无主语参数。

| 事件 | 调整前 | 已配倍率 | 判断依据 |
| --- | --- | ---: | --- |
| [战斗开始时](../../../../Data/Trigger/TriggerTemplate_Battle.json)<br>`OnBattleStart`<br>无主语 | 0 分 ×1 | ×0.5 | 开局只发生一次，按两轮比较，前置收益单独看。 |
| [轮开始](../../../../Data/Trigger/TriggerTemplate_Battle.json)<br>`OnRoundStart` | 0 分 ×1 | ×1 | 每轮一次，先于本轮基础补灵。 |
| [轮结束](../../../../Data/Trigger/TriggerTemplate_Battle.json)<br>`OnRoundEnd` | 0 分 ×1 | ×1 | 本轮收招后结算。若已败退则可能落空。 |
| [每0.1秒](../../../../Data/Trigger/TriggerTemplate_Battle.json)<br>`OnTick`<br>无主语 | −4 分 ×1 | ×50 | 5 行背包每行 10 Tick，正常速度一轮 50 次。每跳给 1 盾就是一轮 50 盾。 |
| [有卡牌进入场上时](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnCardEnter` | 0 分 ×1 | ×2 | 开场已有卡逐张进场，假设己方首发 4 张摊两轮。部署、加伤再增次数。 |
| [卡牌发动后](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnUse` | 0 分 ×1 | ×2 | 算本方或对手所有成功发动，常态每轮 2 张。小牌铺满要看 4 次。 |
| [卡牌效果结算后](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnApply` | 0 分 ×1 | ×2 | 成功结算一张算一次。与发动不同步，待发牌可能延后。 |
| [卡牌被位移时](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnCardDisplaced` | 0 分 ×1 | ×1 | 按位移体系一轮有一张卡实际移动，受阻不算。 |
| [移动他人卡牌时](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnDisplaceOtherCard` | 0 分 ×1 | ×0.75 | 需要主动把别人的卡移成功，少于一般位移机会。 |
| [触发灵活时](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnFlexible` | 0 分 ×1 | ×0.5 | 灵活离场才触发，放出新空间的联动另看。 |
| [卡牌离开](../../../../Data/Trigger/TriggerTemplate_Card.json)<br>`OnCardLeave` | 0 分 ×1 | ×1 | 含多种移除和候补离开，比只看灵活更宽。 |
| [法宝激活时](../../../../Data/Trigger/TriggerTemplate_Artifact.json)<br>`OnArtifactActivated` | 0 分 ×1 | ×0.5 | 按两轮新激活一件法宝估。多法宝开场另验。 |
| [法宝续期时](../../../../Data/Trigger/TriggerTemplate_Artifact.json)<br>`OnArtifactRenewed` | 0 分 ×1 | ×1 | 已激活后再发动，按成型后每轮续一件估。 |
| [法宝失活时](../../../../Data/Trigger/TriggerTemplate_Artifact.json)<br>`OnArtifactDeactivated` | 0 分 ×1 | ×0.5 | 状态实际结束才计，持续供灵可能一直不失活。 |
| [消耗时](../../../../Data/Trigger/TriggerTemplate_Consumption.json)<br>`OnConsumed` | 0 分 ×1 | ×1 | 按扣除事件计，一次扣多份仍算一次。 |
| [消耗耗尽](../../../../Data/Trigger/TriggerTemplate_Consumption.json)<br>`OnExhausted` | 0 分 ×1 | ×0.5 | 存量从正到零才发生，比每次消耗少。 |
| [弹药耗尽时](../../../../Data/Trigger/TriggerTemplate_Consumption.json)<br>`OnAmmoExhausted` | 0 分 ×1 | ×0.5 | 余弹归零才发生，可与补弹组成循环。 |
| [尝试拼点时](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnPreContest`<br>无主语 | 0 分 ×1 | ×1.5 | 候选被取消也算尝试，射击可多出一次机会。 |
| [双方拼点时](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnContest`<br>无主语 | 0 分 ×1 | ×1 | 两人完成一次正式配对，按一次事件算。 |
| [对拼结算后](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnContestOverflow`<br>无主语 | 0 分 ×1 | ×1 | 对拼结束时广播，平局也有结果。输赢由条件筛。 |
| [攻击侧结算时](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnAttack` | 0 分 ×1 | ×1.5 | 配对攻击、直击、未配对射击均有机会，平局不计。 |
| [防御侧结算时](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnDefend` | 0 分 ×1 | ×0.75 | 需要非平局配对，防御空收不计。 |
| [待发单方结算时](../../../../Data/Trigger/TriggerTemplate_Contest.json)<br>`OnStraight` | 0 分 ×1 | ×0.75 | 待发被后招催出或轮末收招，含防御空收，不含单飞射击。 |
| [基础补灵前](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnBaseManaDraw` | −4 分 ×1 | ×1 | 每轮基础补灵前一次，尚未确定实际补入量。 |
| [成功补灵后](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnManaDraw` | −4 分 ×1 | ×1.5 | 成功补灵按批计，基础一次，加上主动汲灵的机会。 |
| [灵元充入时](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnManaCharged` | 0 分 ×1 | ×3 | 每枚实充一次，按一轮 3 枚。灵修顺畅运转时用 6 枚压测。 |
| [灵元使用时](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnManaUsed`<br>零权重 | 0 分 ×1 | ×2 | 一张牌成功支付算一次，按两张牌估，别再乘支付枚数。 |
| [灵元落尘时](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnManaDustCreated` | 0 分 ×1 | ×3 | 每个被扫描吸收并留尘的格子一次。直接给法宝充灵不留尘。 |
| [软尘清除时](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnManaDustCleared` | 0 分 ×1 | ×2 | 按两格尘实际清掉估，清尘与落尘可能跨轮。 |
| [MP 变化后](../../../../Data/Trigger/TriggerTemplate_Mana.json)<br>`OnMPChanged` | 0 分 ×1 | ×2 | 一次实际扣蓝或回蓝各记一次。一次扣 3 MP 仍只算一次。 |
| [扣除 HP 后](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnDamage` | 0 分 ×1 | ×1.5 | 实际掉血才计，按一轮一到两次。全被盾吸收不触发。 |
| [恢复 HP 后](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnHeal` | 0 分 ×1 | ×1 | 按有效回血事件计，满血空疗不计。 |
| [灵盾耗尽时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnShieldExhausted`<br>零权重 | 0 分 ×1 | ×0.75 | 有盾再归零才计，伤害和效果均可能触发。 |
| [以盾蓄力达标时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnShieldChargeReady`<br>零权重 | 0 分 ×1 | ×0.5 | 要求本轮实际吸收满足蓄力门槛，强盾构筑复验。 |
| [五行状态层数变化时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnElementStackChanged`<br>零权重 | 0 分 ×1 | ×2 | 按每轮两次有效层数变化估。连续逐层施加应单列检查。 |
| [获得伤势时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnWoundGained` | 0 分 ×1 | ×0.5 | 两轮新增一张伤势的估值，含耗灵伤，满血阶段较少。 |
| [治愈伤势时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnWoundHealed` | 0 分 ×1 | ×0.5 | 要先有伤势再移除，按两轮成功一次。 |
| [角色败退时](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnDefeated` | −4 分 ×1 | ×0.25 | 败退后能兑现的机会很少，只有确实影响收尾时才有用。 |
| [死亡触发](../../../../Data/Trigger/TriggerTemplate_Status.json)<br>`OnDeath`<br>无主语<br>零权重 | −4 分 ×1 | ×0.25 | 预留价。当前未查到同名战斗派发，不拿它验证收益。 |

## 条件筛选

已配倍率作用于整段。条件自身的参数倍率不能改变后面动作的分数。表中的“细分参考”留给人工评卡，已由事件或构筑保证成立的同一条件按 ×1 处理。

| 名称 | 调整前 | 已配倍率 | 细分参考 | 判断依据 |
| --- | --- | ---: | --- | --- |
| [本卡有关键词](../../../../Data/Condition/ConditionTemplate_Consume.json)<br>`cond_self_has_keyword` | 0 分 ×1 | ×1 | 本卡固定词 ×1 | 制卡时自己就能满足，不能靠写上必有的词降价。 |
| [事件来源卡有关键词](../../../../Data/Condition/ConditionTemplate_Consume.json)<br>`cond_source_has_keyword`<br>需事件来源卡 | 0 分 ×1 | ×0.75 | Active、FaShu、ZhaoShi、FaBao、Passive ×0.75，其余 ×0.5。事件已保证该词时 ×1。 | 主动、法术、招式、法宝、被动算常见。其余算窄类。事件已保证的类别不打折。 |
| [消耗次数条件](../../../../Data/Condition/ConditionTemplate_Consume.json)<br>`cond_check_consume_count` | 0 分 ×1 | ×0.75 | 余量门槛 0～5 的倍率见下方矩阵。 | 按余量 0、1、2、3 四种常见情况估。可刻意卡在某档，恰好不低于半价。详表列出 18 种取值。 |
| [弹药已耗尽](../../../../Data/Condition/ConditionTemplate_Consume.json)<br>`cond_ammo_exhausted` | 0 分 ×1 | ×0.5 | 余弹归零 ×0.5 | 有弹药机制且余弹为零。若触发逻辑已保证本卡耗尽则 ×1。 |
| [还有消耗存量](../../../../Data/Condition/ConditionTemplate_Consume.json)<br>`cond_has_consume_stock` | 0 分 ×1 | ×0.75 | 至少 1 份 ×0.75 | 和消耗次数至少为 1 同价。 |
| [本方对拼结果](../../../../Data/Condition/ConditionTemplate_Contest.json)<br>`cond_check_contest_outcome`<br>限 OnContestOverflow | 0 分 ×1 | ×0.5 | Win ×0.5，Lose ×0.5，Draw ×0.25。 | 只在 OnContestOverflow 后筛，再次筛出胜负只计一次。系数是设计价，三项不作为一组抽样概率。 |
| [某方位有匹配卡](../../../../Data/Condition/ConditionTemplate_Spatial.json)<br>`cond_has_directional_card` | 0 分 ×1 | ×0.75 | 固定六向或任意共边只判断有无。Keyword 选 Any ×1，指定词 ×0.75，摆位锁定后 ×1。 | 有就够，靠摆位可稳定满足。卡种也能锁定时按 ×1。 |
| [某方位匹配卡发动时](../../../../Data/Condition/ConditionTemplate_Spatial.json)<br>`cond_was_card_used_on_side`<br>限 OnUse | 0 分 ×1 | ×0.5 | 固定六向各 ×0.5，Adjacent ×0.75。Keyword 为 Any ×1，其余 ×0.75，两项相乘。 | 筛选已经发动的同主卡，单边比任意共边窄。不能用对手发动去拼己方共边。 |
| [本卡被位移时](../../../../Data/Condition/ConditionTemplate_Spatial.json)<br>`cond_was_card_displaced`<br>限 OnCardDisplaced | 0 分 ×1 | ×0.5 | 移动的是本卡 ×0.5 | 只接受本卡实例，事件主语应是己方。 |
| [入阵时](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_card_moved_into_side`<br>零权重<br>限 OnCardDisplaced | 0 分 ×1 | ×0.5 | 固定六向各 ×0.5，Adjacent ×0.75。Keyword 为 Any ×1，其余 ×0.75，两项相乘。 | 检查从不共边变为共边，比单纯发生位移更窄。 |
| [灵元充入筛选](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_check_mana_charged`<br>限 OnManaCharged | 0 分 ×1 | ×0.75 | WantedElement 选 Any ×1，其余 ×0.5。Keyword 选 Any ×1，其余 ×0.75。OnlyFull 为 false ×1，true ×0.75。三项相乘。 | 从每枚实充开始筛，按偏色构筑估。任意五行且任意牌且不要求满灵时没有门槛。 |
| [伤势筛选](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_check_wound_event`<br>限 OnWoundGained、OnWoundHealed | 0 分 ×1 | ×0.75 | Side 与事件主语匹配或 Any ×1，AtLeastSize 为 1／2 格 ×1／0.5。阵营矛盾无效。 | 事件主语已分阵营，只扣体量门槛。相互矛盾的阵营无有效结算。 |
| [实付灵元比较](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_check_mana_used`<br>零权重<br>限 OnManaUsed | 0 分 ×1 | ×0.75 | 门槛 1／2／3。Total ×1／0.75／0.5，Kinds ×1／0.5／0.25，指定色 ×0.75／0.5／0.25。 | 付费事件至少付一枚。种类至少一种等同总数至少一枚，不能白拿折扣。 |
| [五行层数筛选](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_check_element_stack_change`<br>零权重<br>限 OnElementStackChanged | 0 分 ×1 | ×0.5 | 十种 StatusId 各 ×0.5。Change 选 Any ×1，增或减 ×0.75，两项相乘。 | 一次只查一种状态。专精构筑里会主动制造它，不按十抽一估价。 |
| [灵盾耗尽原因](../../../../Data/Condition/ConditionTemplate_TcaExtension.json)<br>`cond_check_shield_exhaustion`<br>零权重<br>限 OnShieldExhausted | 0 分 ×1 | ×0.75 | Any ×1，Damage ×0.75，Effect ×0.5。 | 在灵盾已耗尽的前提下，只估原因筛选。 |
| [背包灵元数量](../../../../Data/Condition/ConditionTemplate_Workbench.json)<br>`cond_backpack_mana_at_least` | 0 分 ×1 | ×0.75 | 五色同价。Minimum 选 1／2／3／4，分别 ×1／0.75／0.5／0.25。 | 真假门槛只决定给不给。按偏色构筑估，不把阈值当作发放份数。 |

### 消耗次数条件

| 比较方式与配置的阈值 | 0 | 1 | 2 | 3 | 4 | 5 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 恰好 Equal | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 |
| 至少 AtLeast | 1 | 0.75 | 0.5 | 0.25 | 0.25 | 0.25 |
| 至多 AtMost | 0.25 | 0.5 | 0.75 | 1 | 1 | 1 |

仅用于具备消耗机制且有机会抵达门槛的牌。用 0～3 份余量作参照，4 和 5 额外按长存量牌试估。恰好命中可以靠安排消耗进度实现，先按半价。阈值不可达要单列为无效搭配。

## 选区与缩放

选区给目标，缩放给数量。目标参数已经绑定 Selected 时，动作只算单个对象。按实例去重，武器看有效父装备。

| 名称 | 调整前 | 已配倍率 | 细分参考 | 判断依据 |
| --- | --- | ---: | --- | --- |
| [所有卡牌](../../../../Data/Condition/ConditionTemplate_Selector.json)<br>`cond_all_cards_in_domain` | 0 分 ×1 | ×2 | 全场按 2 个有效对象 | 只数能吃到效果的对象。敌我由此槽决定，后面不重复计范围。 |
| [随机场上卡牌](../../../../Data/Condition/ConditionTemplate_Selector.json)<br>`cond_random_card` | 0 分 ×1 | ×1 | 随机一张 ×1 | 随机目标仍只吃一份，方向交给动作判断。 |
| [选取方位匹配卡](../../../../Data/Condition/ConditionTemplate_Spatial.json)<br>`cond_select_directional_cards` | 0 分 ×1 | ×1.25 | 固定六向各 ×1，Adjacent ×2。Keyword 各档 ×1。 | 有效匹配卡按实例计，同一张大牌共用多条边也只算一次。限定词默认已按构筑摆好。 |
| [选角色](../../../../Data/Condition/ConditionTemplate_Workbench.json)<br>`scope_select_npcs` | 0 分 ×1 | ×1 | 一个角色 ×1 | Self、Target 只决定作用方向。选对手灼烧等价于直接给对手灼烧。 |
| [计算方位匹配卡数](../../../../Data/Condition/ConditionTemplate_Spatial.json)<br>`cond_count_directional_cards` | 0 分 ×1 | ×1.25 | 固定六向各 ×1，Adjacent ×2。Keyword 各档 ×1。若缩放的是射击，查合成攻值。 | 按能摆出的一张或两张有效卡估。由动作接收计数，不再收一次选区分。 |
| [每个格上灵元](../../../../Data/Condition/ConditionTemplate_Workbench.json)<br>`scale_backpack_mana` | 0 分 ×1 | ×3 | 每有一枚指定色灵元 ×3 | 金木水火土同价，按格上尚未分配的同色灵元算，低配 1、常态 3、顺风 5。 |

## 需要结合前后槽判断的价格

**选区的敌我。** 先按选区数量乘一次。补弹、装备修正、武器光环的 Selected 档默认按己方单个对象计。若选到敌方，再乘 −1。灼烧的 Selected 试算默认施加给敌方，改为选自己时记负分。位移本身有整阵和干扰两种用途，两边都计正的操作价值。例如选自己加 1 层灼烧是 −2 分，选对手是 +2 分。

**缩放射击。** 这是一次拼点。按常态 3 枚同色灵元折回每份的试算值为 1、2、3.7。第三档乘 3 得 11.1 分。下表按一发的实际点数查价，作为人工对照。工作台使用方向计数 ×1.25、格上灵元 ×3，两者不会自动重查攻表。

| 每份攻击 | 单边一份 | 任意共边两份 | 同色灵元三份 |
| --- | ---: | ---: | ---: |
| 1 | 1 攻，2 分 | 2 攻，2.5 分 | 3 攻，3 分 |
| 2 | 2 攻，2.5 分 | 4 攻，4 分 | 6 攻，6 分 |
| 3 | 3 攻，3 分 | 6 攻，6 分 | 9 攻，11 分 |

**条件与参数。** 14 个模板另列人工细分参考。例子中，赢拼点得 2 盾计 1 分，平局得 2 盾计 0.5 分。只用一份固定的条件模板倍率会把它们都算成 1 分。格上灵元两项按设计估值，当前模板引用的 `backpackMana` 未在通用脚本中查到定义，不能用通过拼装来证明战斗已接通。

## 复核记录

按 [TCA 目录](../../../../Scripts/Game/Domain/GamePlay/TcaEffect/TcaSlotCatalog.cs)取 41 个文件，保留 9 个零权重模板。遍历各模板内部实参的组合，给它们配上可通过拼装检查的其余槽。没有枚举全卡所有组合。

| 对照 | 结果 |
| --- | --- |
| 142 个 ID，935 个参数选项 | 2,903 种模板内部取值组合 |
| 2,903 种取值、18 个例子、5 份样本 | 共 2,926 张测试草稿，正式 JSON 的工作台结果与独立复算一致 |
| 评分精度 | 逐项核对 JSON 分数最多 1 位、倍率最多 2 位。Godot 无窗口检查覆盖输入、失焦、原值保存和预览显示 |
| 5 种五行、正负两性、敌我两方、3 个层数 | 通用附灵与固定模板共 60 组一致 |

以上覆盖配表算术、工作台拼装和分数显示。事件能否被具体卡牌接住、时点是否有资源、最终能否改变胜负，仍需战斗验证。
