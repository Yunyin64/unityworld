# TCA 工作台二版 · 一句话填写卡牌属性

## Why

策划已经抽到值得保留的 TCA 组合，还要逐项填写卡名、类型、费用等资料。输入「天海锻体决」就能得到一份含功法配套数据的可编辑草稿，可以把时间花在判断这张牌是否合适上。

## What Changes

- 把中栏已有的空面板用作对话区。策划对当前组合发一句话，Godot 前端向配置的模型发一次请求，模型根据牌效、合法选项和少量实卡样例建议字段值。
- 校验通过后直接填写右栏。识别为功法时同时选中 `GongFa`、展开并填写功法表单。策划可继续手改，点「确定」才新增样本，随后可按现有流程采用。
- 请求地址、Key、模型名通过 `Data/GlobalSetting.json` 的三个字符串项配置，允许随项目提交。测试版由制作人提供实际值。配置缺项、服务出错或建议不合法时，在对话区提示原因。

## Capabilities

### New Capabilities

- `tca-card-property-assistance` 覆盖 TCA 工作台的自然语言填表、前端模型请求与当前草稿回填。

### Modified Capabilities

## Impact

涉及仓库根的 `scenes/tca/tca_editor.tscn`、`scripts/client/ui/tca/` 和项目的 `UnityWorld/Data/GlobalSetting.json`。复用现有卡牌与功法字段控件、数据目录和样本流程。请求直接从 Godot 发往配置的服务商，运行时依赖其文本生成接口。
