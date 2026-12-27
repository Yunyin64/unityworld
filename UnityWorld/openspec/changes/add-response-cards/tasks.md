# Tasks

路径默认从 `UnityWorld/` 起算，`../scripts/client/` 指仓库根目录下的客户端。勾选记录代码、夹具和资料的交付，实测结果单列在第 6 节。按仓库约定，编译、运行测试和 Godot 验收等到明确要求后再做。详见[验收步骤](verification.md)。

## 1. 主关键词、装配与蓄灵

- [x] 1.1 在 `Data/KeywordDefines.json` 注册主词 `Response`，新增 `Data/LuaScripts/Keywords/Response.lua`，沿用唯一主词和现有局内阶段。扩充 `Scripts/Tests/ActivationMigrationTests.cs`，验证响应法术合法、主动与响应同卡冲突、普通法术身份不改变主词。
- [x] 1.2 对齐 `CardBaseData.cs` 的 `HasScanOpportunity`、`HasEventOpportunity`、`HasActiveAbility` 与 `StageCardLuaFunc.cs` 的主词判断。扫描资格看真实末格入口，响应资格看新增的事件发动入口，保留自定义扫描主词。验证四个主词和原有自定义主词的资格表。
- [x] 1.3 在 `NpcSystemCard.ValidateCard`、`../scripts/client/templates/TemplateEditorValidator.cs` 和制卡费用检查中复用现有规则。验证响应需要正费用，响应与招式或发起拼点的关键词组合不能通过，主动、被动和法宝的合法定义仍可用。
- [x] 1.4 调整 `StageCardManaFunc.cs` 的 `CanAcceptMana`、`HasActivationResources` 与阶段更新，让可付费响应卡参与正常分灵。补 `BackpackCombatTests.cs` 与候补用例，覆盖指定色优先、通用费用、满灵不超收、跨轮、剥离、召回与重新部署，核对软尘和 SP。
- [x] 1.5 在 `StageCDAction.cs` 的冻结选卡及 `StageCardData.cs` 的解冻路径保留响应卡的冻结资格。扩充 `EffectMigrationTests.cs`，核对冻结中蓄灵、末格自然解冻和效果解冻，均不增加充入或用卡事件。
- [x] 1.6 在 `Docs/战斗/背包战斗现行设计.md` 补主词表和迟到灵元的三个局面，逐项与扫描、满灵和解冻场景对照。单独标出扫描额度已有差异，不借此改动旧牌出手频率。

## 2. 两种入口共用支付与结算

- [x] 2.1 从 `StageCardScan.cs` 的 `CommitScanUse` 和 `StageCard.cs` 的 `Use` 提取一次用卡共用部分。保持扫描的 `contestUsed`、`OnScanCommitted`、`OnScanEnd`、原有待发与续期顺序。补主动、法宝、被动和自定义主词回归，验证事件发动不冒充成功末格。
- [x] 2.2 在 `Response.lua` 接入提议新增的 `ResponseTrigger`、`ResponseCondition(event)` 与主词事件资格判定。复用原有入场、`PaidUseAwaitsApply` 和 `ApplyEndPhase` 约定。用独立脚本夹具验证事件名、主语、目标和条件，缺失时机能定位卡牌，命中时只进入一次 `Apply`。
- [x] 2.3 复用 `Data/LuaScripts/Init.lua` 的普通关键词费用检查与支付，核对 `Amount.Lua`、`Consume.lua`、`Flexible.lua`。在 `TcaAlignmentTests.Consumables.cs` 与 `TcaAlignmentTests.ItemConsumption.cs` 增加失败不扣、双段只扣一次、最后一份生效后离场和空弹后补弹不补发的用例。
- [x] 2.4 在 `StageCard.cs`、`StageCardManaFunc.cs` 和 `APIContext.cs` 接续真实触发上下文，保留实付元素与提交时的布局。用「合色炉」和「借灶火」分别验证两色实付和左侧法术发动。对照无 `FaShu` 的响应牌，检查用卡、耗灵与结算次数各为一。
- [x] 2.5 在 `Docs/战斗/TCA工作区/资料/玩法与接口索引.md` 按实际入口区分扫描条件、响应条件和效果条件，修订旧的事件发动入口说明。用两种受伤回血写法逐一核对条件失败的资源结果。

## 3. 严格事件时机与连锁

