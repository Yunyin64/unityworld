# 功法背包点节点领奖 · 实施任务

玩家修到节点后，应当先看见节点亮起，再决定何时取得奖励。当前固定卡和唯一候选过线就入包，现有背包又只能悬停节点。实施顺序为领域发奖 → 节点输入 → 浮层与正式领取 → 跨层验收。每一组完成时同步运行本组用例。

下文路径相对仓库根目录（含 `project.godot`）。标“新增”的文件、节点和方法名是拟定名称。标“复用”的成员已存在。

## 1. 先改授卡时机，锁住玩家、NPC 和模板的差异

- [x] 1.1 **修改玩家过线分支。** 修改 `UnityWorld/Scripts/Game/Domain/Object/GongFa/GongFaSystemReward.cs` 的 `Unlock`。保留候选登记与去重；登记后，`ChoosesCultivationRewards` 为真即留待玩家操作，为假才执行现有自动选取与 `TryClaim`。修改 `UnityWorld/Scripts/Game/Domain/GamePlay/Practice/CultivationMgr.cs` 中奖励结算入口的注释。验收固定、唯一候选、双候选在玩家过线时均有候选，实际奖励卡增量为零。
- [x] 1.2 **沿用同一份已领记录。** 复用同目录 `GongFaRewardData.cs` 的 `Candidates`、`Selected`、`GetCandidates`、`GetSelected`，以及 `GongFa.cs` 的 `GetRewards`、`TryClaimReward`。领域数据新增字段数应为零。核对 `TryClaim` 在授卡成功后才写 `Selected[node]`。在 `UnityWorld/Scripts/Tests/CultivationRewardTests.Claims.cs` 的 `InstanceClaims` 中，对固定卡也执行首次、重复、错实例三次提交，核对只有首次合法领取增加一张。
- [x] 1.3 **把出生矩阵改为真实持卡与节点双重断言。** 修改 `UnityWorld/Scripts/Tests/CultivationRewardTests.Birth.cs` 的 `BirthMatrix`。使用现有 25 点固定、50/80 点抽取夹具，从 60 升到 85，全程先不手领。以“奖励卡/待领/已领”计，玩家应为 `0/2/0 → 0/3/0`，生成 NPC 为 `2/0/2 → 3/0/3`，模板为 `0/0/0 → 1/0/1`。同时更新显式 Player 出生、已拥有唯一候选、全固定功法的旧断言。两册各领一次后才有两份同名奖励，NPC 的同种子重放结果一致。
- [x] 1.4 **把失败放到实际会发牌的步骤测。** 修改 `CultivationRewardTests.Claims.cs` 的 `ProgressAndRetry`。当前夹具用缺失卡定义触发发牌失败。玩家用例改为过线成功、点击授卡失败、恢复定义后用原候选领取成功；自动 NPC 独立保留批次中途失败、恢复再推进的用例。核对同阈值不同序号、首次成功不重复、失败节点未写 `Selected`。在 `CultivationRewardTests.Birth.cs` 的 `Week` 核对待领期间进度与修为照常增长。运行第 5.1 项的奖励专项。

## 2. 把绘制出来的节点接到正确的功法实例

- [x] 2.1 **新增可复用的节点控件。** 新增 `scripts/client/ui/loadout/CultivationRewardMilestones.cs`，主类 `CultivationRewardMilestones`。拟新增绑定方法 `Bind` 和点击事件 `RewardNodePressed`，事件携带 `gongFaId`、`nodeIndex`。从 `PlayerLoadoutAttributes.cs` 迁入 `DrawMilestones`、`OnMilestoneInput` 对应的绘制与命中逻辑。绑定或刷新时读快照，动画帧只重画。用同阈值的两个节点验证绘制区与点击区一致，单击能分别返回两个原始序号。
- [x] 2.2 **接通主功法进度条和悬停说明。** 修改 `scenes/loadout/player_card_loadout.tscn` 的现有 `%Milestones`，挂上新控件。在 `PlayerLoadoutAttributes.cs` 的 `ShowCharacter` 绑定当前展示的实际功法实例，补齐 `RewardName` 对 `CardDraw` 的说明。验收未到阈值、模板已过阈值但无记录、待领、已领四种状态；只有待领循环明灭。悬停固定卡见卡名，唯一抽取见类型和卡名，双候选见类型及二选一，已领见实领卡名。原阈值文字和其他类型的现有提示照常显示。
- [x] 2.3 **让非主功法也能领。** 在 `scenes/ui/CardTip.tscn` 的修炼区域新增默认隐藏的 `%RewardMilestones`，复用同一控件。修改 `scripts/client/ui/DetailTips.PinnedCards.cs` 的内部 `PinCard`、`UpdatePinnedCard` 和 `scripts/client/ui/loadout/PlayerCardLoadout.cs` 的 `ShowDetails`、`Refresh`，仅为玩家实际持有的功法固定详情绑定该册节点。刷新解绑旧回调，关闭释放引用。打开两册同名功法详情，只点第二册，验证第一册、出战主功法与修炼选择均保持原状态；普通卡悬停和编辑器预览不出现领奖入口。
- [x] 2.4 **调整旧宿主检查，让它能跑到领奖步骤。** 修改 `scripts/client/ui/PlayerLoadoutHostCheck.cs` 的 `Run`：从打开的配装窗口已有的 `ActorId` 查询角色，替换“恰有两张金斩”的角色定位；后续确实需要第二张做重复卡摆位检查时，先点击 25 点节点领取并核对数量。保持 `TestHome.CreateLoadoutActor` 的正式 Player 出生路径。调整 `PlayerLoadoutHostCheck.CharacterRules.cs` 的节点检查，保留未解锁金针提示并加入已领后的提示。执行首页宿主检查，角色可被定位、两册实例能分辨。

