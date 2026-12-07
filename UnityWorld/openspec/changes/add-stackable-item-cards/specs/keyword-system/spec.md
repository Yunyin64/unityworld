# 卡牌关键词

## MODIFIED Requirements

### Requirement: Keyword 注册与 Main 标记
Keyword SHALL 通过标准 `KeywordDefine` 定义，沿用 `DefineBase` 的 ID、显示名和标签。编辑器、装配校验和运行时 SHALL 读取同一份 `Data/KeywordDefines.json`。由定义的 `IsMain` 属性决定主词资格，省略时为 `false`。通过 `Script` 加载 Lua 行为并记录生效来源。附加词按显式 ID 查询。新增主词和普通词 SHALL 能通过配置与 Lua 接入。

#### Scenario: 判定主词
- **WHEN** 一张卡引用 `Passive` 和 `Wound`
- **THEN** 系统识别 `Passive` 为主词、`Wound` 为普通词

#### Scenario: 单个 Keyword 脚本加载失败
- **WHEN** 一条定义绑定的行为脚本加载失败
- **THEN** 报告该脚本，其余可正常注册的 Keyword 仍可加载

#### Scenario: Mod 新增主词
- **WHEN** 在玩法目录加入一个项目原先未使用的 Keyword ID，定义将 `IsMain` 设为 `true` 并绑定有效生命周期 Lua
- **THEN** 编辑器与运行时均认出该主词，带它的卡通过唯一主词校验并使用它的生命周期。只需定义、脚本和卡牌配置。

### Requirement: 每张卡恰好拥有一个 Main Keyword
投入使用的 Card SHALL 恰好拥有一个 Main Keyword。该约束适用于配置卡、存档卡、程序生成卡和战斗中创建的卡。系统 SHALL 在装配或战斗入场时校验，报告缺少 Main 或 Main 冲突的卡与相关 Keyword。卡库、装配与战斗 SHALL 对同一卡使用同一个 Main。

#### Scenario: 普通 Keyword 与 Main 共存
- **WHEN** 卡的 `Keywords` 为 `Passive` 和 `Wound`
- **THEN** 卡以 `Passive` 运转，同时保留 `Wound` 的伤口行为

#### Scenario: 缺少 Main
- **WHEN** 卡只配置了 `Item`、`Wound` 或丹药等普通 Keyword
- **THEN** 系统在装配或战斗入场时报告缺少 Main，须补全合法 Main 才能使用。

#### Scenario: 两个 Main 冲突
- **WHEN** 卡同时引用 `Active` 和 `FaBao`
- **THEN** 系统报告两个 Main 冲突，调整 Keyword 顺序也不能通过校验

#### Scenario: 法术身份可以与物品组合
- **WHEN** 分别创建只带 FaShu 的卡、带 Active 和 FaShu 的火球术、带 Active 和多个物品分类且没有 FaShu 的物品
- **THEN** 第一张缺少主词，后两张合法。法术身份条件只命中火球术；若明确给一张物品另配 FaShu，它也能被该条件选中。

### Requirement: Main 决定核心运转方式
卡牌 SHALL 由其唯一 Main 决定核心运转方式。普通 Keyword 可用于分类、附加效果或修正 Main 的参数。主词通过 Lua 生命周期提供末格发动资格。`Active` 的成功发动进入共用的单次结算流程，`FaBao` 的成功发动激活或续期自身被动，`Passive` 在场期间常驻激活。

每次实际扫到本卡末格，核心 SHALL 只向该卡主关键词的 `Lifecycle.OnScanEnd(card, ctx, committed)` 同步提交一次结果。成功时灵元、次数和行额度已提交，主词在 `OnUse` 广播之前处理结果。失败时保留资源和额度，主词在本次扫描解冻之前处理结果。入场、阶段切换和 Apply 完成后的类型专属规则由主关键词 Lua 定义。核心对所有卡使用同一个 `Phase`。

