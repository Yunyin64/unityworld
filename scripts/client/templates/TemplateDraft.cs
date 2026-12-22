using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;

namespace Xianxia.Client.Templates;

public sealed class TemplateCardEntry
{
    public string EntryId { get; set; } = Guid.NewGuid().ToString("N");
    public string CardDefineId { get; set; } = "";
    public BackpackPosition? Position { get; set; }
    /// <summary>条目的摆放朝向，缺省时沿用初始形状。</summary>
    public BackpackRotation Rotation { get; set; }
    public int? GongFaProgress { get; set; }
    public string? EquipDefineId { get; set; }
    public string? ParentEntryId { get; set; }
    public bool IsVital { get; set; }
}
public sealed class TemplatePresentation
{
    public string PortraitKey { get; set; } = "";
    public string ActorVisualKey { get; set; } = "";
}
public sealed class UnresolvedTemplateBinding
{
    public string FieldPath { get; set; } = "";
    public string Reason { get; set; } = "";
    public JsonElement Original { get; set; }
}
public sealed class TemplateDraft
{
    public int SchemaVersion { get; set; } = 1;
    public string DraftId { get; set; } = Guid.NewGuid().ToString("N");
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Source { get; set; } = "New";
    public string SourceTemplateId { get; set; } = "";
    public string SourceFile { get; set; } = "";
    public string SourceFingerprint { get; set; } = "";
    // Only identity and stats are stored here; converter rebuilds placement/binding arrays.
    public NpcDefine NpcFields { get; set; } = new();
    public string? MainEntryId { get; set; }
    public BackpackPosition MainBackpackOrigin { get; set; } = new(1, 1);
    public List<TemplateCardEntry> Entries { get; set; } = new();
    public List<UnresolvedTemplateBinding> UnresolvedBindings { get; set; } = new();
    public TemplatePresentation Presentation { get; set; } = new();
    [JsonIgnore] public bool Dirty { get; set; } = true;
    public void MarkDirty() => Dirty = true;

    public static TemplateDraft New(TemplateCatalog catalog, NpcTypes.NpcType type, string templateId)
    {
        var draft = new TemplateDraft { NpcFields = new NpcDefine { ID = templateId, NpcType = type } };
        foreach (string id in new[] { "QiXue", "TiPo", "QiGan", "LingJi", "ShenShi", "WuXing", "JiYuan", "MeiLi" })
            draft.NpcFields.InitStat[id] = (int)(catalog.GetStat(id)?.DefaultValue ?? 0);
        return draft;
    }

    public bool TryAddCard(TemplateCatalog catalog, string cardId, BackpackPosition? position, out string error, BackpackRotation? rotation = null)
    {
        var card = catalog.GetCard(cardId);
        if (card == null) { error = "卡牌定义不存在。"; return false; }
        error = CardLibraryQuery.UnavailableReason(card, catalog) ?? "";
        if (error.Length != 0) return false;
        var entry = new TemplateCardEntry { CardDefineId = cardId, Rotation = rotation ?? BackpackRotation.None };
        if (position != null && !TrySetPosition(catalog, entry, position, out error)) return false;
        Entries.Add(entry); Dirty = true; return true;
    }

    public bool TryMoveCard(TemplateCatalog catalog, string entryId, BackpackPosition position, out string error, BackpackRotation? rotation = null)
    {
        var entry = Entries.FirstOrDefault(e => e.EntryId == entryId);
        if (entry == null) { error = "卡牌条目不存在。"; return false; }
        if (entryId == MainEntryId) { error = "主功法固定在丹田，可右键取下。"; return false; }
        if (!TrySetPosition(catalog, entry, position, out error, rotation)) return false;
        Dirty = true; return true;
    }

    public bool RemoveCard(TemplateCatalog catalog, string entryId, out string error)
    {
        var entry = Entries.Find(e => e.EntryId == entryId);
        if (entry == null) { error = "条目不存在。"; return false; }
        error = "";
        if (entry.Position.HasValue && catalog.GetCard(entry.CardDefineId)?.Keywords.Contains("Fixed") == true)
        {
            error = "固定卡已落位，无法取下。";
            return false;
        }
        if (MainEntryId == entryId)
        {
            MainEntryId = null;
            // 收起格盘时保留其他卡的原位，装上新功法后再按新布局核对。
        }
        else if (entry.IsVital && !TrySetPosition(catalog, entry, null, out error)) return false;
        Entries.Remove(entry);
        // Keep references to removed parents: invalidity survives saving/reloading.
        Dirty = true; return true;
    }

