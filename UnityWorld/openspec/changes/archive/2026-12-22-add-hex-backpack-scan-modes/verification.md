# 六边背包联合验收

2026-12-22。在仓库根目录执行 [任务清单](tasks.md) 第八节的命令，OpenSpec 命令在 `UnityWorld/` 执行。对照 [改动前基线](baseline.md)。原始日志、逐帧数据和截图只存本机 `.local-verification/hex-joint-20261222/`。

## 8.1 构建和控制台

核心库和 Godot 客户端 Debug 构建均为 0 错误，各有 2 条 NCalcSync 5.12.0 的 NU1902 警告。控制台输出目录的 457 份 JSON、Lua 逐文件与源目录一致。

| 入口 | 基线 | 本轮结果 |
| --- | --- | --- |
| `--backpack-tests` | 模型第 6 项后遇到已移除的 Vertical3，战斗组未运行 | 通过。模型 193 项，战斗 222 项，灵元规则和候补召回样本通过 |
| `--backpack-timing-tests` | 75 项通过 | 153 项通过，包含三种扫法、跨批、轮界和退场 |
| `--template-tests` | 4 项后，内存模板 template-contract 缺 jin_fa | **失败**。仍在同一模板首次装配处中止。当前调用栈为 CoordinatesAndShapes → Assemble → ResolveTemplateSpace，抛出 NullReferenceException。后续项未运行 |
| `--tca-tests` | 1514 项后，预算断言依赖 Vertical3 | 通过。TCA 2817 项，预算抽取 72 次，组合与射击调度均执行 |

## 8.2 模板预检与同版本回放

模板编辑器完整检查 **失败**。先通过布局、TCA 预算 11 项、制卡与圆心 44 项，随后在 `TemplateEditorValidationChecks.Run` 的默认装配预检中断。该样本 `pure-validation-smoke` 也指定了 `jin_fa`。两条中止记录不能当作逐个 NPC 的检查结果。

另跑同一项目的 `--audit-backpack-content` 只读检查。6 份 NPC 中，陆青岚、顾长风、沈归云预检通过。以下三份各自失败。

| NPC 模板 | 缺失的主功法定义 |
| --- | --- |
| test_npc_a | wu_stone_body |
| test_npc_b | huo_fa |
| monster_wolf_0 | jin_fa |

全表审计共报 52 项，另含 18 张功法卡缺定义、20 份功法缺同名卡、11 张主动卡灵元需求未通过预检。当前加载的 35 份功法中，逐行 12、逐列 12、扩圈 11。保留原表，未用测试功法顶替。

`tools/client-observer/verify.ps1` **通过**。取正式案例 `row-ring`，数据指纹为 `7db774587620c4a89136be867c5741353118c73790c96984198a8fea06fc49eb`。两次独立单步基准均关事件观察。每 Tick 读 25 次、自动播放每 Tick 读 3 次、冻结输入新进程重开和额外关闭事件与表现的单步进程共六份轨迹逐字节相同。每份含 Tick 0–1480 共 1481 帧，世界时钟保持 0，陆青岚获胜。重开得到 771 个唯一事件和 696 条跟踪记录。错误指纹被拒，写入失败会停，故意改动 HP 能定位到第 2 行的 `participants[0].hp`。

## 8.3 三组实战与隔离样本

正式模板取 `Data/Npc/BackpackTrial.json`，行、列、圈分别为陆青岚、顾长风、沈归云。用 ClientObserver 的 `--mode=step --stop-tick=200`，世界和战斗种子均为 48031，上限 5000 Tick。前两组取 `assets/testing/battle_cases.json` 的 `row-column` 和 `row-ring`。第三组用顾长风替换 `row-ring` 的 TeamA，队伍顺序固定。每人的八张普通牌实占格相同，冻结牌的 0° 与 180° 占格相同。各自按真实功法和队伍顺序获得灵元，不能据此比较扫法强弱。

