# 实施任务

## 1. 通用条件、组装动作和属性计算

- [x] 1.1 复用 `StageBaseCondition.ReadStageResource` 口径，新增 TCA「自身／对手的 HP、MP、SP 低于一半」Condition。用 `TcaAlignmentTests` 验证 14/30 成立、15/30 不成立、17/35 成立、18/35 不成立，SP 用已占用体量。无对手时目标条件不成立。
- [x] 1.2 为卡牌 Lua 增加通用 C# Action，按传入参数直接在同一个 `StageNpcModifier` 实例中组装属性修正和持续行为，按现有 API 导出流程提供 Lua 入口。用镇元印样本验证组装期间不写角色属性、不额外发放独立状态，`CardDefine` 与卡牌 JSON 结构保持不变。
- [x] 1.3 光环与普通状态共用 `StatModifiers`，固定加减使用 Flat。验证基础抽灵 3、灵修 +100% 时计划抽灵 6，基础减一得 4，撤销后恢复 6。
- [x] 1.4 核对 `Stats.Get`、`GetStat`、`GetReadOnly` 和派生公式均计入已挂载的属性光环。验证 MP 上限有 +100% 时依次加储灵戒、感气环再撤储灵戒得到 60 → 70 → 76 → 66。只读查询不改写缓存，世界属性不受影响。

## 2. 动态 Buff 及其来源

- [x] 2.1 接入卡牌 Lua 的 `CheckAura`、`BuildAura` 和框架按来源执行的 `RemoveAura`。通过 `StageNpcModifier.CreateDynamic` 动态创建，复用 `Tu_Changed.lua` 的攻击判定。验证镇元印只有一个实例，同时携带 `ManaDrawCost` Flat −1 与土系攻击 +1。连续两次土系攻击均生效，非土系攻击不变，无逐卡 Buff 配置和独立强化实例。
- [x] 2.2 在 `StageNpcModifierFunc` 按来源卡实例和实际目标挂载、更新与撤销，复用 `StatSource`。验证同一光环中的多项效果只挂一枚 Buff。两颗火灵珠与独立 +2 状态并存时，召回、重放及移除独立状态后火亲和依次为 18 → 15 → 18 → 16。
- [x] 2.3 分开维持型与独立状态的合层、到期、清除和消耗。验证维持 +1 与独立 +3 土系强化能合计 +4，普通清除与法宝失活各自只影响应处理的一份，挂撤不触发五行状态净化收益。
- [x] 2.4 接入 `StageBuffValue.From`、`ObserveBuff`、`RecordBuff`、`RecordLimits` 和客户端显示。对照基线、变化和回放验证镇元印共用一个图标与两项说明，失效无残留。同名来源可区分，重复刷新不新增记录。

## 3. 统一清算和必要的补充调用

- [x] 3.1 实现共用 `RefreshAuras()`，按在场资格、实际目标和 Condition 比较已挂实例。验证未满足时没有实例，满足时挂一次，持续满足时只更新变化的 Scale，失效时整枚撤销。两次清算之间的属性读取不触发重建。
- [x] 3.2 在 `Stage.FlushChanges` 与 `CombatStage.FlushCombatChanges` 的全员场地变更之后、资源截断或败退判定之前调用同一刷新函数。核对无扫描 Tick、同 Tick 多个扫描批次和败退后续清算。`PracticeStage` 沿用基类，在已有 SP 检查前取得新上限。
- [x] 3.3 对齐 `Stage.Start`、`StageNpc.Start` 与 `InitData`。在 `BasicCombatCardTests` 验证全员常驻上限先于资源补满，开场 MP 38/38，初始零值不误触发低蓝效果，入场和开战动作各执行一次。
- [x] 3.4 核对 `TryDeploy`、`TryRecall`、`EndCardPresence`、法宝阶段变化及 `AssignTargets` 与清算的先后。只在下一次清算来不及提供新结果时补调 `RefreshAuras()`。验证召回储灵戒后 33/33、再部署 33/38，候补无贡献，法宝两次续期不重挂，失活后无状态，锁印换敌及败退依次为 7/10 → 10/7 → 10/10。
- [x] 3.5 在 `DoManaDraw` 的 `OnBaseManaDraw` 与读取 `ManaDrawCost` 之间补调一次光环刷新。验证 12/30 回到 17/30 后本次抽 6，扣费降至 11/30 后下次刷新恢复镇元印，已抽数量保持。另验 16/30 → 16/35 只改变上限即可切换两项效果。
- [x] 3.6 更新 `Scripts/Game/Domain/Stage/README.md`，列明统一清算、必要的补调用和战后清理。核对调用点没有逐卡 Tick、资源或层数订阅、自动依赖追踪、读取时刷新，也没有从光环刷新递归发起清算。