    /// <summary>接收拖到丹田的定义或实例，在新布局可生成后提交主功法和各卡位置。</summary>
    public bool TryPlaceMainCard(TemplateCatalog catalog, string id, bool fromLibrary, out string error)
    {
        var candidate = TemplateJson.Clone(this);
        string entryId = id;
        if (fromLibrary)
        {
            var existing = candidate.Entries.Where(entry => entry.CardDefineId == id).ToArray();
            if (existing.Length > 1)
            {
                error = "这门功法有多个实例，请先移除重复条目。";
                return false;
            }
            if (existing.Length == 0 && !candidate.TryAddCard(catalog, id, null, out error)) return false;
            entryId = existing.Length == 1 ? existing[0].EntryId : candidate.Entries.Last().EntryId;
        }

        try
        {
            if (!candidate.SetMainCard(catalog, entryId, out error)) return false;
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
            return false;
        }

        if (entryId == MainEntryId && Entries.Any(entry => entry.EntryId == entryId && entry.Position.HasValue)) return true;
        foreach (var fixedEntry in Entries.Where(entry => entry.Position.HasValue &&
                     catalog.GetCard(entry.CardDefineId)?.Keywords.Contains("Fixed") == true))
        {
            var after = candidate.Entries.Find(entry => entry.EntryId == fixedEntry.EntryId);
            var before = fixedEntry.Position!.Value;
            if (after?.Position is { } at &&
                at.X - candidate.MainBackpackOrigin.X == before.X - MainBackpackOrigin.X &&
                at.Y - candidate.MainBackpackOrigin.Y == before.Y - MainBackpackOrigin.Y &&
                after.Rotation == fixedEntry.Rotation) continue;
            error = $"固定卡 {fixedEntry.CardDefineId} 必须保留原位和朝向。";
            return false;
        }
        Entries = candidate.Entries;
        MainBackpackOrigin = candidate.MainBackpackOrigin;
        MainEntryId = candidate.MainEntryId;
        UnresolvedBindings.RemoveAll(binding => binding.FieldPath == "MainGongFaId");
        Dirty = true;
        return true;
    }

