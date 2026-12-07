using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyComposition(string dataRoot, TcaEffectMgr manager)
    {
        var configuration = TcaCompositionDefine.Load(dataRoot);
        var singles = configuration.Modes.Where(row => row.Key.Second == null).ToArray();
        var doubles = configuration.Modes.Where(row => row.Key.Second != null).ToArray();
        Check(singles.Length == 16 && singles.Count(row => row.Value > 0) == 14 && singles.Sum(row => row.Value) == 650,
            "单条 16 个模式中有 14 个正权重，总权重 650");
        Check(doubles.Length == 256 && doubles.Count(row => row.Value > 0) == 41 && doubles.Sum(row => row.Value) == 410 &&
            doubles.Where(row => TcaCompositionDefine.PairConflict(row.Key.First, row.Key.Second!.Value) != null).All(row => row.Value == 0),
            "双条各行区分顺序，总权重 410，双触发与双拼点禁用");
        foreach (var result in manager.Draw(100, new Rng(715)))
        {
            if (result.Complete)
                Check(result.SlotResults.SelectMany(row => row).All(slot => slot.NodeScore.HasValue),
                    "完整拼装中每个节点都已算分");
            else
                Check(result.Score == null && result.SlotResults.SelectMany(row => row).Any(slot => slot.Message.Length > 0),
                    "缺素材保留现场与具体槽位");
        }

        var draft = new TcaTemplate { Effects = [Chain(TcaMode.TriggerConditionAction,
            Material(APIType.Trigger, "OnRoundStart", ("Subject", "Self")), Material(APIType.Condition, ""), Material(APIType.Action, ""))] };
        var denied = manager.DrawSlot(draft, 0, 1, new Rng(71), "cond_check_contest_outcome");
        Check(denied.Template.Effects[0].Slots[1].TemplateId.Length == 0, "已选轮首时不能接拼点结果条件");
        draft.Effects[0].Slots[0] = Material(APIType.Trigger, "");
        draft.Effects[0].Slots[1] = Material(APIType.Condition, "cond_check_contest_outcome", ("Outcome", "Win"));
        Check(manager.Evaluate(draft).SlotResults[0][0].TemplateChoices.Select(item => item.Id).SequenceEqual(["OnContestOverflow"]),
            "先选拼点胜负，触发只剩实际对拼结算");
        draft.Effects[0].Slots[0] = Material(APIType.Trigger, "OnContestOverflow");
        draft.Effects[0].Slots[2] = Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2));
        Check(manager.Evaluate(draft).Complete, "条件由 APIType 进入条件槽，按素材的触发名单完成拼装");
        var scaledBurn = new TcaTemplate { Effects = [Chain(TcaMode.ScaleAction,
            Material(APIType.Scale, "cond_count_directional_cards", ("Direction", "Right"), ("Keyword", "Any")),
            Material(APIType.Action, "action_burn_scaled", ("Domain", "Target"), ("Count", 1)))] };
        Check(manager.Evaluate(scaledBurn).Complete, "缩放由 APIType 进入缩放槽，能接可缩放灼烧");
        VerifySpecificDeployOptions(dataRoot);
        var random = new Rng(715);
        var action = Chain(TcaMode.Action, Material(APIType.Action, ""));
        var contest = Chain(TcaMode.Contest, Material(APIType.Contest, ""));
        var paired = manager.DrawSlot(new TcaTemplate { Effects = [action, contest] }, 0, 0, random, "action_gain_shield");
        paired = manager.DrawSlot(paired.Template, 1, 0, random, "action_atk");
        var reversed = manager.Evaluate(new TcaTemplate { Effects = [paired.Template.Effects[1], paired.Template.Effects[0]] });
        Check(paired.Complete && reversed.Complete && paired.Score == reversed.Score &&
            paired.SlotResults.Select(row => row.Single().Kind).Reverse()
                .SequenceEqual(reversed.SlotResults.Select(row => row.Single().Kind)),
            "交换两段时保留各自的槽位，整卡总分不变");
        VerifyCompositionWeights();
        VerifyTriggerSubjects(manager);
        VerifyActionEventRestriction();
        VerifyScopedWeaponPreview(manager);
        var slide = Material(APIType.Action, "action_slide_card", ("Domain", "Selected"), ("Direction", "Left"));
        var selectCards = Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Right"), ("Keyword", "Any"));
        var scopedSlide = manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ScopeAction, selectCards, slide)] });
        Check(ActionDefineMgr.Instance.Get(slide.TemplateId).ParamDefs.Single(parameter => parameter.Name == "Domain").Type == "CardDomain" &&
            scopedSlide.Complete && scopedSlide.SlotResults[0][1].ParameterChoices.Any(choice => choice.ParameterName == "Domain" && choice.IsBound),
            "滑移素材直接声明 CardDomain，Selected 接收本段选中的卡");
        Console.WriteLine("TCA_COMPOSITION_OK");
    }

    private static void VerifySpecificDeployOptions(string dataRoot)
    {
        var action = ActionDefineMgr.Instance.Get("action_deploy_specific");
        var deploy = new TcaSlot { Kind = APIType.Action, TemplateId = action.ID };
        foreach (var parameter in action.ParamDefs)
            deploy.Parameters.Add(parameter.Name, parameter.Value[0]);
        var template = new TcaTemplate { Effects = [new TcaEffect { Mode = TcaMode.Action, Slots = [deploy] }] };
        var result = new TcaEffectMgr(dataRoot).Evaluate(template);
        var expected = action.ParamDefs.Single(parameter => parameter.Name == "CardDefineId").Value;
        var offered = result.SlotResults[0][0].ParameterChoices.Where(choice => choice.ParameterName == "CardDefineId");
        Check(offered.Select(choice => choice.Value.GetString()).SequenceEqual(expected.Select(value => value.GetString())),
            "指定部署逐档采用正式动作配置的卡牌 ID");
    }

    private static TcaSlot Material(APIType kind, string id, params (string Key, object Value)[] values) => new()
    {
        Kind = kind, TemplateId = id,
        Parameters = values.ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value))
    };

    private static TcaEffect Chain(TcaMode mode, params TcaSlot[] slots) => new() { Mode = mode, Slots = [.. slots] };

    private static void VerifyTriggerSubjects(TcaEffectMgr manager)
    {
        var setup = new TcaTemplate { Effects = [Chain(TcaMode.TriggerAction, Material(APIType.Trigger, ""),
            Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2)))] };
        var rolled = manager.DrawSlot(setup, 0, 0, new Rng(715), "OnRoundStart");
        var choices = rolled.SlotResults[0][0].ParameterChoices;
        Check(rolled.Complete && choices.Select(choice => choice.Value.GetString())
            .SequenceEqual(["Self", "Ally", "Enemy", "Target", "All"]), "轮首触发通过原取样接口填写同一个范围参数");
        var defeat = manager.DrawSlot(setup, 0, 0, new Rng(715), "OnDefeated");
        Check(defeat.Complete && defeat.SlotResults[0][0].ParameterChoices.Length == 1 &&
            defeat.Template.Effects[0].Slots[0].Parameters["Subject"].GetString() == "Enemy", "唯一败退范围自动填入敌人");
        foreach (string eventId in new[] { "OnTick", "OnBattleStart" })
        {
            var global = manager.DrawSlot(setup, 0, 0, new Rng(715), eventId);
            Check(global.Complete && global.SlotResults[0][0].ParameterChoices.IsEmpty, eventId + " 全场事件没有角色填空");
        }

        var trigger = rolled.Template.Effects[0].Slots[0];
        foreach (var (_, value, _, _) in choices)
        {
            trigger.Parameters["Subject"] = value;
            var preview = manager.Evaluate(rolled.Template);
            Check(preview.Complete && preview.SlotResults[0][0].Description?.Contains("{Subject}") == true &&
                preview.Template.Effects[0].Slots[1].Parameters["Amount"].GetInt32() == 2,
                $"{value.GetString()} 可用于复核，保留描述占位符与动作数值");
        }
        trigger.Parameters["Subject"] = JsonSerializer.SerializeToElement("Selected");
        Check(!manager.Evaluate(rolled.Template).Complete, "选区的 Selected 无法填入触发范围");
    }

    private static void VerifyCompositionWeights()
    {
        string root = Directory.CreateTempSubdirectory("tca-weights-").FullName;
        string data = Path.Combine(root, "Data");
        string actionFile = Path.Combine(Directory.CreateDirectory(Path.Combine(data, "Action")).FullName, "test.json");
        string conditionFile = Path.Combine(Directory.CreateDirectory(Path.Combine(data, "Condition")).FullName, "test.json");
        var manager = new TcaEffectMgr(root);
        void Configure(TcaMode first, TcaMode? second = null)
        {
            object[] settings =
            [
                new { Key = "TcaModeWeights", ListValue = new[] { new { First = first.ToString(), Second = second?.ToString(), Weight = 1 } } },
                new { Key = "TcaSlotOrderWeights", ListValue = new[] { new { Kind = "Trigger", Weight = 30 },
                    new { Kind = "Condition", Weight = 20 }, new { Kind = "Action", Weight = 20 } } }
            ];
            File.WriteAllText(Path.Combine(data, "GlobalSetting.json"), JsonSerializer.Serialize(settings));
        }

        const string burn = """
            {"ID":"Burn","Tca":{"APIType":"Action","Weight":3,"Score":1,"AllowedTriggers":["First","Apply"],
             "ExcludedParameterCombinations":[{"Gate":1,"Value":2}]},"Desc":"给对手施加{Value}层灼烧",
             "ParamDefs":[{"Name":"Gate","Type":"Int","Value":[1],"Score":[1],"Multiplier":[2]},
                          {"Name":"Value","Type":"Int","Value":[1,2,3],"Weight":[3,2,1],"Score":[2,2,2]}]}
            """;
        const string shield = """
            {"ID":"Shield","Tca":{"APIType":"Action","Weight":1,"Score":5,"AllowedTriggers":["Second","Apply"]},
             "Desc":"获得5点灵盾"}
            """;
        try
        {
            File.WriteAllText(Path.Combine(data, "TriggerDefines.json"), """
                [{"ID":"First","Tca":{"Weight":8,"Score":1,"Multiplier":3}},{"ID":"Second","Tca":{"Weight":1}}]
                """);
            File.WriteAllText(conditionFile, """[{"ID":"Gate","Tca":{"APIType":"Condition","Score":-1,"Multiplier":2},"Desc":"满足条件"}]""");
            Configure(TcaMode.Action);
            File.WriteAllText(actionFile, $"[{burn}]");
            for (int seed = 0; seed < 32; seed++)
            {
                int value = new Rng(seed).Range(0f, 4f) < 3 ? 1 : 3;
                var result = manager.Draw(1, new Rng(seed))[0];
                Check(result.Complete && result.Template.Effects[0].Slots[0].Parameters["Value"].GetInt32() == value &&
                    result.Score == 7, "排除中档后仍按原下标取 3∶1，节点得 7 分");
            }
            foreach (string configuredBurn in new[] { burn, burn.Replace("[1,2,3]", "[1,2,3,4]") })
            {
                File.WriteAllText(actionFile, $"[{configuredBurn},{shield}]");
                for (int seed = 0; seed < 32; seed++)
                {
                    bool isBurn = new Rng(seed).Range(0f, 4f) < 3;
                    var actual = manager.Draw(1, new Rng(seed))[0];
                    Check(actual.Template.Effects[0].Slots[0].TemplateId == (isBurn ? "Burn" : "Shield"),
                        "增加参数档位后模板仍按 3∶1 抽取");
                }
            }
            File.WriteAllText(actionFile, $"[{burn},{shield}]");
            Configure(TcaMode.TriggerAction, TcaMode.ConditionAction);
            for (int seed = 0; seed < 48; seed++)
            {
                var expected = new Rng(seed);
                bool triggerFirst = expected.Range(0f, 50f) < 30;
                bool firstPair = triggerFirst ? expected.Range(0f, 9f) < 8 : expected.Range(0f, 4f) < 3;
                if (firstPair) expected.Range(0f, 4f); // 第一段灼烧的自由参数。
                expected.Range(0f, 40f); // 第二段从自己的两个槽重新抽填充顺序。
                bool secondBurn = expected.Range(0f, 4f) < 3;
                var result = manager.Draw(1, new Rng(seed))[0];
                var effects = result.Template.Effects;
                Check(result.Complete && effects[0].Slots[0].TemplateId == (firstPair ? "First" : "Second")
                    && effects[0].Slots[1].TemplateId == (firstPair ? "Burn" : "Shield")
                    && effects[1].Slots[^1].TemplateId == (secondBurn ? "Burn" : "Shield"), "两段分开抽槽序、模板和参数");
            }
            Configure(TcaMode.TriggerAction);
            File.WriteAllText(actionFile, "[]");
            var missing = manager.Draw(1, new Rng(715))[0];
            Check(!missing.Complete && missing.Template.Effects[0].Slots[0].TemplateId.Length > 0 &&
                missing.SlotResults[0][1].Message == "没有相容动作", "首次缺动作仍保留已抽触发");
            File.WriteAllText(actionFile, $"[{burn},{shield}]");
            var repaired = manager.DrawSlot(missing.Template, 0, 1, new Rng(715));
            string saved = JsonSerializer.Serialize(repaired.Template);
            var retry = manager.DrawSlot(repaired.Template, 0, 1, new Rng(715));
            Check(repaired.Complete && retry.Complete && retry.SlotResults[0][1].Message == "没有其他相容动作" &&
                JsonSerializer.Serialize(retry.Template) == saved, "补料后可填槽，唯一动作不能被重抽丢失");

            const string fixedAction = """{"ID":"Fixed","Tca":{"APIType":"Action","Score":4}}""";
            File.WriteAllText(actionFile, $"[{fixedAction},{shield}]");
            var first = new TcaEffect { Mode = TcaMode.TriggerConditionAction, Slots =
                [new() { Kind = APIType.Trigger, TemplateId = "First" }, new() { Kind = APIType.Condition, TemplateId = "Gate" },
                 new() { Kind = APIType.Action, TemplateId = "Fixed" }] };
            var second = new TcaEffect { Mode = TcaMode.Action, Slots = [new() { Kind = APIType.Action, TemplateId = "Shield" }] };
            Check(manager.Evaluate(new TcaTemplate { Effects = [first, second] }).Score == 29,
                "第一段 (1−1+4)×3×2，第二段独立加 5，整卡得 29");
            File.WriteAllText(actionFile, $"[{fixedAction.Replace("\"Score\":4", "\"Score\":8,\"Multiplier\":1.5")}]");
            second.Slots[0].TemplateId = "Fixed";
            Check(manager.Evaluate(new TcaTemplate { Effects = [second] }).Score == 12,
                "同一素材采用新评分 8×1.5 后重算为 12");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void VerifyActionEventRestriction()
    {
        string root = Directory.CreateTempSubdirectory("tca-winner-").FullName;
        try
        {
            string data = Path.Combine(root, "Data");
            Directory.CreateDirectory(Path.Combine(data, "Action"));
            string official = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            foreach (string file in new[] { "GlobalSetting.json", "TriggerDefines.json" })
                File.Copy(Path.Combine(official, file), Path.Combine(data, file));
            File.WriteAllText(Path.Combine(data, "Action", "winner.json"), """
                [{"ID":"winner_burn","DisplayName":"灼烧胜方","Desc":"使对拼胜方获得一层灼烧",
                  "Tca":{"APIType":"Action","AllowedTriggers":["OnContestOverflow"]}}]
                """);
            var manager = new TcaEffectMgr(root);
            var trigger = Material(APIType.Trigger, "OnRoundStart", ("Subject", "Self"));
            var draft = new TcaTemplate { Effects = [Chain(TcaMode.TriggerAction, trigger, Material(APIType.Action, "winner_burn"))] };
            Check(!manager.Evaluate(draft).Complete, "胜方动作由自己的事件名单限制触发");
            draft.Effects[0].Slots[0] = Material(APIType.Trigger, "OnContestOverflow");
            Check(manager.Evaluate(draft).Complete, "动作和它允许的实际对拼事件能完成拼装");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void VerifyRoleScope(CombatNpc owner, CombatNpc enemy)
    {
        var ctx = new APIContext { Caster = owner, Scene = owner.Scene };
        var api = APIMgr.Instance;
        Check(api.Get("SelectNpcs").Method.GetCustomAttributes(typeof(APIFuncAttribute), false)
            .Single() is APIFuncAttribute { ApiType: APIType.Scope } &&
            api.Get("AddElementBuff").ParamsList.Single(p => p.Name == "Domain").Type == "NpcDomain", "角色选区和动作的正式签名");
        ctx.Set("Domain", "Selected");
        ctx.NpcTargets = [owner, enemy];
        api.Execute("SelectNpcs", ctx);
        Check(ctx.GetObject("Result") is List<CombatNpc> roles && roles.SequenceEqual(new[] { owner, enemy }), "角色选区传递同一批实际角色");
        ctx.NpcTargets.Clear();
        api.Execute("SelectNpcs", ctx);
        Check(ctx.GetObject("Result") is List<CombatNpc> { Count: 0 } && ctx.NpcTargets.Count == 0, "角色选区为空时保留空结果");

        // 用正式的灼烧素材核对角色目标接线。
        string root = Directory.CreateTempSubdirectory("tca-role-scope-").FullName;
        try
        {
            string official = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            string data = Path.Combine(root, "Data");
            Directory.CreateDirectory(Path.Combine(data, "Action"));
            Directory.CreateDirectory(Path.Combine(data, "Condition"));
            File.Copy(Path.Combine(official, "GlobalSetting.json"), Path.Combine(data, "GlobalSetting.json"));
            File.Copy(Path.Combine(official, "Action", "ActionTemplate_ElementBuff.json"),
                Path.Combine(data, "Action", "ActionTemplate_ElementBuff.json"));
            foreach (string name in new[] { "ConditionTemplate_Workbench.json", "ConditionTemplate_Spatial.json" })
                File.Copy(Path.Combine(official, "Condition", name), Path.Combine(data, "Condition", name));
            File.WriteAllText(Path.Combine(data, "Condition", "scope_validation.json"), """
                [{"ID":"scope_missing_domain","Tca":{"APIType":"Scope"}},
                 {"ID":"scope_invalid_domain","Tca":{"APIType":"Scope","ScopeDomain":"String"}}]
                """);
            var mgr = new TcaEffectMgr(root);
            var action = Material(APIType.Action, "action_add_huo_debuff", ("Domain", "Selected"), ("Count", 1));
            var scope = Material(APIType.Scope, "scope_select_npcs", ("Domain", "Self"));
            var draft = new TcaTemplate { Effects = [Chain(TcaMode.ScopeAction, scope, action)] };
            foreach (string domain in new[] { "Self", "Target" })
            {
                scope.Parameters["Domain"] = JsonSerializer.SerializeToElement(domain);
                var preview = mgr.Evaluate(draft);
                Check(preview.Complete && preview.SlotResults[0][1].ParameterChoices.Single(choice => choice.ParameterName == "Domain").IsBound,
                    domain + " 的角色选区能绑定后续的角色动作");
            }
            draft.Effects[0].Slots[0] = Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Right"), ("Keyword", "Any"));
            Check(!mgr.Evaluate(draft).Complete, "选卡的 Scope 不能接角色灼烧");
            foreach (string id in new[] { "scope_missing_domain", "scope_invalid_domain" })
            {
                draft.Effects[0].Slots[0] = Material(APIType.Scope, id);
                var invalid = mgr.Evaluate(draft);
                Check(!invalid.Complete && invalid.SlotResults[0][0].Message.Contains("Tca.ScopeDomain"),
                    id + " 必须直接声明有效选区类型");
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void VerifyScopedWeaponPreview(TcaEffectMgr manager)
    {
        var draft = new TcaTemplate { Effects = [Chain(TcaMode.ScopeAura,
            Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Neighbor"), ("Keyword", "FaBao")),
            Material(APIType.Aura, "aura_weapon_attack", ("Domain", "Selected"), ("Amount", 1)))] };
        var preview = manager.Evaluate(draft);
        Check(preview.Complete && preview.SlotResults[0][1].ParameterChoices.Any(choice => choice.IsBound &&
            choice.ParameterName == "Domain" && choice.Value.GetString() == "Selected"), "选卡能绑定装备攻击光环的范围");
    }
}
