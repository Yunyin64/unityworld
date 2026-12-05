using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI.Templates;

/// <summary>Definition-backed backpack editor. Drag previews run operations on a detached draft; commits are events.</summary>
public partial class TemplateBackpackView : Control
{
    private TemplateCatalog? _catalog;
    private TemplateDraft? _draft;
    private NpcBackpackData? _layout;
    private List<BackpackCell> expansionPreview = new();
    private HashSet<BackpackCell> _problems = new();
    private readonly Dictionary<string, CardDefine?> _cards = new(StringComparer.Ordinal);
    private ObserverArtCatalog? _art;
    private bool _readOnly;
    private string? _selected;
    private List<BackpackCell> _previewCells = new();
    private bool _previewValid;
    private string _layoutError = "";
    private string? _previewKey;
    private string _previewReason = "";
    private const int AuthoringGridSize = 5;
    private bool authoringShapes;
    private bool previewingMain;
    private CardDefine? authoredCard;
    private BackpackPosition? authoredPosition;
    private BackpackRotation authoredRotation;
    private TemplateValidationReport? layoutReport;

    private int DisplayWidth => _layout?.Width ?? AuthoringGridSize;
    private int DisplayHeight => _layout?.Height ?? AuthoringGridSize;
    private Vector2 DantianCenter => Size / 2 - new Vector2(0, 12);
    private const float DantianRadius = 43;

    public event Action<string>? Selected;
    public event Action<string>? Removed;
    public event Action<string, int, int, BackpackRotation>? MoveRequested;
    public event Action<string, int, int, BackpackRotation>? AddRequested;

    internal event Action<string, BackpackPosition, BackpackRotation>? ShapeDropped;
    internal event Action? AuthoredCardSelected;
    internal event Action? AuthoredPreviewRemoved;
    internal event Action<string, bool>? MainRequested;

    public override void _Ready() => MouseExited += () => DetailTips.Hide(this);
    public override void _ExitTree() => DetailTips.Hide(this);

    public TemplateBackpackView()
    {
        CustomMinimumSize = new Vector2(200, 160);
        Resized += QueueRedraw;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        MouseExited += ClearDragPreview;
    }

    public void Configure(TemplateCatalog catalog, TemplateDraft? draft, bool readOnly,
        string? selectedEntryId, IReadOnlyList<BackpackPosition>? problemCells = null)
    {
        _catalog = catalog; _draft = draft; _readOnly = readOnly; _selected = selectedEntryId;
        _art ??= new ObserverArtCatalog();
        _layout = null;
        _cards.Clear();
        ClearDragPreview();
        _layoutError = "";
        _problems = (problemCells ?? Array.Empty<BackpackPosition>()).Where(p => p.X > 0 && p.Y > 0)
            .Select(BackpackCoordinates.ToCell).ToHashSet();
        if (draft != null)
        {
            foreach (var entry in draft.Entries) _cards.TryAdd(entry.CardDefineId, catalog.GetCard(entry.CardDefineId));
            try
            {
                _layout = draft.GetLayout(catalog);
            }
            catch (Exception exception) { _layout = null; _layoutError = exception.Message; }
        }
        // 编辑状态可能刷新卡牌实例；下次悬停按当前草稿解析，而非复用上一个实例。
        DetailTips.Hide(this);
        TooltipText = EmptyCellHint();
        QueueRedraw();
    }

