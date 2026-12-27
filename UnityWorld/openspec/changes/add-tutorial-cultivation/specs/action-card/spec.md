# 行为卡与基础修炼

## MODIFIED Requirements

### Requirement: BehaviorCard 运行时实例
系统 SHALL 提供 `BehaviorCard` 运行时类，包含 DefineId（引用 BehaviorCardDefine）、OwnerId（持有者 int）、UsageCount 等字段，由 BehaviorCardMgr 按所属卡牌的实例编号登记。带有 `Behavior` 关键词的卡按同一配置 ID 自动绑定对应的行为定义，卡牌和行为共用一个实例编号。

#### Scenario: 消耗型卡使用后移除
- **WHEN** BehaviorCard 被使用，且 BehaviorCardDefine.IsConsumable 为 true
- **THEN** 系统 SHALL 从持有者的卡池中移除这张卡及其对应的行为实例

#### Scenario: 非消耗型卡使用后保留
- **WHEN** BehaviorCard 被使用，且 BehaviorCardDefine.IsConsumable 为 false
- **THEN** BehaviorCard 实例 SHALL 保留在持有者卡池中，可重复使用

#### Scenario: 装配只改变构筑中的发动机会
- **WHEN** 玩家把持有的修炼卡装入背包，随后又将它移回持有区
- **THEN** 行为入口始终指向同一张卡，只有装进正式构筑的卡牌才能随背包发动

### Requirement: BehaviorCardMgr 运行时管理器
系统 SHALL 提供 `BehaviorCardMgr`，实现 `IDomainMgrBase`，按卡牌实例登记和注销行为实例，在 WorldMgr.Initialize() 中注册。行为玩法通过 `BehaviorMgr` 处理绑定、持有查询、发放和使用，以修士实际持卡为准。

#### Scenario: 给 NPC 添加行为卡
- **WHEN** 调用 BehaviorMgr.GiveCard(npcId, cardDefineId)
- **THEN** 系统 SHALL 给该 NPC 发放对应卡牌，同时绑定同编号的行为实例

#### Scenario: 查询 NPC 持有的所有行为卡
- **WHEN** 调用 BehaviorMgr.GetCards(npcId)
- **THEN** 系统 SHALL 返回该 NPC 当前持有的所有 BehaviorCard 实例列表，包括没有装配的卡，同定义多张逐张返回

#### Scenario: 出生时取得基础行为
- **WHEN** 修士按全局初始卡牌列表出生，列表中有修炼、探索、闭关疗伤三张行为卡
- **THEN** 三个实例直接随持卡产生，未装主功法、未获法术及未保存摆位均不妨碍显示

#### Scenario: 持有两张同名行为卡
- **WHEN** 同一人持有两张相同定义的行为卡，随后失去其中一张
- **THEN** 初始查询得到两项，失去后只移除对应实例，另一张的使用次数不受影响

### Requirement: BehaviorCard 使用触发 Story
系统 SHALL 在普通叙事行为的触发条件满足时，通过 StoryMgr.TriggerStory 统一触发对应 Story，不绕过三池统一入口。基础修炼卡走闭关准备与收功流程，不创建一份并行的叙事行为。

#### Scenario: BehaviorCard 使用走统一触发入口
- **WHEN** 通过 BehaviorMgr.UseCard(npcId, cardId) 成功发起普通叙事行为，且到达配置的故事触发时机
- **THEN** 系统 SHALL 解析目标 StoryId 后调用 StoryMgr.TriggerStory，与三池其他来源行为一致

#### Scenario: 点击基础修炼卡
- **WHEN** 玩家点选自己的修炼卡进入准备页，整备后返回或成功完成一次闭关
- **THEN** 准备与返回不记使用次数，只有成功完成闭关才使所选实例使用次数增加一次
- **AND** 仅选中其他未接入的基础行动不自动触发故事或扣除时间

## ADDED Requirements

### Requirement: 装配疗伤卡按末格扫描治疗
战斗和修炼 SHALL 共用闭关疗伤与疗愈的扫描条件。场上存在单格伤势时才发动。闭关疗伤暂定三格、三任意，治疗后召回自身，疗愈保留在场。

#### Scenario: 满灵等待目标
- **WHEN** 扫描到末格时没有单格伤势，之后获得单格伤势
- **THEN** 保留满灵，直到下次符合发动条件的末格扫描才随机治疗一张单格伤势，不在受伤瞬间发动

#### Scenario: 局内治疗的结算
- **WHEN** 在战斗或修炼中治好入场前的伤势，或本场新增的伤势
- **THEN** 旧伤仅在当场消失，治好的新伤不带回。装配发动不提交战外疗伤行为