#### Scenario: 附加效果保留原有发动入口
- **WHEN** 一张法术有普通 Keyword 扩展其伤害效果
- **THEN** 法术仍在完整扫描时尝试发动一次，附加效果按该卡定义处理

#### Scenario: 旧事件不会发动法宝
- **WHEN** 满灵法宝在扫到末格之前收到战斗事件
- **THEN** 卡保留蓄灵并等待完整扫描。若它已经激活，事件可触发符合条件的法宝被动

#### Scenario: 服丹与施法分别识别
- **WHEN** 具有 Active 的护心丹和具有 Active、FaShu 的火球术分别在本方合法扫描中成功发动
- **THEN** 两者各自引发一次发动事件，按 FaShu 查询事件来源时只有火球术命中，按 Active 查两者都命中。成功出招或激活法宝仍能触发通用发动事件。

### Requirement: 招式按装备绑定

招式卡 SHALL 配置 `Active + ZhaoShi`。`Active` 处理蓄灵、扫描、待发与结算。`ZhaoShi` 要求绑定一件当前有效且提供该招式的装备实例，成功发动以绑定装备的攻防为基础。实际配对时，招式应用本方场上卡牌提供的招式强化。

#### Scenario: 法宝未激活时仍可出招
- **WHEN** 长剑已经装备但自身被动尚未激活，它带出的剑斩满灵并满足扫描发动条件
- **THEN** 剑斩从长剑读取攻防并进入主动招式的结算流程。

#### Scenario: 同招式绑定到不同装备
- **WHEN** 长剑和短剑都提供同一个剑斩定义，两张招式各自在合法扫描中发动
- **THEN** 两张招式各自读取所绑定装备的攻防。

### Requirement: Temp 标记仅在战斗中存在的卡

`Temp` SHALL 作为可与任一合法 Main 组合的普通 Keyword 注册。世界入口 SHALL 在分配实例 ID 前拒绝临时卡。战斗生成直接从卡牌定义创建战斗实例，战后仅提交可带回世界的卡。`Temp.lua` 决定实际离场和战末的销毁时机，引擎执行登记后的清理。临时卡在场时按自己的主词和其他关键词运转。

#### Scenario: 销毁登记限于关键词回调

- **WHEN** 临时卡实际离场，或战斗结束时它仍在场
- **THEN** 只有关键词回调可返回 `DestroyCard` 登记本实例销毁。重复登记只结算一次，已登记实例在本场不能再次入场

#### Scenario: 清理已登记销毁的实例

- **WHEN** 开始新的 Tick，或本场已经执行完全部战末回调
- **THEN** 引擎从本场卡组移除已登记的实例和编号，并释放它仍占用的格子。战末清理不派发治愈或战斗内离场事件

#### Scenario: 临时伤口与普通伤口同场

- **WHEN** 同一角色本场获得一张「灵力耗尽」和一张普通伤口，两者结算时均未治愈
- **THEN** 在场时各按自身体量占格、计入 SP。提交到世界时，仅保留普通伤口的一个实例，临时伤口不出现在世界持有或备战布局中

#### Scenario: 临时关键词可用于其他卡

- **WHEN** 一张带有 `Active + FaShu + Temp` 的法术在战斗中生成并入场
- **THEN** 它使用法术的正常在场规则，实际离场或战末按临时卡规则销毁，卡牌定义仍可供新实例使用

#### Scenario: 临时清理晚于胜负判定

- **WHEN** 「灵力耗尽」入场使角色 SP 占用超过上限并导致战败
- **THEN** 世界结算按已确定的战败结果提交。随后清理临时卡不改变本场胜负，也不计作一次战斗内治愈

#### Scenario: 试战与重复结算

- **WHEN** 在试战中获得临时卡与普通伤口，或重复提交同一份正式战斗结果
- **THEN** 试战结束后源角色的卡牌和备战布局保持开场前的状态。同一正式结果只提交一次，普通伤口不重复加入，其他卡不受重复清理影响