## 3. 在背包上展示候选，并让一次点击完成领取

- [x] 3.1 **新增领奖浮层及卡面。** 新增 `scenes/loadout/cultivation_reward_picker.tscn` 和 `scripts/client/ui/loadout/CultivationRewardPicker.cs`，主类 `CultivationRewardPicker`。场景内拟设 `%Backdrop` 遮罩与 `%Choices` 横排容器。在 `player_card_loadout.tscn` 实例化为 `%RewardPicker`，默认隐藏。拟新增 `OpenChoices`、`Dismiss` 和 `CardChosen`。用候选定义及 `CardTipData.Definition` 读卡名、卡图、说明、占格、消耗；候选卡面只读预览。用两张不同形状、不同消耗的卡核对左右顺序、内容及鼠标高亮，打开预览时实际持卡不变。
- [x] 3.2 **把节点输入路由到唯一的领取操作。** 在 `scripts/client/ui/loadout/PlayerCardLoadout.cs` 拟新增 `OpenRewardNode(gongFaId, nodeIndex)`、`ClaimRewardCard(gongFaId, nodeIndex, cardId)` 和浮层引用 `rewardPicker`。背包持有者与功法实例在打开、提交时各校验一次。未登记或已领直接返回；一张候选调用正式领取，两张才打开浮层。一次左键点击卡面即触发提交。复用 `TryClaimReward`，界面只读候选；重复点击、点击另一张、移除功法后再点都不能额外发卡。
- [x] 3.3 **保证浮层优先吃到输入。** 在 `CultivationRewardPicker.cs` 管理遮罩、卡面命中和关闭输入，在 `PlayerCardLoadout._UnhandledKeyInput` 优先处理已打开的选牌层。遮罩高于已经打开的固定详情，点击灰色区域与 Esc 均只收起选牌层。背包 `Close`、换人和 `_ExitTree` 时清理浮层。验收背景按钮、拖放、固定详情均收不到该次输入；两种方式各退出一次，再开候选和顺序相同。
- [x] 3.4 **领取成功后保住背包编辑现场。** 在 `PlayerCardLoadout.ClaimRewardCard` 调用已有 `SyncWorldLoadout`、`Refresh`；结合 `SyncOwnedCards` 和 `PlayerLoadoutEditing.cs` 的 `Save` 检查新卡进入已有草稿。只在领域层授卡成功后播放简短选中反馈并更新实领状态；请求失效或授卡失败时重读快照，可重试的候选原样保留。用“移动旧卡 → 领新卡 → 保存”和“移动旧卡 → 领新卡 → 直接关闭”各验一次，前者保留两项结果，后者只保留已领新卡。
- [x] 3.5 **把选牌交互挂入现有 Godot 测试入口。** 新增 `scripts/client/ui/PlayerLoadoutHostCheck.Rewards.cs` 作为已有 `PlayerLoadoutHostCheck` 的测试分部，拟新增 `CheckRewardPicker`。由 `PlayerLoadoutHostCheck.Run` 调用。用隔离的双候选功法夹具走真实解锁；通过现有鼠标输入辅助操作节点、暗处和卡面，不直接调用领取方法代替点击。覆盖左右卡各一次、连点、Esc、背景不穿透、未保存摆位和非主功法。每次检查实际持卡差值及所属节点实领 ID。

