# 功法背包点节点领奖

## Why

修炼里程碑已经能显示功法进度，但玩家的固定卡和唯一候选在过线时就入包，两张候选又缺少背包领取入口。把过线和授卡分开，玩家可以先看自己的配装，再决定何时领、领哪张。

## What Changes

- **BREAKING** 玩家在出生获得功法、后来学习功法或周修炼跨过卡牌节点时只取得领取资格。固定卡与唯一候选点击节点直接入包。两张候选点开浮层，再点任一卡面立即领取。
- 待领节点以明灭动画提示，悬停显示奖励类型与内容。选牌时保留背包画面，背景略暗，两张卡居中并排。点击暗处或按 Esc 可以收起，重开仍是同一批。
- NPC 在结算时自动领取固定卡或唯一候选，有两张时自动选一张。模板角色从恢复的进度继续结算新节点。

## Capabilities

### New Capabilities

- `backpack-cultivation-rewards` 描述玩家在功法背包查看、挑选和领取节点奖励的交互。

### Modified Capabilities

- `cultivation-card-rewards` 调整固定卡、唯一候选和多节点过线的授卡时机。
- `weekly-cultivation` 区分周结算获得的修炼进度、待领奖励和实际持卡。
- `npc-template-backpack` 对齐玩家、生成 NPC 与模板 NPC 的出生获卡规则。

前两项领域能力已由完成实施、尚未归档的前序变更声明。本提案沿用原能力路径，规格合并顺序见设计。

## Impact

修改点集中在 `GongFaSystemReward.Unlock`、Godot 功法背包的节点输入和选牌浮层。沿用每册功法的 `Candidates`、`Selected` 与正式授卡入口。实施范围是 `Card` 和 `CardDraw` 两类卡牌奖励，候选上限沿用两张。
