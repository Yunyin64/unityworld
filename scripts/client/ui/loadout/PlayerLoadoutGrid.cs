using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>两侧卡栏与中央格盘使用相同的形状、命中和拖放逻辑。</summary>
public partial class PlayerLoadoutGrid : Control
{
    private static readonly Color Paper = new("#eee8d9");
    private static readonly Color ShelfLines = new("#cbc3ae");
    private static readonly Color Jade = new("#3f7062");
    private static readonly Color Gold = new("#916641");
    private static readonly Color Brass = new("#805c2e");
    private static readonly Color Soul = new("#39766d");
    private static readonly Texture2D Portrait = GD.Load<Texture2D>("res://assets/art/ui/loadout/cultivator.png");
    private static Bitmap? portraitMask;

    private PlayerCardLoadout owner = null!;
    private string zone = "";
    private PlayerLoadoutView? layout;
    private readonly Dictionary<Vector2I, PlayerLoadoutCardView> occupied = new();
    private readonly List<(PlayerLoadoutCardView Card, Vector2I Anchor)> placements = new();
    private HashSet<Vector2I> field = new();
    private int columns = PlayerCardLoadout.ShelfWidth;
    private PlayerLoadoutCardView? pressed;
    private int? dragSource, previewCard;
    private int? revealedCard;
    private bool needsEdge;
    private Vector2I? hoverCell;
    private Vector2I[] preview = [];
    private bool previewValid;
    private Vector2I[] expansionPreview = [];
    private bool expansionAttached;

    internal int Rows { get; private set; } = 6;
    private bool IsBoard => zone == "board";
    private Rect2 boardBounds = new(Vector2.Zero, BackpackHexGrid.Extent(8, 8));
    private const float NotesHeight = 62;
    internal float FitCellWidth(Vector2 span) => Math.Max(1, Math.Min(BoardSize.X / span.X, BoardSize.Y / span.Y));
    private float DefaultCellWidth => FitCellWidth(boardBounds.Size);
    private float zoom = 1;
    private Vector2 contentSpan;
    private Vector2 BoardSize => new(Size.X, Math.Max(0, Size.Y - NotesHeight));
    // 以真实轮廓限制倍率，给边缘落点留出余量，不把逻辑盘的空白算进去。
    private float MaxZoom => Mathf.Clamp(Math.Min(BoardSize.X / (contentSpan.X + .6f),
        BoardSize.Y / (contentSpan.Y + .6f)) / DefaultCellWidth, 1, 1.6f);
    private float Unit => IsBoard ? DefaultCellWidth * zoom :
        Math.Min(owner.ShelfCellWidth, Math.Max(1, Size.X / Extent.X));
    private Control? surface;
    private Control CanvasTarget => surface ?? this;
    private Vector2 Extent => BackpackHexGrid.Extent(columns, Rows);
    private BackpackHexGrid Grid
    {
        get
        {
            if (!IsBoard) return new(Vector2.Zero, Unit);
            var center = BoardSize / 2;
            var start = center - boardBounds.GetCenter() * Unit;
            return new(start, Unit, layout?.MainOrigin.Y ?? 0);
        }
    }
    private Vector2I Dantian => layout == null ? Vector2I.Zero : Point(layout.Dantian);
    private Vector2 Socket => Grid.Center(new(Dantian.X, Dantian.Y));
    private float SocketRadius => Math.Max(18, Unit * .92f);

    // 剪影和拖放共用同一个矩形，丹田始终在图高的 57% 处。
    private Rect2 PortraitRect
    {
        get
        {
            var center = Socket;
            float fit = Math.Min(center.Y / .57f, (Size.Y - 60 - center.Y) / .43f);
            float side = Math.Max(0, Math.Min(Math.Max(columns, Rows) * Unit * 1.18f, fit));
            return new Rect2(center - new Vector2(side * .5f, side * .57f), new Vector2(side, side));
        }
    }

    private bool HitsEmptyBoard(Vector2 point)
    {
        if (point.DistanceTo(Socket) <= SocketRadius) return true;
        var rect = PortraitRect;
        if (!rect.HasArea() || !rect.HasPoint(point)) return false;
        // 首次拖入时建立透明度掩码，排除图片边角的留白。读不到像素时仍按绘制范围接收。
        if (portraitMask == null)
        {
            using var image = Portrait?.GetImage();
            if (image == null || image.IsEmpty()) return true;
            portraitMask = new Bitmap();
            portraitMask.CreateFromImageAlpha(image, .1f);
        }
        var pixel = (point - rect.Position) / rect.Size * (Vector2)portraitMask.GetSize();
        return portraitMask.GetBit((int)pixel.X, (int)pixel.Y);
    }

