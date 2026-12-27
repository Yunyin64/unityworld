# 故事和选项定义

## MODIFIED Requirements

### Requirement: StoryBaseDefine 基础数据结构
Story 和 Option 的 JSON 定义 SHALL 用首字段 `Type` 声明类型，支持身份、文本、标签、显示方式和关联，以及可省略的 `Conditions`、`Actions` 列表。需要补充逻辑时，从该定义所在目录读取 `Lua/<ID>.lua`。纯 JSON 定义无需脚本文件。

#### Scenario: 加载基础叙事定义
- **WHEN** 故事 `tutorial_wolf` 引用选项 `tutorial_wolf_fight`
- **THEN** 即使两者都没有 Lua 文件，也能按 ID 完成关联。修改标题或按钮文字不影响关联或动作

#### Scenario: 不接受旧效果条目
- **WHEN** 正式定义仍包含旧 `Effects` 数组或 `LuaScript` 路径
- **THEN** 配置检查指出定义 ID 和过时字段，不忽略字段后假装加载成功，也不并行执行另一条逻辑

### Requirement: StoryDefine 事件定义
系统 SHALL 提供带有 `IsHide`、`Title`、`Text`、`OptionIds` 的事件定义。事件可以不配置动作。

#### Scenario: 隐形 Story 不含展示字段
- **WHEN** 事件隐形且其条件通过
- **THEN** 标题、正文和选项列表可为空，执行已配置的事件动作，不生成选择窗口

#### Scenario: 显示 Story 含完整展示字段
- **WHEN** 事件配置为显示且满足触发条件
- **THEN** 标题和正文非空，系统通知界面展示内容及本次可选的选项

### Requirement: OptionDefine 选项定义
系统 SHALL 提供带有 `Text` 与 `StoryIds` 的选项定义。每个选项至少提供一项 JSON 动作或同 ID Lua 的 `Apply` 函数。一个选项可以被多个事件引用。

#### Scenario: Option 反向注入 Story
- **WHEN** 同一选项在 `StoryIds` 中声明两个事件，两个事件均未主动引用它
- **THEN** 两个事件都关联到该选项，复用同一份定义，按各自遭遇独立判断和执行

### Requirement: 双向持有合并规则
系统 SHALL 在故事表与选项表都加载后，先按故事声明顺序收集有效的 `OptionIds`，再按选项表的定义顺序补入 `StoryIds` 指向此故事的选项。相同选项 ID 保留首次出现的位置。合并结果只表示选项归属，修士的条件和已做出的选择不得写回公共定义。

#### Scenario: 正向与反向合并去重
- **WHEN** 故事依次指定甲、乙、甲，反向注入依次提供乙、丙
- **THEN** 最终列表依次为甲、乙、丙，重复构建结果相同

#### Scenario: 加载时孤立引用警告
- **WHEN** 故事引用不存在的选项，或选项注入不存在的故事
- **THEN** 给出包含双方 ID 的警告，跳过该条引用，不在可选列表保留失效 ID，也不丢弃其他有效关联

#### Scenario: 反向注入独立于当前角色
- **WHEN** 两个修士先后查看同一故事，第一人没有通过某个选项的条件
- **THEN** 第二人仍能从完整的合并列表独立判断自己的选项

## REMOVED Requirements

### Requirement: StoryDefineMgr 与 OptionDefineMgr 加载器
**Reason**: 同一条剧情的故事和选项需要按内容组织，分两次加载会重复读取同一目录。

**Migration**: 正式 JSON 移入 `Data/Story`，每条定义首字段填写 `Type`。选项查询改用 `StoryDefineMgr.Instance.GetOption(id)`。

## ADDED Requirements

### Requirement: Story 按通知指定后续故事
故事定义 SHALL 允许省略 `Triggers`，或配置由 `Event` 和 `StoryId` 组成的数组。每个事件名在同一故事内只指定一个目标，按事件总线规则忽略大小写。目标必须是已加载的故事，允许跨文件引用。扳机只指定后续故事，动作在目标故事中配置。

#### Scenario: 跨文件声明战果分支
- **WHEN** 原故事将 `OnBattleVictory` 和 `OnBattleDefeat` 分别指向其他文件中的故事
- **THEN** 全部定义加载完毕后可以解析两个目标，迎战选项无需写入分支或奖励

#### Scenario: 无效分支配置
- **WHEN** 条目缺少必填字段、包含额外动作、目标故事不存在或同一事件重复声明
- **THEN** 配置加载失败，不用后一条覆盖前一条

### Requirement: 按剧情目录统一加载故事和选项
系统 SHALL 只注册一个叙事加载器 `StoryDefineMgr`，递归读取 `Data/Story` 下的 `.json` 数组。按每条定义的 `Type` 将 `Story` 与 `Option` 分别登记，文件全部加载后再处理关联。用 `Get` 查询故事，`GetOption` 查询选项。正式定义缺失或字段错误时给出可定位的诊断。

#### Scenario: 同文件混写或按剧情拆分
- **WHEN** 狼妖和「迎战」同在 `Tutorial/wolf.json`，另一个故事引用其他子目录中的选项
- **THEN** 两种关联均成立，跨目录选项使用自己所在目录的 Lua 脚本。重新加载时不会残留上次的选项

#### Scenario: 区分正式定义与草稿
- **WHEN** 剧情目录中同时有 `.json.draft` 和 `.json`，正式定义缺少 `Type` 或填写了未知类型
- **THEN** 草稿不加载，错误的正式定义会阻止加载，不能根据文件名猜测类型

#### Scenario: 通过 ID 查询 StoryDefine
- **WHEN** 调用 `StoryDefineMgr.Instance?.Get(id)`
- **THEN** 系统 SHALL 返回对应的 StoryDefine，不存在时返回 null

#### Scenario: 查询首遇所需的两类定义
- **WHEN** 使用正式数据初始化新世界并查看狼妖事件
- **THEN** 能通过 ID 读取显示事件及唯一选项「迎战」，战斗请求只写在该选项的 `Actions` 中，事件本身不发起战斗

#### Scenario: 新局配置不可用
- **WHEN** 开局指定的事件或选项缺失、选项没有任何动作，或显示事件缺少标题、正文或有效的选项文本
- **THEN** 开局配置检查指出有问题的定义及相应字段或脚本路径，不把缺失内容当作一次正常的空池探索
