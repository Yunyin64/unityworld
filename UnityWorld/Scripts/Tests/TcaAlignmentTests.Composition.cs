using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyComposition(string dataRoot, TcaEffectMgr manager)
    {
        var configuration = TcaCompositionDefine.Load(dataRoot);
        var onCharge = Chain(TcaMode.TriggerConditionAction,
            Material(APIType.Trigger, "OnManaCharged", ("Subject", "Self")),
            Material(APIType.Condition, "cond_this_card_filled"),
            Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2)));
        var plain = Chain(TcaMode.Action, Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2)));
        var response = new TcaTemplate { Effects = [onCharge] };
        Check(TcaEffectMgr.EventActivationIssue(response) == null && manager.Evaluate(response).Complete,
            "本卡充满能与充入事件组成一个响应动作");
        Check(TcaEffectMgr.EventActivationIssue(new TcaTemplate { Effects = [plain, onCharge] }) == null &&
            TcaEffectMgr.EventActivationIssue(new TcaTemplate { Effects = [onCharge, plain] }) == null &&
            TcaEffectMgr.EventActivationIssue(new TcaTemplate { Effects = [plain] }) != null &&
            TcaEffectMgr.EventActivationIssue(new TcaTemplate { Effects = [onCharge, onCharge] }) != null &&
            TcaEffectMgr.EventActivationIssue(new TcaTemplate { Effects = [onCharge, Chain(TcaMode.Contest,
                Material(APIType.Contest, "contest"))] }) == null, "响应整卡有且仅有一个发动时机，可以同时发起拼点");
        var singles = configuration.Modes.Where(row => row.Key.Second == null).ToArray();
        var doubles = configuration.Modes.Where(row => row.Key.Second != null).ToArray();
        Check(singles.Length == 18 && singles.Count(row => row.Value > 0) == 16 && singles.Sum(row => row.Value) == 700,
            "单条 18 个模式中有 16 个正权重，总权重 700");
        Check(doubles.Length == 324 && doubles.Count(row => row.Value > 0) == 41 && doubles.Sum(row => row.Value) == 410 &&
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
        draft.Effects[0].Slots[1] = Material(APIType.Condition, "cond_check_contest_outcome",
            ("Outcome", "Win"), ("SelfType", "Attack"), ("OpponentType", "Any"));
        Check(manager.Evaluate(draft).SlotResults[0][0].TemplateChoices.Select(item => item.Id).SequenceEqual(["OnContestOverflow"]),
            "先选拼点胜负，触发只剩实际对拼结算");
        draft.Effects[0].Slots[0] = Material(APIType.Trigger, "OnContestOverflow");
        draft.Effects[0].Slots[2] = Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2));
        Check(manager.Evaluate(draft).Complete, "条件由 APIType 进入条件槽，按素材的触发名单完成拼装");
        var practice = new TcaTemplate { Effects = [Chain(TcaMode.TriggerConditionAction,
            Material(APIType.Trigger, "OnManaGenerated", ("Subject", "Self")),
            Material(APIType.Condition, "cond_is_main_card"),
            Material(APIType.Action, "action_gain_cultivation", ("Amount", 2)))] };
        Check(manager.Evaluate(practice).Complete, "可手工组合成功生成灵元、本卡为主功法和获得修为");
        var scaledBurn = new TcaTemplate { Effects = [Chain(TcaMode.ScaleAction,
            Material(APIType.Scale, "scale_count_directional_cards", ("Direction", "Right"), ("Keyword", "Any")),
            Material(APIType.Action, "action_burn_scaled", ("Domain", "Target"), ("Count", 1)))] };
        Check(manager.Evaluate(scaledBurn).Complete, "缩放由 APIType 进入缩放槽，能接可缩放灼烧");
        var scan = Chain(TcaMode.TriggerConditionAction,
            Material(APIType.Trigger, "OnCardScanned", ("Subject", "Self")),
            Material(APIType.Condition, "cond_source_card_is", ("CardDefineId", StageNpc.ManaExhaustionWoundId)),
            Material(APIType.Action, "action_generate_mana", ("Domain", "Self"), ("Element", "Huo"), ("Amount", 1)));
        Check(manager.Evaluate(new TcaTemplate { Effects = [scan] }).Complete, "扫描来源可指定灵力耗尽并生成1火");
        var gate = Chain(TcaMode.ConditionAction,
            Material(APIType.Condition, "cond_stage_npc_flag_at_least", ("Domain", "Self"),
                ("FlagId", StageNpc.GeneratedManaCountFlag), ("Minimum", 3)), plain.Slots[0]);
        var scaledShot = Chain(TcaMode.ScaleContest,
            Material(APIType.Scale, "scale_stage_npc_flag", ("Domain", "Self"),
                ("FlagId", StageNpc.TotalHuoGainedFlag), ("Step", 2), ("Limit", 3)),
            Material(APIType.Contest, "contest_sheji_scaled", ("Element", "Huo"), ("PhysicalType", "SheJi"),
                ("BaseValue", 6), ("AttackValue", 1)));
        var flags = manager.Evaluate(new TcaTemplate { Effects = [gate, scaledShot] });
        var counters = GlobalSettingMgr.Instance!.GetList("StageNpcFlags").EnumerateArray()
            .Where(item => item.GetProperty("Type").ValueEquals("Long"))
            .Select(item => (item.GetProperty("ID").GetString(), item.GetProperty("DisplayName").GetString())).ToArray();
        Check(flags.Complete && flags.SlotResults.All(row => row[0].ParameterChoices
            .Where(choice => choice.ParameterName == "FlagId").Select(choice => (choice.Value.GetString(), choice.Label))
            .SequenceEqual(counters)), "条件与缩放共用全局统计目录的 ID 和中文选项");
        scaledShot.Slots[0] = Material(APIType.Scale, "scale_element_stacks",
            ("Domain", "Target"), ("StatusId", "Element_Debuff_Huo"), ("Step", 2), ("Limit", 10));
        scaledShot.Slots[1] = Material(APIType.Contest, "contest_sheji_scaled",
            ("Element", "Huo"), ("PhysicalType", "SheJi"), ("BaseValue", 3), ("AttackValue", 6));
        Check(manager.Evaluate(new TcaTemplate { Effects = [scaledShot] }).Complete, "敌方灼烧每有2层加6点，上限10，基础射击3点");
        var intercept = new TcaTemplate { Effects = [Chain(TcaMode.TriggerConditionContest,
            Material(APIType.Trigger, "OnUse", ("Subject", "Target")),
            Material(APIType.Condition, "cond_use_attack"),
            Material(APIType.Contest, "action_defend", ("DefendType", "Block"), ("DefendValue", 5)))] };
        Check(TcaEffectMgr.EventActivationIssue(intercept) == null && manager.Evaluate(intercept).Complete,
            "对方用卡实际发起攻击时可以响应格挡");
        intercept.Effects[0].Slots[0] = Material(APIType.Trigger, "OnAttack", ("Subject", "Target"));
        Check(!manager.Evaluate(intercept).Complete, "发起攻击条件只接 OnUse");
        var burn = Material(APIType.Scale, "scale_consume_element_stacks", ("StatusId", "Element_Buff_Huo"), ("Limit", 5));
        var haste = Material(APIType.Action, "action_haste_scaled", ("Domain", "Self"), ("DurationTicks", 20));
        Check(manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ScaleAction, burn, haste)] }).Complete,
            "每消耗一层心火加速两秒");
        var affinity = Material(APIType.Aura, "aura_affinity_scaled", ("Domain", "Target"), ("Element", "Huo"), ("Amount", 10));
        var aura = new TcaTemplate { Effects = [Chain(TcaMode.ScaleAura, burn, affinity)] };
        Check(!manager.Evaluate(aura).Complete, "消耗型缩放不能用于属性光环");
        aura.Effects[0].Slots[0] = scaledShot.Slots[0];
        Check(manager.Evaluate(aura).Complete, "只读层数可接敌方亲和光环");
        aura.Effects[0].Slots[0] = Material(APIType.Scale, "scale_resource", ("Domain", "Self"),
            ("Resource", "MP"), ("Mode", "Missing"), ("Step", 10), ("Limit", 99));
        aura.Effects[0].Slots[1] = Material(APIType.Aura, "aura_element_damage_scaled", ("Element", "Huo"), ("Amount", 1));
        Check(manager.Evaluate(aura).Complete, "每缺失十点 MP 提高火系伤害");
        var payment = Material(APIType.Condition, "cond_consume_element_stacks", ("StatusId", "Element_Buff_Huo"), ("Count", 3));
        var costAura = new TcaTemplate { Effects = [Chain(TcaMode.ConditionAura, payment, Material(APIType.Aura, ""))] };
        Check(manager.Evaluate(costAura).SlotResults[0][0].TemplateChoices.All(choice => choice.Id != payment.TemplateId),
            "未选择具体光环前也排除消耗型条件");
        var lowMana = Material(APIType.Condition, "cond_resource_below_half", ("Domain", "Self"), ("Resource", "MP"));
        var lowManaAura = Chain(TcaMode.ConditionAura, lowMana, Material(APIType.Aura, "aura_affinity",
            ("Domain", "Self"), ("Element", "All"), ("Amount", 10)));
        Check(manager.Evaluate(new TcaTemplate { Effects = [lowManaAura] }).Complete &&
            manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ConditionAction, lowMana, plain.Slots[0])] }).Complete,
            "低于一半的资源条件可以拼入全五行光环和普通动作");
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
        VerifyTuDeComposition(manager);
        VerifyActionEventRestriction();
        VerifyEventSourceRequirement(manager);
        VerifyScopedWeaponPreview(manager);
        var slide = Material(APIType.Action, "action_slide_card", ("Domain", "Selected"), ("Direction", "Left"), ("Pick", "All"));
        var selectCards = Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Right"), ("Keyword", "Any"), ("Size", "Any"));
        var scopedSlide = manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ScopeAction, selectCards, slide)] });
        Check(ActionDefineMgr.Instance.Get(slide.TemplateId).ParamDefs.Single(parameter => parameter.Name == "Domain").Type == "CardDomain" &&
            scopedSlide.Complete && scopedSlide.SlotResults[0][1].ParameterChoices.Any(choice => choice.ParameterName == "Domain" && choice.IsBound),
            "滑移素材直接声明 CardDomain，Selected 接收本段选中的卡");
        var directed = new TcaTemplate { Effects = [Chain(TcaMode.Action,
            Material(APIType.Action, "action_slide_card", ("Domain", "DownRight"), ("Direction", "Up"), ("Pick", "All")))] };
        var preview = manager.Evaluate(directed);
        var choices = preview.SlotResults[0][0].ParameterChoices;
        Check(preview.Score == 1 && choices.Any(p => p.ParameterName == "Direction" && p.Value.GetString() == "Up") &&
            !choices.Any(p => p.ParameterName == "Domain" && p.Value.GetString() is "Up" or "Down") &&
            !choices.Any(p => p.ParameterName == "Direction" && p.Value.GetString() == "Outward"),
            "右下选卡与沿中线上滑独立，单侧按一分计");
        directed.Effects[0].Slots[0].Parameters["Direction"] = JsonSerializer.SerializeToElement("Random");
        Check(manager.Evaluate(directed).Score == 0.75, "只把滑动方向换为随机，保留原倍率");
        Console.WriteLine("TCA_COMPOSITION_OK");
    }

    private static void VerifyTuDeComposition(TcaEffectMgr manager)
    {
        var shield = Material(APIType.Scale, "scale_resource", ("Domain", "Self"), ("Resource", "Shield"),
            ("Mode", "Current"), ("Step", 1), ("Limit", 99));
        var strike = Material(APIType.Contest, "contest_sheji_scaled", ("Element", "Tu"),
            ("PhysicalType", "Da"), ("BaseValue", 0), ("AttackValue", 1));
        var bash = new TcaTemplate { Effects = [Chain(TcaMode.ScaleContest, shield, strike)] };
        var bashResult = manager.Evaluate(bash);
        Check(bashResult.Complete && bashResult.SlotResults[0][0].ParameterChoices
            .Where(choice => choice.ParameterName == "Mode").Select(choice => choice.Value.GetString())
            .SequenceEqual(["Current"]), "盾猛可按当前灵盾值发起打击，灵盾只提供当前值");
        shield.Parameters["Mode"] = JsonSerializer.SerializeToElement("Missing");
        Check(!manager.Evaluate(bash).Complete, "手填缺失灵盾也不能通过拼装");

        var gainShield = Material(APIType.Action, "action_shield_scaled", ("Domain", "Self"), ("Amount", 1));
        var gap = Material(APIType.Scale, "scale_contest_overflow", ("Outcome", "Win"), ("SelfType", "Block"),
            ("Step", 1), ("Limit", 99));
        var armor = new TcaTemplate { Effects = [Chain(TcaMode.TriggerScaleAction,
            Material(APIType.Trigger, "OnContestOverflow"), gap, gainShield)] };
        var armorResult = manager.Evaluate(armor);
        Check(armorResult.Complete && armorResult.SlotResults[0][0].TemplateChoices.Select(choice => choice.Id)
            .SequenceEqual(["OnContestOverflow"]) &&
            !manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ScaleAction, gap, gainShield)] }).Complete,
            "厚土按己方格挡胜差获盾，差值必须接对拼结果事件");
        var payment = Material(APIType.Scale, "scale_mana_used", ("Keyword", "FaShu"), ("Measure", "Kinds"),
            ("Step", 1), ("Limit", 99));
        var colors = new TcaTemplate { Effects = [Chain(TcaMode.TriggerScaleAction,
            Material(APIType.Trigger, "OnManaUsed", ("Subject", "Self")), payment, gainShield)] };
        var colorsResult = manager.Evaluate(colors);
        Check(colorsResult.Complete && colorsResult.SlotResults[0][0].TemplateChoices.Select(choice => choice.Id)
            .SequenceEqual(["OnManaUsed"]), "五霞按法术实付种类获盾，只接受本次支付事件");

        var consume = Material(APIType.Condition, "cond_consume_element_stacks",
            ("StatusId", "Element_Buff_Tu"), ("Count", 1));
        var halve = Material(APIType.Action, "action_incoming_damage_percent", ("Percent", 50));
        var jade = new TcaTemplate { Effects = [Chain(TcaMode.TriggerConditionAction,
            Material(APIType.Trigger, "OnBeforeDamage", ("Subject", "Self")), consume, halve)] };
        Check(manager.Evaluate(jade).Complete && TcaEffectMgr.EventActivationIssue(jade) != null,
            "承伤玉可在受伤前消耗载德减半伤害，此时机不能发动响应卡");
        jade.Effects[0].Slots[0] = Material(APIType.Trigger, "OnDamage", ("Subject", "Self"));
        Check(!manager.Evaluate(jade).Complete, "扣血后的事件不能修改本段伤害倍率");
        var resistance = Chain(TcaMode.ScaleAura, Material(APIType.Scale, "scale_element_stacks",
            ("Domain", "Self"), ("StatusId", "Element_Buff_Tu"), ("Step", 1), ("Limit", 99)),
            Material(APIType.Aura, "aura_damage_resist_scaled", ("Kind", "All"), ("Amount", 1)));
        Check(manager.Evaluate(new TcaTemplate { Effects = [resistance] }).Complete, "载德当前层数可以缩放全伤害抗性光环");

        var adjacent = Material(APIType.Scope, "cond_select_directional_cards",
            ("Direction", "Adjacent"), ("Keyword", "Any"), ("Size", ">2"));
        var push = Material(APIType.Action, "action_slide_card", ("Domain", "Selected"),
            ("Direction", "Outward"), ("Pick", "RandomOne"));
        var move = new TcaTemplate { Effects = [Chain(TcaMode.ScopeAction, adjacent, push)] };
        var moveResult = manager.Evaluate(move);
        Check(moveResult.Complete && moveResult.SlotResults[0][0].TemplateChoices.Select(c => c.Id)
            .SequenceEqual([adjacent.TemplateId]), "移山只与共边选区相容");
        move.Effects[0].Slots[0] = Material(APIType.Scope, "cond_all_cards_in_domain", ("Domain", "All"));
        var invalid = manager.Evaluate(move);
        Check(!invalid.Complete && !invalid.SlotResults[0][1].ParameterChoices.Any(p =>
            p.ParameterName == "Direction" && p.Value.GetString() == "Outward"), "全场选区不能手填或抽到外移");
        var recall = Material(APIType.Action, "action_recall", ("Selection", "Selected"), ("Keyword", "Any"));
        var returned = manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ScopeAction, adjacent, recall)] });
        Check(returned.Complete && returned.SlotResults[0][1].ParameterChoices.Single(p => p.ParameterName == "Selection").IsBound,
            "填海的召回绑定方位选卡");

        var weaken = Material(APIType.Action, "action_self_attack_contest_weaken_once",
            ("BuffId", "Attack_Changed_Once"), ("Stacks", 5));
        TcaEffect EarthStrike(int value) => Chain(TcaMode.Contest, Material(APIType.Contest, "action_atk",
            ("Element", "Tu"), ("PhysicalType", "Da"), ("AttackValue", value)));
        Check(manager.Evaluate(new TcaTemplate { Effects = [EarthStrike(14), Chain(TcaMode.Action, weaken)] }).Complete,
            "覆岳的高点打击和自身单次弱化可合用");
        var change = Material(APIType.Scale, "scale_element_stack_change", ("StatusId", "AnyDebuff"),
            ("Change", "Decrease"), ("Step", 1), ("Limit", 99));
        var bonus = Material(APIType.Action, "action_add_card_stat_buff_scaled", ("Domain", "Self"),
            ("StatId", "ContestValueAdd"), ("Value", 1), ("Duration", "UntilUse"));
        var punch = new TcaTemplate { Effects = [Chain(TcaMode.TriggerScaleAction,
            Material(APIType.Trigger, "OnElementStackChanged", ("Subject", "Self")), change, bonus), EarthStrike(2)] };
        var punchResult = manager.Evaluate(punch);
        Check(punchResult.Complete && punchResult.SlotResults[0][0].TemplateChoices.Select(c => c.Id)
            .SequenceEqual(["OnElementStackChanged"]), "涤尘拳按减益实际减少量累计本卡下次拼点");

        var low = Material(APIType.Condition, "cond_resource_below_half", ("Domain", "Self"), ("Resource", "MP"));
        var draw = Material(APIType.Aura, "aura_owner_physique", ("StatId", "ManaDrawCost"), ("Amount", -1));
        var earth = Material(APIType.Aura, "aura_modifier_effect", ("BuffId", "Tu_Changed"), ("Amount", 1));
        Check(manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.ConditionAura, low, draw),
            Chain(TcaMode.ConditionAura, low, earth)] }).Complete, "镇元印两段光环可用相同的半蓝条件");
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
        var triggers = TriggerDefineMgr.Instance.GetAll();
        var withoutSubject = triggers.Where(trigger => trigger.ParamDefs.Count == 0)
            .Select(trigger => trigger.ID).ToHashSet(StringComparer.Ordinal);
        Check(withoutSubject.SetEquals(["OnBattleStart", "OnTick", "OnPreContest", "OnContest", "OnContestOverflow", "OnDeath"]),
            "只有全场、双边拼点和未接入的死亡事件没有角色填空");
        foreach (var definition in triggers.Where(trigger => !withoutSubject.Contains(trigger.ID)))
        {
            var subject = definition.ParamDefs.Single();
            if (definition.ID == "OnBeforeDamage")
            {
                Check(subject.Name == "Subject" && subject.Value.Select(value => value.GetString()).SequenceEqual(["Self"]) &&
                    subject.Labels.SequenceEqual(["自己"]) && subject.Weight.SequenceEqual([1f]) &&
                    definition.Desc.Contains("{Subject}", StringComparison.Ordinal), "受伤前只对受击者本人提供同步时机");
                continue;
            }
            // 省略己方主语是卡面文案的选择，仍保留 Self 档和对应的抽取权重。
            string selfLabel = definition.ID switch
            {
                "OnCardEnter" or "OnCardScanned" or "OnUse" or "OnApply" or
                    "OnCardDisplaced" or "OnDisplaceOtherCard" or "OnBaseManaDraw" => "",
                "OnDefeated" => "自身",
                "OnCardLeave" => "己方",
                _ => "自己"
            };
            Check(subject.Name == "Subject" && subject.Value.Select(value => value.GetString()).SequenceEqual(["Self", "Target"]) &&
                subject.Labels.SequenceEqual([selfLabel, "对手"]) && subject.Weight.SequenceEqual([9f, 1f]) &&
                definition.Desc.Contains("{Subject}", StringComparison.Ordinal),
                $"{definition.ID} 使用统一的主语两档、显示标签和抽取权重");
        }

        var setup = new TcaTemplate { Effects = [Chain(TcaMode.TriggerAction, Material(APIType.Trigger, ""),
            Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2)))] };
        var rolled = manager.DrawSlot(setup, 0, 0, new Rng(715), "OnRoundStart");
        var choices = rolled.SlotResults[0][0].ParameterChoices;
        Check(rolled.Complete && choices.Select(choice => choice.Value.GetString())
            .SequenceEqual(["Self", "Target"]), "轮首触发通过原取样接口填写主语");
        var defeat = manager.DrawSlot(setup, 0, 0, new Rng(715), "OnDefeated");
        Check(defeat.Complete && defeat.SlotResults[0][0].ParameterChoices.Select(choice => choice.Value.GetString())
            .SequenceEqual(["Self", "Target"]), "败退事件使用实际败退者的两档主语");
        for (int seed = 0; seed < 32; seed++)
        {
            string expected = new Rng(seed).Range(0f, 1f) < 0.9f ? "Self" : "Target";
            var selected = manager.DrawSlot(setup, 0, 0, new Rng(seed), "OnAttack");
            Check(selected.Complete && selected.Template.Effects[0].Slots[0].Parameters["Subject"].GetString() == expected,
                "攻击侧触发按 9 比 1 抽主语");
        }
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
        string triggerDirectory = Directory.CreateDirectory(Path.Combine(data, "Trigger")).FullName;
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
            {"ID":"Burn","Tca":{"APIType":"Action","Weight":3,"Score":1,"AllowedHooks":["First","Apply"],
             "ExcludedParameterCombinations":[{"Gate":1,"Value":2}]},"Desc":"给对手施加{Value}层灼烧",
             "ParamDefs":[{"Name":"Gate","Type":"Int","Value":[1],"Score":[1],"Multiplier":[2]},
                          {"Name":"Value","Type":"Int","Value":[1,2,3],"Weight":[3,2,1],"Score":[2,2,2]}]}
            """;
        const string shield = """
            {"ID":"Shield","Tca":{"APIType":"Action","Weight":1,"Score":5,"AllowedHooks":["Second","Apply"]},
             "Desc":"获得5点灵盾"}
            """;
        try
        {
            File.WriteAllText(Path.Combine(triggerDirectory, "First.json"), """[{"ID":"First","Tca":{"Weight":8,"Score":1,"Multiplier":3}}]""");
            File.WriteAllText(Path.Combine(triggerDirectory, "Second.json"), """[{"ID":"Second","Tca":{"Weight":1}}]""");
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
            string triggerDirectory = Directory.CreateDirectory(Path.Combine(data, "Trigger")).FullName;
            string official = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            File.Copy(Path.Combine(official, "GlobalSetting.json"), Path.Combine(data, "GlobalSetting.json"));
            foreach (string file in Directory.EnumerateFiles(Path.Combine(official, "Trigger"), "*.json"))
                File.Copy(file, Path.Combine(triggerDirectory, Path.GetFileName(file)));
            File.WriteAllText(Path.Combine(data, "Action", "winner.json"), """
                [{"ID":"winner_burn","DisplayName":"灼烧胜方","Desc":"使对拼胜方获得一层灼烧",
                  "Tca":{"APIType":"Action","AllowedHooks":["OnContestOverflow"]}},
                 {"ID":"event_action","Tca":{"APIType":"Action","RequiresEvent":"Any"}}]
                """);
            var manager = new TcaEffectMgr(root);
            var trigger = Material(APIType.Trigger, "OnRoundStart", ("Subject", "Self"));
            var draft = new TcaTemplate { Effects = [Chain(TcaMode.TriggerAction, trigger, Material(APIType.Action, "winner_burn"))] };
            Check(!manager.Evaluate(draft).Complete, "胜方动作由自己的事件名单限制触发");
            draft.Effects[0].Slots[0] = Material(APIType.Trigger, "OnContestOverflow");
            Check(manager.Evaluate(draft).Complete, "动作和它允许的实际对拼事件能完成拼装");
            var any = Material(APIType.Action, "event_action");
            Check(manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.TriggerAction,
                Material(APIType.Trigger, "OnBattleStart"), any)] }).Complete &&
                !manager.Evaluate(new TcaTemplate { Effects = [Chain(TcaMode.Action, any)] }).Complete,
                "任意事件也必须有本段的显式触发槽");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void VerifyEventSourceRequirement(TcaEffectMgr manager)
    {
        var condition = Material(APIType.Condition, "cond_source_has_keyword", ("Keyword", "Wound"));
        var action = Material(APIType.Action, "action_gain_shield", ("Domain", "Self"), ("Amount", 2));
        var effect = Chain(TcaMode.TriggerConditionAction, Material(APIType.Trigger, ""), condition, action);
        var template = new TcaTemplate { Effects = [effect] };
        var triggers = manager.Evaluate(template).SlotResults[0][0].TemplateChoices.Select(item => item.Id).ToHashSet();
        Check(triggers.Contains("OnCardLeave") && triggers.Contains("OnDamage") && !triggers.Contains("OnBattleStart"),
            "先抽来源卡条件时只保留可能带卡的触发");
        effect.Slots[0] = Material(APIType.Trigger, "OnBattleStart");
        Check(!manager.Evaluate(template).SlotResults[0][1].TemplateChoices.Any(item => item.Id == condition.TemplateId),
            "先定无卡来源的事件时条件也被排除");
        var other = Chain(TcaMode.TriggerAction, Material(APIType.Trigger, "OnCardLeave", ("Subject", "Self")), action);
        Check(!manager.Evaluate(new TcaTemplate { Effects = [other, Chain(TcaMode.ConditionAction, condition, action)] }).Complete,
            "另一段的触发不能给本段提供事件来源卡");
    }

    private static void VerifyRoleScope(StageNpc owner, StageNpc enemy)
    {
        var ctx = new APIContext { Caster = owner, Scene = owner.Scene };
        var api = APIMgr.Instance;
        Check(api.Get("SelectNpcs").Method.GetCustomAttributes(typeof(APIFuncAttribute), false)
            .Single() is APIFuncAttribute { ApiType: APIType.Scope } &&
            api.Get("AddElementBuff").ParamsList.Single(p => p.Name == "Domain").Type == "NpcDomain", "角色选区和动作的正式签名");
        ctx.Set("Domain", "Selected");
        ctx.NpcTargets = [owner, enemy];
        api.Execute("SelectNpcs", ctx);
        Check(ctx.GetObject("Result") is List<StageNpc> roles && roles.SequenceEqual(new[] { owner, enemy }), "角色选区传递同一批实际角色");
        ctx.NpcTargets.Clear();
        api.Execute("SelectNpcs", ctx);
        Check(ctx.GetObject("Result") is List<StageNpc> { Count: 0 } && ctx.NpcTargets.Count == 0, "角色选区为空时保留空结果");

        // 用正式素材核对目标接线，素材可以在目录内拆分或改名。
        string root = Directory.CreateTempSubdirectory("tca-role-scope-").FullName;
        try
        {
            string official = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            string data = Path.Combine(root, "Data");
            foreach (string kind in new[] { "Action", "Condition" })
            {
                string target = Directory.CreateDirectory(Path.Combine(data, kind)).FullName;
                foreach (string file in Directory.EnumerateFiles(Path.Combine(official, kind), "*.json"))
                    File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }
            File.Copy(Path.Combine(official, "GlobalSetting.json"), Path.Combine(data, "GlobalSetting.json"));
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
            draft.Effects[0].Slots[0] = Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Right"), ("Keyword", "Any"), ("Size", "Any"));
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
            Material(APIType.Scope, "cond_select_directional_cards", ("Direction", "Adjacent"), ("Keyword", "FaBao"), ("Size", "Any")),
            Material(APIType.Aura, "aura_weapon_attack", ("Domain", "Selected"), ("Amount", 1)))] };
        var preview = manager.Evaluate(draft);
        Check(preview.Complete && preview.SlotResults[0][1].ParameterChoices.Any(choice => choice.IsBound &&
            choice.ParameterName == "Domain" && choice.Value.GetString() == "Selected"), "选卡能绑定装备攻击光环的范围");
    }
}
