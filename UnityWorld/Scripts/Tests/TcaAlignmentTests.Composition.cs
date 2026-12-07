using System.Text.Json;
using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyComposition(Lua lua, string dataRoot, TcaComposer composer)
    {
        var singles = composer.Modes.Where(pair => !pair.Key.Contains('。')).ToArray();
        var doubles = composer.Modes.Where(pair => pair.Key.Contains('。')).ToArray();
        Check(singles.Length == 16 && singles.Count(pair => pair.Value > 0) == 14 && singles.Sum(pair => pair.Value) == 650,
            "单条权重从 16 个模式中启用 14 个，合计 650");
        Check(doubles.Length == 256 && doubles.Count(pair => pair.Value > 0) == 41 && doubles.Sum(pair => pair.Value) == 410,
            "双条保留有序的 256 个排列，启用 41 个，合计 410");
        Check(doubles.Where(pair => pair.Key.Split('。').All(segment => segment.StartsWith("T+"))).All(pair => pair.Value == 0) &&
            doubles.Where(pair => pair.Key.Split('。').All(segment => segment.EndsWith("Co"))).All(pair => pair.Value == 0),
            "双 T 和双 Co 都禁用");

        var random = new Rng(715);
        foreach (var pair in composer.Modes.Where(pair => pair.Value > 0))
        {
            var sampled = composer.Draw(random, pair.Key);
            Check(composer.IsComplete(sampled), "默认目录能拼出 " + pair.Key);
            using var script = (LuaFunction)lua.DoString("return function()\n" + composer.BuildLua(sampled) + "\nend")[0];
        }

        var eventSlots = composer.Draw(random, "T+c+A").Segments[0];
        eventSlots[1] = new TcaSlot("c", "", []);
        Check(composer.Replace(eventSlots, 0, random, "OnRoundStart") &&
            !composer.Replace(eventSlots, 1, random, "cond_check_contest_outcome"), "先选轮首时不能接胜负条件");
        eventSlots[0] = new TcaSlot("T", "", []);
        Check(composer.Replace(eventSlots, 1, random, "cond_check_contest_outcome") &&
            composer.Candidates(eventSlots, 0).Select(template => template.ID).SequenceEqual(["OnContestOverflow"]),
            "先选胜负条件时只能接实际对拼结算");

        var scopeSlots = composer.Draw(random, "s+A").Segments[0];
        scopeSlots[1] = new TcaSlot("A", "", []);
        Check(composer.Replace(scopeSlots, 0, random, "cond_select_directional_cards") &&
            !composer.Replace(scopeSlots, 1, random, "action_add_huo_debuff") &&
            composer.Replace(scopeSlots, 1, random, "action_slide_card") &&
            scopeSlots[1].Parameters["Domain"].GetString() == "Selected", "共边选卡只绑定可接卡的动作目标");

        var deploySlot = new TcaSlot("A", "action_deploy_specific", []);
        var deployParameter = composer.GetTemplate(deploySlot)!.ParamDefs.Single(parameter => parameter.Name == "CardDefineId");
        var loadedChoices = ActionDefineMgr.Instance.Get(deploySlot.TemplateId).ParamDefs
            .Single(parameter => parameter.Name == "CardDefineId").Value;
        var composedChoices = composer.ParameterChoices([deploySlot], 0, deployParameter);
        Check(loadedChoices.Count > 1 && composedChoices.Select(value => value.GetString())
            .SequenceEqual(loadedChoices.Select(value => value.GetString())), "指定部署共用动作管理器解析出的卡牌选项");

        var actionThenContest = composer.Draw(random, "A。Co");
        var contestThenAction = composer.Draw(random, "Co。A");
        Check(composer.BuildLua(actionThenContest).Contains("-- 第 1 段 · Apply") &&
            composer.BuildLua(contestThenAction).Contains("-- 第 1 段 · Contest") &&
            composer.Describe(actionThenContest).StartsWith("本卡结算时"), "Lua 保留段号，跨回调文案显示动作的结算时机");

        var scoreConfig = JsonSerializer.Deserialize<TcaCompositionDefine>(File.ReadAllText(
            Path.Combine(dataRoot, "Data", "TcaComposition.json")))!;
        VerifyCompositionWeights(scoreConfig);
        VerifyComposedBattle(lua, composer, random);
        Console.WriteLine("TCA_COMPOSITION_OK");
    }

    private static void VerifyCompositionWeights(TcaCompositionDefine configuration)
    {
        JsonElement Number(int value) => JsonSerializer.SerializeToElement(value);
        var first = new TcaTemplate { ID = "First", IsTrigger = true, Weight = 8, Score = 1, Multiplier = 3 };
        var second = new TcaTemplate { ID = "Second", IsTrigger = true, Weight = 1 };
        var gate = new TcaTemplate { ID = "Gate", APIType = APIType.Condition, LuaTemplate = "true", Score = -1, Multiplier = 2 };
        var burn = new TcaTemplate
        {
            ID = "Burn", APIType = APIType.Action, Weight = 1, AllowedTriggers = ["First", "Apply"],
            Score = 1, LuaTemplate = "Fake(ctx, {Gate}, {Value})",
            ParamDefs =
            [
                new() { Name = "Gate", Type = "Int", Value = [Number(1)], Score = [1], Multiplier = [2] },
                new() { Name = "Value", Type = "Int", Value = [Number(1), Number(2), Number(3)],
                    Score = [2, 2, 2], Weight = [3, 2, 1] }
            ],
            ExcludedParameterCombinations = [new() { ["Gate"] = Number(1), ["Value"] = Number(2) }]
        };
        var shield = new TcaTemplate
        {
            ID = "Shield", APIType = APIType.Action, Weight = 8, AllowedTriggers = ["Second", "Apply"],
            LuaTemplate = "Fake(ctx)", Score = 5
        };
        var fixture = new TcaComposer(configuration, [first, second, gate, burn, shield]);

        // 用同一随机流复算两个区间，检出把两段槽位合并抽或让档位数量影响模板权重的实现。
        for (int seed = 0; seed < 40; seed++)
        {
            var expected = new Rng(seed);
            bool triggerFirst = expected.Range(0f, 50f) < 30;
            bool firstPair = expected.Range(0f, 9f) < (triggerFirst ? 8 : 1);
            var actual = fixture.Draw(new Rng(seed), "T+A。c+A");
            Check(actual.Segments[0][0].TemplateId == (firstPair ? "First" : "Second") &&
                actual.Segments[0][1].TemplateId == (firstPair ? "Burn" : "Shield") &&
                actual.Segments[1][0].TemplateId == "Gate", "每段各自按槽位权重取样");
        }
        var isolated = new TcaComposer(configuration, [burn]);
        for (int seed = 0; seed < 12; seed++)
        {
            bool low = new Rng(seed).Range(0f, 4f) < 3;
            var actual = isolated.Draw(new Rng(seed), "A");
            Check(actual.Segments[0][0].Parameters["Value"].GetInt32() == (low ? 1 : 3),
                "档位权重 3、2、1 排除中档后按 3:1 取样");
        }
        burn.Weight = 3;
        shield.Weight = 1;
        for (int seed = 0; seed < 12; seed++)
        {
            bool pickBurn = new Rng(seed).Range(0f, 4f) < 3;
            Check(fixture.Draw(new Rng(seed), "A").Segments[0][0].TemplateId == (pickBurn ? "Burn" : "Shield"),
                "灼烧和灵盾的模板权重为 3:1，与参数档位数量无关");
        }
        var fixedAction = new TcaTemplate { ID = "Fixed", APIType = APIType.Action, LuaTemplate = "Fake(ctx)", Score = 4 };
        var formula = new TcaComposer(configuration, [first, gate, fixedAction, shield, burn]);
        var scored = new TcaDraft("T+c+A。A", [[new("T", first.ID, []), new("c", gate.ID, []), new("A", fixedAction.ID, [])],
            [new("A", shield.ID, [])]]);
        Check(formula.Score(scored) == 29, "触发、条件与动作分先加，再乘本段倍率，第二段独立加分");
        Check(formula.NodeScore(isolated.Draw(new Rng(1), "A").Segments[0][0]) == (7, 1),
            "模板分 1 与参数分 (1+2)×2 合计 7，缺省倍率为 1");
        fixedAction.Score = 8;
        fixedAction.Multiplier = 1.5f;
        Check(formula.Score(new TcaDraft("A", [[new("A", fixedAction.ID, [])]])) == 12,
            "改用新评分时 8×1.5 得 12，抽取权重独立");
        Check(!isolated.Replace(isolated.Draw(new Rng(1), "A").Segments[0], 0, new Rng(1)),
            "只有原有动作时不替换节点");
        var missing = new TcaComposer(configuration, [first]);
        var incomplete = missing.Draw(new Rng(1), "T+A").Segments[0];
        Check(incomplete[0].TemplateId == first.ID && incomplete[1].TemplateId.Length == 0 &&
            missing.Candidates(incomplete, 1).Count == 0, "无相容动作时保留已填的触发");
        Check(fixture.Candidates(incomplete, 1).Select(action => action.ID).SequenceEqual([burn.ID]),
            "补上兼容模板即可解除动作槽缺口");
    }

    private static void VerifyComposedBattle(Lua lua, TcaComposer composer, Rng random)
    {
        lua.DoString("CardBase = CardBase or {}");
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var actionCard = BackpackModelTests.Place(a, "bp_focus", 1, 0);
        var shot = BackpackModelTests.Place(a, "card_huo_shot", 1, 1);
        var targetCard = BackpackModelTests.Place(a, "bp_focus", 2, 0);
        var scene = StartContestScene(a, b);
        var owner = scene.GetCombatants()[a.Id];
        var enemy = scene.GetCombatants()[b.Id];
        var source = owner.GetField().Single(card => card.Id == actionCard.Id);
        void Bind(CombatCard card, TcaDraft draft)
        {
            card.env = (LuaTable)lua.DoString(composer.BuildLua(draft))[0];
            card.env["m_Self"] = card;
            card.env["m_Owner"] = owner;
            card.ScanLuaHooks();
        }
        APIContext Context() => new() { Caster = owner, SourceCard = source, Scene = scene };
        void Choose(TcaSlot[] slots, int index, string id) =>
            Check(composer.Replace(slots, index, random, id), "可直选 " + id);
        void Value(TcaSlot slot, string key, object value) => slot.Parameters[key] = JsonSerializer.SerializeToElement(value);

        try
        {
            var scoped = composer.Draw(random, "s+A");
            var slots = scoped.Segments[0];
            slots[1] = new TcaSlot("A", "", []);
            Choose(slots, 0, "cond_select_directional_cards");
            Choose(slots, 1, "action_slide_card");
            Value(slots[0], "Direction", "Right");
            Value(slots[0], "Keyword", "Any");
            Value(slots[1], "Direction", "Right");
            Bind(source, scoped);
            var before = owner.Backpack.GetCardPosition(targetCard.Id);
            source.InvokeOwnHook("Apply", Context());
            Check(owner.Backpack.GetCardPosition(targetCard.Id)?.X > before?.X &&
                owner.Backpack.GetCardPosition(source.Id)?.X == 2, "生成的选区滑移只作用于本段选中的卡");

            var paired = composer.Draw(random, "c+A。A");
            Choose(paired.Segments[0], 0, "cond_backpack_mana_at_least");
            Value(paired.Segments[0][0], "ManaElement", "Huo");
            Choose(paired.Segments[0], 1, "action_add_huo_debuff");
            Choose(paired.Segments[1], 0, "action_gain_shield");
            Value(paired.Segments[1][0], "Domain", "Self");
            int originalShield = owner.ShieldValue;
            Bind(source, paired);
            source.InvokeOwnHook("Apply", Context());
            Check(owner.ShieldValue > originalShield && enemy.GetAllModifiers().All(buff => buff.DefineId != "Burn"),
                "第一段的条件失败，第二段仍在同一回调结算");

            var triggered = composer.Draw(random, "T+A。A");
            Choose(triggered.Segments[0], 0, "OnRoundStart");
            foreach (var segment in triggered.Segments)
            {
                Choose(segment, segment.Length - 1, "action_gain_shield");
                Value(segment[^1], "Domain", "Self");
            }
            Bind(source, triggered);
            int shieldBeforeEvent = owner.ShieldValue;
            scene.TriggerCombatEvent("OnRoundStart", new APIContext { Caster = enemy, Scene = scene });
            Check(owner.ShieldValue == shieldBeforeEvent, "对方轮首不触发本方轮首效果");
            scene.TriggerCombatEvent("OnRoundStart", new APIContext { Caster = owner, Scene = scene });
            Check(owner.ShieldValue == shieldBeforeEvent + triggered.Segments[0][1].Parameters["Amount"].GetInt32(),
                "本方轮首只结算带 T 的那一段");
            int shieldBeforeApply = owner.ShieldValue;
            source.InvokeOwnHook("Apply", Context());
            Check(owner.ShieldValue == shieldBeforeApply + triggered.Segments[1][0].Parameters["Amount"].GetInt32(),
                "卡牌结算只执行未带 T 的那一段");

            var aura = composer.Draw(random, "sc+Au");
            Choose(aura.Segments[0], 0, "scale_backpack_mana");
            Value(aura.Segments[0][0], "ManaElement", "Huo");
            Choose(aura.Segments[0], 1, "aura_owner_physique_scaled");
            float physique = owner.GetStat("TiPo");
            Bind(source, aura);
            source.InvokeOwnHook("PreStart", Context());
            foreach (var cell in owner.Backpack.EmptyCells().Take(4).ToArray()) owner.Backpack.PlaceMana(cell, ElementType.Huo);
            Check(owner.GetStat("TiPo") == physique + 4 && owner.GetStat("TiPo") == physique + 4, "体魄光环实时汇总且不累加");
            owner.Backpack.RemoveMana(2, ElementType.Huo, scene.Soul);
            Check(owner.GetStat("TiPo") == physique + 2, "移除两个灵元后体魄贡献随下次读取减少");

            var attack = composer.Draw(random, "sc+Co");
            Choose(attack.Segments[0], 0, "scale_backpack_mana");
            Choose(attack.Segments[0], 1, "contest_shot_scaled");
            Value(attack.Segments[0][0], "ManaElement", "Huo");
            Value(attack.Segments[0][1], "Element", "Huo");
            Value(attack.Segments[0][1], "AttackValue", 3);
            var shotCard = owner.GetField().Single(card => card.Id == shot.Id);
            Bind(shotCard, attack);
            LightContest(owner, shot);
            int hp = enemy.GetHp();
            ScanContestRows(scene, owner, enemy);
            ScanContestRows(scene, owner, enemy);
            Check(shotCard.ApplyCount == 1 && enemy.GetHp() == hp - 6, "2 倍缩放的一道 3 点火射击结算为一道 6 点");
        }
        finally
        {
            scene.Cleanup();
        }
    }

    private static void BindScopedWeaponAura(Lua lua, CombatCard source)
    {
        var composer = TcaComposer.Load(Path.GetDirectoryName(Path.GetDirectoryName(CardDefineMgr.Instance.DataDir))!);
        var draft = new TcaDraft("s+Au",
        [
            [
                new("s", "cond_select_directional_cards", new()
                {
                    ["Direction"] = JsonSerializer.SerializeToElement("Neighbor"),
                    ["Keyword"] = JsonSerializer.SerializeToElement("FaBao")
                }),
                new("Au", "aura_weapon_attack", new()
                {
                    ["Domain"] = JsonSerializer.SerializeToElement("Selected"),
                    ["Amount"] = JsonSerializer.SerializeToElement(1)
                })
            ]
        ]);
        lua.DoString("CardBase = CardBase or {}");
        source.env = (LuaTable)lua.DoString(composer.BuildLua(draft))[0];
        source.env["m_Self"] = source;
        source.env["m_Owner"] = source.Owner;
        source.ScanLuaHooks();
        source.InvokeOwnHook("PreStart", new APIContext { Caster = source.Owner, SourceCard = source, Scene = source.Scene });
    }
}
