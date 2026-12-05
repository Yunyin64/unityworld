# CardTip 动态数值验证

在「测试武修」的隔离战例里，用同一张 `card_form_zhan` 验证能否安全展示发动前的装备攻击力，以及它和实际拼点、伤害的区别。所有数值改动都发生在测试实例，正式 CardTip 使用配置效果文案。

## 真实战斗结果

| 观察时点 | 取得的值 | 核对结果 |
| --- | --- | --- |
| 第一次出手前 | 绑定武器攻击力 8 | 实际斩击拼点为 8。 |
| 用限时装备修正给同一武器加 4 | 战斗装备快照为 12 | 已进待发槽的拼点保留 8。 |
| 持有「单次斩击强化 +3」后再次发动 | 装备读数为 12，实际拼点为 15 | 强化在新拼点构造时匹配并消费。 |
| 改用持续斩击强化 +2 后再发动 | 实际拼点为 14 | 持续强化仍在。 |
| 拼点 15 的斩击直击有 2 点斩击抗性的目标 | 扣除 13 气血 | 入伤修正发生在伤害阶段。 |

反复读取装备与值快照，Tick、已记录事件、招式属性缓存及 Buff 层数和时长保持相等。用同一战斗种子跑一场不取样的对照，两场在相同阶段抽取的后续随机序列一致。Godot 的单卡验证入口消费同一实例两次复制的快照，鼠标静止时效果中的 8 更新到 12。 [战斗验证](../../../../tools/client-observer/PresentationCoreChecks.cs) · [界面验证](../../../../scripts/client/ui/ObserverDetailFixture.cs)

## 后续设施

- **取到正确的值**。现有 `GetEquipData()` 能按招式绑定读取已包含装备属性修正的战斗装备副本。当前客户端逐卡快照只包含在场卡牌，父装备可能在候补或未占格。通用正文需要由战斗侧按绑定实例显式投影可读值，避免界面依赖父装备恰好出现在背包上。
- **说清值对应的结算阶段**。属性、出手入槽和实际伤害各有不同的输入。需要为数值位声明阶段和参数来源。战斗已经记录的拼点和伤害可以按动作显示。要在出手前预估单次 Buff、目标和伤害，需要能隔离上下文、随机数、事件副作用与消费行为的求值入口，再以真实结算作对照。

## 复现

在仓库根目录运行核心验证，检查 `CARD_TIP_NUMBER_PROBE_OK` 与 `PRESENTATION_CORE_OK`。

```powershell
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --check-presentation-core
```

打开 Godot 战斗观察器场景，传入以下用户参数。检查 `CARD_TIP_NUMBER_VIEW_OK` 和输出目录中的 `detail-number-probe.png`。

```text
--battle-observer --observer-presentation-fixture=<绝对输出目录> --observer-card-tip-only --observer-card-tip-number-probe
```