    internal void Configure(PlayerCardLoadout window, string area)
    {
        owner = window;
        zone = area;
        if (IsBoard)
        {
            // 说明区仍由原节点排版，盘面和长卡预览单独裁剪。
            surface = new Control { Name = "BoardSurface", ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(surface);
            surface.Draw += DrawGrid;
        }
        Resized += ResizeGrid;
        MouseExited += () =>
        {
            hoverCell = null;
            DetailTips.Hide(this);
            preview = [];
            expansionPreview = [];
            QueueRedraw();
        };
    }

    private static bool IsPlacedReserve(PlayerLoadoutCardView card) =>
        card.BoardPosition.HasValue && card.IsReserve && !card.IsField;

    internal void SetBoard(PlayerLoadoutView value)
    {
        layout = value;
        hoverCell = null;
        columns = value.BoardWidth;
        Rows = value.BoardHeight;
        field = value.FieldCells.Select(cell => new Vector2I(cell.X, cell.Y)).ToHashSet();
        Fill(value.Cards, card => card.BoardPosition);
        // 逻辑盘含长卡拖放余量；仅在换布局时计算显示轮廓，拖动中保持坐标稳定。
        var basis = new BackpackHexGrid(Vector2.Zero, 1, value.MainOrigin.Y);
        var cells = new HashSet<Vector2I>(field);
        bool hasReserve = false;
        foreach (var (card, anchor) in placements)
        {
            if (!IsPlacedReserve(card)) continue;
            hasReserve = true;
            cells.UnionWith(Cells(card, anchor));
        }
        if (cells.Count == 0) cells.Add(Dantian);
        // 格数按含端点的坐标范围计；中心按实际错行外框计，避免偏心或负坐标被截断。
        var min = cells.First();
        var max = min;
        var bounds = basis.Box(new(min.X, min.Y));
        foreach (var cell in cells)
        {
            min = min.Min(cell);
            max = max.Max(cell);
            bounds = bounds.Merge(basis.Box(new(cell.X, cell.Y)));
        }
        contentSpan = bounds.Size;
        int extra = hasReserve ? 1 : 3;
        var span = BackpackHexGrid.Extent(max.X - min.X + 1 + extra, max.Y - min.Y + 1 + extra);
        boardBounds = new(bounds.GetCenter() - span / 2, span);
        ResizeGrid();
    }

    internal void SetShelf(IReadOnlyList<PlayerLoadoutCardView> cards, PlayerLoadoutCategory category)
    {
        Fill(category == PlayerLoadoutCategory.All ? cards : cards.Where(card => category switch
        {
            PlayerLoadoutCategory.Pill or PlayerLoadoutCategory.Accessory or PlayerLoadoutCategory.Material or PlayerLoadoutCategory.SpiritStone
                => card.Card?.GetKeywords().Contains(category.ToString()) == true,
            _ => card.Category == category
        }),
            card => card.ShelfPosition);
        columns = placements.Select(entry => entry.Card.ShelfColumns).DefaultIfEmpty(PlayerCardLoadout.ShelfWidth).Max();
        // 原 8 × 6 格为下限，末件下方仍留空行供拖放。
        Rows = Math.Max((48 + columns - 1) / columns, occupied.Keys.Select(cell => cell.Y + 2).DefaultIfEmpty(0).Max());
        if (revealedCard is int id && !placements.Any(entry => entry.Card.Id == id)) revealedCard = null;
        ResizeGrid();
    }

    internal void RevealCard(int id)
    {
        revealedCard = id;
        // 换页会改变卡栏高度，等容器重新排版后再使用真实占格定位。
        Callable.From(ScrollToRevealedCard).CallDeferred();
        QueueRedraw();
    }

    private void ScrollToRevealedCard()
    {
        if (revealedCard is not int id || !IsVisibleInTree() || GetParent() is not ScrollContainer scroll) return;
        var boxes = occupied.Where(pair => pair.Value.Id == id).Select(pair => Box(pair.Key)).ToArray();
        if (boxes.Length == 0) return;
        var bounds = boxes.Aggregate((a, b) => a.Merge(b));
        var height = scroll.GetVScrollBar().Page;
        if (bounds.Position.Y < scroll.ScrollVertical || bounds.End.Y > scroll.ScrollVertical + height)
            scroll.ScrollVertical = Math.Max(0, Mathf.RoundToInt(bounds.GetCenter().Y - (float)height / 2));
    }

    internal void ResizeGrid()
    {
        if (IsBoard)
        {
            surface!.Size = BoardSize;
            if (BoardSize.Y > 0) zoom = Math.Min(zoom, MaxZoom);
            var notes = GetNode<Control>("%BoardNotes");
            owner.RefreshShelfSizes();
            notes.Position = new Vector2(0, Size.Y - NotesHeight + 5);
            notes.Size = new Vector2(Size.X, 0);
        }
        else
        {
            var minimum = new Vector2(0, Extent.Y * Unit);
            if (!CustomMinimumSize.IsEqualApprox(minimum)) CustomMinimumSize = minimum;
            if (revealedCard.HasValue) Callable.From(ScrollToRevealedCard).CallDeferred();
        }
        QueueRedraw();
    }

    private void Fill(IEnumerable<PlayerLoadoutCardView> cards, Func<PlayerLoadoutCardView, BackpackPosition?> position)
    {
        occupied.Clear();
        placements.Clear();
        preview = [];
        foreach (var source in cards)
        {
            if (position(source) is not { } anchor) continue;
            var card = IsBoard ? source : source with { Rotation = source.ShelfRotation };
            var start = Point(anchor);
            placements.Add((card, start));
            foreach (var cell in Cells(card, start)) occupied[cell] = card;
        }
        QueueRedraw();
    }

    private static Vector2I Point(BackpackPosition position) => new(position.X - 1, position.Y - 1);
    private IEnumerable<Vector2I> Cells(PlayerLoadoutCardView card, Vector2I anchor)
    {
        var body = card.Shape;
        return body.Count == 0 ? [] : BackpackCoordinates.GetCells(new(anchor.X, anchor.Y), body, body, layout?.MainOrigin ?? default)
            .Select(cell => new Vector2I(cell.X, cell.Y));
    }

    private bool InGrid(Vector2 point) => !IsBoard || new Rect2(Vector2.Zero, BoardSize).HasPoint(point);

    private Vector2I Hit(Vector2 point)
    {
        var cell = Grid.Hit(point);
        return new(cell.X, cell.Y);
    }

    private PlayerLoadoutCardView? CardAt(Vector2 position)
    {
        if (!InGrid(position) || Unit <= 0 || !occupied.TryGetValue(Hit(position), out var card)) return null;
        return card;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && !GetViewport().GuiIsDragging())
        {
            hoverCell = InGrid(motion.Position) && Unit > 0 ? Hit(motion.Position) : null;
            if (CardAt(motion.Position) is { } card) owner.ShowDetails(this, card, false);
            else DetailTips.Hide(this);
            QueueRedraw();
        }

        if (GetViewport().GuiIsDragging() || @event is not InputEventMouseButton button) return;
        if (IsBoard && button.Pressed && InGrid(button.Position) &&
            button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.Middle)
        {
            float step = .1f * (button.Factor > 0 ? button.Factor : 1);
            zoom = button.ButtonIndex == MouseButton.Middle ? 1 :
                Mathf.Clamp(zoom + (button.ButtonIndex == MouseButton.WheelUp ? step : -step), .6f, MaxZoom);
            hoverCell = Hit(button.Position);
            DetailTips.Hide(this);
            QueueRedraw();
            AcceptEvent();
            return;
        }
        if (button.Pressed && revealedCard.HasValue)
        {
            revealedCard = null;
            QueueRedraw();
        }
        var hit = CardAt(button.Position);
        if (button.ButtonIndex == MouseButton.Left)
        {
            if (button.Pressed) pressed = hit;
            else
            {
                if (hit != null && pressed?.Id == hit.Id && !GetViewport().GuiIsDragging())
                    owner.ShowDetails(this, hit, true);
                pressed = null;
            }
            QueueRedraw();
            AcceptEvent();
        }
        if (button.ButtonIndex == MouseButton.Right && button.Pressed)
        {
            if (hit != null)
            {
                if (button.ShiftPressed) owner.ShowSplit(hit);
                else owner.TakeOff(hit);
            }
            DetailTips.Hide(this);
            AcceptEvent();
        }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        var card = CardAt(atPosition);
        if (card == null || owner.ActorId is not int actorId ||
            IsBoard && card.Id == layout?.MainCardId || card.Card?.IsFixed == true && card.BoardPosition.HasValue)
            return default;
        pressed = null;
        DetailTips.Hide(this);
        var anchor = IsBoard ? card.BoardPosition : card.ShelfPosition;
        if (anchor == null) return default;
        // 投影保留格子顺序，按索引找回局部抓取格，跨奇偶行时不能直接减行列。
        int index = Array.IndexOf(Cells(card, Point(anchor.Value)).ToArray(), Hit(atPosition));
        if (index < 0) return default;
        dragSource = card.Id;
        QueueRedraw();
        return BackpackDragPreview.Start(this, new()
        {
            ["player_loadout_actor"] = actorId,
            ["player_loadout_card"] = card.Id,
            ["source"] = zone
        }, card.InitialShape, card.InitialExpansion, card.Rotation, card.Shape[index], Unit);
    }