## 4. 走通一轮真实周结算

- [x] 4.1 **把现有金针周测试改成点领闭环。** 修改 `scripts/client/ui/PlayerLoadoutHostCheck.CharacterRules.cs` 的 `CheckCultivationWeek`。记录金针数量，沿用悟性 10、金法 40 点和真实 `WorldMgr.AdvanceWeek()`。过周先断言功法到 50 点、境界修为加 10、金针数量不变、50 点节点待领；再点节点，断言金针增加一张、详情刷新、再次点击不变。保留原停练和下周修为断言。
- [x] 4.2 **分别验证接近首次游玩和多奖励积压的情况。** 在奖励专项及 `CheckRewardPicker` 中覆盖 45 → 85 点、50 点固定加 80 点双选的样例。先领 80 点，退出背包再回到该册领 50 点。分步核对实际奖励卡增量为 0、1、2，已领顺序与点击一致，两份奖励互不消耗。NPC 同批次自动得到两张，待领数为零。

## 5. 集成验收与交付

- [x] 5.1 **运行领域专项与关联回归。** 在 `UnityWorld/` 执行 `dotnet build UnityWorld.csproj`。执行 `dotnet run --project Console/UnityWorld.Console.csproj -- --cultivation-reward-tests`，再分别以 `--template-tests`、`--npc-movement-tests` 运行模板、世界周回归。验收第 1.3 项的六组实测计数，并确认重复领取、失败重试、同种子 NPC 抽取均通过。
- [x] 5.2 **验证真实背包画面与输入。** 在仓库根执行 `dotnet build Xianxia.Client.csproj`，用 Godot .NET 启动 `--headless --path . -- --check-player-loadout-host`。再以有窗口模式从首页查看节点明灭、背景压暗和两张卡的可读性，实际点一次选择。交付时列出原文件的逐项改动、新增文件，并附待领节点、双卡浮层及领取后状态的验收记录。

## 验收记录

- 真实工作周将玩家功法从 45 点推到 85 点，境界修为加 40。50 点金针和 80 点双候选同时待领。先领 80 点，退出背包后回到原册再领 50 点，奖励卡累计增量依次是 0、1、2。自动 NPC 在同样的两个节点直接获得两张，待领数为零。
- 当前数据下领域专项与 Godot 选牌专项通过。模板回归 193 项断言、NPC 移动与世界周回归 476 项断言、完整 Godot 背包宿主回归，均使用 `3b6f1ed` 的隔离数据副本通过，因为旧宿主仍引用当前数据中已移除的功法定义。两套工程均编译通过。
- 有窗口的 Godot 在 1920×1080 下执行了真实界面点击。记录 `reward-week-01-pending.png` 与 `reward-week-02-pulse.png` 对照节点明灭，`reward-week-03-picker.png` 展示背包遮罩、卡图、占格、灵元消耗和效果，`reward-week-04-claimed.png` 显示两张奖励已入包且节点停止明灭。窗口截图中的测试牌借用项目已有卡图。

### 原文件改动

- `GongFaSystemReward.cs` 按角色来源分流发奖。`CultivationMgr.cs` 更新节点结算入口注释。
- `CultivationRewardTests.Birth.cs` 覆盖三类出生与混合节点过周。`CultivationRewardTests.Claims.cs` 覆盖错实例、失败重试和重复提交。`TemplateBackpackTests.cs` 校验玩家固定卡待领和生成 NPC 自动授卡。
- `PlayerLoadoutAttributes.cs` 将主功法进度交给节点控件。`DetailTips.PinnedCards.cs` 为固定详情绑定对应功法实例。`PlayerCardLoadout.cs` 接入节点、浮层与领取后的草稿同步。
- `player_card_loadout.tscn` 安装主功法节点控件与浮层。`CardTip.tscn` 增加固定详情的节点区。
- `PlayerLoadoutHostCheck.cs` 接入领奖回归并调整角色定位。`PlayerLoadoutHostCheck.CharacterRules.cs` 验证主功法、同名非主功法与金法过周点领。`TestHome.cs` 增加独立选牌回归入口。

### 新增文件

- `CultivationRewardMilestones.cs` 绘制进度节点，并处理悬停和命中。
- `CultivationRewardPicker.cs` 与 `cultivation_reward_picker.tscn` 提供双卡浮层、模态输入与领取反馈。
- `PlayerLoadoutHostCheck.Rewards.cs` 通过真实鼠标事件验证选牌、取消、去重、草稿及同周多节点领取。