    public bool SetMainCard(TemplateCatalog catalog, string entryId, out string error)
    {
        error = "";
        var entry = Entries.FirstOrDefault(e => e.EntryId == entryId);
        var cultivation = entry == null ? null : catalog.GetCultivation(entry.CardDefineId);
        var card = entry == null ? null : catalog.GetCard(entry.CardDefineId);
        if (entry == null || cultivation == null || card == null) { error = "主功法必须同时有卡牌与功法定义。"; return false; }
        if (Entries.Any(other => other != entry && other.CardDefineId == entry.CardDefineId))
        {
            error = "这门功法有多个实例，请先移除重复条目。";
            return false;
        }
        error = CardLibraryQuery.UnavailableReason(card, catalog) ?? "";
        if (error.Length != 0) return false;
        BackpackLevelDefine layout;
        try { layout = cultivation.GetBackpackDefinition(1); layout.GetValidCells(); }
        catch (Exception ex) { error = ex.Message; return false; }
        if (layout.MainCardCells.Count == 0) { error = "功法缺少固定占格。"; return false; }
        var origin = new BackpackCell(layout.MainCardCells.Min(c => c.X), layout.MainCardCells.Min(c => c.Y));
        // 此时新主包还没接上本命物，不沿用上一门功法的原点。
        var shape = BackpackCoordinates.GetCells(BackpackCoordinates.ToPosition(origin), card.GetShape(catalog.GetShape)).ToHashSet();
        if (!shape.SetEquals(layout.MainCardCells)) { error = "主功法形状与固定占格不符。"; return false; }
        if (entryId == MainEntryId && entry.Position.HasValue) return true;
        var previous = Entries.FirstOrDefault(e => e.EntryId == MainEntryId);
        if (previous != null && previous != entry) Entries.Remove(previous);
        MainEntryId = entry.EntryId;
        entry.IsVital = false;
        entry.Rotation = BackpackRotation.None;
        entry.Position = BackpackCoordinates.ToPosition(origin);
        entry.GongFaProgress ??= 0;
        // 换主功法时按原主包的坐标重新整理，失去落点的卡留在未放置列表。
        var original = MainBackpackOrigin is { X: >= 1, Y: >= 1 } ? BackpackCoordinates.ToCell(MainBackpackOrigin) : default;
        MainBackpackOrigin = new(1, 1);
        var occupied = new HashSet<BackpackCell>(shape);
        var space = new NpcBackpackData { Path = NpcFields.NpcType == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None };
        var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
        foreach (var other in Entries.Where(e => e != entry && e.Position.HasValue))
        {
            var at = other.Position!.Value;
            other.Position = new(at.X - original.X, at.Y - original.Y);
            if (!other.IsVital) continue;
            try
            {
                if (catalog.GetCard(other.CardDefineId) is { } definition &&
                    PreviewVital(catalog, definition, other.Position.Value, other.Rotation) is { } joined && !joined.Body.Any(occupied.Contains))
                {
                    attachments.Add(joined);
                    occupied.UnionWith(joined.Body);
                    continue;
                }
            }
            catch (InvalidOperationException) { /* 配置有误的卡继续在条目列表中显示。 */ }
            other.IsVital = false;
        }

        var shift = NpcSystemBackpack.ComposeSpace(space, layout, attachments);
        BackpackPosition Shift(BackpackPosition p) => new(p.X + shift.X, p.Y + shift.Y);
        occupied = occupied.Select(cell => new BackpackCell(cell.X + shift.X, cell.Y + shift.Y)).ToHashSet();
        MainBackpackOrigin = BackpackCoordinates.ToPosition(space.MainOrigin);
        entry.Position = Shift(entry.Position.Value);
        foreach (var other in Entries.Where(e => e != entry && e.Position.HasValue))
        {
            var at = Shift(other.Position!.Value);
            if (other.IsVital) { other.Position = at; continue; }
            if (catalog.GetCard(other.CardDefineId) is { } definition && at.X >= 1 && at.Y >= 1)
            {
                try
                {
                    var cells = Cells(catalog, definition, at, other.Rotation);
                    if (cells.All(cell => space.Cells.ContainsKey((cell.X, cell.Y)) && !occupied.Contains(cell)))
                    { other.Position = at; occupied.UnionWith(cells); continue; }
                }
                catch (InvalidOperationException) { /* 配置有误的卡继续在条目列表中显示。 */ }
            }
            other.Position = null;
        }
        Dirty = true; return true;
    }

    public NpcBackpackData? GetLayout(TemplateCatalog catalog)
    {
        var main = GetCultivation(catalog);
        return main == null ? null : NpcMgr.ResolveTemplateSpace(TemplateDocumentConverter.ToDefinition(this),
            main, catalog.GetCard, catalog.GetShape);
    }

    internal CultivationDefine? GetCultivation(TemplateCatalog catalog) =>
        Entries.Find(entry => entry.EntryId == MainEntryId) is { } main ? catalog.GetCultivation(main.CardDefineId) : null;

    internal (List<BackpackCell> Body, List<BackpackCell> Expansion)? PreviewVital(
        TemplateCatalog catalog, CardDefine card, BackpackPosition position, BackpackRotation? rotation = null)
    {
        if (NpcFields.NpcType != NpcTypes.NpcType.Human || GetCultivation(catalog) is not { PathType: PracticePath.Hun } cultivation ||
            !NpcSystemBackpack.CanBeVitalItem(card.Keywords)) return null;
        var shape = BackpackCoordinates.RotateShape(card, catalog.GetShape, rotation ?? BackpackRotation.None, out var expansion);
        return NpcSystemBackpack.JoinVitalItem(cultivation.GetBackpackDefinition(1),
            BackpackCoordinates.ToCell(MainBackpackOrigin), position, shape, expansion);
    }

