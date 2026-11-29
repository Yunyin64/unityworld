# 软尘的战斗 Trigger

## ADDED Requirements

### Requirement: 成功落尘后广播一次

后端 SHALL 将 `OnManaDustCreated`（灵元落尘时）公开登记为 TCA Trigger。每枚格上灵元经扫描实际充入卡牌并使原格落尘后，该次转移 SHALL 先通知既有充入事件，再广播一次落尘事件。`Caster` 为背包主人，`SourceCard` 为接收卡，`ChargedElement` 为被吸收的五行，`CellX`、`CellY` 为从 0 开始的源格列、行。以上数据取自本次提交。

#### Scenario: 卡牌收到格上的火灵

- **WHEN** 无界面战斗中，本方扫描将第 3 列、第 2 行的一枚火灵实际转入卡牌
- **THEN** 先提交蓄灵和源格软尘，再依次通知 `OnManaCharged` 与 `OnManaDustCreated`；落尘事件携带本方主人、接收卡、`Huo` 及坐标 (2, 1)，监听卡可以据此结算

#### Scenario: 灵元没有留下软尘

- **WHEN** 普通格上灵元未被接收、被回收、被减灵移除，或法宝直接得到一枚供能
- **THEN** 这些操作的落尘和清尘广播次数均为 0，直接供能仍正常通知 `OnManaCharged`

### Requirement: 实际清除软尘后广播一次

后端 SHALL 将 `OnManaDustCleared`（软尘清除时）公开登记为 TCA Trigger。在扫描或减灵实际移除一个尘格后，按该格广播一次。`Caster` 为背包主人，`CellX`、`CellY` 为从 0 开始的格坐标。清尘自身没有来源卡或五行。对空格的访问、轮次切换、战斗结束时释放背包以及客户端播放均不产生此事件。

#### Scenario: 多个尘格分别触发

- **WHEN** 同一行有两格软尘，扫描线依次经过它们，之后再次扫描已清空的两格
- **THEN** 第一遍按格子访问顺序广播两次，每次处理的坐标已无尘；第二遍广播 0 次

#### Scenario: 清尘监听触发额外补灵

- **WHEN** 唯一可能补灵的位置刚被清尘，`OnManaDustCleared` 的监听效果立即补入一枚灵元
- **THEN** 该格可以接收这枚灵元，本次访问不再分配它，也不会当场再次触发落尘；以后实际扫描吸收时才会落尘
