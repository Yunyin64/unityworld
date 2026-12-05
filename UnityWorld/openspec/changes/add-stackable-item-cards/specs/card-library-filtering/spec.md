# 卡库与制卡

## MODIFIED Requirements

### Requirement: 用原始 Keyword ID 勾选
筛选和制卡 SHALL 用下拉菜单按原始 ID 显示选项，从当前玩法目录的 `KeywordDefine.IsMain` 识别主词并在顶部标记 `[主]`。附加词支持连续勾选和取消。选择新的主词 SHALL 替换当前主词。制卡始终保留一项主词，卡库筛选可以清除主词。

#### Scenario: 连续勾选关键词
- **WHEN** 用户展开关键词并依次勾选 Passive 和 Fixed
- **THEN** 两项在菜单中都显示为已勾选，控件上显示原始 ID。保存新卡时写入 ID 列表。

#### Scenario: 切换主关键词
- **WHEN** 用户已选 Passive 和 Fixed，再选 Active
- **THEN** Active 替换 Passive，Fixed 保留。清空制卡附加词后仍选中 Active。

#### Scenario: 类别与法术身份是附加词
- **WHEN** 在 Active 主词上勾选 FaShu，或给同一张物品同时勾选材料与灵石
- **THEN** 已选主词保留。筛选 Active 加 FaShu 能找到主动法术，单纯回复 MP 的灵石只在匹配其实际词表时出现；勾选材料和灵石可找到同时具备两词的测试卡。

#### Scenario: 编辑器冷启动识别 Mod 主词
- **WHEN** 当前玩法目录中已有自定义主词和自定义附加词，编辑器在世界和 Lua 尚未启动时打开制卡
- **THEN** 两词均可选，只有主词标记为 `[主]`。新主词取代原主词，附加词保留，保存仍写词 ID。