## 4. TCA 素材与独立 Lua 制卡

- [x] 4.1 对齐 `Aura_Base_Stat.json`、`Aura_Ling_Affinity.json` 的素材说明与 Lua 模板，保留条件、选区、数量来源、符号和 All。用 `TcaAlignmentTests` 验证自身、对手、全五行与单系叠加，游离火灵元 4 → 2 在两次清算后贡献 +4 → +2。
- [x] 4.2 沿用 `TcaSampleStore.Adopt` 现有行为和独立 Lua 流程。用包含常驻属性、`SubPassive` 和出招的混合牌，验证采用不写额外光环字段，光环和主动效果各结算一次。装备攻击选区、冻结免疫、单次强化保留原时机。

## 5. 首批正式卡迁移

- [x] 5.1 保留 `BasicCombatCardTests.cs` 对逐卡有效 Lua 入口的检查。只调整直接依赖旧属性 Hook 的断言，验证纯属性牌经 Lua 组装后实际生成预期 Buff，缺失牌效仍能被识别。
- [x] 5.2 对照[迁移表](design.md#migration-plan)，迁移 `BasicItems.json`、`Item_Monster.json`、`BasicGongFa.json` 对应的 18 张卡在 `Data/Card/Lua` 下的属性牌效。核对五灵珠、五锁印、储灵戒、四环、兽血、兽肉与凡兽诀的目标、符号和固定加值。
- [x] 5.3 迁移离火和土德 5 张卡的 Lua 入口与 `LiHuoAffinity.lua`、`AffinityAura.lua`。验证熔金化火与火灵之体合计火亲和增量为 +100 → +70 → +50。火毒入体读取对手灼烧。己土、戊土各自仅生成一枚同名 Buff，土亲和各 +40。
- [x] 5.4 复查 23 张卡的运行入口及旧 `OnModifierStatX` 引用，确保每项贡献只有一个来源。保留厚德载物与承伤玉的逐段回归，3 层载德承受 3、9 点伤害时实扣依次为 0、3，最终剩 2 层，换位结果相同。

## 6. 紫府和战斗准备页

- [x] 6.1 用隔离输入与 `StatBlock.Snapshot()` 复用光环条件、缩放和组装。在 `BackpackModelTests.PlayerLoadout.cs` 覆盖反复试装、取消与保存。验证不启动战斗，原属性、缓存、卡牌份数、正式摆位、随机序列和一次性效果不受影响。
- [x] 6.2 让 `PlayerCardLoadout` 将 `draftCards`、`draftLayout` 与当前形态交给 `PlayerLoadoutView`。在 `PlayerLoadoutAttributes` 展示基础属性、资源上限、补灵与亲和的预计值、差额和来源。验证未保存 MP 上限 30 → 35 → 38，非法放置不改变结果，移至备战区后回退。
- [x] 6.3 将装配 SP 与预计战斗 SP 分列，沿用 `NpcBackpackValidation` 和现有保存入口。验证凝神环显示 10 与 11 时仍按 10 校验。镇元印未激活时显示实际抽灵 6，单列激活且低于半蓝时抽灵 4 和土系强化 +1，不展示已持有图标。
- [x] 6.4 调整 `CombatPreparation.ShowSide`、`RefreshPlayer` 和 `ExplorationView.Combat.cs` 返回路径，按已保存阵容同时刷新双方。验证保存锁火印后原对手火亲和 10 → 7，撤下保存后恢复 10，放弃草稿不影响准备页。

## 7. 跨系统验收

- [ ] 7.1 对照[战斗](specs/combat-status-effects/spec.md)、[制卡](specs/combat-tca-effect-composition/spec.md)及[试装](specs/player-card-loadout/spec.md)场景检查覆盖。取得运行授权后，从仓库根目录用 `dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj --` 分别接 `--basic-card-tests`、`--tca-tests`、`--backpack-tests`，记录实际结果与未覆盖项。
- [ ] 7.2 取得客户端验收授权后，在实际 1920×1080 依次完成试装、保存、准备、开战与回放。核对开战动作前的数值与预览一致，反复悬停不提前发盾、抽灵或消耗强化，战后重新打开紫府没有叠加残留。
