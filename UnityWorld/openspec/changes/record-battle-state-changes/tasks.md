# Tasks

实现范围见[技术设计](design.md)。先按设计第 2 节给每个字段确定唯一的记录来源，已有事实完整时直接复用。后端文件相对 `UnityWorld/Scripts/Game/Domain`，客户端与工具相对仓库根目录。以下新增命名是提议。各组随实现编写用例和文档。编译、执行测试、模拟和 Godot 验收遵循仓库约定，只有收到对应授权后才运行。

## 1. A · 在原观察通道交付 v3 帧

- [x] 1.1 在 `Stage/Presentation` 新增 `StageStateChange.cs`。用不可变类型表达目标实例、字段、前后值与可空目标。给 `StagePresentationEvent.cs` 增加 `IReadOnlyList<StageStateChange> Changes`、`long? CauseSequence` 和 `StagePresentationKind.StateChanged`。在 `PresentationCoreChecks.cs` 断言同值零记录、同一字段改回仍有两笔、旧值不随实体变动。
- [x] 1.2 在 `Stage/Presentation/StagePresentation.cs` 增加 `RecordChange`，复用已有的 `RecordPresentation`、`EnablePresentationRecording`、`DrainPresentationEvents` 与 `ClearPresentationEvents`。沿用 `Stage.cs` 的完整 Tick、开场与清理调用。用开关、两场交错、空步和退出用例核对初值不重复、历史不串场、失败步未提交。
- [x] 1.3 在 `StagePresentation.cs` 与 `StagePresentationEvent.cs` 扩充 `PresentationOrigin`、`PresentationScope` 的前因传递，沿用 `StageEvents.cs` 中的入队和出队调用。给 `PresentationCoreChecks.cs` 增加同卡两击、另一卡响应和延迟写入用例，核对序号连续、前因在先、玩法分发顺序和卡牌生效次数不变。
- [x] 1.4 将 `scripts/client/battle/BattlePresentationFrame.cs` 的 `CurrentSchemaVersion` 提至 3。同步 `BattleSnapshotProjector.TakeCombatFrame`、`BattleObserverSession`、`ObserverWorker.OnFrame`、`RemoteObserver`、`BattleReplay`、`PracticeReplay` 与构造帧的夹具。覆盖序列化往返、无变化空步、版本不符诊断、闭关开场修为飘字仅一次。
- [x] 1.5 同步 `ObserverSessionOutput.cs`、`BattleWindowCheck.cs`、`tools/client-observer/verify-windows.ps1`、`UI_PRESENTATION.md`、`README_GODOT.md` 的录制路径与版本说明。核对所有活跃读写端指向 `presentation-v3.jsonl`，明确旧帧需重录，保留既有历史材料。

## 2. A · 记录命中、恢复、伤口和败退

- [x] 2.1 在 `StageNpcData.cs` 增加私有 `SetMP(int value)`，供 `StageNpcManaFunc.cs` 中的 `ChangeMP` 与 `ClampResources` 共用。保留 `ChangeMP` 中的 `OnMPChanged`，开场只建基线。验证 MP 8/10 回满再截至 7 有两笔变化，只有普通回复派发一次原通知，满值无效回复零变化。
- [x] 2.2 在 `StageNpcData.cs` 增加 `SetHP(int value)`，让 `StageNpcHealth.cs` 的 `RecoverHP`、`StageNpcDamage.cs` 的扣血和归零恢复、`ClampResources` 都调用它。测试治疗、负血量、截断和系统恢复的真实值，确认只有原来的治疗路径触发 `OnHeal`。
- [x] 2.3 在现有 `ApplyShieldChange` 的实际写入处记录盾值。`StageNpcDamage.cs` 的 `ApplyDamage` 将吸盾和扣血归到同一 `DamageResolved`，在派发后续回调前封存。用直接加盾、主动破盾、全吸收和两击夹具验证每项实际变化只提交一次。
- [x] 2.4 在 `StageNpcCardFunc.cs` 统一提交场上增删前后的 `GetSp()`。接入 `TryDeploy`、`TryRecall`、`DealFieldChange` 的增删分支以及 `DestroyMarkedCards` 的实际在场清理。核对落格与 SP 同时生效、普通移除及临时销毁不漏记，排队和失败无虚假变化。
- [x] 2.5 在 `StageNpcCombat.cs` 保留 `Status` 和 `ChangeTarget` 的真实变化，不改 `CheckDefeated` 判定和 `OnDefeated` 分发时序。在客户端按状态失效和已有目标记录处理清空与切换。以灰狼耗尽、受击后仍有对拼、双方同时败退和转火验证 HP 归零本身不触发退场。
- [x] 2.6 在 `tools/client-observer/PresentationCoreChecks.cs` 增加从初始值和变化逐笔还原的对照，不读待验快照填入受管字段。人工删掉一笔、重复一笔和交换两笔各应定位首个异常。将实际归零恢复与延迟入包顺序写入 `UI_PRESENTATION.md`，与夹具逐项对照。

