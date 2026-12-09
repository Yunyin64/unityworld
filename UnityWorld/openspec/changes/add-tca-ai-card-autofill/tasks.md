# TCA 工作台二版 · 一句话填表的 20 项实施任务

策划已经抽到一组满意的效果。现在即使有了卡名，还要逐项填写右栏，选中功法后还要再填一张表。二版让策划在中栏输入「天海锻体决」，一次请求填好两张表，手改后点「确定」保存。先用固定回复打通这条路径，再接制作人的模型，这样可以分别判断问题出在提示词、接口还是表单。

下面按实施顺序列出 20 项。从仓库根定位文件，工作台脚本位于 `scripts/client/ui/tca/`，共用属性控件位于 `scripts/client/ui/templates/`，制卡目录和存储逻辑位于 `scripts/client/templates/`。

## 1. 让策划能在当前组合下面发一句话

- [x] 1.1 **配置测试模型。** 在 `UnityWorld/Data/GlobalSetting.json` 新增 `TcaAiApiUrl`、`TcaAiApiKey`、`TcaAiModel` 三行，每行只含 `Key` 和 `StringValue`。地址填写完整请求 URL。用现有 `GlobalSettingMgr.GetString` 分别读出三个测试字符串；测试版实际值由制作人填写，可随项目提交。
- [x] 1.2 **让两种启动方式读到同一份配置。** 在 `TcaEditorView._Ready()` 的 AI 初始化处，沿用 `GameBootstrap.ResolveDataRoot()` 指向的玩法目录，处理独立启动时全局配置管理器尚未初始化的情况。将 Key 留空，分别从首页和 `--tca-editor` 进入，两次都要显示缺少 `TcaAiApiKey`，并能正常抽组合。
- [x] 1.3 **把中栏空面板变成可用的输入区。** 在 `scenes/tca/tca_editor.tscn` 的 `CenterColumn/ReservedPanel` 放文字输入框、「发送」按钮和一行状态提示，在 `TcaEditorView.BindControls()` 绑定控件。在工作台输入「天海锻体决」，检查输入全文、发送按钮和上方的效果总分都能看到，右栏卡名仍可点击编辑。
- [x] 1.4 **一次点击只启动一次填表。** 发送入口检查配置完整、`effects.Complete`、输入去空白后有内容、没有在途请求。通过时立刻标记请求中并保留输入。分别试空格、缺动作槽、快速双击，测试端点收到的请求数应为 0、0、1。

## 2. 给廉价模型一份能照着填的表

- [x] 2.1 **告诉模型这次在做哪张牌。** 在工作台发送入口取得 `TcaEffectText.Describe(effects)` 的当前文案、各段模式和右栏当前值，连同用户原话组成消息。先手改灵盾档位从 1 到 2 再发送，在捕获的请求中核对「2」、当前卡形和「天海锻体决」均与发送瞬间一致。
- [x] 2.2 **列出模型可以选的值。** 按 `RenderProperties()`、`CardAuthoringFields` 和 `CultivationAuthoringFields` 的实际选项组织精简列表。形状取有格子的 `catalog.Shapes`，关键词取目录 ID，费用取现有基础及扩展灵元，稀有度取 0 至 3，新功法道途取 Ling、Wu、Hun。用数据副本增一个合法卡形，刷新目录后检查下一次请求也列出它。
- [x] 2.3 **用真实卡牌给模型数值参照。** 从 `TemplateCatalog.Cards` 取少量有代表性的样例，优先当前组合相容的主关键词，并包含带配套定义的功法样例；按同 ID 用 `GetCultivation` 取得功法数据。每例只传名称、关键词、费用及适用的功法基础值。抽查一条功法样例，逐项对照当前目录；空目录时省略样例，仍能构造消息。
- [x] 2.4 **写出模型实际收到的填表指令。** 明确指定卡名照录、结合牌效推断卡型、缺省数值参考实卡，只返回一个 JSON 对象。基础字段采用下方固定回复的拼写，普通卡的 `Cultivation` 取 null，功法须填写六项。验收时检查实际消息包含输出形状，并同时支持「天海锻体决」和「给这张普通卡起名叫潮生掌」两种输入。

以下是固定回复，用于验证从模型文本到右栏的字段映射。选一个可用主动主词的组合。数值是测试输入，真实模型可以按牌效给出其他合法值。

```json
{
  "DisplayName": "天海锻体决",
  "SizeShape": "1",
  "Rarity": 0,
  "ManaCost": { "None": 1 },
  "Keywords": ["Active", "GongFa"],
  "Cultivation": {
    "PathType": "Wu", "RealmLevel": 2, "MaxPoint": 120,
    "Completeness": 0.8, "BackpackWidth": 6, "BackpackHeight": 4
  }
}
```

## 3. 让前端从服务商拿回一份可读的建议

