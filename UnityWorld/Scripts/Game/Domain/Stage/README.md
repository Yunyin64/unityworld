# Stage 与玩法分层

世界保存人物和持有卡。进入一场活动时，每名参与者只创建一个 `StageNpc`，每张选中的牌只创建一个 `StageCard`。两者都沿用世界实例 Id，局内属性、占格、蓄灵和消耗各自独立。它们都已封闭继承。

```text
Object                        Stage                        玩法
Npc ──── 复制属性与装备 ────→ StageNpc ── 持有 ──→ StageBackpack
Card ─── 复制选中卡与属性 ──→ StageCard ── 上场或候补 ────┘

                              Stage
                                ├── CombatStage      目标、拼点、伤害、胜负
                                └── PracticeStage    单人或多人，按时长收功
```

## 从哪里读代码

| 想改的规则 | 文件 |
|---|---|
| 参与者怎样建立副本、怎样开场和结束 | [Stage.cs](Stage.cs) 和 [StageData.cs](StageData.cs) |
| 同一 Tick 内哪些背包先扫、什么时候换轮 | [StageScan.cs](StageScan.cs) |
| 排行、排列、扩圈、清尘、分灵、末格 | [StageBackpackScan.cs](StageBackpack/StageBackpackScan.cs) |
| 卡牌怎样支付、发动、等待和生效 | [StageCardScan.cs](StageCard/StageCardScan.cs) 和 [StageCard.cs](StageCard/StageCard.cs) |
| 事件排队、重入和监听顺序 | [StageEvents.cs](StageEvents.cs) |
| 消耗、普通伤口和生成灵元数 | [StageNpcSettlement.cs](StageNpc/StageNpcSettlement.cs) 和 [StageSettlement.cs](StageSettlement.cs) |
| 敌我关系、待发槽和伤害队列 | [CombatantData.cs](../Combat/CombatStage/CombatantData.cs) |
| 同批拼点、射击、后招和败退 | [CombatStageScan.cs](../Combat/CombatStage/CombatStageScan.cs) |
| 战斗结束和写回 | [CombatStage.cs](../Combat/CombatStage/CombatStage.cs) 和 [CombatMgr.cs](../Combat/CombatMgr.cs) |
| 闭关运转与现行按周修炼 | [PracticeStage.cs](../Practice/PracticeStage.cs) 和 [CultivationMgr.cs](../Practice/CultivationMgr.cs) |

## 一批怎样结算

每个背包独立积累扫描进度。所有角色先按 Tick 开始时的速度推进，再执行本 Tick 的回调。同刻到点的背包各扫一批，统一处理玩法交互和场上变化，只有扫完最后一批的背包换轮。最后再处理多出来的充能。

例如一批消耗 10 点，甲有 25 点，乙有 10 点。甲乙各扫一批，战斗在这里处理交手。双方仍可继续时，甲再扫一批，剩余 5 点。闭关沿用相同顺序，单人也可以运行至指定时长。

战斗数据由每个 `CombatStage` 按角色 Id 持有。`Combat` 下的 `partial class StageNpc` 和 `partial class StageCard` 给同一份实例提供操作入口。新增一类玩法时，先考虑怎样组织一场活动、怎样读取结算结果。

## 手动验收

在已经启动世界、已完成合法装配的地方，用同一个世界角色 `npc` 发起两次独立运转。以下 480 Tick 仅为示例，时长由调用方传入。

```csharp
var stage = new PracticeStage();
var ready = stage.Init(12345, npc, 480);
if (!ready.Success) throw new InvalidOperationException(string.Join("、", ready.Issues));
var summary = stage.Run().Single();
```

- 单人运行至 `CurrentTick == 480`，`summary.NpcId` 对应原角色。只抽灵时生成量为零，实际生成并落格时才增加。无目标攻击保留自身出招事件，不制造命中和伤害。
- 两次各用一个新场景。第一场的消耗、伤口和局内蓄灵不会被第二场继承。改用多名不同的修士时，传入角色集合，结果按角色 Id 排序。
- 逐步观察时，在初始化成功后按 `PreStart() → Start() → Tick()` 推进至 `IsFinished`，用 `GetSettlements()` 读取结果，最后在 `finally` 调用 `Cleanup()`。连续运行的 `Run()` 已经处理清理。
- 正式战斗通过 `CombatMgr.RunCombat` 交付结果。单独运行 `CombatStage` 或 `PracticeStage` 只生成局内结算。现有世界周仍由 `CultivationMgr.SettleWeek` 处理，闭关计分和世界进度写回尚未接入这一入口。

从仓库根目录可分别运行现有专项用例。

```powershell
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --backpack-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --backpack-timing-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --tca-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --basic-card-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --cultivation-reward-tests
```