**逐 Tick 断言通过。** 三场共 603 帧、120 次角色批次结算。5×5 盘全程在场，无加速、减速或眩晕，每批 10 Tick。行、列每轮 5 批各 50 Tick，圈每轮 4 批共 40 Tick，四批格数依次为 1、6、12、6。每人到 Tick 200 都扫完 20 批，直扫完成 4 轮，扩圈完成 5 轮。扩圈被动本体占 5 批，余下 15 批可供普通牌竞争。Tick 200 已结算下一轮轮首。

下表取各自前两轮。首次主动按第 1 轮和第 2 轮列出。待发箭头表示进槽和取出 Tick，同 Tick 出入也列出。末格未发动按代码检查顺序计数，先计同批已用名额，再计灵元不足。依据格序、上一帧蓄灵、当批实际分配来源格和发动事件复算，96 次主动牌末格中 23 次提交、16 次同批额度已用、57 次缺灵。额度已用的 16 次中有 14 次本身已满灵。

| 对阵与角色 | 两轮首次主动 | 待发交接 | 额度已用 / 缺灵 |
| --- | --- | --- | --- |
| 行列 · 陆 | 30 木突刺、80 木突刺 | 木突刺 30→30、80→80 | 2 / 11 |
| 行列 · 顾 | 20 金锋斩、60 木突刺 | 金锋斩 20→30、木突刺 60→80、招架 100→100 | 3 / 9 |
| 行圈 · 陆 | 30 木突刺、80 木突刺 | 木突刺 30→30、80→80 | 2 / 11 |
| 行圈 · 沈 | 30 木突刺、60 金锋斩 | 木突刺 30→30、金锋斩 60→70、招架 70→80 | 3 / 8 |
| 列圈 · 顾 | 50 招架、60 木突刺 | 招架 50→50、木突刺 60→60、招架 100→100 | 3 / 10 |
| 列圈 · 沈 | 30 木突刺、60 金锋斩 | 木突刺 30→40、金锋斩 60→60、招架 70→80 | 3 / 8 |

例子是行圈第 70 Tick，沈的旧金锋斩先直击，招架接入待发，到第 80 Tick 才取出。列圈第 40 Tick，沈的木突刺被自己的轮末强制取出，顾尚未换轮。列圈第 50 Tick，顾的招架在本方轮末取出，防御溢出。

**每轮实际补灵 / 支付后 MP**。开场 MP 90，计划每次 6 枚，本组每枚消耗 1 MP。每列按各自轮首对齐。直扫从 Tick 0 起每 50 Tick 一次，扩圈每 40 Tick 一次。后期不足 6 枚均因可用空格不足，未耗尽 MP。

| 对阵与角色 | 开场 | 第 2 轮 | 第 3 轮 | 第 4 轮 | 第 5 轮 | 第 6 轮 |
| --- | --- | --- | --- | --- | --- | --- |
| 行列 · 陆 | 6/84 | 6/78 | 6/72 | 1/71 | 2/69 | 未到 |
| 行列 · 顾 | 6/84 | 6/78 | 6/72 | 6/66 | 4/62 | 未到 |
| 行圈 · 陆 | 6/84 | 6/78 | 6/72 | 1/71 | 0/71 | 未到 |
| 行圈 · 沈 | 6/84 | 6/78 | 6/72 | 5/67 | 4/63 | 2/61 |
| 列圈 · 顾 | 6/84 | 6/78 | 5/73 | 2/71 | 2/69 | 未到 |
| 列圈 · 沈 | 6/84 | 6/78 | 6/72 | 6/66 | 5/61 | 3/58 |

**独立验证设计图**。使用 BackpackModelTests 与真实 CombatScene，在内存标准盘 (2,2) 放主功法，A (1,2) 和 B (2,1) 各放一张满灵 bp_focus，战斗种子 6001。实测逐行为 B20、A30，逐列为 A20、B30。扩圈第一圈中 B 是全轮第 3 格，A 是第 7 格，B20 发动，A 留 1 份灵元。改 A 到 (0,2) 后为 B20、A30。未修改正式源表。

