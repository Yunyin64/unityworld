using System.Text.Json;
using System.Text.RegularExpressions;
using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyCatalog(Lua lua, string dataDir)
    {
        VerifyRegisteredLuaExports();
        lua["package.path"] = Path.Combine(dataDir, "LuaScripts", "?.lua") + ";" + lua["package.path"];
        lua.DoString("require('TcaAura')");
        Check(APIMgr.Instance.Get("AddAuraStat") == null && APIMgr.Instance.Get("AddAuraEffect") == null &&
            lua["AddAuraStat"] is LuaFunction && lua["AddAuraEffect"] is LuaFunction, "TCA 自动合并只由 Lua 素材层提供");
        var triggerIds = VerifyJsonCatalog(Directory.EnumerateFiles(Path.Combine(dataDir, "Trigger"), "*.json"),
            TriggerDefineMgr.Instance.GetAll().Select(entry => entry.ID));
        Check(!triggerIds.Contains("trigger_none") && triggerIds.SetEquals(LuaMgr.HookToEventId.Values),
            "正式目录的每个触发都映射到事件，无触发由效果模式表示");

        var keywords = KeywordMgr.Instance.GetAll().ToArray();
        VerifyJsonCatalog([Path.Combine(dataDir, "KeywordDefines.json")], keywords.Select(word => word.ID), tcaMaterial: false);
        Check(keywords.All(word => KeywordMgr.Instance.GetKeyword(word.ID) != null),
            "内置关键词都已成功绑定行为表");
        var shield = keywords.Single(word => word.ID == "Shield");
        var response = keywords.Single(word => word.ID == "Response");
        Check(response is { IsMain: true, UsesEventTrigger: true, StartsContest: false } &&
            KeywordMgr.Instance.CanUseOnEvent(response.ID) && !KeywordMgr.Instance.CanUseAtScan(response.ID),
            "内置响应词的离线制卡说明与真实 Lua 入口一致");
        Check(shield.Script == "Equip_Shield.lua" && !shield.StartsContest,
            "装备盾关键词绑定装备脚本，不开放拼点");

        var actions = ActionDefineMgr.Instance.GetAll().ToArray();
        VerifyJsonCatalog(Directory.EnumerateFiles(Path.Combine(dataDir, "Action"), "*.json"),
            actions.Select(entry => entry.ID));
        var selectedTargets = actions.SelectMany(action => action.ParamDefs)
            .Where(parameter => parameter.Value.Any(value => value.ValueKind == JsonValueKind.String && value.GetString() == "Selected"));
        Check(selectedTargets.All(parameter => parameter.Type is "CardDomain" or "NpcDomain"),
            "允许 Selected 的动作参数在素材中直接声明接收卡牌或角色");
        Check(actions.Any(entry => CallsApi(entry, "RecoverMP"))
            && actions.Any(entry => CallsApi(entry, "ReduceMP")), "目录收录直接增减 MP");
        Check(actions.All(entry => !CallsApi(entry, "ModifyContest") && !CallsApi(entry, "NextContestBonus"))
            && APIMgr.Instance.Get("ModifyContest") == null && APIMgr.Instance.Get("NextContestBonus") == null,
            "拼点强化使用 Buff，不发布通用槽内改值及下次改值接口");
        Check(APIMgr.Instance.Get("ScheduleRoundAction") == null && lua["ScheduleRoundAction"] == null
            && APIMgr.Instance.Get("AddRoundBuff") == null && lua["AddRoundBuff"] == null,
            "已移除两个轮次动作的 API 和 Lua 包装");
        Check(actions.All(entry => entry.ID != "action_add_npc_buff"), "通用拼点模板已由用途明确的动作替代");
        var deflectionApi = APIMgr.Instance.Get("AddDeflection")?.Method
            ?.GetCustomAttributes(typeof(APIFuncAttribute), false).FirstOrDefault();
        Check(actions.Any(entry => entry.ID == "action_add_deflection" && CallsApi(entry, "AddDeflection"))
            && actions.Where(entry => CallsApi(entry, "AddNpcBuff")).SelectMany(entry => entry.ParamDefs)
                .Where(param => param.Name == "BuffId").All(param => param.Value.All(value => value.GetString() != "Deflection"))
            && deflectionApi is APIFuncAttribute { ApiType: APIType.Action },
            "卸力通过独立防御动作选择");
        var conditions = ConditionDefineMgr.Instance.GetAll().ToArray();
        VerifyJsonCatalog(Directory.EnumerateFiles(Path.Combine(dataDir, "Condition"), "*.json"),
            conditions.Select(entry => entry.ID));
        using var hasKeyword = lua.GetFunction("HasKeyword");
        var probe = new StageCard();
        var query = new APIContext();
        string[] cardKinds = ["FaBao", "FaShu", "Pill", "Accessory", "Material", "SpiritStone", "ZhaoShi", "GongFa", "Item", "Wound"];
        foreach (string id in new[] { "cond_self_has_keyword", "cond_source_has_keyword" })
        {
            var options = conditions.Single(c => c.ID == id).ParamDefs.Single(p => p.Name == "Keyword");
            Check(options.Value.Select(v => v.GetString()).SequenceEqual(cardKinds)
                && options.Labels.Count == cardKinds.Length && options.Labels.All(label => !string.IsNullOrWhiteSpace(label)),
                id + " 仅提供有显示名称的卡类");
        }
        Check(triggerIds.Contains("OnCardScanned") && !triggerIds.Contains("OnScanEnd"),
            "扫描到卡牌使用独立公开事件，主关键词内部的末格回调仍不参与 TCA 抽取");
        // 组卡只选卡类，脚本仍可查询发动方式、机制和装备部位。
        string[] otherKeywords = ["Active", "Passive", "Response", "Amount", "Consume", "Flexible", "LianJi", "Armor", "Shield", "Shoes"];
        foreach (var word in cardKinds.Concat(otherKeywords))
        {
            var system = CardMgr.Instance.KeywordSystem;
            bool main = GameDataMgr.Instance.Keywords.Get(word).IsMain;
            system.Initialize(probe, main ? [word] : ["Passive", word]);
            Check(KeywordMgr.Instance.GetKeyword(word) != null && (bool)hasKeyword.Call(query, probe, word)[0],
                "关键词变体可检查已注册的 " + word);
            system.Initialize(probe, [word == "Passive" ? "Active" : "Passive"]);
            Check(!(bool)hasKeyword.Call(query, probe, word)[0], "关键词变体读取本卡实际词表 " + word);
        }
        foreach (var action in actions)
            VerifyTemplate(lua, action);
    }

    private static bool CallsApi(ActionDefine? action, string name) =>
        action?.LuaTemplate.TrimStart().StartsWith(name + "(", StringComparison.Ordinal) == true;

    private static void VerifyRegisteredLuaExports()
    {
        string directory = Directory.CreateTempSubdirectory("tca-api-").FullName;
        try
        {
            APIMgr.Instance.ExportLua(directory);
            using var lua = new Lua();
            lua["API"] = APIMgr.Instance;
            foreach (string file in Directory.GetFiles(directory, "*.lua")) lua.DoString(File.ReadAllText(file));
            foreach (string name in new[] { "CheckContestOutcome", "SelectDirectionalCards", "CountDirectionalCards", "HasDirectionalCard",
                "WasCardUsedOnSide", "WasCardMovedIntoSide", "GrantFreezeImmunityAura", "SelectNpcs", "SlideCard", "Deploy", "Recall",
                "ReadStageResource", "ReadManaUsed", "ConsumeElementStacks", "ScaleIncomingDamage", "AddStatBuff",
                "CheckResourceBelowHalf", "CreateAuraModifier", "AddModifierStat", "AddModifierEffect", "ApplyAuraModifier" })
            {
                var inputs = APIMgr.Instance.Get(name).ParamsList.Where(p => p.Name != "Result").Select(p => p.Name).Prepend("ctx");
                string expected = $"{name} = function({string.Join(", ", inputs)})";
                Check(Directory.EnumerateFiles(directory, "*.lua").Count(f => File.ReadAllText(f).Contains(expected)) == 1,
                    name + " 导出参数与正式签名同序，含可选参数");
            }
            var ctx = new APIContext { Caster = new StageNpc(0) };
            using var createModifier = lua.GetFunction("CreateAuraModifier");
            Check(createModifier.Call(ctx) is [StageNpcModifier { Owner: null }] && ctx.SubmittedAuras == null,
                "创建返回独立的未提交实例，不提前指定角色");
            using var outcome = lua.GetFunction("CheckContestOutcome");
            using var select = lua.GetFunction("SelectDirectionalCards");
            using var count = lua.GetFunction("CountDirectionalCards");
            using var selectNpcs = lua.GetFunction("SelectNpcs");
            using var slide = lua.GetFunction("SlideCard");
            Check(outcome.Call(ctx, ctx.Caster, "Win", "Any", "Any")[0] is false, "生成的条件包装返回实际布尔");
            Check(select.Call(ctx, "Right", "Any")[0] is List<StageCard> cards && cards.Count == 0, "方向选区返回卡列表");
            Check(Convert.ToInt32(count.Call(ctx, "Right", "Any")[0]) == 0, "数值条件返回实际整数");
            Check(File.ReadAllText(Path.Combine(directory, "StageCard_Scope.lua")).Contains("SelectNpcs = function(ctx, Domain)")
                && selectNpcs.Call(ctx, "Self") is [List<StageNpc> { Count: 1 } targets] && targets[0] == ctx.Caster,
                "新导出的 Scope 接受两个实参并向 Lua 返回本卡主人");
            Check(selectNpcs.Call(ctx, "Target") is [List<StageNpc> { Count: 0 }], "再次查询缺少的目标返回空列表");
            Check(slide.Call(ctx, "Self", "Left").Length == 0, "普通动作保留无返回调用");
            using var deploy = lua.GetFunction("Deploy");
            using var recall = lua.GetFunction("Recall");
            var empty = new APIContext();
            empty.Set("ReserveCard", new StageCard());
            empty.Set("RecallSourceCard", new StageCard());
            Check(deploy.Call(empty, "Random", "Any", "UpRight") is [false] && empty.GetObject("ReserveCard") is false &&
                recall.Call(empty, "DownLeft", "Any") is [false] && empty.GetObject("RecallSourceCard") is false,
                "重新导出的候补动作返回布尔值，省略的卡实例不会沿用上次参数");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void VerifyValueBuffActions(Lua lua, StageNpc owner, StageNpc opponent)
    {
        var defines = StageNpcModifierDefineMgr.Instance;
        Check(defines.Get("Ci_Changed_Once").DisplayName == "单次刺击强化"
            && defines.Get("Zhan_DamageIn_Changed").DisplayName == "斩击抗性"
            && defines.Get("Zhan_DamageIn_Changed_Once").DisplayName == "单次斩击抗性"
            && defines.Get("Zhan_DamageOut_Changed").DisplayName == "斩击伤害提高"
            && defines.Get("Zhan_DamageOut_Changed_Once").DisplayName == "单次斩击伤害提高",
            "拼点强化、伤害提高和抗性按约定显示中文名");
        string[] attacks = ["Attack", "Zhan", "Ci", "Da", "SheJi", "Jin", "Mu", "Shui", "Huo", "Tu"];
        string[] defenses = ["Defend", "Block", "Parry", "Dodge"];
        string[] damage = ["All", .. attacks.Skip(1)];
        var cases = new (string Prefix, StageNpc Target, int Sign, string Stage, string[] Ranges)[]
        {
            ("action_self_attack_contest_boost", owner, 1, "Contest", attacks),
            ("action_target_attack_contest_weaken", opponent, -1, "Contest", attacks),
            ("action_self_defense_contest_boost", owner, 1, "Contest", defenses),
            ("action_target_defense_contest_weaken", opponent, -1, "Contest", defenses),
            ("action_self_damage_boost", owner, 1, "DamageOut", damage),
            ("action_target_damage_weaken", opponent, -1, "DamageOut", damage),
            ("action_self_damage_resist", owner, -1, "DamageIn", damage),
            ("action_target_damage_vulnerability", opponent, 1, "DamageIn", damage)
        };

        foreach (var (prefix, target, sign, stage, ranges) in cases)
        {
            VerifyAction(prefix, target, sign, stage, ranges, false);
            VerifyAction(prefix + "_once", target, sign, stage, ranges, true);
        }
        VerifyAction("action_self_attack_contest_weaken_once", owner, -1, "Contest", attacks, true, 5, "Attack_Changed_Once");
        VerifyAction("action_target_attack_contest_boost_once", opponent, 1, "Contest", attacks, true);

        void VerifyAction(string actionId, StageNpc target, int sign, string stage, string[] ranges, bool once,
            int stacks = 2, string? sample = null)
        {
            var action = ActionDefineMgr.Instance.Get(actionId);
            Check(CallsApi(action, "AddNpcBuff"), actionId + " 使用通用施加接口");
            Check(action!.DisplayName.Contains("单次") == once && !action.DisplayName.Contains("下次"),
                actionId + " 的时机显示为持续或单次");
            var axes = stage == "Contest" ? "" : "_" + stage;
            var expectedIds = ranges.Select(range => range + axes + "_Changed" + (once ? "_Once" : "")).ToArray();
            var idParam = action.ParamDefs.SingleOrDefault(param => param.Name == "BuffId");
            if (expectedIds.Length == 1)
            {
                Check(idParam == null && action.LuaTemplate.Contains($"\"{expectedIds[0]}\"", StringComparison.Ordinal),
                    action.ID + " 固定使用对应的状态");
            }
            else
            {
                var candidates = idParam!.Value.Select(value => value.GetString()).ToArray();
                Check(candidates.Length == expectedIds.Length && candidates.ToHashSet().SetEquals(expectedIds),
                    action.ID + " 只提供对应阶段、范围及期限的完整候选");
            }

            foreach (string id in expectedIds)
            {
                var define = defines.Get(id);
                using var script = LuaMgr.Instance.LoadModifierScript(id);
                using var hook = script?["Modify" + stage] as LuaFunction;
                Check(hook != null && define.DisplayName.StartsWith("单次", StringComparison.Ordinal) == once,
                    action.ID + " 候选状态有对应 Lua 回调 " + id);
            }

            if (once && ranges == attacks)
            {
                Check(action.ParamDefs.Select(p => p.Name).SequenceEqual(["BuffId", "Stacks"]),
                    actionId + " 的目标与强化或弱化方向由动作决定");
                var amounts = action.ParamDefs.Single(p => p.Name == "Stacks").Value;
                Check(amounts.All(v => v.GetInt32() > 0) && amounts.Any(v => v.GetInt32() == stacks),
                    actionId + " 提供正数层数选项");
            }

            string selected = sample ?? expectedIds[^1];
            var template = action.LuaTemplate.Replace("{BuffId}", selected).Replace("{Stacks}", stacks.ToString())
                .Replace("{DurationRounds}", "2");
            lua["sampleContext"] = new APIContext { Caster = owner, Scene = owner.Scene };
            lua.DoString("local ctx = sampleContext\n" + template);
            var modifier = target.GetAllModifiers().SingleOrDefault(mod => mod.DefineId == selected);
            var other = target == owner ? opponent : owner;
            Check(modifier?.CurrentStack == stacks * sign && modifier.HasHook("Modify" + stage)
                && modifier.Duration == -1 && modifier.RemainingRounds == (once ? null : (int?)2)
                && other.GetAllModifiers().All(mod => mod.DefineId != selected),
                action.ID + " 生成 Lua 的挂载目标、层数和时限正确");
            target.RemoveModifier(selected);
        }
    }

    private static void VerifyResourceBuffActions(Lua lua, StageNpc owner, StageNpc opponent)
    {
        var cases = new (string Prefix, StageNpc Target, int Sign, string Stage)[]
        {
            ("action_self_heal_boost", owner, 1, "HealOut"),
            ("action_target_heal_received_weaken", opponent, -1, "HealIn"),
            ("action_self_shield_gain_boost", owner, 1, "ShieldGain"),
            ("action_target_shield_gain_weaken", opponent, -1, "ShieldGain"),
            ("action_self_mp_recovery_boost", owner, 1, "MpRecovery"),
            ("action_target_mp_recovery_weaken", opponent, -1, "MpRecovery")
        };
        int[] sustainedRounds = [0, 1, 2, 3];
        foreach (var (prefix, target, sign, stage) in cases)
        foreach (bool once in new[] { false, true })
        {
            var id = prefix + (once ? "_once" : "");
            var action = ActionDefineMgr.Instance.Get(id);
            Check(CallsApi(action, "AddNpcBuff") && action!.Tca.Weight == 1,
                id + " 使用通用施加接口和独立权重");
            var amounts = action!.ParamDefs.Single(param => param.Name == "Stacks").Value;
            var roundsParam = action.ParamDefs.SingleOrDefault(param => param.Name == "DurationRounds");
            var buffId = $"All_{stage}_Changed" + (once ? "_Once" : "");
            Check(amounts.Select(value => value.GetInt32()).SequenceEqual([1, 2, 3])
                && action.ParamDefs.Count == (once ? 1 : 2)
                && (once ? roundsParam == null : roundsParam != null
                    && roundsParam.Value.Select(value => value.GetInt32()).SequenceEqual(sustainedRounds))
                && action.LuaTemplate.Contains($"\"{buffId}\"", StringComparison.Ordinal),
                id + " 只提供点数及持续版的有效期，并绑定对应状态");

            int[] roundOptions = once ? [0] : sustainedRounds;
            var other = target == owner ? opponent : owner;
            foreach (var amount in amounts)
            foreach (var rounds in roundOptions)
            {
                var template = action.LuaTemplate
                    .Replace("{Stacks}", amount.GetRawText())
                    .Replace("{DurationRounds}", rounds.ToString());
                lua["sampleContext"] = new APIContext { Caster = owner, Scene = owner.Scene };
                lua.DoString("local ctx = sampleContext\n" + template);
                var modifier = target.GetAllModifiers().SingleOrDefault(mod => mod.DefineId == buffId);
                Check(modifier?.CurrentStack == sign * amount.GetInt32() && modifier.Duration == -1
                    && modifier.RemainingRounds == (rounds == 0 ? null : (int?)rounds)
                    && modifier.HasHook("Modify" + stage) && other.GetAllModifiers().All(mod => mod.DefineId != buffId),
                    $"{id} {amount} 点按轮挂载正确");
                target.RemoveModifier(buffId);
            }
        }
    }

    private static HashSet<string> VerifyJsonCatalog(IEnumerable<string> files, IEnumerable<string> loadedIds, bool tcaMaterial = true)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            foreach (var entry in json.RootElement.EnumerateArray())
            {
                var id = entry.GetProperty("ID").GetString()!;
                Check(ids.Add(id), "目录 ID 唯一：" + id);
                if (entry.TryGetProperty("Tags", out var tags) && tags.EnumerateArray().Any(tag => tag.GetString() == "进阶"))
                {
                    var weightSource = tcaMaterial ? entry.GetProperty("Tca") : entry;
                    var weight = weightSource.TryGetProperty("Weight", out var declared) ? declared : weightSource.GetProperty("weight");
                    var desc = entry.TryGetProperty("Desc", out var actionDesc) ? actionDesc : entry.GetProperty("desc");
                    var explain = entry.GetProperty("Explain");
                    Check(weight.GetDouble() == 0 &&
                        explain.GetString()!.Contains("进阶内容，有调整可能") &&
                        !desc.GetString()!.Contains("进阶内容，有调整可能"),
                        id + " 进阶说明位于解释，模板可手动执行且权重为零");
                }
            }
        }
        Check(ids.SetEquals(loadedIds), "已加载目录保留全部配置 ID");
        return ids;
    }

    private static void VerifyTemplate(Lua lua, ActionDefine action)
    {
        string id = action.ID;
        string template = action.LuaTemplate;
        Check(!string.IsNullOrWhiteSpace(template), id + " 配有可执行 Lua");
        // 测试直接执行模板。单个注册接口调用再核对包装参数的顺序和类型。
        var call = Regex.Match(template, @"^\s*(?<name>[A-Za-z_]\w*)\(\s*ctx\s*(?:,\s*(?<args>.*))?\)\s*$");
        var api = call.Success ? APIMgr.Instance.Get(call.Groups["name"].Value) : null;
        var input = api?.ParamsList.Where(param => param.Name != "Result").ToArray() ?? [];
        string arguments = call.Groups["args"].Value;
        var args = api != null && arguments.Length > 0 ? arguments.Split(',').Select(arg => arg.Trim()).ToArray() : [];
        if (api != null)
            Check(args.Length >= input.Count(param => !param.IsOptional) && args.Length <= input.Length, id + " 参数个数匹配");
        if (call.Groups["name"].Value == "AddNpcBuff")
        {
            Check(args.Length == 5 && args[3] == "-1" && args[4] is "0" or "{DurationRounds}",
                id + " 显式使用轮数");
            if (args[4] == "{DurationRounds}")
            {
                var rounds = action.ParamDefs.Single(param => param.Name == "DurationRounds");
                Check(rounds.Value.Select(value => value.GetInt32()).SequenceEqual([0, 1, 2, 3])
                    && rounds.Labels.SequenceEqual(["", "，持续1轮", "，持续2轮", "，持续3轮"])
                    && rounds.Weight.SequenceEqual([10f, 2f, 1f, 1f]),
                    id + " 本场持续省略时长，四档按 10、2、1、1 抽取");
            }
        }
        for (int i = 0; i < args.Length; i++)
        {
            var placeholder = Regex.Match(args[i], @"^-?""?\{(\w+)\}""?$");
            if (!placeholder.Success) continue; // 固定元素、布尔字面量及空字符串来源 ID。
            var parameter = action.ParamDefs.SingleOrDefault(p => p.Name == placeholder.Groups[1].Value);
            var sourceName = id == "action_add_artifact_power" ? input[i].Name switch
            {
                "Stacks" => "Amount",
                "DurationRounds" => "Rounds",
                _ => input[i].Name
            } : input[i].Name;
            string inputType = input[i].Type;
            bool typeMatches = parameter?.Type == inputType ||
                (parameter?.Type, inputType) is ("String", "CardDomain" or "NpcDomain") or ("CardDomain" or "NpcDomain", "String");
            Check(parameter != null && parameter.Name == sourceName && typeMatches, id + " 参数 " + input[i].Name);
            Check(parameter!.Value.All(value => parameter.Type switch
            {
                "String" or "CardDomain" or "NpcDomain" => value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value.GetString()),
                "Bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _ => value.ValueKind == JsonValueKind.Number
            }), id + " 候选类型 " + parameter.Name);
            var value = parameter.Value.First();
            template = template.Replace("{" + parameter.Name + "}", value.ValueKind == JsonValueKind.String
                ? value.GetString()! : value.GetRawText(), StringComparison.Ordinal);
        }
        // 表达式模板的用途和期限也需要展开，实际挂载由战斗回归核对。
        foreach (var parameter in action.ParamDefs)
        {
            var value = parameter.Value.First();
            template = template.Replace("{" + parameter.Name + "}", value.ValueKind == JsonValueKind.String
                ? value.GetString()! : value.GetRawText(), StringComparison.Ordinal);
        }
        var ctx = new APIContext();
        if (template.Contains("ctx.SourceCard", StringComparison.Ordinal))
            ctx.SourceCard = (StageCard)lua["templateCard"];
        lua["sampleContext"] = ctx;
        Check(!Regex.IsMatch(template, @"\{([\p{L}_][\w]*)\}"), id + " Lua 参数已填齐");
        const string setup = "local ctx = sampleContext\nlocal self = {m_Self = templateCard, m_Owner = templateNpc}\n";
        if (action.Tca.APIType == APIType.Aura && action.Tca.Hook == "BuildAura")
        {
            ctx.Caster = (StageNpc)lua["templateNpc"];
            ctx.SourceCard = (StageCard)lua["templateCard"];
            lua.DoString(setup + template, id);
            if (id == "aura_modifier_effect")
                Check(ctx.SubmittedAuras is [var effect] && effect.Owner == ctx.Caster &&
                    effect.Effects is [("Jin_Changed", 1)],
                    id + " 在本卡的光环中组装首个持续效果选项");
            else
                Check(ctx.SubmittedAuras is [var aura] && aura.Owner == ctx.Caster &&
                    aura.StatModifiers is [{ Type: ModifierType.Flat }],
                    id + " 在本卡的同一份光环中组装首个属性选项");
        }
        else if (action.Tca.APIType == APIType.Aura && action.Tca.Hook.StartsWith("OnModifierStat", StringComparison.Ordinal))
        {
            // 与战斗中的装备属性查询相同，模板从上下文读取持有者、父卡和原始装备定义。
            ctx.Caster = (StageNpc)lua["templateNpc"];
            const string equipmentQuery = "local caller = {GetObject=function(_,key) if key=='EquipmentDefine' then return {Tags={Contains=function() return true end}} elseif key=='ParentCardId' then return 1 elseif key=='Owner' then return templateNpc end end}\n";
            var result = lua.DoString(setup + equipmentQuery + "return " + template, id);
            Check(result is [double or long], id + " 光环 Lua 返回数值");
        }
        else if (action.Tca.APIType == APIType.Aura && action.Tca.Hook == "ModifyDamageOut")
        {
            var hit = new DamageInfo { Damage = 5, ElementType = ElementType.Jin };
            ctx.Set("DamageInfo", hit);
            using var elements = (LuaTable)lua.DoString("return {}")[0];
            foreach (var kind in Enum.GetValues<BaseElementType>()) elements[kind.ToString()] = kind;
            lua["BaseElementType"] = elements;
            lua.DoString(setup + template, id);
            Check(hit.Damage == 6, id + " 在输出伤害阶段对金系命中增加一点");
            hit.ElementType = ElementType.Huo;
            lua.DoString(setup + template, id);
            Check(hit.Damage == 6, id + " 不修改其他五行伤害");
        }
        else if (action.Tca.APIType == APIType.Aura && action.Tca.Hook == "ModifyDamageIn")
        {
            var hit = new DamageInfo { Damage = 5, damageType = DamageType.Da, ElementType = ElementType.Tu };
            ctx.Set("DamageInfo", hit);
            using var elements = (LuaTable)lua.DoString("return {}")[0];
            using var types = (LuaTable)lua.DoString("return {}")[0];
            foreach (var kind in Enum.GetValues<BaseElementType>()) elements[kind.ToString()] = kind;
            foreach (var kind in Enum.GetValues<DamageType>()) types[kind.ToString()] = kind;
            lua["BaseElementType"] = elements;
            lua["DamageType"] = types;
            lua.DoString(setup + template, id);
            Check(hit.Damage == 4, id + " 全伤害抗性每份减一点入伤");
            foreach (string kind in new[] { "Da", "Tu", "Zhan", "Jin" })
            {
                hit.Damage = 5;
                lua.DoString(setup + action.LuaTemplate.Replace("{Kind}", kind).Replace("{Amount}", "2"), id);
                Check(hit.Damage == (kind is "Da" or "Tu" ? 3 : 5), id + " 土系打击按指定伤害范围减免 " + kind);
            }
        }
        else if (CallsApi(action, "ScaleIncomingDamage"))
        {
            // 即使保留原事件及伤害对象，离开同步派发后也不能再改写这一段。
            var hit = new DamageInfo { Damage = 7 };
            ctx.Scene = new CombatStage();
            ctx.EventName = "OnBeforeDamage";
            ctx.EventId = 1;
            ctx.Set("DamageInfo", hit);
            lua.DoString(setup + template, id);
            Check(hit.Damage == 7, id + " 不修改已经结束的受伤事件");
        }
        else
        {
            lua.DoString(setup + template, id);
        }
        foreach (var param in input.Take(args.Length))
            Check(ctx.GetObject(param.Name) != null, id + " Lua 包装传递 " + param.Name);
    }
}
