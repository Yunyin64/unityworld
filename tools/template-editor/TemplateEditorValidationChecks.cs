using System.Text.Json;
using Xianxia.Client.Templates;
using Xianxia.Client.Battle;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.TemplateEditorChecks;

/// <summary>编辑器配置检查与预览回归；只加载定义目录，不启动世界或创建运行时实体。</summary>
public static class TemplateEditorValidationChecks
{
    // 使用当前源表和编辑器的只读预检。列出全部问题，便于分清表间缺失与实际模板阻塞。
    internal static int Audit(TemplateCatalog catalog)
    {
        var issues = new List<string>();
        void Report(string kind, string id, string message)
        {
            var source = catalog.GetSource(kind, id);
            issues.Add($"{source?.File} 第 {source?.Index} 条 {id}  {message}");
        }

        var cards = catalog.Cards;
        var methods = catalog.Cultivations;
        var templates = catalog.Npcs;
        foreach (var shape in catalog.Shapes)
        {
            try { shape.Validate(); }
            catch (InvalidOperationException error) { Report("Shape", shape.ID, error.Message); }
        }
        foreach (var card in cards)
        {
            foreach (var issue in TemplateEditorValidator.ValidateCard(card, catalog).Where(i => i.Severity == TemplateIssueSeverity.Error))
                Report("Card", card.ID, issue.Message);
            if (card.Keywords?.Contains("GongFa") == true && catalog.GetCultivation(card.ID) == null)
                Report("Card", card.ID, "缺同 ID 的功法定义");
        }
        foreach (var method in methods)
        {
            var card = catalog.GetCard(method.ID);
            if (card?.Keywords?.Contains("GongFa") != true)
                Report("Practice/GongFa", method.ID, "缺同 ID 的功法卡");
            foreach (int level in method.BackpackLevels.Select(l => l.Level).Append(1).Distinct())
            {
                try
                {
                    var layout = method.GetBackpackDefinition(level, card, catalog.GetShape);
                    if (card == null) continue;
                    var anchor = BackpackCoordinates.ToPosition(layout.Center);
                    if (!BackpackCoordinates.GetCells(anchor, card.GetShape(catalog.GetShape)).ToHashSet().SetEquals(layout.MainCardCells))
                        Report("Practice/GongFa", method.ID, $"第 {level} 级固定格与卡形 {card.SizeShape} 不符");
                }
                catch (InvalidOperationException error) { Report("Practice/GongFa", method.ID, error.Message); }
            }
            foreach (var point in method.Points.Where(p => p.Type == CultivationPointType.Card && catalog.GetCard(p.RefId) == null))
                Report("Practice/GongFa", method.ID, $"奖励缺卡 {point.RefId}");
        }
        foreach (var npc in templates)
        {
            var errors = TemplateEditorValidator.Validate(npc, catalog, allowEmpty: true).Issues.Where(i => i.Severity == TemplateIssueSeverity.Error);
            if (errors.Any()) Report("Npc", npc.ID, string.Join("；", errors.Select(i => $"{i.FieldPath} {i.Message}")));
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            cards = cards.Count, methods = methods.Count, templates = templates.Count,
            modes = methods.GroupBy(m => m.ScanMode).ToDictionary(g => g.Key.ToString(), g => g.Count()),
            errorCount = issues.Count, issues
        }, TemplateJson.Options));
        return issues.Count == 0 ? 0 : 1;
    }

    public static void Run(TemplateCatalog catalog)
    {
        int assertions = 0;
        void Check(bool valid, string reason) { assertions++; if (!valid) throw new InvalidOperationException("纯模板预检：" + reason); }
        NpcDefine Basic() => new()
        {
            ID = "pure-validation-smoke", MainGongFaId = "Ling_XuanRui",
            InitCardPlacements = [new() { Key = "Ling_XuanRui", Value = new(3, 3) },
                new() { Key = "card_jin_slash", Value = new(1, 1) }, new() { Key = "card_jin_slash", Value = new(1, 2) }]
        };
        var definitions = new TestDefinitions(catalog);
        var template = Basic();
        var appearanceDraft = TemplateDocumentConverter.FromDefinition(Basic());
        appearanceDraft.NpcFields.Appearance = new()
        {
            ["hairFront"] = "hair/front/braid",
            ["hairRear"] = "hair/rear/jade[#AA5555]"
        };
        var loaded = TemplateDraftStore.ParseDraft(JsonSerializer.Serialize(appearanceDraft, TemplateJson.Options));
        var exported = TemplateDocumentConverter.ToDefinition(loaded);
        Check(exported.Appearance?.Count == 2 &&
            exported.Appearance["hairFront"] == "hair/front/braid" && exported.Appearance["hairRear"] == "hair/rear/jade[#AA5555]",
            "草稿和导出保留各插槽的外观和染色");
        loaded.NpcFields.Appearance = new() { ["face"] = "face/angular[#bad]" };
        Check(TemplateDocumentConverter.Validate(loaded, catalog).Issues.Any(issue => issue.Code == "Appearance" &&
            issue.Severity == TemplateIssueSeverity.Error), "无效染色需要编辑器报告");
        loaded.NpcFields.Appearance = new() { ["face"] = "mod/face[#555555]" };
        Check(TemplateDocumentConverter.Validate(loaded, catalog).Issues.Any(issue => issue.Code == "Appearance" &&
            issue.Severity == TemplateIssueSeverity.Warning), "缺包地址需要保留并提示");
        var beforeJson = JsonSerializer.Serialize(template);
        var baseline = TemplateEditorValidator.Validate(template, definitions);
        Check(baseline.IsValid && baseline.OccupiedSp == 3 && baseline.Layout?.Width == 5, "默认装配可预检");
        Check(baseline.HpMax == 20 && baseline.MpMax == 30 && baseline.SpMax == 10, "沿用默认八维与公式");

        var again = TemplateEditorValidator.Validate(template, definitions);
        Check(JsonSerializer.Serialize(baseline) == JsonSerializer.Serialize(again), "重复检查结果一致");
        Check(beforeJson == JsonSerializer.Serialize(template), "检查和预览不改写模板");
        var invalid = Basic(); invalid.MainGongFaId = "";
        Check(TemplateEditorValidator.Validate(invalid, definitions).Issues.Any(i => i.Code == "main.missing"),
            "缺少主功法由编辑器诊断");
        var empty = new NpcDefine { ID = "empty-world-npc" };
        Check(TemplateEditorValidator.Validate(empty, definitions, allowEmpty: true).IsValid &&
            !TemplateEditorValidator.Validate(empty, definitions).IsValid &&
            !TemplateEditorValidator.Validate(invalid, definitions, allowEmpty: true).IsValid,
            "目录可收录空构筑，试战和已有摆位的模板仍需主功法");

        var twoProblems = Basic();
        twoProblems.InitCardPlacements[1].Key = "missing-card";
        twoProblems.InitCardPlacements[2].Value = new(6, 2);
        var issues = TemplateEditorValidator.Validate(twoProblems, definitions).Issues;
        Check(issues.Any(i => i.Code == "card.missing" && i.PlacementIndex == 2) &&
              issues.Any(i => i.Code == "placement.outside" && i.PlacementIndex == 3 && i.Cells?.Contains(new(6, 2)) == true), "引用和越界独立定位");
        var overlap = Basic(); overlap.InitCardPlacements[2].Value = new(1, 1);
        Check(TemplateEditorValidator.Validate(overlap, definitions).Issues.Any(i => i.Code == "placement.overlap"), "重叠可定位");
        var badBinding = Basic(); badBinding.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword" });
        Check(TemplateEditorValidator.Validate(badBinding, definitions).Issues.Any(i => i.Code == "binding.ambiguous"), "重复卡绑定须明确实例");
        var wrongIndex = Basic(); wrongIndex.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword", PlacementIndex = 1 });
        Check(TemplateEditorValidator.Validate(wrongIndex, definitions).Issues.Any(i => i.Code == "binding.index"), "错误绑定序号拒绝");
        var overSp = Basic(); overSp.InitStat["ShenShi"] = 2;
        Check(TemplateEditorValidator.Validate(overSp, definitions).Issues.Any(i => i.Code == "sp.exceeded"), "SP超限");
        var overCapacity = Basic(); overCapacity.InitStat["ShenShi"] = 26;
        Check(TemplateEditorValidator.Validate(overCapacity, definitions).Issues.Any(i => i.Code == "sp.capacity"), "SP本身不得超空间");
        var unsupported = Basic(); unsupported.InitStat["UnknownStat"] = 123; unsupported.InitStat["AffinityHuo"] = 77;
        unsupported.InitialTraits = ["example"];
        var warnings = TemplateEditorValidator.Validate(unsupported, definitions);
        Check(warnings.IsValid && warnings.Issues.Any(i => i.Code == "stat.unknown") && warnings.Issues.Any(i => i.Code == "stat.affinity-overwritten") &&
            warnings.Issues.Any(i => i.Code == "field.traits-unused"), "不消费字段给提示且保留原值");
        definitions.Stats["HpMax"].ExtraBase = "HpMax + 1";
        var cycle = TemplateEditorValidator.Validate(Basic(), definitions);
        Check(cycle.HpMax == null && cycle.SpMax == 10, "循环公式不可用不伪造数值、不阻断独立SP");
        definitions.Stats.Remove("SpMax");
        var unavailable = TemplateEditorValidator.Validate(Basic(), definitions);
        Check(!unavailable.IsValid && unavailable.SpMax == null && unavailable.Issues.Any(i => i.Code == "sp.unavailable"), "SP不可用阻塞");
        var large = new CardDefine { ID = "one-fire", SizeShape = "3", Keywords = ["FaBao"], ManaCost = new() { ["Huo"] = 1 } };
        var small = new CardDefine { ID = "two-wood", SizeShape = "1", Keywords = ["Active", "FaShu"], ManaCost = new() { ["Mu"] = 2 } };
        Check(TemplateEditorValidator.ValidateCard(large, catalog).Count == 0 && TemplateEditorValidator.ValidateCard(small, catalog).Count == 0,
            "编辑器按形状验证占格，独立读取大卡低费与小卡高费");
        large.ManaCost = new() { ["None"] = 1 };
        var generic = new CardLibraryFilter { Element = "None" };
        Check(CardLibraryQuery.Search([large, small], generic, catalog).Single().ID == large.ID
            && CardLibraryQuery.UnavailableReason(large, catalog) == null, "卡库能筛选并预检通用费用");
        large.ManaCost["Hou"] = 1;
        Check(TemplateEditorValidator.ValidateCard(large, catalog).Any(i => i.Code == "card.mana-key"
            && i.Message.Contains("Hou") && i.Message.Contains(large.ID)), "拼错的费用键单独定位");
        large.ManaCost.Clear();
        Check(TemplateEditorValidator.ValidateCard(large, catalog).Any(i => i.Code == "card.mana-cost"), "主动卡空费用非法");
        Check(TemplateEditorValidator.ValidateCard(new CardDefine { ID = "no-main", SizeShape = "1", Keywords = ["Item"] }, catalog)
            .Any(i => i.Message.Contains("缺少 Main")), "编辑器报告零 Main");
        Check(TemplateEditorValidator.ValidateCard(new CardDefine { ID = "two-main", SizeShape = "1", Keywords = ["FaBao", "Passive"] }, catalog)
            .Any(i => i.Message.Contains("Main Keyword 冲突")), "编辑器报告两个 Main");
        Check(TemplateEditorValidator.ValidateCard(new CardDefine { ID = "wound", SizeShape = "1", Keywords = ["Passive", "Wound"] }, catalog).Count == 0,
            "常驻空被动和普通伤势词可共存");

        var wu = catalog.GetNpc("test_npc_a")!;
        var realDefinitions = new TestDefinitions(catalog);
        var real = TemplateEditorValidator.Validate(wu, realDefinitions);
        int expectedSp = wu.InitCardPlacements.Sum(placement => catalog.GetCard(placement.Key)!.GetShape(catalog.GetShape).Count);
        Check(real.IsValid && real.OccupiedSp == expectedSp && real.SpMax == wu.InitStat["ShenShi"], "正式武修预检读取配置占格和神识");
        var swordIndex = wu.InitEquip.Single(entry => entry.EquipID == "long_sword").PlacementIndex;
        int formIndex = wu.InitCardPlacements.FindIndex(placement => placement.ParentPlacementIndex == swordIndex);
        wu.InitCardPlacements.RemoveAt(formIndex);
        Check(TemplateEditorValidator.Validate(wu, realDefinitions).Issues.Any(i => i.Code == "equip.form-missing" && i.PlacementIndex == swordIndex),
            "缺少招式时定位长剑装配条目");
        Console.WriteLine($"TEMPLATE_EDITOR_VALIDATION_OK assertions={assertions}");
    }

    // Formula fault injection uses detached definitions, so it cannot alter the loaded catalog.
    private sealed class TestDefinitions(TemplateCatalog catalog) : ITemplateEditorDefinitions
    {
        public Dictionary<string, StatDefine> Stats { get; } = catalog.Stats
            .ToDictionary(d => d.ID, StringComparer.Ordinal);
        public KeywordDefine? GetKeyword(string id) => catalog.GetKeyword(id);
        public CardDefine? GetCard(string id) => catalog.GetCard(id);
        public ShapeDefine? GetShape(string id) => catalog.GetShape(id);
        public CultivationDefine? GetCultivation(string id) => catalog.GetCultivation(id);
        public EquipDefine? GetEquip(string id) => catalog.GetEquip(id);
        public StatDefine? GetStat(string id) => Stats.GetValueOrDefault(id);
        public bool HasExtraElement(string id) => catalog.HasExtraElement(id);
        public IEnumerable<StatDefine> GetStats() => Stats.Values;
    }
}
