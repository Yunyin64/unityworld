# 由卡牌 Lua 组装光环，在统一清算时挂撤

## Context

镇元印在法宝激活且 MP 低于一半时，角色身上有一枚「镇元印」。这一枚同时提供持续土系强化 +1 和基础灵元抽取数 −1。失去资格后，图标、属性和强化同时消失。

旧卡通过 `OnModifierStatX` 在读取时追加数值，无法让抽灵 −1 参与灵修倍率。`StageNpcModifier` 已能携带 `StatModifiers` 与 `LuaHooks`，但 `AddModifierCore` 依赖正式定义并按普通状态规则合层。光环需要直接组装实例、保留来源并控制其存续。

## Goals / Non-Goals

**目标**

让单卡 Lua 复用通用 Condition、Scale 和 Action。由框架决定检查时机，卡牌判断是否满足和提供什么，生成的 Buff 承担属性及持续行为。战前试装复用同一条件与组装逻辑。

**范围外**

`CardDefine` 及卡牌 JSON 结构保持不变。无需另建逐卡 Buff 配置或 Buff 脚本。不新增 MP、HP、SP、层数、灵元等事件订阅，不追踪 Lua 读取依赖，也不在每个动作后或读属性时全场重算。保留单卡 Lua 制作方式、普通 Buff、装配资格、世界存档与结算规则。镇元印只作验收样本。

## Decisions

### 1. 由卡牌判断条件，由通用动作拼成一枚 Buff

沿用 `LuaMgr.LoadCardScript` 和 `StageCard.InitializeLuaCards` 的单卡入口。以下 `CheckAura`、`BuildAura`、`RemoveAura`、`RefreshAuras` 为拟新增的职责。卡牌提供条件和组装逻辑，框架负责刷新、登记和按来源撤销。没有光环的卡保持原流程。

```text
镇元印卡牌实例
  在场且法宝激活 + Condition「自身 MP 低于一半」
                 ↓ 满足时 BuildAura
  同一枚 StageNpcModifier「镇元印」
    ├─ StatModifiers   ManaDrawCost  Flat −1
    └─ ModifyContest   土系攻击 +1，持续有效
                 ↓ 失效时 RemoveAura
  撤销同一来源的属性、行为和图标
```

- 新增 TCA「指定资源低于一半」，参数沿用自身／对手、HP／MP／SP。复用 `StageBaseCondition.ReadStageResource` 的取值规则，用 `2 × 当前值 < 上限` 判断，SP 当前值为场上占用体量。无目标时不成立。条件由卡牌在刷新时判断，避免在单卡里手写 MP 比较或把条件附在每个 Modifier 上。
- 手写卡在 `BuildAura` 内用 `CreateAuraModifier(ctx)` 创建实例，通过 `AddModifierStat`、`AddModifierEffect` 追加属性与持续行为，再用 `ApplyAuraModifier(ctx, domain, modifier)` 指定受益者并提交。未提交的实例不参与结算。C# 收集各次提交，等本次组装结束后统一挂撤。试装只在属性副本上应用修正，普通状态保留按定义创建的入口。
- TCA 的 `AddAuraStat`、`AddAuraEffect` 在 `Data/LuaScripts/TcaAura.lua` 内共用 `GetOrCreateAuraModifier`。同一次组装中相同目标的素材写入同一个实例，只提交一次。自动合并由 Lua 负责，不影响手写卡向同一角色显式提交多枚状态。
- `Tu_Changed.lua` 已有土系攻击判定。将可复用的判定和加值供普通强化与动态 Buff 共用，动态实例按传入的 +1 执行。组合后的 `ModifyContest` 归镇元印所有，不能要求 `InitializeLuaModifier` 用动态名称查找专属脚本，也不能让强化数值成为整枚 Buff 的公共层数倍率。
- 用**来源卡实例、实际受益角色和对该角色的提交顺序**识别已挂光环。己土之精的全五行 +10 与单系 +30 在 Lua 中合为一枚 Buff。手写卡向同一目标分两次提交时，每枚状态各有自己的 `StatSource`。刷新时更新对应的在场实例，失效时只撤对应贡献。

### 2. 把刷新放入现有清算流程

