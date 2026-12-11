# 功法抽取节点实施清单

从 UnityWorld 项目根目录执行下列任务。各组随实现补回归；只有该项的验收条件满足后才勾选。文件路径均相对于该目录。

## 1. 建立功法节点的 C# 配置契约

- [x] 1.1 增加抽取节点类型与 RequiredTags。固定节点继续使用 RefId。通过反序列化与全固定功法测试。
- [x] 1.2 将全部已加载的卡牌定义交给通用 Tag 匹配器。新增符合条件的卡后重新加载，同一节点自动出现这张卡。
- [x] 1.3 校验抽取节点阈值、非空标签及匹配结果，错误指出功法与节点；恰有一种候选可以加载。
- [x] 1.4 在测试临时数据根复制现有金法，仅将副本 50 点改为抽取，使用测试 JSON 配置的标签。复用正式加载入口，断言 25 和 80 点仍是固定节点。对照生产文件及现有 Godot 用例，正式金法仍在 50 点发金针。测试数据与 C# 新字段名保持一致。

## 2. 实现可复现的两张候选抽样

- [x] 2.1 用全标签、部分标签、重复标签、空标签及省略标签的卡牌验证严格匹配和候选去重；卡片从匹配改为无标签后不再入选。
- [x] 2.2 用角色世界持卡取得已拥有的定义 ID，未拥有和已拥有分组，各组按 ID 稳定排序。通过 `CultivationMgr.Soul.Random(0, count)` 等项目随机入口，不放回抽到两种为止。覆盖三种未拥有、一新一旧、全已拥有、唯一候选四种输入；核对张数、定义互异、补位顺序，并比较抽样前后的卡实例数。
- [x] 2.3 用相同种子、卡定义和持卡条件分别以正序、倒序提供卡牌定义，重放同一串抽样。两次完整候选序列应相同。额外插入只读查询后再次比较；查询不得推进随机序列。

## 3. 登记实例奖励并实现一次性领取

- [x] 3.1 在 `Scripts/Game/Domain/Object/GongFa` 增加职责对应的系统和 Data，由 `GongFaMgr` 持有，按实例 Id 登记。接通创建、接入、移除及 End，定位并覆盖直接调用 Add/Remove 的路径。在同一定义上建两册、分别写入记录并移除一册，核对另一册记录完好，已移除册不可查。
- [x] 3.2 每项记录保存原节点序号、候选定义 ID、处理状态及成功选中的定义。通过功法对象提供只读查询，处理决定留在系统；实现 Data 的 Log、深拷贝 Clone 和实例诊断。对同阈值两条记录分别断言身份；修改查询结果或克隆中的候选集合，原记录应保持原值。
- [x] 3.3 实现领取入口，校验角色的世界持卡及功法槽位、功法实例、节点资格、候选成员；通过 `Npc.GainCard` 授卡，成功后才标记完成。按“错角色、错实例、错候选、合法提交、重复合法提交”执行，断言只有合法首次提交增加一张卡、留下一个选中结果。
- [x] 3.4 覆盖失败与重试。用受控夹具触发授卡前的可恢复失败，恢复条件后重试同一节点；候选与首次相同，只成功授予一次。再对移除后的实例提交旧请求，断言角色持卡数与其他待领记录不变。

## 4. 连接初始授法与每周修炼

- [x] 4.1 改造 `CultivationMgr.AddCultivation`、`GrantCardsFromCultivation` 与 `GrantCardsForRange`，传入实际持有的功法实例，按阈值及定义内顺序逐个结算。用 0、恰好等于阈值、显式上限、缺省点数四组输入，核对零点节点、边界节点和默认修满行为；固定节点继续直接发卡。
- [x] 4.2 从 `AddProgress` 接入同一结算，处理区间为（旧点数，新点数］。确保一批中途失败后能继续剩余项，已完成项可查重。夹具从 45 升到 85，50 与 80 各有抽取，另加一个同阈值节点；验证三个结果独立，再加 0 点不会触发结算。模拟第二项失败后重试，首项持卡不增加，末项可完成。
- [x] 4.3 在 `Scripts/Tests/NpcWeeklyEncounterTests.cs` 所属世界周测试链加入真实跨节点用例。通过 `WorldMgr.AdvanceWeek()` 推进，玩家待选期间仍得到本周实际进度和境界修为；切换再切回后确认第一项并重复确认，核对持卡只增一、第二项候选不变。同步回归原有停练、满点和闭关断言。

## 5. 接通初始玩家、生成 NPC 与模板装配

