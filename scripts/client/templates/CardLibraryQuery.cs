using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

public sealed class CardLibraryFilter
{
    public string Text { get; set; } = "";
    public HashSet<string> Keywords { get; set; } = new(StringComparer.Ordinal);
    /// <summary>卡库中“无灵元需求”的筛选项，区别于通用费用键。</summary>
    public const string NoCost = "(无费用)";
    /// <summary>空字符串显示全部，其他选项按费用键或无费用筛选。</summary>
    public string Element { get; set; } = "";
    public int? Size { get; set; }
    public bool OnlyAvailable { get; set; }
    public void Clear() { Text = ""; Keywords.Clear(); Element = ""; Size = null; OnlyAvailable = false; }
}

public static class CardLibraryQuery
{
    public static IReadOnlyList<CardDefine> Search(IEnumerable<CardDefine> cards, CardLibraryFilter filter,
        ITemplateEditorDefinitions definitions)
    {
        string text = filter.Text.Trim();
        return cards.Where(c =>
            (text.Length == 0 || c.ID.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                c.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                c.Desc.Contains(text, StringComparison.OrdinalIgnoreCase)) &&
            filter.Keywords.All(k => c.Keywords.Contains(k, StringComparer.Ordinal)) &&
            (filter.Element.Length == 0 || (filter.Element == CardLibraryFilter.NoCost ? c.ManaCost.Count == 0 : c.ManaCost.ContainsKey(filter.Element))) &&
            (!filter.Size.HasValue || c.GetSize(definitions.GetShape) == filter.Size) && (!filter.OnlyAvailable || UnavailableReason(c, definitions) == null))
            .OrderBy(c => c.DisplayName, StringComparer.Ordinal).ThenBy(c => c.ID, StringComparer.Ordinal).ToArray();
    }

    public static IReadOnlyList<string> Reconcile(CardLibraryFilter filter, IReadOnlyList<CardDefine> cards,
        IReadOnlyList<string> keywordIds, ITemplateEditorDefinitions definitions)
    {
        var ids = keywordIds.ToHashSet(StringComparer.Ordinal);
        var messages = filter.Keywords.Where(k => !ids.Contains(k)).Select(k => $"关键词 {k} 已不存在，已移除筛选。").ToList();
        filter.Keywords.IntersectWith(ids);
        if (filter.Size.HasValue && !cards.Any(c => c.GetSize(definitions.GetShape) == filter.Size)) { filter.Size = null; messages.Add("原占格选项已不存在，已清除。"); }
        if (filter.Element.Length > 0 && filter.Element != CardLibraryFilter.NoCost && !cards.Any(c => c.ManaCost.ContainsKey(filter.Element)))
        { filter.Element = ""; messages.Add("原灵元需求选项已不存在，已清除。"); }
        return messages;
    }

    /// <summary>Per-card content availability. Missing artwork is deliberately never consulted.</summary>
    public static string? UnavailableReason(CardDefine card, ITemplateEditorDefinitions definitions)
    {
        var errors = TemplateEditorValidator.ValidateCard(card, definitions).Where(i => i.Severity == TemplateIssueSeverity.Error).Select(i => i.Message).ToArray();
        return errors.Length == 0 ? null : string.Join("；", errors);
    }
}
