# TCA 效果拼装 · 讨论稿

## Why

现有 Python 实验先抽模板，再统计拼出来的结构。策划希望直接控制每种结构出现的机会，并最终在游戏工具界面里看到抽到的具体效果。[实验脚本](../../../tools/sample_tca.py)

## What Changes

- 本轮已确定模式层：先抽完整模式；单条有 16 种，有序双条逐行配权重，两段最多出现一个拼点。
- 本轮已用实际例子核对模式语义，并记录 C# 模板、API 和 Lua 的可扩展方向。[阶段记录及完整权重表](../../../Docs/战斗/TCA工作区/单条效果模式与抽取权重.md)
- 提案保持开放。下一轮讨论从已选模式生成具体效果的过程，包括候选如何组成、模板与参数如何选择，以及缺少素材时怎样处理。UI 和 Lua 生成的完整流程随后补入。

## Capabilities

### New Capabilities

- `combat-tca-effect-composition` 管理战斗效果的拼装模式与模式权重。本轮增量规格仅覆盖已经确认的模式规则。

### Modified Capabilities

本轮沿用现行的战斗 TCA 目录作为素材来源。[目录规格](../../specs/combat-tca-catalog/spec.md)

## Impact

后续涉及 UnityWorld 的 C# 配置与拼装逻辑、战斗 Lua 及 Godot 工具界面。此稿记录讨论进度，实施范围与任务等内容抽取流程明确后再定。
