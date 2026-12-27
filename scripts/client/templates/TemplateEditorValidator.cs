using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>模板预检的只读定义入口；缺失定义返回 null，不能创建运行时实例。</summary>
public interface ITemplateEditorDefinitions
{
    /// <summary>查询当前目录声明的关键词。</summary>
    KeywordDefine? GetKeyword(string id);
    CardDefine? GetCard(string id);
    ShapeDefine? GetShape(string id);
    CultivationDefine? GetCultivation(string id);
    EquipDefine? GetEquip(string id);
    StatDefine? GetStat(string id);
    IEnumerable<StatDefine> GetStats();
    /// <summary>当前定义目录中是否注册了该扩展五行。</summary>
    bool HasExtraElement(string id);
}

/// <summary>客户端编辑器的配置检查与属性预览；只读取定义，不创建角色或调用后端装配。</summary>
public static class TemplateEditorValidator
{
    private static readonly HashSet<string> GeneratedAffinities = new(StringComparer.Ordinal)
        { "AffinityJin", "AffinityMu", "AffinityShui", "AffinityHuo", "AffinityTu" };

    public static TemplateValidationReport Validate(NpcDefine? template, ITemplateEditorDefinitions definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var backpackValidation = new NpcBackpackValidation();
        var issues = new List<TemplateIssue>();
        void Error(string code, string message, string field, int? index = null, IEnumerable<BackpackPosition>? cells = null)
            => issues.Add(new(code, TemplateIssueSeverity.Error, message, field, index,
                Array.AsReadOnly((cells ?? []).ToArray())));
        void Warning(string code, string message, string field, int? index = null)
            => issues.Add(new(code, TemplateIssueSeverity.Warning, message, field, index, Array.Empty<BackpackPosition>()));

        if (template == null)
        {
            Error("template.missing", "模板为空。", "");
            return new() { Issues = issues.AsReadOnly() };
        }
        if (string.IsNullOrWhiteSpace(template.ID)) Error("template.id", "模板 ID 不能为空。", "ID");
        if (!Enum.IsDefined(template.Gender)) Error("template.gender", "性别值无效。", "Gender");
        if (!Enum.IsDefined(template.NpcType)) Error("template.type", "种族值无效。", "NpcType");
        if (template.Surname == null || template.GivenName == null || template.DaoTitle == null)
            Error("template.name", "姓名和道号字段不能为 null，可使用空字符串。", "Surname");

        var placements = template.InitCardPlacements ?? [];
        if (template.InitCardPlacements == null) Error("placements.null", "位置列表不能为 null。", "InitCardPlacements");
        var cards = new CardDefine?[placements.Count];
        var cellsByEntry = new Dictionary<int, List<BackpackCell>>();
        long occupied = 0;
        bool completeSizes = true;
        BackpackLevelDefine? layout = null;
        HashSet<BackpackCell>? validCells = null;
        NpcBackpackData? space = null;
        var mainIndices = new List<int>();
        if (string.IsNullOrWhiteSpace(template.MainGongFaId))
            Error("main.missing", "请将功法拖入丹田。", "MainGongFaId");
        else
        {
            mainIndices = placements.Select((entry, index) => (entry, index))
                .Where(pair => pair.entry?.Key == template.MainGongFaId).Select(pair => pair.index).ToList();
            if (mainIndices.Count != 1)
                Error("main.ambiguous", $"主功法 {template.MainGongFaId} 必须唯一对应位置列表实例，实际 {mainIndices.Count} 张。", "MainGongFaId");
            var cultivation = definitions.GetCultivation(template.MainGongFaId);
            if (cultivation == null) Error("main.cultivation-missing", $"主功法 {template.MainGongFaId} 没有功法定义。", "MainGongFaId");
            else
            {
                // 本命物条目属于模板数据，问题在预检时定位，NPC 装配直接使用绑定。
                var vital = template.VitalItemLayout;
                int before = issues.Count;
                if (vital?.PlacementIndices is { Count: > 0 } indices)
                {
                    const string field = "VitalItemLayout.PlacementIndices";
                    if (template.NpcType != NpcTypes.NpcType.Human || cultivation.PathType != PracticePath.Hun)
                        Error("vital.path", "只有魂修主功法可以拼接本命物。", field);
                    var seen = new HashSet<int>();
                    foreach (int index in indices)
                    {
                        if (index < 1 || index > placements.Count || !seen.Add(index) ||
                            placements[index - 1] is not { Value: not null } entry)
                            Error("vital.index", $"本命物条目 {index} 缺失、重复或没有坐标。", field, index);
                        else if (entry.Key == template.MainGongFaId || string.IsNullOrWhiteSpace(entry.Key) ||
                            definitions.GetCard(entry.Key)?.Keywords is not { } words || !NpcSystemBackpack.CanBeVitalItem(words))
                            Error("vital.card", $"条目 {index} 的卡 {entry.Key} 不能作为本命物。", field, index);
                    }
                }
                try
                {
                    if (issues.Count == before)
                    {
                        space = NpcMgr.ResolveTemplateSpace(template, cultivation, definitions.GetCard, definitions.GetShape);
                        layout = space.ToLevelDefinition(main: cultivation);
                        validCells = space.ValidCells.ToHashSet();
                        if (vital != null && BackpackCoordinates.ToPosition(space.MainOrigin) != vital.MainBackpackOrigin)
                            Error("vital.origin", "原主包和卡牌应使用同一套合成盘坐标。", "VitalItemLayout.MainBackpackOrigin");
                    }
                }
                catch (Exception exception)
                {
                    string field = template.VitalItemLayout == null ? "MainGongFaId" : "VitalItemLayout";
                    Error("main.layout", exception.Message, field);
                }
            }
        }

        var occupiedBy = new Dictionary<BackpackCell, int>();
        for (int i = 0; i < placements.Count; i++)
        {
            int index = i + 1;
            string field = $"InitCardPlacements[{i}]";
            var entry = placements[i];
            if (entry == null) { completeSizes = false; Error("placement.null", "位置条目为空。", field, index); continue; }
            if (entry.Value == null) Error("placement.missing-position", "卡牌尚未放置。", field + ".Value", index);
            var card = string.IsNullOrWhiteSpace(entry.Key) ? null : definitions.GetCard(entry.Key);
            cards[i] = card;
            if (card == null) { completeSizes = false; Error("card.missing", $"卡牌定义不存在：{entry.Key}。", field + ".Key", index); continue; }
            var cardIssues = ValidateCard(card, definitions, out var body, out var expansion);
            if (body != null) occupied += body.Count; else completeSizes = false;
            issues.AddRange(cardIssues.Select(issue => issue with { FieldPath = field + ".Key", PlacementIndex = index }));
            if (entry.Rotation is < BackpackRotation.None or > BackpackRotation.Clockwise300)
            {
                Error("placement.rotation", "摆放朝向无效。", field + ".Rotation", index);
                continue;
            }
            if (mainIndices.Contains(i) && entry.Rotation != BackpackRotation.None)
                Error("main.rotation", "丹田主功法按原始形状固定放置。", field + ".Rotation", index);
            if (body == null) continue; // 定义错误由 ValidateCard 统一报告。
            List<BackpackCell> shape;
            try
            {
                shape = BackpackCoordinates.Rotate(body, body, entry.Rotation);
                BackpackCoordinates.Rotate(body, expansion, entry.Rotation);
            }
            catch (OverflowException)
            {
                Error("placement.rotation", "旋转后的形状坐标超出范围。", field + ".Rotation", index);
                continue;
            }
            if (entry.Value is not BackpackPosition position) continue;
            List<BackpackCell> cells;
            try { cells = BackpackCoordinates.GetCells(position, shape, space?.MainOrigin ?? default); }
            catch (OverflowException)
            {
                Error("placement.outside", $"卡 {entry.Key} 越出背包有效空间。", field + ".Value", index, [position]);
                continue;
            }
            cellsByEntry[i] = cells;
            if (validCells != null)
            {
                var outside = cells.Where(cell => !validCells.Contains(cell)).ToList();
                if (outside.Count > 0) Error("placement.outside", $"卡 {entry.Key} 在 {BackpackCoordinates.ToPosition(outside[0])} 越出背包有效空间。", field + ".Value", index, outside.Select(BackpackCoordinates.ToPosition));
            }
            var overlap = cells.Where(occupiedBy.ContainsKey).Distinct().ToList();
            if (overlap.Count > 0) Error("placement.overlap", $"卡 {entry.Key} 与其他条目重叠。", field + ".Value", index, overlap.Select(BackpackCoordinates.ToPosition));
            foreach (var cell in cells) occupiedBy.TryAdd(cell, index);
        }
        if (mainIndices.Count == 1 && layout != null && cellsByEntry.TryGetValue(mainIndices[0], out var mainCells) &&
            (placements[mainIndices[0]].Value != BackpackCoordinates.ToPosition(layout.Center) ||
             !mainCells.ToHashSet().SetEquals(layout.MainCardCells)))
            Error("main.position", "主功法必须完整占用功法定义的固定格，不能移动。", $"InitCardPlacements[{mainIndices[0]}].Value", mainIndices[0] + 1,
                layout.MainCardCells.Select(BackpackCoordinates.ToPosition));

        int? Resolve(string cardId, int? bindingIndex, string field)
        {
            if (string.IsNullOrWhiteSpace(cardId)) { Error("binding.card-id", "绑定卡牌 ID 不能为空。", field); return null; }
            if (bindingIndex is int index)
            {
                if (index < 1 || index > placements.Count || placements[index - 1]?.Key != cardId)
                { Error("binding.index", $"绑定 {cardId} 的 PlacementIndex={index} 不匹配位置条目。", field, index); return null; }
                return index;
            }
            var matches = placements.Select((entry, i) => (entry, i)).Where(pair => pair.entry?.Key == cardId).ToArray();
            if (matches.Length != 1) { Error("binding.ambiguous", $"绑定 {cardId} 匹配 {matches.Length} 张卡，重复定义必须指定 PlacementIndex。", field); return null; }
            return matches[0].i + 1;
        }

        if (template.InitGongFa == null) Error("gongfa.null", "功法绑定列表不能为 null。", "InitGongFa");
        var gongEntries = template.InitGongFa ?? [];
        var gongBindings = new HashSet<int>();
        for (int i = 0; i < gongEntries.Count; i++)
        {
            var entry = gongEntries[i]; string field = $"InitGongFa[{i}]";
            int? index = Resolve(entry.DefineId, entry.PlacementIndex, field);
            if (index.HasValue && !gongBindings.Add(index.Value)) Error("gongfa.duplicate", "同一功法实例被重复绑定。", field, index);
            var cultivation = string.IsNullOrWhiteSpace(entry.DefineId) ? null : definitions.GetCultivation(entry.DefineId);
            if (cultivation == null) Error("gongfa.missing", $"功法定义不存在：{entry.DefineId}。", field + ".DefineId", index);
            else if (entry.CurrentPoint < 0 || entry.CurrentPoint > cultivation.MaxPoint)
                Warning("gongfa.progress-clamped", $"功法进度将在装配时夹紧至 0–{cultivation.MaxPoint}。", field + ".CurrentPoint", index);
        }
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] is not { } placedCard) continue;
            var method = definitions.GetCultivation(placedCard.ID);
            if (method == null && placedCard.Keywords?.Contains("GongFa") == true &&
                placedCard.ID != template.MainGongFaId && !gongBindings.Contains(i + 1))
                Error("gongfa.missing", $"功法定义不存在：{placedCard.ID}。", $"InitCardPlacements[{i}].Key", i + 1);
            if (method is { MaxPoint: < 0 })
                Error("gongfa.max-point", "功法 MaxPoint 不能为负数。", $"InitCardPlacements[{i}].Key", i + 1);
        }

        if (template.InitEquip == null) Error("equip.null", "装备绑定列表不能为 null。", "InitEquip");
        var equipEntries = template.InitEquip ?? [];
        var equipBindings = new Dictionary<int, NpcBackpackValidation.EquippedForms>();
        for (int i = 0; i < equipEntries.Count; i++)
        {
            var entry = equipEntries[i]; string field = $"InitEquip[{i}]";
            int? index = Resolve(entry.CardID, entry.PlacementIndex, field);
            var equip = string.IsNullOrWhiteSpace(entry.EquipID) ? null : definitions.GetEquip(entry.EquipID);
            if (equip == null) Error("equip.missing", $"装备定义不存在：{entry.EquipID}。", field + ".EquipID", index);
            if (index is int cardIndex && equip != null && !equipBindings.TryAdd(cardIndex, new(equip.ID, equip.FormListBase)))
                Error("equip.duplicate", "同一实例被重复绑定装备。", field, index);
        }
        var forms = new List<NpcBackpackValidation.PlacedForm>();
        for (int i = 0; i < placements.Count; i++)
        {
            var entry = placements[i];
            if (entry == null) continue;
            if (cards[i] is { } card && card.Keywords?.Contains("ZhaoShi") == true)
            {
                forms.Add(new(i + 1, card.ID, entry.ParentPlacementIndex, entry.Value is { X: >= 1, Y: >= 1 }));
                continue;
            }
            if (entry.ParentPlacementIndex is int parent && (parent == i + 1 || !equipBindings.ContainsKey(parent)))
                Error("parent.invalid", $"父装备序号 {parent} 无效、引用自身或没有有效装备绑定。", $"InitCardPlacements[{i}].ParentPlacementIndex", i + 1);
        }
        var activeEquipment = equipBindings;
        if (space is { Path: not PracticePath.None })
            activeEquipment = equipBindings.Where(pair => space.Path == PracticePath.Wu &&
                cellsByEntry.TryGetValue(pair.Key - 1, out var cells) && cells.Any(space.EquipmentCells.Contains))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        backpackValidation.ValidateEquipmentForms(activeEquipment, forms, out var equipmentIssues);
        foreach (var issue in equipmentIssues)
        {
            string field = issue.Code switch
            {
                "form.parent" or "form.owner" => "ParentPlacementIndex",
                "form.position" => "Value",
                _ => "Key"
            };
            Error(issue.Code, issue.Message, $"InitCardPlacements[{issue.EntryId - 1}].{field}", issue.EntryId);
        }

        Warning("field.age-unused", "当前出生流程未消费 InitAge；原值保留，运行时年龄仍从 0 初始化。", "InitAge");
        if (template.InitialTraits?.Length > 0) Warning("field.traits-unused", "当前特质系统尚未装配 InitialTraits；原列表保留。", "InitialTraits");
        var projection = ProjectStats(template, definitions, issues);
        if (!projection.Sp.HasValue) Error("sp.unavailable", "SP 上限不可可靠计算，容量校验未通过。", "InitStat");
        else
        {
            if (completeSizes && occupied > projection.Sp.Value)
                Error("sp.exceeded", $"上场占格 {occupied} 超过 SP 上限 {projection.Sp.Value}。", "InitCardPlacements");
            if (validCells != null && projection.Sp.Value > validCells.Count)
                Error("sp.capacity", $"SP 上限 {projection.Sp.Value} 超过背包有效格数 {validCells.Count}。", "InitStat.ShenShi");
        }
        if (occupied > int.MaxValue) Error("sp.overflow", "占格总量超出支持范围。", "InitCardPlacements");
        return new()
        {
            Issues = issues.AsReadOnly(), Layout = layout, Path = space?.Path ?? PracticePath.None,
            OccupiedSp = (int)Math.Min(occupied, int.MaxValue),
            HpMax = projection.Hp, MpMax = projection.Mp, SpMax = projection.Sp
        };
    }

    /// <summary>供目录兼容提示与模板预检使用；不读取 Lua、不需要运行实体。</summary>
    public static IReadOnlyList<TemplateIssue> ValidateCard(CardDefine? card, ITemplateEditorDefinitions definitions) =>
        ValidateCard(card, definitions, out _, out _);

    private static IReadOnlyList<TemplateIssue> ValidateCard(CardDefine? card, ITemplateEditorDefinitions definitions,
        out List<BackpackCell>? body, out List<BackpackCell> expansion)
    {
        body = null;
        expansion = [];
        if (card == null) return [new("card.missing", TemplateIssueSeverity.Error, "卡牌定义不存在。", "")];
        try { body = card.GetShape(definitions.GetShape, out expansion); }
        catch (InvalidOperationException exception) { return [new("card.shape", TemplateIssueSeverity.Error, exception.Message, "SizeShape")]; }
        var keywords = card.Keywords;
        var mana = card.ManaCost;
        var issues = new List<TemplateIssue>();
        void Add(string code, string message, string field) => issues.Add(new(code, TemplateIssueSeverity.Error, message, field));
        if (keywords == null || mana == null) { Add("card.fields-null", "Keywords 和 ManaCost 不能为 null。", ""); return issues.AsReadOnly(); }
        foreach (var keyword in keywords.Distinct(StringComparer.Ordinal))
            if (string.IsNullOrWhiteSpace(keyword) || definitions.GetKeyword(keyword) == null)
                Add("card.keyword", $"卡 {card.ID} 引用了未定义的关键词 '{keyword}'。", "Keywords");
        bool validMain = CardSystemKeyword.TryGetMain(keywords, definitions.GetKeyword, out var main, out var mainError);
        if (!validMain) Add("card.main", $"卡 {card.ID} 的 {mainError}", "Keywords");
        foreach (var key in mana.Keys)
            if (!ElementType.IsKnownCostKey(key, definitions.HasExtraElement))
                Add("card.mana-key", $"卡 {card.ID} 的费用键 {key} 未注册。", "ManaCost");
        if (validMain && main != "Passive" && (mana.Count == 0 || mana.Values.Any(n => n <= 0)))
            Add("card.mana-cost", "付费卡至少需要一份灵元，且各项需求须为正数。", "ManaCost");
        if (validMain && definitions.GetKeyword(main)!.UsesEventTrigger && keywords.Any(id => definitions.GetKeyword(id)?.StartsContest == true))
            Add("card.main", $"卡 {card.ID} 的事件发动主词不能发起拼点。", "Keywords");
        bool isForm = keywords.Contains("ZhaoShi");
        if (isForm && validMain && main != "Active")
            Add("card.main", $"招式 {card.ID} 必须使用 Active 主词。", "Keywords");
        return issues.AsReadOnly();
    }

    internal static (float? Hp, float? Mp, float? Sp) ProjectStats(NpcDefine template,
        ITemplateEditorDefinitions definitions, List<TemplateIssue> issues)
    {
        void Warning(string code, string message, string field) => issues.Add(new(code, TemplateIssueSeverity.Warning, message, field));
        StatBlock block;
        try
        {
            block = new StatBlock(definitions.GetStats());
            block.InitType("Npc");
        }
        catch (Exception exception)
        {
            Warning("stat.catalog", "属性目录无法初始化：" + exception.Message, "InitStat");
            return (null, null, null);
        }
        // 亲和将由 Soul 生成，预览不使用默认 0 或手填值假装知道生成结果。
        foreach (var affinity in GeneratedAffinities) block.GetFinalCache().Remove(affinity);
        var failedInputs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in template.InitStat ?? [])
        {
            string field = "InitStat." + pair.Key;
            var stat = definitions.GetStat(pair.Key);
            if (stat == null) { Warning("stat.unknown", $"未知属性 {pair.Key} 将被运行时忽略。", field); continue; }
            if (GeneratedAffinities.Contains(pair.Key)) { Warning("stat.affinity-overwritten", $"{pair.Key} 将被 Soul 生成的亲和值覆盖。", field); continue; }
            if (stat.BaseType != StatBaseType.Primary) { Warning("stat.derived-ignored", $"{pair.Key} 不是 Primary，手填基础值不会生效。", field); continue; }
            try { block.SetBase(pair.Key, pair.Value); }
            catch (Exception exception)
            {
                failedInputs.Add(pair.Key);
                block.GetFinalCache().Remove(pair.Key);
                Warning("stat.input-unavailable", $"{pair.Key} 无法按出生顺序求值：{exception.Message}", field);
            }
        }
        float? Read(string id)
        {
            try
            {
                if (definitions.GetStat(id) == null || failedInputs.Contains(id)) throw new InvalidOperationException("定义缺失或配置求值失败。");
                float value = block.GetReadOnly(id, float.NaN);
                if (!float.IsFinite(value) || value < int.MinValue || (double)value > int.MaxValue)
                    throw new InvalidOperationException("结果不是有限的有效整数范围数值。");
                return (int)value; // 与 Npc.GetHpMax/GetMpMax/GetSpMax 相同。
            }
            catch (Exception exception) { Warning("stat.preview-unavailable", $"{id} 预览不可用：{exception.Message}", "InitStat." + id); return null; }
        }
        return (Read("HpMax"), Read("MpMax"), Read("SpMax"));
    }
}
