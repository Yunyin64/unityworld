# 实施任务

## 1. 开场、属性和数值修正

- [x] 1.1 在 KeywordDefines.json 和 Keywords/FuLu.lua 登记符箓，关键词 OnBattleStart 统一先调 Apply 再 Recall，在本命物资格中排除符箓。更新符箓说明，核对单卡只写 Apply、部署不会再次触发开场。
- [x] 1.2 在 CombatNpc.ModifyHook、属性汇总与有效卡判断中接通 Card 与 Buff，补光环说明和小样本，检查叠加撤销、修正只算一次及项目编译。最终属性读取方式见 3.2。
- [x] 1.3 扩展 CombatBaseAction.RemoveRandomWound 和冻结选取，按物理伤势标签、格数和 Active 主词筛选，核对既有调用保留原语义。检查 Lua 能调用实际的灵元统计、装备及动作接口。

## 2. 已选卡与配套定义

- [x] 2.1 配置 59 张法术及对应 Lua，核对五行顺序、十种双色射击、冰锥术刺击、实际移盾和共边计数。
- [x] 2.2 配置 40 门功法的卡、修炼定义与 Lua，沿用 Ling_JuLing 和 Ling_TuNa。检查相同 ID、主词、扫法、武修装备格、轮首与对拼事件。
- [x] 2.3 配置 46 种物品、8 个法宝效果和同 ID 物品记录，补全其 Lua。同步卡表索引并以清单核对 153 项无重名漏项，轻量检查符箓、光环、耗材、法宝状态和脚本加载。

## 3. 替换引用与集成

- [x] 3.1 在 Data/Npc、功法奖励、配装示例及相关检查中替换旧 ID，保留行列圈及装备和本命物语义。记录对应关系，检查正式模板与替换后的奖励引用完整。
- [x] 3.2 将所有属性光环统一为 OnModifierStat 读取，去掉 CombatCard 上的受益者登记及挂撤刷新。同步 15 张卡、派生公式和光环说明，核对重复读取、只读上限、转移、叠加、召回与重部署。
- [x] 3.3 用少量代表场景核对模板装配和卡牌联动，检查 OpenSpec 严格校验、编译和改动范围，记录已查及仍需全量验证的内容。

## 验证记录

2026-12-22 在 UnityWorld 目录完成以下检查。

- 将[已选基础卡](../../../Docs/战斗/已选基础卡.md)逐系列展开，153 项的名称、主词与类型、体量、费用、脚本及配套定义一致。40 门功法的 162 个奖励节点均能解析，覆盖 59 张法术。5 张符箓只实现 `Apply`，15 张属性光环只在属性读取时贡献。
- `dotnet run --project Console/UnityWorld.Console.csproj --no-restore -- --basic-card-tests` 编译并返回 `BASIC_COMBAT_CARDS_OK`。[小样本](../../../Scripts/Tests/BasicCombatCardTests.cs)检查了全部牌效脚本加载、两符叠加及再部署、锁印换人、属性环与上限、卡和状态修正、法宝激活、物理伤势治疗、移盾、灼烧、六份模板装配及长剑招式。编译仍有既存的 CS0414 和 CS8632 警告。
- `openspec validate add-basic-combat-cards-and-auras --strict` 和 `git diff --check` 通过。旧属性转发配置和脚本已去掉，无 C# 文件删除。

本次只做轻量检查。全部牌效组合、长局战斗、完整模板与修炼回归、Godot 回放和数值平衡仍需另行验证。预览只记录在[设计](design.md)中，丹药品阶留给炼丹。