`Stage.Tick` 在 `OnTick` 后调用 `FlushChanges()`。`StageScan.FinishBatch` 在扫描批次结算后、存在轮末事件时和换轮处理后还会调用它。一个运行中的自然 Tick 至少检查一次，同一 Tick 内可检查多次。无需在 Tick 中再加一轮扫描，也不能按 Tick 编号跳过后续清算。

| 现有路径 | 共用的 `RefreshAuras()` 放置点 |
| --- | --- |
| `Stage.FlushChanges` | 全员 `DealFieldChange` 之后、`ClampResources` 之前。`PracticeStage` 已调用基类，沿用其后的 SP 检查 |
| `CombatStage.FlushChanges` | 该覆盖转入 `FlushCombatChanges`，没有调用基类。在其每轮全员 `DealFieldChange` 后、`CheckDefeated` 前接入，覆盖开场直接调用和败退后的后续清算。不要在外层再调一次 |

一次刷新先核对来源和实际目标，再计算条件和缩放。先应用影响上限的常驻贡献，再用更新后的上限和有效资源量判断比例。收集变更再提交，避免遍历中修改集合或用临时上限截断资源。对失效来源按已挂实例清理，即使原卡已经不在场，也能撤掉留在对手身上的 Buff。

| 刷新时的资格及条件 | 已有该来源 Buff | 处理 |
| --- | --- | --- |
| 不满足 | 否 | 无操作 |
| 满足 | 否 | `BuildAura` 构建、挂载并记录一次 |
| 满足 | 是 | 数值相同则保留。Scale 变化只更新变化的项，保留实例和观察编号 |
| 不满足 | 是 | `RemoveAura` 整枚移除，撤销全部贡献 |

目标变更先撤旧再挂新。续期不重复激活。普通状态的合层、消耗、清除、轮次到期和五行状态统计不处理来源维持的光环。战斗结束清理所有局内实例。普通心火、载德和出血继续按自身规则结算。

**何时补调用**

默认等下一次统一清算。只有现有清算点之前已经需要使用新结果，才在该流程明确补调同一个 `RefreshAuras()`。不从光环刷新反向调用完整的 `FlushChanges()`，以免重复结算伤害或败退。

| 已有时序 | 需要保证的结果 |
| --- | --- |
| `Stage.Start` 早于第一次常规清算 | 将全员在场卡就绪与 `StageNpc.InitData` 补满分开。常驻上限先参与补满，资源条件在资源初始化后再判断。比较时点在入场动作与开战动作之前 |
| 手动部署、召回可直接执行 `ClampResources`，换敌可能发生在清算之后 | 若本次流程已要读取新上限或向新对手结算，先让已完成的阵容或目标变更生效。批量变更在批次完成后一并刷新，避免每个格子触发一次 |
| `DoManaDraw` 在 `OnBaseManaDraw` 后立即读取 `ManaDrawCost` | 在这两步之间补调光环刷新。12/30 回到 17/30 后本次按 6 枚计划，实付降至 11/30 时留到下一次刷新重新挂载，不改写本次计划 |

两次刷新之间沿用上次结果。普通支付、回复、层数或游离灵元变化都无需单独通知光环。已经锁定的拼点与抽取量不追溯。

### 3. 光环和普通状态共用属性修正

养血环和淬体术各增加 1 点气血。基础气血为 10 时，两项生效后为 12，召回养血环后剩 11。它们都使用 `Flat`，只按各自的来源撤销。

所有属性条目都写入 `StageNpcModifier.StatModifiers`，沿用 `StatBlock.AddModifier`、`RemoveModifiersBySource` 和现有公式。固定加值先于百分比。局内 `Stats.Get`、`GetStat`、`GetReadOnly` 和派生属性均计入已挂载的光环。试装使用隔离副本，世界角色保持原值。未迁移的按次查询仍走已有 Hook。

镇元印使灵修的计划抽取数从 6 变成 `(3 − 1) × 2 = 4`。在 MP 上限有 +100% 的验收用例中，气感 10，感气环与储灵戒合计得到 `((10 + 1) × 3 + 5) × 2 = 76`。

### 4. 保持独立 Lua 制卡与已有结算时机

