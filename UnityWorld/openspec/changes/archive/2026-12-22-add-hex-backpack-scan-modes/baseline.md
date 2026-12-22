# 六边形背包改动前的核对记录

[任务 1.1–1.3](tasks.md) · [设计依据](design.md#data-check) · [扫描顺序图](figures/scan-modes.svg)

2026-12-21，代码基于 `11f37679885d872d55d4f18bba58ca0c662cadd1`。取工作区源数据，包含作者已改的 [Shape/Basic.json](../../../../Data/Shape/Basic.json)。保留原来的功法、卡、脚本和模板，不给缺失 ID 补值。下文路径以 `UnityWorld/` 为起点。

## 1.1 源表交叉核对

分别读取 [功法](../../../../Data/Practice/GongFa/)、[卡](../../../../Data/Card/) 和 [NPC](../../../../Data/Npc/) 目录顶层的 `*.json`。按 ID 精确配对，功法卡须带 `GongFa` 关键词。单卡脚本只核对 [Data/Card/Lua](../../../../Data/Card/Lua/) 中的 `<ID>.lua` 和文件长度。未加载 `TodoGongFa.json.txt`。

| 检查项 | 结果 |
| --- | --- |
| 定义与卡 | 35 份功法定义，196 张卡，其中 33 张功法卡。三张表内部均无重复 ID。15 对匹配，20 份缺卡，18 张缺功法定义。没有同 ID 普通卡冒充功法卡 |
| NPC | 3 个模板共 20 条摆放，全部能找到卡。主功法 ID、首条摆放的 Key、初始功法的 DefineId 和 PlacementIndex 均相符。三者都在查功法定义时受阻 |
| 修炼奖励 | 155 个 Card 奖励节点引用的 55 个卡 ID 均存在。下表五行文件中的 100 个节点都指向 `card_ling_lun_zhuan_huo_sheng_tu`，这里只核对引用 |
| 可配对范围 | [LingBase.json](../../../../Data/Practice/GongFa/LingBase.json) 与 [GongFaBaseLing.json](../../../../Data/Card/GongFaBaseLing.json) 12 对，[NewGongFa.json](../../../../Data/Practice/GongFa/NewGongFa.json) 与 [NewCard.json](../../../../Data/Card/NewCard.json) 2 对，[木桩定义](../../../../Data/Practice/GongFa/TrainingDummy.json) 与 [木桩卡](../../../../Data/Card/TrainingDummy.json) 1 对。15 对均无同名单卡 Lua。未据此判断关键词效果 |

### 已知的 3 个模板阻塞

这 3 个 ID 已含在下方的 18 张卡中。[NpcMgr](../../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs#L125) 装配时先查主功法定义。下表列出每个模板在源文件中的三处引用，按主功法、摆放、初始功法排列。实际测试先停在哪一步另见 1.2。

| 模板与引用行 | 缺少的功法定义 ID | 已有卡 | 同名单卡脚本 |
| --- | --- | --- | --- |
| [Test.json](../../../../Data/Npc/Test.json#L43) · `test_npc_a` · 43 / 50 / 122 | `wu_stone_body` | [GongFaBase.json 第 21 行](../../../../Data/Card/GongFaBase.json#L21) | [有，0 字节](../../../../Data/Card/Lua/wu_stone_body.lua) |
| [Test.json](../../../../Data/Npc/Test.json#L181) · `test_npc_b` · 181 / 188 / 177 | `huo_fa` | [GongFaBase.json 第 126 行](../../../../Data/Card/GongFaBase.json#L126) | [有，0 字节](../../../../Data/Card/Lua/huo_fa.lua) |
| [Monster.json](../../../../Data/Npc/Monster.json#L30) · `monster_wolf_0` · 30 / 33 / 24 | `jin_fa` | [GongFaBase.json 第 75 行](../../../../Data/Card/GongFaBase.json#L75) | [有，0 字节](../../../../Data/Card/Lua/jin_fa.lua) |

### 缺失清单

每行的脚本状态适用于该行所有 ID。除上表三项外，其余未配对 ID 均未出现在这三个 NPC 模板中。

| 缺少什么 | 已有记录所在文件 | ID | 同名单卡脚本 |
| --- | --- | --- | --- |
| 功法定义 | [GongFaBase.json](../../../../Data/Card/GongFaBase.json) | `ling_golden_blade`、`wu_stone_body`、`ling_flame_heart`、`hun_frost_mind`、`jin_fa`、`mu_fa`、`shui_fa`、`huo_fa`、`tu_fa`、`hun_yuan_gong`、`qing_ling_jue`、`tan_ling_shu`、`gu_yuan_gong` | 13 个均有，全部 0 字节 |
| 功法定义 | [GongFaBaseLing.json](../../../../Data/Card/GongFaBaseLing.json) | `Ling_TuNa`、`Ling_JuLing`、`Ling_GanLing`、`Ling_DiChen`、`Ling_PoYuan` | 无 |
| 卡 | [LingHuo.json](../../../../Data/Practice/GongFa/LingHuo.json) | `Ling_YanGong`、`Ling_HuoYu`、`Ling_HuoYuan`、`Ling_HuoSha` | 无 |
| 卡 | [LingJin.json](../../../../Data/Practice/GongFa/LingJin.json) | `Ling_FengRui`、`Ling_JinGang`、`Ling_JinYuan`、`Ling_JinSha` | 无 |
| 卡 | [LingMu.json](../../../../Data/Practice/GongFa/LingMu.json) | `Ling_ShengFa`、`Ling_QingMu`、`Ling_MuYuan`、`Ling_MuLing` | 无 |
| 卡 | [LingShui.json](../../../../Data/Practice/GongFa/LingShui.json) | `Ling_LiuBian`、`Ling_ShuiYu`、`Ling_ShuiYuan`、`Ling_ShuiLing` | 无 |
| 卡 | [LingTu.json](../../../../Data/Practice/GongFa/LingTu.json) | `Ling_HouZhong`、`Ling_DiZai`、`Ling_TuYuan`、`Ling_TuLing` | 无 |

### 与提案时相比

功法、卡、模板之间没有新增缺失。另查 196 张卡的形状引用时发现 1 处变化。形状库现有 8 项，[BackpackTest.json 第 5 行](../../../../Data/Card/BackpackTest.json#L5) 的 `bp_charge` 引用已移除的 `Vertical3`，其[单卡 Lua](../../../../Data/Card/Lua/bp_charge.lua) 存在，94 字节。[TCA 预算测试](../../../../Scripts/Tests/TcaAlignmentTests.Budget.cs#L75) 仍直接引用此形状。三套模板都未摆放这张卡。这个问题在本次新增测试样本前已存在。

## 1.2 五组控制台基线

在加入 1.3 样本之前，使用 .NET SDK 9.0.201、运行时 8.0.14，Debug 构建成功（0 错误，8 警告）。[控制台入口](../../../../Program.cs#L118) 以种子 12345 初始化。五组分别用新进程，单次只传一个参数。首个未处理异常会终止该组。下表失败组的退出码均为 `0xE0434352`，通过组为 0。

| 参数 | 已执行及首个失败点 | 没有覆盖到的部分 |
| --- | --- | --- |
| `--backpack-model-tests` | 6 项通过。无主功法拒绝、两种尺寸、阻止移动/备战/卸下主卡。[Layouts](../../../../Scripts/Tests/BackpackModelTests.cs) 首次放入 `bp_charge` 时，[GetShape](../../../../Scripts/Game/Data/Defines/CardDefine.cs#L41) 抛出「卡 bp_charge 引用了不存在的形状 Vertical3。」 | 三格 SP 断言及其后的摆放、旋转、战斗副本和 Lua 用例 |
| `--backpack-tests` | 模型组同样通过 6 项并在同一处中断。[串行入口](../../../../Program.cs#L149) 尚未调用战斗组 | `BackpackCombatTests.Run` 和它末尾的 `CombatManaRuleTests.Run` 均未进入 |
| `--backpack-timing-tests` | **通过**，`BACKPACK_TIMING_TESTS_OK assertions=75`。时钟、清尘、多行推进、效果边界、同时轮末、装备招式、败退停止均执行完毕 | 这些结果只覆盖现行扫描规则 |
| `--template-tests` | 4 项通过，涵盖装备标记、克隆隔离、两次坐标换算。[CoordinatesAndShapes 第 189 行](../../../../Scripts/Tests/TemplateBackpackTests.cs#L189) 第一次装配内存模板 `template-contract` 时，[NpcMgr 第 126 行](../../../../Scripts/Game/Domain/Object/Npc/NpcMgr.cs#L126) 抛出「不存在功法 jin_fa。」 | 此后横条摆放、正式模板、道途、武修、本命物、修炼奖励均未运行。1.1 中三个模板的错误由源表查出，不能称为本组逐个实测失败 |
| `--tca-tests` | 部署/候补复用战斗组计数 31，TCA 自身通过 1514 个 Check，已出现 `TCA_COMPOSITION_OK`。[VerifyBudget 第 75 行](../../../../Scripts/Tests/TcaAlignmentTests.Budget.cs#L75)「三格同分，扩展格不计入」失败。三格形状实际为 `3`、`L3`，列表断言还要求 `Vertical3`，后续分数条件被短路 | 剩余预算、射击调度、方位和后续组均未执行 |

**计数口径**　五组结果取原始进程输出和异常栈。另用同一程序集的入口复核各组已有静态计数器，未在测试中插入计数逻辑。模型组的 6 项包含 3 次预期拒绝。TCA 自身只在 Check 成功后累加，局部 Reject 不计入。

**数据一致性**　[WorldMgr](../../../../Scripts/Game/World/WorldMgr.cs#L96) 默认读取程序所在目录的 Data。逐文件比对源目录与构建目录的 456 份 JSON/Lua，五组运行前后内容相同。按相对 Data 的路径（正斜杠、区分大小写）升序，每行拼接路径、一个空格、文件 SHA-256 小写十六进制和 LF，整体 UTF-8 的 SHA-256 为 `11988501e07844a23a0b99d4d7772c7281df7103deef5ded77a62357c820289f`。

复查时从 `UnityWorld/` 运行，输出到空目录。每次把最后一项换成上表的一个参数。

```powershell
dotnet build Console/UnityWorld.Console.csproj --output Console/bin/hex-baseline
dotnet Console/bin/hex-baseline/UnityWorld.Console.dll --backpack-model-tests
```

## 1.3 扫描样本

[RegisterGongFa](../../../../Scripts/Tests/BackpackModelTests.cs#L43) 允许指定测试形状。[ScanFixtures](../../../../Scripts/Tests/BackpackTimingTests.cs#L59) 在内存中准备功法、卡、形状与布局，沿用世界管理器。没有引用正式功法、NPC 模板、`bp_charge` 或 `Vertical3`。预期坐标直接按图逐批列出，不调用扫描排序器。

| 样本 | 手写预期 |
| --- | --- |
| 5×5 单格，圆心 (2,2) | 逐行 5 批、逐列 5 批，扩圈 1 / 6 / 12 / 6 格 |
| 5×5 横三格，中格为圆心 | 3 / 4 / 12 / 6 格，两端不重复扫 |
| 5×5 七格，包含完整第一圈 | 7 / 12 / 6 格。首批检查起点 (1,1) 与本体集合，未规定圆心在首批中的次序 |
| 6×4 非方盘 | 逐行 4 批各 6 格，逐列 6 批各 4 格 |
| 5×5 向上扩一行 | 原点 (0,1)，圆心 (2,3)。顶行仅 (2,0)、(3,0) 有效，合计 27 格，扩圈 1 / 6 / 12 / 8 格 |

新增后控制台编译通过，单独调用样本检查通过 14 项，核对固定格、有效格覆盖、每批起点与上扩位置。未重跑五组或启动战斗。实际扫描器及逐格顺序比对属于任务 4.1–4.2。