**扰动单测**。BackpackTimingTests 把越轮充能、眩晕、移牌、备战部署和退场分别隔离。一次越轮扫 6 批余 5，眩晕 2 Tick 时充能 25 点仍能扫 2 批余 5，剩余眩晕 1 Tick。移过已扫列的卡本轮不补发，移回全未扫格会更新末格。部署跨过已扫列要等下一轮。成员败退后同批结束，双方各剩 91 进度，没有再扫。表现记录另通过 17 项六边检查及播放器 40 个场景、189 项断言。

## 8.4 Godot 实窗

使用 Godot 4.7.2 Mono 的 Windows 窗口。按 PNG 头核实尺寸。每个尺寸的完整通过记录各有 7 张配装截图、17 张实战截图和 32 张构造值截图。自动输入经过 Godot GUI。原始文件在本机验收目录下，以下给出文件前缀和复现入口。

| 验收范围 | 实际结果 |
| --- | --- |
| `--check-hex-backpack` | `layout-1920x1080-2`、`layout-1440x900` 均完整跑通。两种行偏移、六条边和两种尺寸核对命中。同名卡分别转 60°、300°，抓住本体连转六次、取消、换功法、保存重开通过。模板中两张同名卡朝向和实占格进入试战快照并推进一步 |
| 装备、本命物和备战 | Wu、Hun 为独立样本目录。装备生成 3 招，L3 六转接入后 31 格、主包上移偏移量为 3，备战随保存恢复。观战盘 230×223 与 310×280 对同一张异形卡悬停命中，空洞不命中 |
| `--battle-observer --observer-mode=scan` | `battle-1920x1080` 和 `battle-1440x900` 用正式双方。暂停 1 秒战斗和世界时钟不动，战报展开收起、播放、暂停、单步通过。两份 `godot-scan-0.jsonl` 各 61 帧与控制台 Tick 0–60 完全相同。两张 `scan-0-tick-0025.png` 均可见左侧第 3 行、右侧连续六边形第 2 圈和各自 5/10 进度，格内无常驻坐标 |
| `--observer-hex-only` | 两个 `target-尺寸` 目录用构造值切换右侧对象，从逐列第 3 列切到七格本体，复核 (5,4) 命中、跳空圈、跨轮和左侧进度不变。六向异形卡、灵元飞入、清尘和入包画面有独立帧记录。两场均在第 13 Tick 清空队列 |
| 首页与编辑器 | 复核同指纹的 `.local-verification/full-battle-20261222/` 记录。首页逐行对扩圈有交手特写及音频播放，退出恢复首页。自选顾长风对陆青岚，种子 51999 / 48031，上限 2300、每批 9 Tick。冻结输入重开后实窗与控制台 61 帧一致。另开默认陆青岚对沈归云后仍保留编辑器所选双方 |

**实窗复测有波动。** 宽窗首轮停在 L3 六转后接合，第二轮完整通过，第三轮停在同名卡转向。增设只读输入监听后，60 FPS 完整通过，30 FPS 的同名卡转向失败帧中，原生鼠标在松手前从 (1020,395) 移至 (1048,372)，与注入的松手位置 (1020,396) 不一致。此记录能确认该帧有输入偏移，首次 L3 失败没有同样的输入记录，原因未定。未放宽断言或更改玩法。

**覆盖边界。** 实战检查两套正式输入的时钟、落格和表现一致性。七格本体、切目标、武修装备、魂修扩展为构造场景。未逐卡实测所有功法奖励、随机滑移分布、各个方向的部署牌效或每个 Lua 分支。缺图的卡仍按现有客户端逻辑显示名称。

## 8.5 规格核对

`openspec.cmd validate add-hex-backpack-scan-modes --strict` 通过。逐项核对如下。表内区分静态检查、控制台断言、正式实战和构造场景，范围以 8.1–8.4 的实际执行记录为准。