`TcaSampleStore.Adopt` 保留现行写入规则。样本继续保留结构化效果、参数和评分，牌效由独立 Lua 制卡流程提供。更新 `Aura_Base_Stat.json`、`Aura_Ling_Affinity.json` 等相关素材的说明与模板，使自身属性、指定亲和、All、条件与缩放可拼入同一动态 Buff。目标、数量来源、选区和正负号沿用原段。灵珠与锁印的 ±3 留在正式 Lua，不扩充随机抽选参数。

复用 `AffinityAura.lua`、`LiHuoAffinity.lua` 改造已有卡，保留每张卡的脚本入口。火灵之体按自身心火、火毒入体按对手灼烧更新。按背包元素数量缩放时只计游离灵元。混合卡保留 `SubPassive`、主动出招与其他 Hook。厚德载物、承伤玉仍按伤害段结算，装备选区与冻结免疫维持原规则。

### 5. 试装复用组装逻辑，回放只读记录

试装在 `StatBlock.Snapshot()` 与当前草稿或已保存阵容构成的隔离输入上调用同一光环条件、缩放和组装逻辑。光环所需的只读数据由本次输入提供，不依赖正式 `StageCard` 的可变环境。预览只生成临时修正与说明，不启动战斗、不走 `PreStart` 或事件派发，也不执行攻击、支付或消费 Hook。悬停只读已生成结果。

- 紫府由 `PlayerCardLoadout` 传入 `draftCards`、`draftLayout` 与当前卡形态。`PlayerLoadoutView`、`PlayerLoadoutAttributes` 显示世界值、预计值和来源明细。储灵戒直接 +5，感气环经气感 +1 带来 MP +3。复杂叠加展示实际总差额及修正位置。装配容量继续读世界 SP，战斗 SP 独立标识。
- `CombatPreparation` 使用双方已保存的出战阵容。由紫府返回后保留本次对手，同时刷新两边。无对手或未激活时仅说明条件。镇元印的条件示例在副本上单独计算，不计入当前合计。
- 战斗内沿用 `ObserveBuff`、`RecordBuff` 和 `RecordLimits`。基线与变化记录都要携带足以还原来源、图标及当时效果的值，回放无需按动态 ID 查全局定义或重跑脚本。只在实际变化时产生记录。

## Risks / Trade-offs

- 清算前状态发生变化 → 在普通动作间允许延迟到下一次刷新。需在清算前读取结果的流程按上表补调，避免把所有资源变化都变成一次刷新。
- 同一时步多次清算 → 按来源比较现有值。变化时再更新，无变化不新建实例、不新增图标或回放记录。
- 旧属性 Hook 和动态修正重复 → 同批替换对应 Lua 回调。归档时与 `add-basic-combat-cards-and-auras` 的读属性规则核对，保留未迁移的按次查询。

## Migration Plan

1. 接入通用 Condition、组装 Action、来源管理、统一刷新与只读试算，保留现有 Lua 加载和正式卡采用流程。
2. 对照下表迁移 23 张卡的 Lua 牌效。固定属性加减统一使用 `Flat`，原卡 ID、定义字段、标注数值和其他效果保持不变。

| 对照用的 `Data/Card` 定义文件 | 数量 | 对照内容 |
| --- | ---: | --- |
| `BasicItems.json` | 15 | 五灵珠自身对应亲和 +3，五锁印当前对手对应亲和 −3，储灵戒 MP 上限 +5，养血、感气、凝神、结缘四环各自属性 +1 |
| `Item_Monster.json`、`BasicGongFa.json` | 3 | 兽血气感 +1、兽肉与凡兽诀气血各 +1 |
| `LiHuo.json` | 3 | 熔金化火火 +50 金 −30，火灵之体按自身心火每层给自身火亲和 +10，火毒入体按对手灼烧每层给对手火亲和 +10 |
| `TuDe.json` | 2 | 己土之精全五行 +10、土额外 +30，戊土之精全五行 −10、土额外 +50 |

3. 核对制卡样本、正式卡、状态栏、回放与两处预览。发布或回退时将通用能力、素材和配套 Lua 一并处理，避免两套效果同时生效。局内与试装实例均不写入存档。