    internal void SetAuthoringPreview(bool enabled, CardDefine? card, BackpackPosition? position, BackpackRotation rotation, TemplateValidationReport? report)
    {
        authoringShapes = enabled;
        authoredCard = card;
        authoredPosition = position;
        authoredRotation = rotation;
        layoutReport = report;
        TooltipText = EmptyCellHint();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_previewKey != null && !GetViewport().GuiIsDragging()) ClearDragPreview();
    }

    public override void _GuiInput(InputEvent @event)
    {
        bool dragging = GetViewport().GuiIsDragging();
        bool overAuthoredCard = authoringShapes && !dragging
            && @event is InputEventMouse mouseEvent && IsAuthoredCell(mouseEvent.Position);
        if (!dragging && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } rightClick)
        {
            var installed = EntryAt(rightClick.Position);
            // 预览叠住已装卡时，先取下已装卡，方便直接腾出预览位置。
            if (installed != null && (!_readOnly || authoringShapes && !overAuthoredCard))
                Removed?.Invoke(installed.EntryId);
            else if (overAuthoredCard)
                AuthoredPreviewRemoved?.Invoke();
            else return;
            AcceptEvent();
            return;
        }
        if (overAuthoredCard && @event is InputEventMouse previewMouse)
        {
            DetailTips.Hide(this);
            TooltipText = !_readOnly && EntryAt(previewMouse.Position) != null
                ? "左键编辑新卡 · 右键取下已装卡"
                : "左键编辑新卡 · 右键收起预览";
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                AuthoredCardSelected?.Invoke();
                AcceptEvent();
            }
            return;
        }
        if (_draft == null) return;
        if (@event is InputEventMouseMotion motion)
        {
            var entry = EntryAt(motion.Position);
            if (entry == null || dragging)
            {
                DetailTips.Hide(this);
                if (!dragging) TooltipText = EmptyCellHint();
                return;
            }
            _cards.TryGetValue(entry.CardDefineId, out var card);
            TooltipText = card == null ? $"卡牌定义缺失：{entry.CardDefineId}" : "";
            if (card == null)
                DetailTips.ShowCard(this, entry.EntryId, entry.CardDefineId, "卡牌定义缺失");
            else
            {
                var tip = CardTipData.Definition(card, _art?.Card(card.ID), _art, EntryCells(entry).ToArray(),
                    _catalog?.GetCultivation(card.ID), node => _catalog?.GetCard(node.RefId)?.DisplayName ?? node.RefId,
                    points: entry.GongFaProgress);
                if (entry.EquipDefineId is { } equipId && _catalog?.GetEquip(equipId) is { } equip)
                    tip = tip with
                    {
                        Equipment = $"{(IsEquipped(entry) ? "装备中　" : "")}攻击 {equip.AttackBase}　防御 {equip.DefendBase}　速度 {equip.SpeedBase:g}"
                    };
                DetailTips.ShowCard(this, entry.EntryId, tip);
            }
        }
        if (@event is not InputEventMouseButton { Pressed: true } mouse) return;
        var hit = EntryAt(mouse.Position);
        if (hit == null) return;
        if (mouse.ButtonIndex == MouseButton.Left)
        { _selected = hit.EntryId; Selected?.Invoke(hit.EntryId); QueueRedraw(); AcceptEvent(); }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (authoringShapes || _readOnly || _draft == null) return default;
        var entry = EntryAt(atPosition);
        if (entry == null || entry.EntryId == _draft.MainEntryId || _catalog == null) return default;
        DetailTips.Hide(this);
        if (!_cards.TryGetValue(entry.CardDefineId, out var card) || card == null ||
            card.Keywords.Contains("Fixed")) return default;
        var shape = card.GetShape(_catalog.GetShape, out var expansion);
        var position = PublicPosition(atPosition);
        var anchor = entry.Position!.Value;
        return BackpackDragPreview.Start(this, new() { ["kind"] = "entry", ["id"] = entry.EntryId },
            shape, expansion, entry.Rotation,
            new BackpackCell(position.X - anchor.X, position.Y - anchor.Y));
    }

    private string EmptyCellHint() => authoringShapes ? "拖入形状预览新卡" : _readOnly
        ? "项目模板只读；复制到我的模板后可拖放编辑。"
        : _layout == null ? "从卡牌库拖一门功法到丹田" : "拖入或移动卡牌 · 拖动中右键旋转";

    private string? DropCardId(string kind, string id) =>
        kind == "card" ? id : _draft?.Entries.FirstOrDefault(entry => entry.EntryId == id)?.CardDefineId;

    private bool TargetsDantian(Vector2 point, string? cardId)
    {
        bool hitsSlot = _layout == null
            ? point.DistanceTo(DantianCenter) <= DantianRadius
            : GridRect().HasPoint(point) && _layout.MainCardCells.Contains(BackpackCoordinates.ToCell(PublicPosition(point)));
        return hitsSlot && cardId != null && _catalog?.GetCultivation(cardId) != null;
    }

    private void ClearDragPreview()
    {
        _previewKey = null;
        previewingMain = false;
        _previewCells.Clear();
        expansionPreview.Clear();
        QueueRedraw();
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (!TryPayload(data, out string kind, out string id) || _catalog == null) return false;
        BackpackDragPreview.TrackTarget(data, this);
        if (kind == "shape")
        {
            if (!authoringShapes || !GridRect().HasPoint(atPosition))
            {
                ClearDragPreview();
                return false;
            }
            var anchor = DropPosition(atPosition, data);
            var rotation = BackpackDragPreview.RotationOf(data);
            string shapeKey = $"shape/{id}/{anchor.X}/{anchor.Y}/{rotation}";
            if (_previewKey == shapeKey) return true;
            var definition = new CardDefine { ID = id, SizeShape = id };
            try
            {
                var cells = BackpackCoordinates.RotateShape(definition, _catalog.GetShape, rotation, out var expansion);
                _previewCells = OffsetCells(anchor, cells);
                expansionPreview = OffsetCells(anchor, expansion);
            }
            catch (InvalidOperationException) { return false; }
            _previewKey = shapeKey;
            _previewReason = ShapeConflict(_previewCells, _previewCells.Count);
            _previewValid = _previewReason.Length == 0;
            if (_previewValid) _previewReason = "新卡形状";
            TooltipText = _previewReason;
            QueueRedraw();
            return true;
        }
        if (authoringShapes || _readOnly || _draft == null) return false;
        string? cardId = DropCardId(kind, id);
        if (TargetsDantian(atPosition, cardId))
        {
            string mainKey = $"main/{kind}/{id}";
            if (_previewKey == mainKey) return true;
            ClearDragPreview();
            _previewKey = mainKey;
            previewingMain = true;
            _previewCells = _layout?.MainCardCells ?? [];
            var mainCandidate = TemplateJson.Clone(_draft);
            _previewValid = mainCandidate.TryPlaceMainCard(_catalog, id, kind == "card", out _previewReason);
            if (_previewValid) _previewReason = "松手放入主功法";
            TooltipText = _previewReason;
            return true;
        }
        if (_layout == null)
        {
            ClearDragPreview();
            return false;
        }
        var position = DropPosition(atPosition, data);
        var card = cardId == null ? null : _catalog.GetCard(cardId);
        var direction = BackpackDragPreview.RotationOf(data,
            (kind == "entry" ? _draft.Entries.Find(entry => entry.EntryId == id)?.Rotation : null) ?? BackpackRotation.None);
        string key = $"{kind}/{id}/{position.X}/{position.Y}/{direction}";
        if (_previewKey == key) return true;
        ClearDragPreview();
        _previewKey = key;
        _previewValid = false;
        if (card != null)
        {
            try
            {
                var shape = BackpackCoordinates.RotateShape(card, _catalog.GetShape, direction, out _);
                _previewCells = OffsetCells(position, shape);
                expansionPreview = _draft.PreviewVital(_catalog, card, position, direction)?.Expansion ?? [];
            }
            catch (InvalidOperationException exception) { _previewReason = exception.Message; }
        }
        var candidate = TemplateJson.Clone(_draft);
        _previewValid = kind == "card"
            ? candidate.TryAddCard(_catalog, id, position, out _previewReason, direction)
            : candidate.TryMoveCard(_catalog, id, position, out _previewReason, direction);
        if (_previewValid)
        {
            var space = candidate.GetLayout(_catalog);
            var placed = kind == "card" ? candidate.Entries.Last() : candidate.Entries.Find(entry => entry.EntryId == id)!;
            _previewReason = placed.IsVital ? $"本命物 · {space?.Cells.Count} 个有效格"
                : _layout.Path == PracticePath.Wu && placed.EquipDefineId != null && _previewCells.Any(_layout.EquipmentCells.Contains)
                ? "放置后装备" : "可放置";
        }
        TooltipText = _previewReason;
        QueueRedraw();
        return true;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (!TryPayload(data, out string kind, out string id)) return;
        if (kind == "shape")
        {
            if (!authoringShapes || !GridRect().HasPoint(atPosition)) return;
            ClearDragPreview();
            ShapeDropped?.Invoke(id, DropPosition(atPosition, data), BackpackDragPreview.RotationOf(data));
            QueueRedraw();
            return;
        }
        if (authoringShapes || _readOnly || _draft == null) return;
        bool main = TargetsDantian(atPosition, DropCardId(kind, id));
        ClearDragPreview();
        if (main)
        {
            MainRequested?.Invoke(id, kind == "card");
            return;
        }
        if (_layout == null) return;
        var position = DropPosition(atPosition, data);
        var rotation = BackpackDragPreview.RotationOf(data,
            (kind == "entry" ? _draft.Entries.Find(entry => entry.EntryId == id)?.Rotation : null) ?? BackpackRotation.None);
        if (kind == "card") AddRequested?.Invoke(id, position.X, position.Y, rotation);
        else MoveRequested?.Invoke(id, position.X, position.Y, rotation);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        if (_layout == null && !authoringShapes)
        {
            if (_draft != null) DrawDantian();
            else DrawString(font, new Vector2(0, Size.Y / 2), "选择一个模板", HorizontalAlignment.Center, Size.X, 18, new Color("696348"));
            return;
        }
        var grid = GridRect(); float cellSize = grid.Size.X / DisplayWidth;
        for (int x = 0; x < DisplayWidth; x++)
            DrawString(font, new Vector2(grid.Position.X + x * cellSize, grid.Position.Y - 7), (x + 1).ToString(), HorizontalAlignment.Center, cellSize, 14, new Color("5C543A"));
        for (int y = 0; y < DisplayHeight; y++)
            DrawString(font, new Vector2(grid.Position.X - 22, grid.Position.Y + y * cellSize + cellSize / 2 + 5), (y + 1).ToString(), HorizontalAlignment.Center, 20, 14, new Color("5C543A"));
        for (int y = 0; y < DisplayHeight; y++)
        for (int x = 0; x < DisplayWidth; x++)
        {
            var cell = new BackpackCell(x, y); var rect = CellRect(cell).Grow(-2);
            var tile = default(BackpackCell);
            bool valid = _layout == null || _layout.Cells.TryGetValue((x, y), out tile);
            DrawRect(rect, tile.IsExpansionCell ? new Color("D7E8DA") : tile.IsEquipCell ? new Color("E9D5A4") :
                valid ? new Color("D1C7A6D0") : new Color("6D706180"));
            DrawRect(rect, tile.IsExpansionCell ? new Color("548A7D") : new Color("8A7F5D"), false, tile.IsEquipCell ? 2 : 1);
            if (!valid) DrawLine(rect.Position, rect.End, new Color("66664F"), 1);
        }
        if (_draft != null)
            foreach (var entry in _draft.Entries.Where(e => e.Position != null)) DrawEntry(entry);
        foreach (var cell in _problems.Where(c => c.X >= 0 && c.Y >= 0 && c.X < DisplayWidth && c.Y < DisplayHeight))
        {
            var rect = CellRect(cell).Grow(-2);
            DrawRect(rect, new Color("C45D4340")); DrawRect(rect, new Color("A64136"), false, 2);
        }
        foreach (var cell in expansionPreview)
        {
            var rect = CellRect(cell).Grow(-3);
            DrawRect(rect, new Color(_previewValid ? "71B7A850" : "CB756450"));
            DrawRect(rect, new Color(_previewValid ? "438A7C" : "AB473E"), false, 1.5f);
        }
        foreach (var cell in _previewCells)
        {
            var rect = CellRect(cell).Grow(-1);
            DrawRect(rect, new Color(_previewValid ? "75B58B70" : "CB756470"));
            DrawRect(rect, new Color(_previewValid ? "3F8B5A" : "AB473E"), false, 2);
        }
        if (authoringShapes && _previewCells.Count == 0 && authoredCard != null && authoredPosition is { } anchor
            && _catalog != null)
        {
            List<BackpackCell> cells;
            List<BackpackCell> expansion;
            try { cells = BackpackCoordinates.RotateShape(authoredCard, _catalog.GetShape, authoredRotation, out expansion); }
            catch (InvalidOperationException) { return; }
            var occupied = OffsetCells(anchor, cells);
            string conflict = ShapeConflict(occupied, cells.Count);
            foreach (var cell in OffsetCells(anchor, expansion))
            {
                var rect = CellRect(cell).Grow(-4);
                DrawRect(rect, new Color("71B7A850"));
                DrawRect(rect, new Color("438A7C"), false, 1.5f);
            }
            foreach (var cell in occupied)
            {
                var rect = CellRect(cell).Grow(-2);
                DrawRect(rect, new Color(conflict.Length == 0 ? "487E67B0" : "AA554CB0"));
                DrawRect(rect, new Color(conflict.Length == 0 ? "D0E2AC" : "FFE0A8"), false, 2);
            }
            string title = string.IsNullOrWhiteSpace(authoredCard.DisplayName) ? "新卡" : authoredCard.DisplayName;
            DrawPreviewCaption(occupied[0], conflict.Length == 0 ? title : $"{title} · {conflict}");
        }
        if (_previewCells.Count > 0) DrawPreviewCaption(_previewCells[0], _previewReason);
    }

    private void DrawDantian()
    {
        var ink = new Color("665436");
        var outline = new Color(previewingMain ? (_previewValid ? "4D805F" : "A64136") : "A88A58");
        DrawCircle(DantianCenter, DantianRadius, new Color(previewingMain && _previewValid ? "DDE9D1" : "E7DABB"));
        DrawArc(DantianCenter, DantianRadius, 0, Mathf.Tau, 48, outline, 2, true);
        DrawArc(DantianCenter, DantianRadius - 5, 0, Mathf.Tau, 48, outline, 1, true);
        var font = GetThemeDefaultFont();
        DrawString(font, new Vector2(0, DantianCenter.Y + 7), "丹田", HorizontalAlignment.Center, Size.X, 21, ink);
        string hint = previewingMain ? _previewReason : _layoutError.Length > 0 ? _layoutError : EmptyCellHint();
        DrawString(font, new Vector2(10, DantianCenter.Y + DantianRadius + 25), hint,
            HorizontalAlignment.Center, Math.Max(1, Size.X - 20), 15, ink);
    }

    private void DrawPreviewCaption(BackpackCell cell, string caption)
    {
        var rect = CellRect(cell);
        float labelWidth = Math.Min(240, Size.X - 4);
        var at = new Vector2(Mathf.Clamp(rect.Position.X, 2, Size.X - labelWidth - 2),
            Mathf.Clamp(rect.End.Y + 16, 16, Size.Y - 4));
        var font = GetThemeDefaultFont();
        DrawStringOutline(font, at, caption, HorizontalAlignment.Center, labelWidth, 13, 4, new Color("34463F"));
        DrawString(font, at, caption, HorizontalAlignment.Center, labelWidth, 13, new Color("FFF5DE"));
    }

    private string ShapeConflict(IReadOnlyList<BackpackCell> cells, int size)
    {
        if (cells.Any(cell => cell.X < 0 || cell.Y < 0 || cell.X >= DisplayWidth || cell.Y >= DisplayHeight))
            return "形状超出背包";
        if (_layout == null) return "";
        if (cells.Any(cell => _layout.Cells.TryGetValue((cell.X, cell.Y), out var tile) && tile.IsMainCard))
            return "占用主功法固定格";
        if (cells.Any(cell => !_layout.Cells.ContainsKey((cell.X, cell.Y)))) return "覆盖无效格";
        if (_draft != null && _draft.Entries.SelectMany(EntryCells).Any(cells.Contains)) return "与已装配卡重叠";
        return layoutReport?.SpMax is { } capacity && layoutReport.OccupiedSp + size > capacity ? "SP 不足" : "";
    }

    private void DrawEntry(TemplateCardEntry entry)
    {
        if (entry.Position is not { X: >= 1, Y: >= 1 } position || _layout == null || _draft == null) return;
        _cards.TryGetValue(entry.CardDefineId, out var card);
        var cells = EntryCells(entry).Where(c => c.X >= 0 && c.Y >= 0 && c.X < _layout.Width && c.Y < _layout.Height).ToArray();
        if (cells.Length == 0) return;
        var regions = cells.Select(c => CellRect(c).Grow(-2)).ToArray();
        var bounds = regions.Aggregate((a, b) => a.Merge(b));
        string? element = card?.ManaCost.Keys.FirstOrDefault();
        Color color = element == null ? new Color("85816B") : ObserverArtCatalog.ElementColor(element).Lerp(new Color("4F5E5C"), 0.68f);
        foreach (var rect in regions) DrawRect(rect, color);
        // 矩形卡可以一块画完，带缺角的卡只绘制真实占格。
        bool rectangle = cells.Length == (cells.Max(c => c.X) - cells.Min(c => c.X) + 1) * (cells.Max(c => c.Y) - cells.Min(c => c.Y) + 1);
        if (rectangle) DrawRect(bounds, color);
        var texture = card == null ? null : _art?.Card(card.ID);
        string name = card == null ? entry.CardDefineId : TemplateCardTile.NameOf(card);
        if (texture != null)
        {
            var rotation = entry.Rotation;
            var artArea = new Rect2(bounds.Position + new Vector2(5, 18), new Vector2(Math.Max(1, bounds.Size.X - 10), Math.Max(1, bounds.Size.Y - 23)));
            if (rectangle) TemplateEditorSkin.DrawFit(this, texture, artArea, _art!.CardTranspose(card!.ID), rotation: rotation);
            else
            {
                // Never paint over holes in custom test shapes; use the largest occupied cell for its icon.
                var rect = regions[0];
                TemplateEditorSkin.DrawFit(this, texture, new Rect2(rect.Position + new Vector2(3, 17), new Vector2(Math.Max(1, rect.Size.X - 6), Math.Max(1, rect.Size.Y - 20))), _art!.CardTranspose(card!.ID), rotation: rotation);
            }
        }
        bool main = entry.EntryId == _draft.MainEntryId;
        var labelArea = rectangle ? bounds : regions[0];
        int fontSize = texture == null ? 16 : 13;
        int maxChars = Math.Max(2, (int)(labelArea.Size.X / fontSize));
        var font = GetThemeDefaultFont();
        var at = labelArea.Position + new Vector2(3, texture == null ? labelArea.Size.Y / 2 + 5 : 15);
        DrawString(font, at, TemplateCardTile.ShortName(name, maxChars), HorizontalAlignment.Center, Math.Max(1, labelArea.Size.X - 6), fontSize, new Color("FFF2D3"));
        bool equipped = IsEquipped(entry);
        Color outline = entry.IsVital ? new Color("8AC9B7") : equipped ? new Color("F4CC72") :
            entry.EntryId == _selected ? new Color("F0CB6B") : main ? new Color("D0B364") : new Color("A89A70");
        float width = entry.IsVital || equipped || entry.EntryId == _selected || main ? 2 : 1;
        if (rectangle)
        {
            DrawRect(bounds, outline, false, width);
            if (equipped) DrawRect(bounds.Grow(-3), outline, false, 1);
        }
        else foreach (var rect in regions) DrawRect(rect, outline, false, width);
        if (main) DrawString(font, labelArea.Position + new Vector2(2, labelArea.Size.Y - 3), "主", HorizontalAlignment.Right, labelArea.Size.X - 5, 12, new Color("FFE5A3"));
    }

    private bool IsEquipped(TemplateCardEntry entry) => _layout != null && entry.EquipDefineId != null &&
        (_layout.Path == PracticePath.None || _layout.Path == PracticePath.Wu && EntryCells(entry).Any(_layout.EquipmentCells.Contains));

    private IEnumerable<BackpackCell> EntryCells(TemplateCardEntry entry)
    {
        if (entry.Position is not { X: >= 1, Y: >= 1 } position) return Array.Empty<BackpackCell>();
        _cards.TryGetValue(entry.CardDefineId, out var card);
        try
        {
            var shape = card != null && _catalog != null ? BackpackCoordinates.RotateShape(card, _catalog.GetShape, entry.Rotation, out _) : [new(0, 0)];
            return BackpackCoordinates.GetCells(position, shape);
        }
        catch { return new[] { new BackpackCell(position.X - 1, position.Y - 1) }; }
    }
    private TemplateCardEntry? EntryAt(Vector2 point)
    {
        if (_draft == null || _layout == null || !GridRect().HasPoint(point)) return null;
        var position = PublicPosition(point);
        var cell = new BackpackCell(position.X - 1, position.Y - 1);
        return _draft.Entries.LastOrDefault(e => EntryCells(e).Contains(cell));
    }

    private bool IsAuthoredCell(Vector2 point)
    {
        if (authoredCard == null || authoredPosition is not { } anchor || !GridRect().HasPoint(point)) return false;
        if (_catalog == null) return false;
        var cells = BackpackCoordinates.RotateShape(authoredCard, _catalog.GetShape, authoredRotation, out _);
        return OffsetCells(anchor, cells)
            .Contains(BackpackCoordinates.ToCell(PublicPosition(point)));
    }

    private Rect2 GridRect()
    {
        // 魂修编辑时预留一圈空白，允许把卡拖到主包左上或右下，再按新外接框归一化。
        int padding = !_readOnly && _layout?.Path == PracticePath.Hun ? 4 : 0;
        float step = Math.Max(1, Math.Min((Size.X - 36) / (DisplayWidth + padding), (Size.Y - 32) / (DisplayHeight + padding)));
        var extent = new Vector2(step * DisplayWidth, step * DisplayHeight);
        return new(new Vector2((Size.X - extent.X) / 2 + 8, (Size.Y - extent.Y) / 2 + 6), extent);
    }
    private Rect2 CellRect(BackpackCell cell)
    {
        var grid = GridRect(); float step = grid.Size.X / DisplayWidth;
        return new(grid.Position + new Vector2(cell.X * step, cell.Y * step), new Vector2(step, step));
    }
    internal Vector2 GetCellCenter(BackpackPosition position) => CellRect(BackpackCoordinates.ToCell(position)).GetCenter();

    private BackpackPosition PublicPosition(Vector2 point)
    {
        var grid = GridRect(); float step = grid.Size.X / DisplayWidth;
        return new((int)Math.Floor((point.X - grid.Position.X) / step) + 1, (int)Math.Floor((point.Y - grid.Position.Y) / step) + 1);
    }
    private static List<BackpackCell> OffsetCells(BackpackPosition anchor, IEnumerable<BackpackCell> cells) =>
        cells.Select(cell => new BackpackCell(anchor.X - 1 + cell.X, anchor.Y - 1 + cell.Y)).ToList();

    private BackpackPosition DropPosition(Vector2 point, Variant data)
    {
        var at = PublicPosition(point);
        var payload = data.AsGodotDictionary();
        return payload.TryGetValue("grab", out var value) && value.VariantType == Variant.Type.Vector2I
            ? new(at.X - value.AsVector2I().X, at.Y - value.AsVector2I().Y) : at;
    }

    private static bool TryPayload(Variant data, out string kind, out string id)
    {
        kind = id = "";
        if (data.VariantType != Variant.Type.Dictionary) return false;
        var dictionary = data.AsGodotDictionary();
        if (!dictionary.TryGetValue("kind", out var k) || !dictionary.TryGetValue("id", out var v)) return false;
        kind = k.AsString(); id = v.AsString();
        return (kind is "card" or "entry" or "shape") && !string.IsNullOrWhiteSpace(id);
    }
}
