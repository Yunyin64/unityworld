# 响应卡验收

下面是执行步骤与预期结果。尚未编译、执行测试或启动 Godot。命令从仓库根目录运行，验收不需要往正式卡表加卡。

## 一、主词和用卡

```powershell
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --activation-migration-tests
```

在 [ActivationMigrationTests](../../../Scripts/Tests/ActivationMigrationTests.cs) 中先看 `CustomEventKeyword`。它用独立主词 `EventUseProbe` 监听 `OnProbe`。没有内置响应牌的单卡字段，也没勾选离线制卡标记，仍能获得灵元并通过自身 Lua 发动一次。

| 独立场景 | 预期观察 |
| --- | --- |
| 普通主动在末格之后才蓄满 | 保留灵元，等下次合法末格 |
| 反震先满灵，随后对手破盾，再自身破盾 | 只在自身破盾时支付。实付两色触发合色炉，带法术身份才触发右邻借灶火 |
| 自身先破盾，本卡随后才充满，旧破盾通知仍在队列 | 保留满灵，等真正的新破盾 |
| 瞬发在冻结时充满，同一段稍后解冻 | 不补发。再扫一轮、同名卡充满也不发动 |
| 剥离一枚再补回 | 重新充满立即使用一次。开关回放都得到相同结果 |
| 受伤后剩 8/20，两张牌都要求低于一半才回 5 | 第一张将气血恢复到 13，第二张保留灵元 |
| 自己补灵、两张牌互相补灵、伤害或离场排队形成回环 | 同一路径不重复发动原卡。新的独立事件可以再次发动 |

继续按对应入口分别检查背包、冻结、时间、制卡及模板。若某组被已有问题中断，记录第一个失败位置和未覆盖的后续场景。

```powershell
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --backpack-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --backpack-timing-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --effect-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --tca-tests
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --template-tests
dotnet run --project tools/template-editor/TemplateEditor.Checks.csproj
```

## 二、制卡、展示与回放

1. 进入 TCA 制卡工作台。普通主动保持默认末格发动，触发列表没有末格素材。切换为响应，抽取时只出现一个带事件的动作段，没有拼点。
2. 在带条件的事件段选择「灵元充入时」「自己」「本卡刚充满」。检查预览说明错过后需要重新充满。更换动作、保存样本再回选，核对主语、条件和段序。不采用到正式目录。
3. 检查同名实例切换、冻结时满灵、解冻待命和瞬发回放。使用已构建的 Godot .NET 客户端及独立输出目录。

```powershell
$out = Join-Path $PWD (".local-verification/response-" + [guid]::NewGuid().ToString("N"))
godot --path . --resolution 1920x1080 -- --battle-observer "--observer-presentation-fixture=$out"
```

预期详情中能区分满灵待命和已经发动。查看 `instant-cast` 一组，最后一枚灵元入卡后同一逻辑步只显示一次付费用卡、一次生效，终态空灵。该回放是独立表现夹具，游戏内实际支付次数以核心用例为准。

## 三、本次改动范围

下表只记录此次响应卡相关的改动。同一文件中其他功能已有的编辑没有计入。

| 职责 | 文件 | 影响 |
| --- | --- | --- |
| 主词及定义 | 新增 [Response.lua](../../../Data/LuaScripts/Keywords/Response.lua)，更新 `KeywordDefines.json`、`KeywordDefine.cs` | 主词自行判断事件、条件、支付附加费用和切换阶段。制卡端能读出名称及事件段用途 |
| 主词登记及费用资格 | `KeywordMgr.cs`、`CardBaseData.cs`、`NpcSystemCard.cs`、`StageCDAction.cs` | 根据主词的真实 Lua 入口确定付费能力，检查装配和冻结资格 |
| 局内卡 | `StageCard.cs`、`StageCardScan.cs`、`StageCardManaFunc.cs`、`StageCardData.cs`、`StageCardLuaFunc.cs` | 提交一次支付、使用和效果，区分实际末格和事件，解冻不补发 |
| 事件与延迟结算 | `StageEvents.cs`、`APIContext.cs`、`DamageInfo.cs`、`StageNpcDamage.cs`、`StageNpcCardFunc.cs` | 保存原事件及发动路径，覆盖排队伤害和进出场，没有改动伤害公式 |
| 抽取和回放 | `TcaEffectMgr.Draw.cs`、`TcaEffectMgr.Budget.cs`、`StagePresentation.cs` | 主词约束抽取，费用提示适用所有付费牌。实际用卡与被动效果分别记录 |
| TCA 素材 | `ConditionTemplate_Consume.json`、`ConditionTemplate_TcaExtension.json`、`TriggerTemplate_Card.json` | 本卡与来源卡的主词查询、本卡充满条件、正常发动描述 |
| 工作台 | `TcaCardProperties.cs`、`TemplateEditorValidator.cs`、`TcaCardAutofill.cs`、`TcaCardAutofill.Reply.cs`、`TcaEffectText.cs`、`TcaEditorView.cs`、`TcaEditorView.Samples.cs` | 手工输入、抽取、辅助填表、预览和保存共用时机约束 |
| 卡牌提示 | `CardTip.cs`、`ObserverBackpackView.cs`、`BackpackScanPreview.cs` | 显示主词、满灵待命、冻结和扫描位置 |
| 夹具及断言 | `ActivationMigrationTests.cs`、`BackpackCombatTests.cs`、`EffectMigrationTests.cs`、`TcaAlignmentTests` 的 Budget、Catalog、Composition、Consumables、Extension、ItemConsumption 分文件，`TcaCardAutofillChecks.cs`、`ObserverDetailFixture.cs`、`ObserverPresentationFixture.cs` | 覆盖自定义主词、实付、错过事件、回环、制卡和展示 |
| 规则与接口说明 | [背包战斗现行设计](../../../Docs/战斗/背包战斗现行设计.md)、[玩法与接口索引](../../../Docs/战斗/TCA工作区/资料/玩法与接口索引.md)、[现有 TCA](../../../Docs/战斗/TCA工作区/资料/现有TCA.md) 及本变更文档 | 明确主词 Lua 与单卡 Lua 的分工，提供示例和验收步骤 |
