# 只读属性投影

`StatBlock.GetReadOnly(string statId, float defaultValue = 0f)` 是本次观察器新增的属性读取入口。它返回 `float`；上限投影按现有 NPC getter 的顺序，在读取完成（含定义夹紧）之后使用 `(int)` 截断。UI 只消费提交后的整数快照。

## 读取白名单

| 用途 | 允许调用 | 约束 |
| --- | --- | --- |
| 当前气血上限 | `npc.Stats.GetReadOnly("HpMax", float.NaN)` | 只在采集 Tick 快照时读取，检查结果有限 |
| 当前灵力上限 | `npc.Stats.GetReadOnly("MpMax", float.NaN)` | 同上 |
| 当前空间上限 | `npc.Stats.GetReadOnly("SpMax", float.NaN)` | 同上；不能替换成背包格数 |
| UI 刷新、悬停、动画 | 已提交的值快照 | 不再次调用核心属性接口 |

`NaN` 后备值让采集层区分缺失定义与真正零上限；异常继续交给观察器诊断边界。不要在 UI 兜底成零或初始参考值。已存在定义、没有条目的情况，仍按既有 `Get` 返回定义默认值，不自行推导公式。

面板只消费已经提交的值。不要用 `StageNpc.GetStat()` 额外运行光环，也不要通过复制整个属性块重算展示数据。

## 保留的核心语义

- 条目缺失时沿用定义的缺省值。公式按依赖读取实际值，属性块的版本变化会使已缓存的公式重新求值。只读查询不改脏标志、修正集合、公式版本或最终缓存。
- 公式每次使用独立的 NCalc 表达式。普通求值与只读查询共用 `StatEntry.Evaluate`，依次考虑基础值、加算、百分比、累加、覆盖、修正夹紧和定义边界。
- 玩法读取 `GetModified` 保存当次光环贡献。只读投影沿用已求出的贡献，不再运行 Lua。装备和弹药上限如果需要额外运行动态钩子，显示值留空。有效上限为 0 时保留 0。

## 验证

入口为 `Xianxia.Client.Battle.StatProjectionChecks.Run(string dataRoot)`。`dataRoot` 是包含 `Data` 的核心项目目录。宿主应在独立新进程中调用，然后退出；入口自行初始化和结束 `WorldMgr`，不得与已运行战斗共用世界。

当前 `--verify-stat-projection` 通过相同操作序列分别构造观察状态与正常查询状态。覆盖公式参数隔离、依赖失效、上限降低、真实零值、缺失定义、未定义参数、修正顺序和重复读取。额外用 `--check-presentation-core` 检查储灵戒进退场、上限截断、脚本执行次数和装备到期。

## 历史记录

2026-10-31 独立临时宿主验证通过：`STAT_PROJECTION_OK scenarios=26 assertions=11560 repeatedReads=2048 sourceState=unchanged sharedParameters=unchanged`。原状态审计仅使用只读反射，没有反射写入。构建与运行记录保存在 `.local-verification/stat-projection/`。

这组验证证明属性层等价性与隔离；连续战斗、观察开关及多 Tick 对照由整体 V1 验证承担，不能用这些属性单测代替。