## 3. A · 播放器按生效时点提交显示变化

- [x] 3.1 在 `BattlePresentationPlayer.cs` 扩展 `PresentationCue` 和 `ApplyAtTime`，在开始和结束之间处理命中、施法释放与落格。按时间和序号消费跨过的所有时点。为 `PresentationPlayerChecks.Playback.cs` 增加 HP 10 → 7 → 3，用小步、一次大步、两击间暂停和切速确认每击仅应用一次。
- [x] 3.2 调整 `WaitKeys`、`HoldKeys` 和 `BattlePresentationState.Reconcile/Apply`。按同一字段与直接前因排序，受管字段从上一显示值推进，保留最新扫描时钟。用跨 Tick、独立两组交手、等待入槽与旧飘字重叠的断言核对无整步等待、无自等待、无旧值回写。
- [x] 3.3 将 `MarkFinishingExchange` 中按最后扣血挑选败者的逻辑改为按实际状态事件为每位败者排独立退场，覆盖没有受击的出手者。同步 `ObserverDuelStage.cs`、其音效和特效分片、`ObserverBattleLayout.cs`。在 `ObserverPresentationFixture.cs` 分别覆盖两次直击、真正对拼、两只同名灰狼、同时败退，断言交手期间可见，退场完成后透明且只释放一次。
- [x] 3.4 在 `CombatReplayView.cs` 和 `BattleReplay.cs` 以已完成的末次退场控制离开，移除固定等待对同步的影响。给 `PlayerLoadoutHostCheck.TutorialCombat.cs` 补充末击前、入包中和退场时跳过或关闭，核对只收一次战果、伤口与使用次数不变。
- [x] 3.5 在 `PresentationPlayerChecks.Recovery.cs` 覆盖无动画、断序、超限、取消和重开。核对可靠终态、诊断与旧会话失效。在 `UI_PRESENTATION.md` 更新退场、目标交接、正式暂停与观察器收尾说明，删去以最后一次扣血确定退场的旧描述。

## 4. B · 状态实例与动态上限

- [x] 4.1 在 `StageNpcModifierFunc.cs` 的 `AddModifierCore`、`DoRemoveModifier` 与 `Object/Modifier/StageNpcModifier.cs` 的 `Consume` 处按观察编号记录首次出现和首次失效。用两份同名状态及移除回调重建同名实例验证身份隔离、移除只交付一次。
- [x] 4.2 在 `StageNpcModifier.cs` 内将 `CurrentStack` 写入转交给同一个局内方法，保留 `IModifierBase` 契约。覆盖 `StackModifier`、触发减层、五行消耗、免疫抵扣、护盾阈值的直接写入和未入场初始化。断言正负层数、上限与实际记录一致，空操作不重复通知。
- [x] 4.3 让 `StageNpcModifier.Tick` 与 `RemainingTime` 刷新共用计时记录，在 `StageBackpackScan.cs` 的 `FinishRow` 推进轮数后记录剩余轮数。将 `BuffSnapshot`、`BattleSnapshotProjector.CopyNpc`、`ObserverActorPanel.cs` 统一按观察编号定位。验证同层刷新、自然到期与悬停 3 → 2 → 消失，另一份同名状态不变。
- [x] 4.4 在 `StageNpcStatBuffFunc.cs` 的 `AddStatBuff/RemoveStatBuff`、`StageNpcModifierFunc.cs` 的属性修正、`ClampResources` 和 `CheckDefeated` 处复用安全读值或实际求值结果。扩展 `StatProjectionChecks.cs` 覆盖光环、降低上限、零值与不可用，核对同一输入采集开关不影响脚本调用和随机进度。
- [x] 4.5 在 `StageNpcEquipmentFunc.cs` 的 `ChangeEquipmentStat` 和 `StageNpcRoundFunc.cs` 的 `ExpireRoundEffects` 保存实际装备变化。调整 `BattleSnapshotProjector` 避免重复执行装备光环。验证绑定同一装备的招式显示一致，修正到期可恢复，取值不可靠时不伪造数值。
- [x] 4.6 用独立夹具组合碎玉回灵诀、逆鳞和已有加状态操作。验证护盾 4 → 0 → 4、MP 9/10 → 10/10、健康系统确定伤口后先恢复 HP、稍后实际落格与后续响应。人为移除两次盾变化后，即使终值相同，过程断言仍须失败。在 `UI_PRESENTATION.md` 写明组合新效果无需同步代码及新增可见字段的接入范围。

## 5. B · 战报跟随已播放的事件

