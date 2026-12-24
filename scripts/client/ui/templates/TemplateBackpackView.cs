using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI.Templates;

/// <summary>模板编辑器只操作独立草稿。格子、卡牌显示与鼠标命中交给共用背包。</summary>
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
    private string? _previewKey, _movingEntry;
    private string _previewReason = "";
    private const int AuthoringGridSize = 5;
    private bool authoringShapes;
    private bool previewingMain;
    private CardDefine? authoredCard;
    private BackpackPosition? authoredPosition;
    private BackpackRotation authoredRotation;
    private TemplateValidationReport? layoutReport;
    private BackpackScanPreview? scan;
    private BackpackView surface = null!;
    private BackpackCell MainOrigin => _layout?.MainOrigin ?? default;
    private BackpackHexGrid Grid => surface.Grid;

    private BackpackHexGrid FitGrid()
    {
        // 可编辑的魂修盘面预留两圈，允许拖到主包以外再归一化。
        int pad = !_readOnly && _layout?.Path == PracticePath.Hun ? 2 : 0;
        var grid = BackpackHexGrid.Fit(new Rect2(24, 26, Size.X - 32, Size.Y - 56),
            DisplayWidth + 2 * pad, DisplayHeight + 2 * pad, MainOrigin.Y);
        return grid with { Start = grid.Start + new Vector2(grid.Width, grid.RowStep) * pad };
    }

    private int DisplayWidth => _layout?.Width ?? AuthoringGridSize;
    private int DisplayHeight => _layout?.Height ?? AuthoringGridSize;
    private Vector2 DantianCenter => Size / 2 - new Vector2(0, 12);
    private const float DantianRadius = 43;

    /// <summary>选中草稿中的一张卡。</summary>
    public event Action<string>? Selected;
    /// <summary>请求取下一个已放置条目。</summary>
    public event Action<string>? Removed;
    /// <summary>请求按新的锚点和朝向移动条目。</summary>
    public event Action<string, int, int, BackpackRotation>? MoveRequested;
    /// <summary>请求把卡库中的牌放入模板。</summary>
    public event Action<string, int, int, BackpackRotation>? AddRequested;

    internal event Action<string, BackpackPosition, BackpackRotation>? ShapeDropped;
    internal event Action? AuthoredCardSelected;
    internal event Action? AuthoredPreviewRemoved;
    internal event Action<string, bool>? MainRequested;

    /// <summary>模板点击选中条目，双向拖放仍由模板草稿处理。</summary>
    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(200, 160);
        ClipContents = true;
        surface = GetNode<BackpackView>("BoardSurface");
        _art = new ObserverArtCatalog();
        surface.Configure(_art, FitGrid);
        surface.EnableEditing(this);
        surface.CellHint = _ => EmptyCellHint();
        surface.EditorInput = EditInput;
        surface.OpenDetails = piece =>
        {
            _selected = surface.SelectedKey = piece.Key;
            Selected?.Invoke(piece.Key);
        };
        surface.DrawOverlay += DrawEditorOverlay;
        surface.MouseExited += ClearDragPreview;
    }

    /// <summary>切换模板或刷新草稿时，按条目身份和真实占格重新投影。</summary>
    public void Configure(TemplateCatalog catalog, TemplateDraft? draft, bool readOnly,
        string? selectedEntryId, IReadOnlyList<BackpackPosition>? problemCells = null)
    {
        _catalog = catalog; _draft = draft; _readOnly = readOnly; _selected = selectedEntryId;
        _layout = null;
        scan = null;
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
                if (_layout != null && draft.GetCultivation(catalog) is { } main)
                {
                    scan = new BackpackScanPreview(_layout, main, 1);
                    foreach (var entry in draft.Entries.Where(e => e.Position.HasValue))
                        if (_cards[entry.CardDefineId] is { } card && card.Keywords.Contains("Active"))
                            scan.AddActive(TemplateCardTile.NameOf(card), EntryCells(entry));
                }
            }
            catch (Exception exception) { _layout = null; _layoutError = exception.Message; }
        }
        PresentDraft();
    }

    private void PresentDraft()
    {
        surface.ClearHover();
        surface.SelectedKey = _selected;
        // 无主功法时只有形状制作工具需要临时画布，普通模板保留丹田落点。
        if (_layout == null)
        {
            BackpackCell[] empty = authoringShapes
                ? Enumerable.Range(0, DisplayWidth * DisplayHeight)
                    .Select(i => new BackpackCell(i % DisplayWidth, i / DisplayWidth)).ToArray()
                : [];
            surface.Present(empty, []);
            return;
        }

        var pieces = new List<BackpackPiece>();
        foreach (var entry in _draft!.Entries)
        {
            if (entry.Position is not { X: >= 1, Y: >= 1 }) continue;
            var cells = EntryCells(entry).Where(InsideGrid).ToArray();
            if (cells.Length == 0) continue;
            _cards.TryGetValue(entry.CardDefineId, out var card);
            var face = new BackpackFace(entry.CardDefineId, card == null ? entry.CardDefineId : TemplateCardTile.NameOf(card),
                (int)entry.Rotation, card?.ManaCost ?? [])
            {
                IsMain = entry.EntryId == _draft.MainEntryId, IsVital = entry.IsVital,
                IsEquipped = IsEquipped(entry), IsWound = card?.Keywords.Contains("Wound") == true
            };
            pieces.Add(new BackpackPiece(entry.EntryId, cells, face, () => Describe(entry, card))
                { LastCell = scan?.Last(cells) });
        }
        surface.Present(_layout.Cells.Values.ToArray(), pieces);
    }

    internal void SetAuthoringPreview(bool enabled, CardDefine? card, BackpackPosition? position, BackpackRotation rotation, TemplateValidationReport? report)
    {
        bool canvasChanged = authoringShapes != enabled;
        authoringShapes = enabled;
        authoredCard = card;
        authoredPosition = position;
        authoredRotation = rotation;
        layoutReport = report;
        if (canvasChanged && _layout == null) PresentDraft();
        surface.QueueRedraw();
    }

    /// <summary>拖动取消后释放未提交的模板预览。</summary>
    public override void _Process(double delta)
    {
        if (_previewKey != null && !GetViewport().GuiIsDragging()) ClearDragPreview();
    }

    private bool EditInput(InputEventMouse mouse)
    {
        bool authored = authoringShapes && IsAuthoredCell(mouse.Position);
        if (mouse is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            // 新卡盖住已有条目时先取下已装卡，保留预览位置。
            if (!_readOnly && EntryAt(mouse.Position) is { } installed) Removed?.Invoke(installed.EntryId);
            else if (authored) AuthoredPreviewRemoved?.Invoke();
            else return false;
            return true;
        }
        if (!authored) return false;
        surface.TooltipText = !_readOnly && EntryAt(mouse.Position) != null
            ? "左键编辑新卡 · 右键取下已装卡"
            : "左键编辑新卡 · 右键收起预览";
        if (mouse is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            AuthoredCardSelected?.Invoke();
        return true;
    }

    private CardTipData Describe(TemplateCardEntry entry, CardDefine? card)
    {
        if (card == null) return new CardTipData(entry.CardDefineId, "卡牌定义缺失", null);
        var body = BackpackCoordinates.RotateShape(card, _catalog!.GetShape, entry.Rotation, out _);
        var tip = CardTipData.Definition(card, _art?.Card(card.ID), _art, body,
            _catalog?.GetCultivation(card.ID), node => _catalog?.GetCard(node.RefId)?.DisplayName ?? node.RefId,
            points: entry.GongFaProgress) with
        {
            Rotation = entry.Rotation, IsMain = entry.EntryId == _draft!.MainEntryId, CurrentMode = scan?.Batches[0].Mode
        };
        if (tip.IsMain && _layout != null)
            tip = tip with { Layout = _layout.ToLevelDefinition(1, _draft.GetCultivation(_catalog!)), MainRow = MainOrigin.Y };
        if (scan?.Last(EntryCells(entry)) is { } last)
            tip = tip with { State = (tip.State + "\n" + scan!.Describe(last)).Trim() };
        if (entry.EquipDefineId is { } equipId && _catalog?.GetEquip(equipId) is { } equip)
            tip = tip with
            {
                Equipment = $"{(IsEquipped(entry) ? "装备中　" : "")}攻击 {equip.AttackBase}　防御 {equip.DefendBase}　速度 {equip.SpeedBase:g}"
            };
        return tip;
    }

    /// <summary>按实例和抓取格创建独立的模板拖放数据。</summary>
    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (authoringShapes || _readOnly || _draft == null) return default;
        var entry = EntryAt(atPosition);
        if (entry == null || entry.EntryId == _draft.MainEntryId || _catalog == null) return default;
        surface.ClearHover();
        if (!_cards.TryGetValue(entry.CardDefineId, out var card) || card == null ||
            card.Keywords.Contains("Fixed")) return default;
        var shape = card.GetShape(_catalog.GetShape, out var expansion);
        // 用投影保留的顺序还原抓取格，不能把错行坐标差当成形状轴差。
        var body = BackpackCoordinates.Rotate(shape, shape, entry.Rotation);
        int index = BackpackCoordinates.GetCells(entry.Position!.Value, body, MainOrigin).IndexOf(Grid.Hit(atPosition));
        if (index < 0) return default;
        return BackpackDragPreview.Start(surface, new() { ["kind"] = "entry", ["id"] = entry.EntryId },
            shape, expansion, entry.Rotation, body[index], Grid.Width);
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
            : _layout.MainCardCells.Contains(Grid.Hit(point));
        return hitsSlot && cardId != null && _catalog?.GetCultivation(cardId) != null;
    }

    private void ClearDragPreview()
    {
        _previewKey = null;
        _movingEntry = surface.MovingKey = null;
        previewingMain = false;
        _previewCells.Clear();
        expansionPreview.Clear();
        surface.QueueRedraw();
    }

    /// <summary>在草稿副本中计算当前落点的结果。</summary>
    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        if (!TryPayload(data, out string kind, out string id) || _catalog == null) return false;
        BackpackDragPreview.TrackTarget(data, surface, Grid.Width);
        if (kind == "shape")
        {
            if (!authoringShapes || !InsideGrid(Grid.Hit(atPosition)))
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
                _previewCells = Project(anchor, cells, cells);
                expansionPreview = Project(anchor, cells, expansion);
            }
            catch (InvalidOperationException) { return false; }
            _previewKey = shapeKey;
            _previewReason = ShapeConflict(_previewCells, _previewCells.Count);
            _previewValid = _previewReason.Length == 0;
            if (_previewValid) _previewReason = "新卡形状";
            surface.TooltipText = _previewReason;
            surface.QueueRedraw();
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
            _previewCells = _layout?.MainCardCells.ToList() ?? [];
            var mainCandidate = TemplateJson.Clone(_draft);
            _previewValid = mainCandidate.TryPlaceMainCard(_catalog, id, kind == "card", out _previewReason);
            if (_previewValid) _previewReason = "松手放入主功法";
            surface.TooltipText = _previewReason;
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
        _movingEntry = surface.MovingKey = kind == "entry" ? id : null;
        _previewValid = false;
        if (card != null)
        {
            try
            {
                var shape = BackpackCoordinates.RotateShape(card, _catalog.GetShape, direction, out _);
                _previewCells = Project(position, shape, shape);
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
        surface.TooltipText = _previewReason;
        surface.QueueRedraw();
        return true;
    }

    /// <summary>把确认后的放置请求交给模板编辑器。</summary>
    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (!TryPayload(data, out string kind, out string id)) return;
        if (kind == "shape")
        {
            if (!authoringShapes || !InsideGrid(Grid.Hit(atPosition))) return;
            ClearDragPreview();
            ShapeDropped?.Invoke(id, DropPosition(atPosition, data), BackpackDragPreview.RotationOf(data));
            surface.QueueRedraw();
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
        surface.QueueRedraw();
    }

    // 只画模板独有的轴标、未落地预览和冲突；格子与正式卡面由公共场景绘制。
    private void DrawEditorOverlay()
    {
        var font = GetThemeDefaultFont();
        if (_layout == null && !authoringShapes)
        {
            if (_draft != null) DrawDantian();
            else surface.DrawString(font, new Vector2(0, Size.Y / 2), "选择一个模板", HorizontalAlignment.Center, Size.X, 18, UiPalette.Get("text.muted"));
            return;
        }
        var grid = Grid;
        for (int x = 0; x < DisplayWidth; x++)
        {
            var first = grid.Center(new(x, 0));
            surface.DrawString(font, new Vector2(first.X - grid.Width / 2, first.Y - grid.Radius - 6), (x + 1).ToString(),
                HorizontalAlignment.Center, grid.Width, 14, UiPalette.Get("text.muted"));
        }
        for (int y = 0; y < DisplayHeight; y++)
        {
            surface.DrawString(font, new Vector2(grid.Start.X - 22, grid.Center(new(0, y)).Y + 5), (y + 1).ToString(),
                HorizontalAlignment.Center, 20, 14, UiPalette.Get("text.muted"));
        }
        if (scan != null)
        {
            var last = surface.Hovered?.LastCell;
            if (last == null && _draft?.Entries.Find(e => e.EntryId == _selected) is { } selected)
                last = scan.Last(EntryCells(selected));
            if (_previewCells.Count > 0) last = scan.Last(_previewCells);
            scan.Draw(surface, grid, default, last);
            string note = last is { } end ? $"{scan.Summary}　{scan.Describe(end).Split('\n')[0]}" : scan.Summary;
            surface.DrawString(font, new Vector2(0, Size.Y - 8), note,
                HorizontalAlignment.Center, Size.X, 14, UiPalette.Get("text.primary"));
        }
        foreach (var cell in _problems.Where(InsideGrid))
            SharedCardFace.Landing(surface, grid, cell, false, "冲突");
        foreach (var cell in expansionPreview)
            grid.Draw(surface, cell, _previewValid ? UiPalette.Get("template.valid") : UiPalette.Get("template.invalid"),
                _previewValid ? UiPalette.Get("status.accent") : UiPalette.Get("status.error"), 1.5f, 3);
        if (_previewCells.Count > 0) DrawLanding(_previewCells, _previewValid);
        if (authoringShapes && _previewCells.Count == 0 && authoredCard != null && authoredPosition is { } anchor
            && _catalog != null)
        {
            List<BackpackCell> cells;
            List<BackpackCell> expansion;
            try { cells = BackpackCoordinates.RotateShape(authoredCard, _catalog.GetShape, authoredRotation, out expansion); }
            catch (InvalidOperationException) { return; }
            var occupied = Project(anchor, cells, cells);
            string conflict = ShapeConflict(occupied, cells.Count);
            foreach (var cell in Project(anchor, cells, expansion))
                grid.Draw(surface, cell, UiPalette.Get("template.valid"), UiPalette.Get("status.accent"), 1.5f, 4);
            DrawLanding(occupied, conflict.Length == 0);
            string title = string.IsNullOrWhiteSpace(authoredCard.DisplayName) ? "新卡" : authoredCard.DisplayName;
            DrawPreviewCaption(occupied[0], conflict.Length == 0 ? title : $"{title} · {conflict}");
        }
        if (_previewCells.Count > 0) DrawPreviewCaption(_previewCells[0], _previewReason);
    }

    private void DrawLanding(IReadOnlyList<BackpackCell> cells, bool valid)
    {
        var grid = Grid;
        if (valid)
        {
            foreach (var cell in cells) SharedCardFace.Landing(surface, grid, cell, true);
            return;
        }
        // 判定仍来自原草稿校验；这里仅定位冲突，移动中不把自身当作遮挡物。
        var occupied = _draft?.Entries.Where(e => e.EntryId != _movingEntry).SelectMany(EntryCells).ToHashSet() ?? [];
        string Issue(BackpackCell c) => previewingMain ? "不可" : occupied.Contains(c) ? "重叠" :
            !InsideGrid(c) ? "越界" : _layout != null && !_layout.Cells.ContainsKey((c.X, c.Y)) ? "无效" : "";
        bool localized = cells.Any(c => Issue(c).Length != 0);
        foreach (var cell in cells) SharedCardFace.Landing(surface, grid, cell, false, localized ? Issue(cell) : "冲突");
    }

    private void DrawDantian()
    {
        var ink = UiPalette.Get("text.umber");
        string state = !previewingMain ? "slot" : _previewValid ? "slot_valid" : "slot_invalid";
        var size = Vector2.One * DantianRadius * 2;
        surface.DrawStyleBox(GameBootstrap.Assets.UiStyle(state), new Rect2(DantianCenter - size / 2, size));
        var font = GetThemeDefaultFont();
        surface.DrawString(font, new Vector2(0, DantianCenter.Y + 7), "丹田", HorizontalAlignment.Center, Size.X, 21, ink);
        string hint = previewingMain ? _previewReason : _layoutError.Length > 0 ? _layoutError : EmptyCellHint();
        surface.DrawString(font, new Vector2(10, DantianCenter.Y + DantianRadius + 25), hint,
            HorizontalAlignment.Center, Math.Max(1, Size.X - 20), 15, ink);
    }

    private void DrawPreviewCaption(BackpackCell cell, string caption)
    {
        var rect = CellRect(cell);
        var font = GetThemeDefaultFont();
        float labelWidth = Math.Min(font.GetStringSize(caption, fontSize: UiPalette.FontSize("small")).X + 16, Size.X - 4);
        float y = rect.End.Y + 28 < Size.Y - 22 ? rect.End.Y + 5 : rect.Position.Y - 28;
        var at = new Vector2(Mathf.Clamp(rect.GetCenter().X - labelWidth / 2, 2, Size.X - labelWidth - 2),
            Mathf.Clamp(y, 2, Size.Y - 26));
        surface.DrawStyleBox(GameBootstrap.Assets.UiStyle("duration"), new Rect2(at, new Vector2(labelWidth, 23)));
        surface.DrawString(font, at + new Vector2(4, 17), caption, HorizontalAlignment.Center, labelWidth - 8, UiPalette.FontSize("small"), UiPalette.Get("text.onSurface"));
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

    private bool IsEquipped(TemplateCardEntry entry) => _layout != null && entry.EquipDefineId != null &&
        (_layout.Path == PracticePath.None || _layout.Path == PracticePath.Wu && EntryCells(entry).Any(_layout.EquipmentCells.Contains));

    private IEnumerable<BackpackCell> EntryCells(TemplateCardEntry entry)
    {
        if (entry.Position is not { X: >= 1, Y: >= 1 } position) return Array.Empty<BackpackCell>();
        _cards.TryGetValue(entry.CardDefineId, out var card);
        try
        {
            var shape = card != null && _catalog != null ? BackpackCoordinates.RotateShape(card, _catalog.GetShape, entry.Rotation, out _) : [new(0, 0)];
            return BackpackCoordinates.GetCells(position, shape, MainOrigin);
        }
        catch { return new[] { new BackpackCell(position.X - 1, position.Y - 1) }; }
    }
    private TemplateCardEntry? EntryAt(Vector2 point)
    {
        if (_draft == null || _layout == null) return null;
        var cell = Grid.Hit(point);
        if (!_layout.Cells.ContainsKey((cell.X, cell.Y))) return null;
        return surface.Find(cell) is { } piece ? _draft.Entries.Find(entry => entry.EntryId == piece.Key) : null;
    }

    private bool IsAuthoredCell(Vector2 point)
    {
        if (authoredCard == null || authoredPosition is not { } anchor || _catalog == null) return false;
        var cells = BackpackCoordinates.RotateShape(authoredCard, _catalog.GetShape, authoredRotation, out _);
        return Project(anchor, cells, cells).Contains(Grid.Hit(point));
    }

    private bool InsideGrid(BackpackCell c) => c.X >= 0 && c.Y >= 0 && c.X < DisplayWidth && c.Y < DisplayHeight;

    private Rect2 CellRect(BackpackCell cell) => Grid.Box(cell);

    internal Vector2 GetCellCenter(BackpackPosition position) => Grid.Center(BackpackCoordinates.ToCell(position));

    private List<BackpackCell> Project(BackpackPosition anchor, IReadOnlyList<BackpackCell> body, IEnumerable<BackpackCell> cells) =>
        BackpackCoordinates.GetCells(new(anchor.X - 1, anchor.Y - 1), body, cells, MainOrigin);

    private BackpackPosition DropPosition(Vector2 point, Variant data)
    {
        var payload = data.AsGodotDictionary();
        var drag = (BackpackDragPreview)payload["preview"].AsGodotObject();
        return BackpackDragPreview.GrabAnchor(Grid.Hit(point), drag.Body, MainOrigin, data);
    }

    private static bool TryPayload(Variant data, out string kind, out string id)
    {
        kind = id = "";
        if (data.VariantType != Variant.Type.Dictionary) return false;
        var dictionary = data.AsGodotDictionary();
        if (!dictionary.TryGetValue("kind", out var k) || !dictionary.TryGetValue("id", out var v)) return false;
        kind = k.AsString(); id = v.AsString();
        return (kind is "card" or "entry" or "shape") && !string.IsNullOrWhiteSpace(id) &&
            dictionary.ContainsKey("preview") && dictionary.ContainsKey("grab");
    }
}