    private bool TrySetPosition(TemplateCatalog catalog, TemplateCardEntry entry, BackpackPosition? position, out string error, BackpackRotation? rotation = null)
    {
        error = "";
        try
        {
            var cultivation = GetCultivation(catalog) ?? throw new InvalidOperationException("请先将功法拖入丹田。");
            var card = catalog.GetCard(entry.CardDefineId) ?? throw new InvalidOperationException("卡牌定义不存在。");
            var layout = new NpcBackpackData
            {
                MainOrigin = BackpackCoordinates.ToCell(MainBackpackOrigin),
                Path = NpcFields.NpcType == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None
            };
            var direction = rotation ?? entry.Rotation;
            if (entry.Position.HasValue && card.Keywords.Contains("Fixed") &&
                (entry.Position != position || direction != entry.Rotation))
                throw new InvalidOperationException("固定卡已落位，无法移动或旋转。");
            var attached = position is { } anchor ? PreviewVital(catalog, card, anchor, direction) : null;
            var body = attached?.Body.ToHashSet() ??
                (position is { } at ? Cells(catalog, card, at, direction).ToHashSet() : new HashSet<BackpackCell>());
            var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
            if (attached is { } joined) attachments.Add(joined);
            foreach (var other in Entries.Where(other => other != entry && other.IsVital))
            {
                if (other.Position is not { } otherAt || catalog.GetCard(other.CardDefineId) is not { } otherCard ||
                    PreviewVital(catalog, otherCard, otherAt, other.Rotation) is not { } existing)
                    throw new InvalidOperationException($"本命物 {other.CardDefineId} 须与原主包共边。");
                attachments.Add(existing);
            }

            var shift = NpcSystemBackpack.ComposeSpace(layout, cultivation.GetBackpackDefinition(1), attachments);
            bool InLayout(BackpackCell cell) => layout.Cells.ContainsKey((cell.X + shift.X, cell.Y + shift.Y));
            BackpackPosition Shift(BackpackPosition p) => new(p.X + shift.X, p.Y + shift.Y);
            if (body.Any(cell => !InLayout(cell)))
                throw new InvalidOperationException("卡牌超出背包有效范围。本命物需要与原主包共边。");

            int occupied = body.Count;
            foreach (var other in Entries.Where(other => other != entry && other.Position.HasValue))
            {
                if (catalog.GetCard(other.CardDefineId) is not { } definition) continue;
                var cells = Cells(catalog, definition, other.Position!.Value, other.Rotation);
                occupied += cells.Count;
                if (cells.Any(body.Contains)) throw new InvalidOperationException($"卡牌位置与 {other.CardDefineId} 重叠。");
                if ((entry.IsVital || attached.HasValue) && cells.Any(cell => !InLayout(cell)))
                    throw new InvalidOperationException($"{other.CardDefineId} 会失去落点，请先移走这张卡。");
            }
            if (position.HasValue && entry.Position == null)
            {
                var sp = TemplateEditorValidator.ProjectStats(NpcFields, catalog, []).Sp;
                if (!sp.HasValue) throw new InvalidOperationException("SP 上限无法确定，请先修复属性配置。");
                if (occupied > sp.Value) throw new InvalidOperationException($"占格 {occupied} 超出 SP 上限 {sp.Value}。");
            }

            // 校验成功后一次写回，向上或左拼接时所有条目和原主包使用同一坐标偏移。
            foreach (var other in Entries.Where(other => other != entry && other.Position.HasValue))
                other.Position = Shift(other.Position!.Value);
            MainBackpackOrigin = BackpackCoordinates.ToPosition(layout.MainOrigin);
            entry.Position = position is { } placed ? Shift(placed) : null;
            entry.Rotation = direction;
            entry.IsVital = attached.HasValue;
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }
    private List<BackpackCell> Cells(TemplateCatalog catalog, CardDefine card, BackpackPosition position,
        BackpackRotation? rotation = null)
        => BackpackCoordinates.GetCells(position, BackpackCoordinates.RotateShape(card, catalog.GetShape, rotation ?? BackpackRotation.None, out _),
            BackpackCoordinates.ToCell(MainBackpackOrigin));
}