- [x] 3.1 **从 Godot 发出请求。** 将完整配置地址作为 POST 目标，按 Chat Completions 格式发送 `model` 和 `messages`，Key 放在 Bearer 认证头。用本地测试端点查看实际路径、模型名和认证头，确认路径与配置逐字一致，一次发送只有一个 POST。
- [x] 3.2 **把服务商的外层响应拆成填表对象。** 读取 `choices[0].message.content`，接受纯 JSON 和单层 Markdown 代码围栏内的 JSON，再读取任务 2.4 约定的字段。用两种包装返回同一份固定回复，结果都应读到原字「决」以及数值 0.8；空 choices 和损坏 JSON 分别显示可理解的原因。
- [x] 3.3 **把服务失败留在对话区。** 区分连接失败或超时、认证失败和服务端错误，结束等待、恢复发送并保留输入。让测试端点依次返回 401、500、超时和成功，检查每次失败后均可重发、草稿未变，状态文字和日志中都没有测试 Key。
- [x] 3.4 **挡住发给旧草稿的回包。** 将在途请求绑定到发送时的草稿版本。在 `MarkEdited()`、`DrawEffects()`、目录刷新、`OpenSample()`、成功确认及当前样本被清空等实际变更入口使旧版本失效，在 `_ExitTree()` 释放请求。用延迟回复分别试手改、换样本、重抽、确认、刷新、清空和退回首页；旧结果不得改写当前牌，再进入可正常发送。

## 4. 验完一整张牌，再同时填入右栏

- [x] 4.1 **把基础字段放进临时卡牌副本。** 复制当前 `CardDefine`，只映射名称、形状、稀有度、费用和关键词，核对必填类型、非空名称、合法形状与档位。先将固定回复的稀有度改为 4，再把形状改成目录不存在的 ID，分别应报对应字段错误，右栏原名仍在。
- [x] 4.2 **让 AI 草稿走手动制卡的关键词与费用规则。** 从 `TcaEditorView.Samples.cs` 的 `ConfirmSample()` 复用与保存无关的相容性检查，沿用 `AddFieldAuraKeyword()` 和 `CardLibraryQuery.UnavailableReason()`。用带拼点组合配 Passive、主动卡配空费用分别验失败；用同一合法输入走 AI 与手动确认，得到一致的关键词。
- [x] 4.3 **一次准备完功法的六项属性。** 按 `CultivationAuthoringFields` 的字段和范围填副本，保留已有奖励节点，再用 `TemplateCardStore.PrepareNewCultivation` 检查配套数据和卡形占格。固定回复应得到武修、境界 2、上限 120、完整度 0.8、背包 6×4。再分别试选中功法却缺对象、完整度 1.2、多格形状放进 1×1 背包，三次都应整份拒绝。
- [x] 4.4 **直接刷新用户正在看的表单。** 全部校验通过后，在工作台同时接入卡牌和功法副本，调用 `RenderProperties()` 与 `MarkPropertiesEdited()`。固定回复应立刻展开填好的功法表单；将名字换为「潮生掌」、关键词换为 Active、功法置空后，右栏应显示普通卡。两次均核对当前效果、总分和左栏样本数，失败时尤其检查没有只写入卡名。

## 5. 跑通手改、保存、采用和真实模型

- [x] 5.1 **核对「确定」保存的是策划手改后的数据。** 在数据副本回填「天海锻体决」，手动把境界 2 改为 1，点一次「确定」。检查 `ConfirmSample()` 只新增一条样本，且 `OpenSample()` 重开后仍为境界 1、武修、6×4，原组合和当前分与确认时一致。
- [x] 5.2 **核对「采用为正式卡」写入对应文件。** 在数据副本先采用「潮生掌」，检查 `Data/Card/NewCard.json` 增一张普通卡；再采用功法样本，检查同一 ID 出现在卡表和 `Data/Practice/GongFa/NewGongFa.json`，功法境界为手改的 1。再点一次采用，核对两份文件的条数。
- [x] 5.3 **让自动检查能发现回填回归。** 在已有 `tools/template-editor` 检查中补固定回复到草稿的通过与拒绝用例，复用现有功法样本往返数据；Godot 场景与请求生命周期按 3.4 实测。在仓库根运行 `dotnet build Xianxia.Client.csproj` 和 `dotnet run --project tools/template-editor/TemplateEditor.Checks.csproj -- .`，两条命令应成功退出。
- [ ] 5.4 **用制作人的廉价模型验收真实意图识别。** 填入实际 URL、Key 和模型名，分别从首页进入和用 `--tca-editor` 独立启动。发送「天海锻体决」时检查原字、功法关键词及六项配套值；发送「给这张普通卡起名叫潮生掌」时检查卡名和普通属性。记录模型名、两次实际回填结果和能否确认保存；只有本项需要真实接口。