    private bool ReadDrop(Vector2 point, Variant data, out int id, out Vector2I anchor, out bool atDantian)
    {
        id = 0;
        anchor = default;
        atDantian = false;
        if (!InGrid(point) || Unit <= 0 || data.VariantType != Variant.Type.Dictionary) return false;
        var payload = data.AsGodotDictionary();
        if (!payload.ContainsKey("player_loadout_actor") || !payload.ContainsKey("player_loadout_card") ||
            !payload.ContainsKey("grab") || !payload.ContainsKey("source")) return false;
        id = payload["player_loadout_card"].AsInt32();
        if (!owner.CanUsePayload(payload["player_loadout_actor"].AsInt32(), id, zone) ||
            !IsBoard && payload["source"].AsString() == "board") return false;
        var card = owner.FindCard(id);
        if (card == null) return false;
        // 空盘没有可命中的有效格。先判断画面上的人物，再把合法功法吸附到丹田。
        if (IsBoard && layout is { MainCardId: null })
        {
            if (!card.IsGongFa || !HitsEmptyBoard(point) ||
                GongFaMgr.Instance.GetById(id) is not { } book || book.DefineId != card.DefineId ||
                CultivationDefineMgr.Instance.Get(book.DefineId) == null) return false;
            atDantian = true;
            anchor = Dantian;
            return true;
        }
        var hit = Hit(point);
        if (hit.X < 0 || hit.Y < 0 || hit.X >= columns || hit.Y >= Rows) return false;
        // 已有主功法时只接受其实际占格，保留多格功法外接框里的空位。
        if (IsBoard && card.IsGongFa && occupied.TryGetValue(hit, out var placed) && placed.Id == layout?.MainCardId)
        {
            atDantian = true;
            anchor = Dantian;
            return true;
        }
        var grab = payload["grab"].AsVector2I();
        var shape = (card with { Rotation = BackpackDragPreview.RotationOf(data, card.Rotation) }).Shape;
        if (!shape.Contains(new(grab.X, grab.Y))) return false;
        anchor = Point(BackpackDragPreview.GrabAnchor(new(hit.X, hit.Y), shape, layout?.MainOrigin ?? default, data));
        return true;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        PreviewDrop(atPosition, data, out _, out _, out _, out _);

    private bool PreviewDrop(Vector2 atPosition, Variant data, out int id, out Vector2I anchor, out bool atDantian,
        out (bool Success, List<string> Issues)? preparation)
    {
        bool accepts = ReadDrop(atPosition, data, out id, out var dropAnchor, out atDantian);
        anchor = dropAnchor;
        preparation = null;
        if (accepts) BackpackDragPreview.TrackTarget(data, this, Unit);
        previewCard = accepts ? id : null;
        previewValid = false;
        preview = [];
        expansionPreview = [];
        expansionAttached = false;
        if (accepts && owner.FindCard(id) is { } card)
        {
            var rotation = atDantian
                ? BackpackRotation.None
                : BackpackDragPreview.RotationOf(data, card.Rotation);
            card = card with { Rotation = rotation };
            preview = Cells(card, dropAnchor).ToArray();
            var attachment = layout?.GetVitalPreview(card, new(dropAnchor.X + 1, dropAnchor.Y + 1));
            expansionAttached = attachment.HasValue;
            if (attachment is { } joined)
                expansionPreview = joined.Expansion.Select(cell => new Vector2I(cell.X, cell.Y)).ToArray();
            else if (layout?.CanPreviewVital(card) == true)
                expansionPreview = BackpackCoordinates.GetCells(new(dropAnchor.X, dropAnchor.Y), card.Shape, card.ExpansionCells, layout.MainOrigin)
                    .Select(cell => new Vector2I(cell.X, cell.Y)).ToArray();
            // 拿掉旧本命再加上本次接合，普通上场和贴边备战都按候选格判断。
            bool fitsBoard = !IsBoard;
            if (IsBoard && !atDantian && layout != null && layout.CanChangeVitalSpace(card, attachment, out var candidateField))
            {
                var cells = preview.Select(cell => new BackpackCell(cell.X, cell.Y)).ToArray();
                fitsBoard = cells.All(candidateField.Contains);
                if (!fitsBoard && !card.IsEquipmentForm && !cells.Any(candidateField.Contains))
                {
                    preparation = ValidationMgr.Instance!.Backpack.ValidatePreparationPlacement(candidateField, cells, layout.MainOrigin);
                    fitsBoard = preparation.Value.Success;
                }
            }
            previewValid = atDantian ||
                fitsBoard && preview.All(cell => cell.X >= 0 && cell.Y >= 0 && cell.X < columns && cell.Y < Rows &&
                    (!occupied.TryGetValue(cell, out var item) || item.Id == card.Id)) &&
                (!expansionAttached || expansionPreview.All(cell => !occupied.TryGetValue(cell, out var item) || item.Id == card.Id || item.IsField));
        }
        needsEdge = preparation is { Success: false };
        QueueRedraw();
        return accepts;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (PreviewDrop(atPosition, data, out int id, out var anchor, out bool atDantian, out var preparation))
        {
            if (previewValid)
                owner.Place(id, new BackpackPosition(anchor.X + 1, anchor.Y + 1), zone,
                    atDantian ? BackpackRotation.None : BackpackDragPreview.RotationOf(data), atDantian);
            else if (preparation.HasValue && !preparation.Value.Success)
            {
                ValidationMgr.Instance!.Validate("摆放备战卡", () => preparation.Value);
                owner.ShowPlacementConflict(needsEdge: true);
            }
            else owner.ShowPlacementConflict(onMain: IsBoard && layout?.MainCardId is int mainId &&
                preview.Any(cell => occupied.TryGetValue(cell, out var placed) && placed.Id == mainId));
        }
        preview = [];
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd) return;
        dragSource = previewCard = null;
        pressed = null;
        preview = [];
        expansionPreview = [];
        QueueRedraw();
    }