| 规格 | 核对位置与结论 |
| --- | --- |
| combat-backpack | BackpackCoordinates、ShapeDefine、CombatBackpackFunc。奇数行错位，本体与扩展同转，固定六向、随机合法方向与显式上下滑移分开 |
| combat-backpack-scan | CombatBackpackScan、CombatNpc。有效格唯一覆盖，依次按 X+Y 和 X 取起点，主功法本体首批，空圈跳过，末格提交 |
| combat-contest-scheduling | CombatSceneFunc 与实战待发事件。各自轮末收尾，同批配对一次，交接后旧招不重复 |
| combat-status-effects | CombatCardScan、BackpackTimingTests。冻结在真实末格处理，眩晕和充能按独立时钟推进 |
| combat-tca-catalog | 动作、条件与触发目录及 TCA 断言。候补找位用随机或固定六向，召回按共边选卡 |
| keyword-system | 战斗主词回调与装备样本。批次名额、法宝续期、绑定招式和离场按真实实例处理 |
| card-target-domain | APIDomainFunc、空间条件、光环和流动配置。相邻、光环、召回只取六条共边，显式滑移可用上下 |
| npc-template-backpack | NpcMgr、NpcSystemBackpack、模板预检。扫法来自出战主功法，圆心随主包原点换算，旧模板失败见 8.2 |
| character-template-editor | TemplateDraft、TemplateBackpackView。真实形状、实例朝向、冻结试战输入与 SP 预检一致 |
| player-card-loadout | PlayerLoadoutGrid、PlayerLoadoutView。以抓取格旋转、保存重开、外沿备战及换功法预览 |
| card-definition-authoring | CultivationAuthoringFields 与制卡检查。保存扫法、功法本体内圆心和初始形状 |
| tca-card-property-assistance | TCA 辅助填写和编辑器检查。与制卡使用相同的扫法和圆心规则 |
| client-detail-tips | CardTip 与弹窗。形状、朝向、装备格和功法圆心随当前实例刷新 |
| battle-observer-session | BattleCase、BattleObserverSession、BattleSnapshotProjector。默认与自选输入分开，暂停和重开保持输入 |
| battle-observer-ui | ObserverBackpackView 与两种窗口。格内隐藏坐标，整圈连续向外推进，命中按有效格 |
| battle-presentation-stream | CombatScenePresentation、BattlePresentationFrame。每 Tick 交付终态与有序事件，记录当时朝向 |
| battle-presentation-playback | BattlePresentationPlayer、实战与构造帧。灵元按实际来源飞入，局部动画不拖慢扫描 |

**与其他活动变更的同名条款**。按规格路径和完整条款名相交，共 7 个变更、25 处。下表保留本次结论，其他变更单独归档时应先对照，避免恢复旧口径。

| 活动变更 | 处数 | 本次采用的规则 |
| --- | --- | --- |
| add-cultivation-path-mechanics | 4 | 保留主包、主副功法和本命物的职责，空间按合成盘六边格计算，固定六向 |
| defense-contests-and-card-shapes | 7 | 锚点与实际占格分开，投影后校验。预检放在编辑器，NPC 按表装配，发动看真实末格 |
| add-backpack-card-rotation | 2 | 实例保存最终朝向。每次顺时针 60°，共六档 |
| add-soft-mana-dust | 1 | 点亮与尘按实际访问格生效，扫过新尘时不再次吸收 |
| add-stackable-item-cards | 4 | 主词和装备绑定保留，行、列、圈都按批占用一次主动名额 |
| separate-shots-and-advance-pending-attacks | 6 | 保留先配旧招、再处理射击和交接的次序，轮末按各自最后一批结算 |
| standardize-combat-value-buffs | 1 | 保留数值节点，空间节点按各自允许的六向、随机或显式滑移配置 |

主规格同步前先做全库预检，原有 64 份中 6 份失败。为 action-card、modifier-base、story-define、story-effect、story-pool 补主规格标题和用途，保留原条款。为 card-target-domain 补已有选卡结果复用场景，复检 64/64 通过。
