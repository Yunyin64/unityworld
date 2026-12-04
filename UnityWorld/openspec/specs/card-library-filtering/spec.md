# card-library-filtering Specification

## Purpose

让卡牌库和制卡表单使用当前玩法目录的 Keyword。检索结果同时反映用户选择的关键词、文本、灵元需求和占格条件，并明确内容可用性。

## Requirements

### Requirement: Keyword 选项来自当前玩法目录
筛选和制卡 SHALL 共用当前玩法目录的 `Data/KeywordDefines.json`，并按原始 ID 提供选项及对应脚本来源。编辑器 SHALL 在未启动 Lua 时也能读取完整词表。

#### Scenario: 卡牌引用未知词
- **WHEN** 卡牌引用了词表中没有的 ID
- **THEN** 编辑器在该卡上报告未知词，候选菜单只列出已声明的 ID

#### Scenario: 新增定义但暂无卡牌使用
- **WHEN** 词表新增一个 ID 和行为脚本并刷新目录
- **THEN** 筛选和制卡下拉菜单均出现该 ID，筛选结果暂时为空。

### Requirement: 用原始 Keyword ID 勾选
筛选和制卡 SHALL 用下拉菜单按原始 ID 显示选项，主关键词排在顶部并标记 `[主]`。附加词支持连续勾选和取消。选择新的主词 SHALL 替换当前主词。制卡始终保留一项主词，卡库筛选可以清除主词。

#### Scenario: 连续勾选关键词
- **WHEN** 用户展开关键词并依次勾选 Passive 和 Fixed
- **THEN** 两项在菜单中都显示为已勾选，控件上显示原始 ID。保存新卡时写入 ID 列表。

#### Scenario: 切换主关键词
- **WHEN** 用户已选 Passive 和 Fixed，再选 FaShu
- **THEN** FaShu 替换 Passive，Fixed 保留。清空制卡附加词后仍选中 FaShu。

### Requirement: 多 Keyword 筛选支持组合
用户 SHALL 能选择多个 Keyword。结果 SHALL 同时包含所有所选 Keyword，清空勾选后 SHALL 取消该维度限制。筛选依据卡牌显式配置的 Keyword。

#### Scenario: 同时选择功法与被动
- **WHEN** 用户选择 GongFa 和 Passive
- **THEN** 仅显示同时拥有两个显式 Keyword 的卡，具有多个 Keyword 的卡只出现一次

### Requirement: 检索维度独立组合
文本搜索 SHALL 匹配名称、ID 和描述，忽略英文大小写并去除首尾空白；灵元需求 SHALL 依据实际需求元素而非描述性 Tag；占格 SHALL 依据 Size。各维度 SHALL 以交集组合，提供清空全部筛选；纯被动无消耗卡 SHALL 可通过“无灵元需求”筛选找到。

#### Scenario: 区分火标签与火需求
- **WHEN** 卡牌描述或 Tag 含“火”但其灵元需求不含火，用户选择火灵元需求
- **THEN** 该卡不因文本或 Tag 命中而进入结果

#### Scenario: 混合需求
- **WHEN** 卡牌需要金和火灵元，用户筛选火需求
- **THEN** 卡牌符合元素条件，并显示完整混合需求而不是改写成纯火卡

### Requirement: 筛选结果保留兼容状态
卡牌库 SHALL 提供“全部状态”和“可装配”范围，默认显示全部状态并标明不可装配原因。Keyword、缺图或可见性 SHALL 不替代正式兼容校验；不可用卡可以查看，但不得通过拖放变成可试战内容。

#### Scenario: 找到未迁移卡
- **WHEN** 搜索命中一张依赖已禁用机制的卡
- **THEN** 显示该卡及不可用原因，添加操作不可用，用户可以继续查看详情

#### Scenario: 已有卡牌没有图片
- **WHEN** 已有可装配 Card 没有图片映射、图片文件缺失或图像加载失败
- **THEN** 卡库、背包和选中详情直接显示其名称文字，名称为空才回退 ID；仍能搜索、选中、拖放、保存并进入试战，不生成替代卡图，也不因缺图隐藏或禁用该卡

### Requirement: 刷新保持草稿并反馈结果
目录刷新 SHALL 同时更新卡牌列表与 Keyword 集合，保留仍有效的筛选条件和用户草稿。已选 Keyword 消失 SHALL 提示并移除该筛选；草稿引用失效 SHALL 转为可定位问题。刷新失败 SHALL 保留上一次成功目录并展示失败原因。

#### Scenario: 数据变化后刷新
- **WHEN** 一张草稿引用的卡定义被移除且用户刷新目录
- **THEN** 草稿条目仍存在并显示缺失引用，不能静默删除或替换卡牌

#### Scenario: 没有匹配结果
- **WHEN** 组合筛选没有匹配卡牌
- **THEN** 显示“没有符合条件的卡牌”及清空操作，不把结果为空表示成加载失败