    private Rect2 Box(Vector2I cell) => Grid.Box(new(cell.X, cell.Y));

    internal Vector2 GetCellCenter(BackpackPosition position) => Box(Point(position)).GetCenter();

    public override void _Draw()
    {
        if (surface != null) surface.QueueRedraw();
        else DrawGrid();
    }

    private void DrawGrid()
    {
        if (owner == null || Size.X <= 0 || Size.Y <= 0) return;
        var grid = Grid;
        if (IsBoard && layout != null)
        {
            CanvasTarget.DrawTextureRect(Portrait, PortraitRect, false,
                new Color(1, 1, 1, layout.MainCardId.HasValue ? .28f : .94f));
            if (!layout.MainCardId.HasValue)
            {
                DrawSocket();
                if (previewValid && preview.Length > 0) SharedCardFace.Landing(CanvasTarget, grid, new(Dantian.X, Dantian.Y), true);
                return;
            }
        }

        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < columns; x++)
        {
            var cell = new BackpackCell(x, y);
            if (IsBoard && !field.Contains(new(x, y))) continue;
            var tile = layout?.SpecialCells.GetValueOrDefault(cell) ?? default;
            var fill = tile.IsExpansionCell ? new Color("#dbeae0") :
                tile.IsEquipCell ? new Color("#ecddba") : new Color(Paper, .77f);
            grid.Draw(CanvasTarget, cell, IsBoard ? fill : default, IsBoard ? Jade : ShelfLines, IsBoard ? 1.2f : .8f);
            if (tile.IsEquipCell || tile.IsExpansionCell)
                grid.Draw(CanvasTarget, cell, default, tile.IsEquipCell ? Brass : Soul, 1.6f, 3);
        }
        foreach (var (card, anchor) in placements) DrawCard(card, anchor);
        if (layout?.Scan is { } scan)
        {
            BackpackCell? last = null;
            if (preview.Length > 0)
                last = scan.Last(preview.Select(c => new BackpackCell(c.X - layout.FieldOffset.X, c.Y - layout.FieldOffset.Y)));
            else if (hoverCell is { } hit && occupied.TryGetValue(hit, out var focused) && focused.IsField)
                last = focused.LastCell;
            scan.Draw(CanvasTarget, grid, layout.FieldOffset, last);
        }
        if (preview.Length != 0) DrawPreview(grid);
    }

    private void DrawPreview(BackpackHexGrid grid)
    {
        bool Outside(Vector2I c) => c.X < 0 || c.Y < 0 || c.X >= columns || c.Y >= Rows;
        bool Overlap(Vector2I c) => occupied.TryGetValue(c, out var item) && item.Id != previewCard;
        bool ExpansionBlocked(Vector2I c) => expansionAttached && Overlap(c) && !occupied[c].IsField;
        foreach (var cell in expansionPreview)
        {
            if (!previewValid && ExpansionBlocked(cell))
                SharedCardFace.Landing(CanvasTarget, grid, new(cell.X, cell.Y), false, "重叠");
            else grid.Draw(CanvasTarget, new(cell.X, cell.Y), expansionAttached ? new Color(Soul, .24f) : default, Soul, 1.5f, 2);
        }
        // 只标识原校验给出的结果，不以可视范围代替上场/贴边备战判定。
        bool overlap = !previewValid && (preview.Any(Overlap) || expansionPreview.Any(ExpansionBlocked));
        bool overflow = !previewValid && preview.Any(Outside);
        foreach (var cell in preview)
        {
            if (Outside(cell)) continue;
            string issue = previewValid ? "" : Overlap(cell) ? "重叠" : overlap ? "" :
                overflow ? "越界" : needsEdge ? "贴边" : "冲突";
            SharedCardFace.Landing(CanvasTarget, grid, new(cell.X, cell.Y), previewValid, issue);
        }
    }

    private void DrawSocket()
    {
        float radius = SocketRadius * .23f;
        CanvasTarget.DrawCircle(Socket, radius, Paper);
        CanvasTarget.DrawArc(Socket, radius, 0, Mathf.Tau, 48, Gold, 2, true);
        CanvasTarget.DrawArc(Socket, radius - 4, 0, Mathf.Tau, 48, Gold, 1, true);
        var left = new Vector2(-12, -7);
        var right = new Vector2(12, -7);
        CanvasTarget.DrawPolyline([Socket + left, Socket + new Vector2(-4, -8), Socket + new Vector2(0, -5),
            Socket + new Vector2(4, -8), Socket + right, Socket + new Vector2(12, 6),
            Socket + new Vector2(4, 5), Socket + new Vector2(0, 8), Socket + new Vector2(-4, 5),
            Socket + new Vector2(-12, 6), Socket + left], Gold, 1.5f, true);
        CanvasTarget.DrawLine(Socket + new Vector2(0, -5), Socket + new Vector2(0, 8), Gold, 1.5f, true);
    }

    private void DrawCard(PlayerLoadoutCardView card, Vector2I anchor)
    {
        var cells = Cells(card, anchor).ToHashSet();
        if (cells.Count == 0) return; // 世界卡可能刚在战后移除，等待界面重读。
        bool selected = revealedCard == card.Id || pressed?.Id == card.Id || dragSource == card.Id ||
            (!GetViewport().GuiIsDragging() && hoverCell is { } h && cells.Contains(h));
        bool placedOnShelf = !IsBoard && card.BoardPosition.HasValue;
        bool reserve = IsPlacedReserve(card);
        bool main = card.Id == layout?.MainCardId;
        var grid = Grid;
        var boxes = cells.Select(cell => grid.Box(new(cell.X, cell.Y))).ToArray();
        string tag = placedOnShelf ? (reserve ? "备战" : "出战") : main ? "主功法" : reserve ? "备战" :
            card.IsVital ? "本命" : card.IsEquipped ? "装备" : "";
        if (card.Stack > 1) tag += $"×{card.Stack}";
        SharedCardFace.Draw(CanvasTarget, boxes.Aggregate((a, b) => a.Merge(b)), boxes, card.Name,
            owner.TextureFor(card), (int)card.Rotation, owner.TransposeArt(card),
            card.ManaCost.Select(c => new SharedCardFace.Cost(c.Key.ToString(), c.Value)),
            alpha: placedOnShelf && !selected ? .74f : 1f,
            border: reserve ? new Color("f4c18d") : card.IsVital ? new Color("8ac9b7") :
                main || card.IsEquipped ? new Color("ffda82") : null,
            dashed: reserve, tag: tag, selected: selected);
    }
}