- [x] 5.1 在 `NpcSystemCultivation.OnEntityBorn` 读取 `BirthContext.AssemblySource`，在应用 `InitGongFa` 前写入实例的领奖方式，并确保 `NpcCultivationData.Clone` 保留该值。以 Player 上下文经 `NpcMgr.Birth` 创建初始玩家，另用 `AssembleGenerated(..., Player)` 走显式装配，验证两条路径在 60 点各拿 25 点固定卡、保留 50 点候选。
- [x] 5.2 对 Generated 复用同一抽样和领取入口，用项目随机源从本次两张中等概率选一张；唯一候选直接领取。经普通生成入口及世界周各触发一次，断言所获定义属于该节点记录、每节点持卡只增一、结束时待领为零。使用同种子和同操作重复运行，比较选择结果。
- [x] 5.3 在 `NpcMgr.Assemble` 的模板功法装配路径登记空奖励数据，以恢复的初始点数为起点。用相同的 60 点功法经模板出生，核对持卡定义、数量和坐标与显式条目一致，待领为零；再推进到 85 点，只领取新增的 80 点奖励。用全固定五行轮转功单独回归非模板授卡。
- [x] 5.4 检查 `NpcSystemTrait` 创建功法、`CultivationMgr.RemoveCultivation`、NPC 删除及出生/模板装配失败的清理。让实例分别经正常移除和装配失败退出；断言对应奖励数据被注销、旧请求不能授卡、其他角色仍可领取。涉及原版分支处写明注释，说明初始化和历史奖励处理时机。

## 6. 编译、回归与交付

- [x] 6.1 执行 `dotnet build UnityWorld.csproj`。核对新增 public 成员有 `<summary>`、新文件与主类同名、Data/Domain 命名空间及四空格缩进符合所在模块，原有 .cs 文件均保留。若实施中新增独立领域管理器，检查其在 WorldMgr 的初始化与退出清理；按本设计奖励系统由既有 GongFaMgr 持有。
- [x] 6.2 执行 `dotnet run --no-build --project Console/UnityWorld.Console.csproj -- --template-tests` 和 `dotnet run --no-build --project Console/UnityWorld.Console.csproj -- --npc-movement-tests`，确认新增用例已挂到实际 Run 链、两条命令均成功。整理三类角色在 60 点出生和升至 85 点后的实际持卡增量、待领数与已领数。
- [x] 6.3 执行 `dotnet run --no-build --project Console/UnityWorld.Console.csproj -- --core-smoke-test`，验证正式数据根能启动。逐文件核对 C# 改动，在交付说明列出原文件、职责变化和上述命令的实际结果。

## 交付验收

当前规则通过类库编译、核心启动和功法奖励专项。使用 Console/UnityWorld.Console.csproj 运行。相同代码配合提交 3b6f1ed 的数据副本通过模板回归（192 项）与世界周回归（476 项）。

实测从 60 点到 85 点，以“实际奖励卡 / 待领 / 已领”计：玩家 `1/1/1 → 1/2/1`，生成 NPC `2/0/2 → 3/0/3`，模板 NPC `0/0/0 → 1/0/1`。抽取测试只修改临时目录中的卡牌与功法 JSON。

### 本轮逐文件 diff

| 文件 | 新增 | 删除 |
|---|---:|---:|
| `Data/Practice/CardPools/BasicMetal.json` | +0 | −7 |
| `openspec/changes/add-cultivation-card-draw-rewards/design.md` | +5 | −7 |
| `openspec/changes/add-cultivation-card-draw-rewards/proposal.md` | +3 | −3 |
| `openspec/changes/add-cultivation-card-draw-rewards/specs/cultivation-card-rewards/spec.md` | +9 | −9 |
| `openspec/changes/add-cultivation-card-draw-rewards/tasks.md` | +29 | −37 |
| `Scripts/Game/Data/Defines/Practice/CultivationPointDefine.cs（原 CultivationCardPoolDefine.cs）` | +18 | −4 |
| `Scripts/Game/Data/Defines/Practice/CultivationDefine.cs` | +0 | −22 |
| `Scripts/Game/Data/Enum/EnumTypes.cs` | +1 | −1 |
| `Scripts/Game/Data/GameDataMgr.cs` | +2 | −6 |
| `Scripts/Game/Data/Mgr/Practice/CultivationDefineMgr.Rewards.cs（原 CultivationCardPoolDefineMgr.cs）` | +9 | −32 |
| `Scripts/Game/Data/Mgr/Practice/CultivationDefineMgr.cs` | +1 | −1 |
| `Scripts/Game/Domain/Object/GongFa/GongFaSystemReward.cs` | +1 | −1 |
| `Scripts/Tests/CultivationRewardTests.Birth.cs` | +17 | −7 |
| `Scripts/Tests/CultivationRewardTests.Claims.cs` | +2 | −2 |
| `Scripts/Tests/CultivationRewardTests.cs` | +17 | −22 |
| `Scripts/Tests/CultivationRewardTests.Sampling.cs` | +9 | −16 |