- [x] 5.1 保留 `StageLog.Trace` 原文与顺序。由客户端 `BattleRecordCollector.FlushTrace/OnCoreEvent` 仅对可靠关联的记录标记展示进度，其余等该步相关状态和交手收尾。对照观察开关核对原文、事件编号、完整记录条数和顺序相同，不解析文本猜测败退。
- [x] 5.2 调整 `BattleReplay.VisibleRecords`、`ObserverBattleLayout.SubmitStage` 和观察器战报入口，按已满足前置的连续记录更新。未关联的内容等相应步骤完成再显示。新增两击之间展开战报和同 Tick 败退的用例，验证第二击不提前出现，收尾后无漏行、乱序或重复。
- [x] 5.3 在 `BattleWindowCheck.cs` 补两种窗口的可见进度对照，并在 `UI_PRESENTATION.md` 区分画面战报与完整导出。核对暂停、单步和重开路径都保留原始导出且只显示当前会话内容。

## 6. C · 背包、卡牌和待发槽

- [x] 6.1 在 `StageCard.cs` 的 `SetPhase`、`StageCardData.cs` 的 `Freeze/Thaw` 和 `StageCardDataAmount.cs` 的 `CurrentAmount` 记录真实变化。由 `StagePresentation.cs` 中的 `PresentationCard` 复制实际使用、生效次数，复用 `CardUsed`，覆盖 `CommitUse` 的扫描和事件两条入口，区分 `ApplyEffect` 的真实计数与被动生效。覆盖冻结末格、解冻、弹药耗尽和回填，检查开场与失败不重复。
- [x] 6.2 在 `StageBackpackManaFunc.cs` 的 `PlaceMana` 补放入值，`TryAssign/RemoveManaAt` 复用 `ManaAssigned/ManaRemoved`。在 `StageCardManaFunc.cs` 为直接充入和剥离补前后值，清空分别归 `CardUsed` 与进出场。用 `PresentationPlayerChecks.StateConsistency.cs` 验证开启留尘、关闭腾空、同格再生、充入后立即使用与无源供能，无重复飞行或重复扣除。
- [x] 6.3 在 `StageBackpackFunc.cs` 的 `TrySlide` 成功提交后保存实际终点与朝向，插入、移除复用第 2.4 项的在场记录。用两个同定义实例、对称形状和同一步召回再部署核对实际占格。失败零变化，两个位移通知不重复播放。
- [x] 6.4 客户端 `BattlePresentationState` 直接使用 `StageNpcContest.cs` 已有的 `PendingChanged` 和 `ContestResolved`。移除与已交付数值重复的前端推算。覆盖入槽、取出、取消、换新待发、接箭和直击，核对无第二份状态写入且射手不多出待发卡。
- [x] 6.5 将卡牌、格子、Buff、有效目标和待发加入逐 Tick 独立还原对照。另测同一步入槽后又清空的完整过程。在 `UI_PRESENTATION.md` 列出按事件显示、按扫描时钟更新和静态字段三类，核对现有快照字段各有明确归属。

## 7. 跨模块验收

- [x] 7.1 在获准运行相应测试后，用 `tools/client-observer/ClientObserver.csproj` 的 `--check-presentation-core`、`--check-presentation-player`、`--check-stage-footwork` 及固定输入对照，核对采集开关、重复观察的逻辑结果和随机序列。保留首差异，比较长局耗时、内存、事件数和录制体积。
- [x] 7.2 在获准做界面验收后，以正式灰狼战斗和独立的多人对拼夹具核对 ×½、×1、×2、×3 下的人物、HP、SP、目标、战报与退场顺序。当前窗口与独立观察窗口使用相同输入，交手不出现空位，独立动作不互相拖停。
- [x] 7.3 在获准验证正式流程后，对照正常看完、跳过、暂停恢复与闭关回放。确认世界只结算一次，正式伤势、资源和用卡结果相同，修炼开场与行动卡的修为飘字仍归属正确。

## 8. 正式战斗的准备、开场和重放

- [x] 8.1 改造 `combat_preparation.tscn`、`combat_side.tscn` 和 `CombatPreparation.cs`，突出真实对阵双方、形象、主功法、战前资源、特性和可检查的格盘，保持整备回写与无效配装拦截。
- [x] 8.2 在探索战斗入口和 `CombatReplayView` 交接原格盘。准备信息淡出、两盘分列、舞台淡入并播放「战斗开始！」。开场不推进战斗或提前展示战果。
- [x] 8.3 看完或跳过后出现胜负字幕和真实新伤、掉落，停留供查阅战报、重放或返回。重放沿用同一批帧和已提交战果，重置显示进度、战报与退场状态。返回恢复来源输入与一次短记录。
- [x] 8.4 通过新局和地图两条实窗路径验收，保存准备、过场、开始、战果与重放的画面，核对连续重放、跳过与返回均没有重复结算。更新操作说明。