- [x] 3.1 在 `StageEvents.cs` 与 `StageCardLuaFunc.cs` 的 `DispatchStageEvent` 中衔接主词的事件尝试与普通监听，保留参与者和卡牌顺序。覆盖仅声明响应时机的牌、已有 Tick 分支、普通关键词监听、被动和激活中的法宝，确保没有空回调依赖或双重执行。
- [x] 3.2 用现有事件编号区分当前可响应期间与旧通知。接收最后一枚时先更新满灵，再发 `OnManaCharged`。在 `ActivationMigrationTests.cs` 覆盖先破盾后充满、冻结时充满后同一段解冻、同名卡充满、跨轮无补发、剥离后重新充满，前四种不发动，最后一种恰好发动一次。
- [x] 3.3 沿用现有事件链去重与 `ActivationPath`，禁止沿同一条路径再次发动同一实例。核对 `DamageInfo.cs`、`StageNpcDamage.cs` 与 `StageNpcCardFunc.cs` 排队时的路径传递，不依赖回放记录。补直接自触发、甲引乙再引甲、延迟伤害回环和两个独立事件的对照用例。
- [x] 3.4 按轮到本卡时的资源和目标复核条件。补两张回血牌与同一指定目标被先召回的用例，验证第二张在 13/20 时不再支付，指定目标失效不改选。同一事件中两张没有互斥条件的卡仍能分别成功。
- [x] 3.5 在 `Docs/战斗/TCA工作区/资料/现有TCA.md` 记录事件事实与当前状态的读取时点。对照「冻结时充满」的轴线，确认不存在解冻补发、满灵轮询或新增末格 Trigger 的描述。

## 4. TCA 制卡和校验

- [x] 4.1 在 `Data/Condition/ConditionTemplate_TcaExtension.json` 和对应条件实现中提供「本卡本次充满」的明确选项，复用 `OnManaCharged` 与 `CheckManaCharged` 的事件字段，额外核对接收实例。更新本卡和来源卡的响应关键词候选。用 `TcaAlignmentTests.Extension.cs` 验证同主人的另一实例、未满充入和仅生成落格都不命中。
- [x] 4.2 在 `TcaEffectMgr.Draw.cs` 的模式筛选及 `../scripts/client/templates/TcaCardProperties.cs` 的保存校验中统一响应主词规则。补 `TcaAlignmentTests.Composition.cs`、`TcaAlignmentTests.Budget.cs`，验证单段、双段、无 T、双 T、拼点、无相容素材及预算不足，原有主动默认值、抽取权重和评分方式不变。
- [x] 4.3 在 `TcaEditorView.cs`、`TcaEditorView.Samples.cs` 与 `TcaEffectText.cs` 标明整卡时机和条件。核对 `TcaSampleStore.cs` 与辅助回填路径。验证主动和响应采用同样两段时能读出不同的支付规则，换槽、保存、回选和采用保持主词、主语、段序与参数，失败保留草稿。
- [x] 4.4 在制卡资料补响应卡样本与单卡 Lua 的对应关系。确认手写脚本只有一个支付入口，动作沿用正常结算。待实现事件和动作仅保留设计说明，不调整正式卡池，不增加运行时可用性筛选。

## 5. 详情与回放

- [x] 5.1 在 `../scripts/client/ui/CardTip.cs` 识别响应主词，配合 `ObserverBackpackView.cs` 和 `BackpackScanPreview.cs` 区分等待事件、冻结和末格。扩充 `ObserverDetailFixture.cs` 或相应预览夹具，验证定义不显示局内数值，同名实例分别展示真实状态，响应卡不参与末格争用。
- [x] 5.2 在 `StagePresentation.cs` 区分付费结算与普通被动，避免只凭 `HasScanOpportunity` 设置 `CardAppliedPresentation.IsPassive`。在 `ObserverPresentationFixture.cs` 及核心夹具核对同一步充满、使用、清空和生效的来源与顺序，验证开关表现记录不改变战果。
- [x] 5.3 将普通主动、反震、瞬发的观察步骤写入对应验收资料。核对过早扫描、破盾、冻结错过、持续满灵和再次充满五种现象，示例使用独立夹具。

## 6. 跨模块验收

- [ ] 6.1 获得测试授权后，按 `Program.cs` 的入口分别执行 `--activation-migration-tests`、`--backpack-tests`、`--backpack-timing-tests`、`--effect-tests`、`--tca-tests`、`--template-tests`。记录各组结果与已有失败，核对响应自身充满和响应外部事件在共享局内流程的差异。
- [ ] 6.2 获得客户端验收授权后，从制卡样本、配装预览到战斗回放核对同一组实例。确认响应不改变旧牌的扫描机会，冻结时错过充满的牌即使跨轮也没有成功记录，再次真正充满后才出现一次使用和生效。
