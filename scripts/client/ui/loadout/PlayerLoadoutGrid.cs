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
    private static readonly Color Ink = new("#263e38");
    private static readonly Color Brass = new("#805c2e");
    private static readonly Color Soul = new("#39766d");
    private static readonly Texture2D Portrait = GD.Load<Texture2D>("res://assets/art/ui/loadout/cultivator.png");

    private PlayerCardLoadout owner = null!;
    private string zone = "";
    private PlayerLoadoutView? layout;
    private readonly Dictionary<Vector2I, PlayerLoadoutCardView> occupied = new();
    private readonly List<(PlayerLoadoutCardView Card, Vector2I Anchor)> placements = new();
    private HashSet<Vector2I> field = new();
    private int columns = PlayerCardLoadout.ShelfWidth;
    private PlayerLoadoutCardView? pressed;
    private Vector2I? hoverCell;
    private Vector2I[] preview = [];
    private bool previewValid;
    private Vector2I[] expansionPreview = [];
    private bool expansionAttached;

    internal int Rows { get; private set; } = 6;
    private bool IsBoard => zone == "board";
    private float Unit => IsBoard
        ? Math.Max(1, Math.Min(Size.X * .78f / Extent.X, (Size.Y - 62) / Extent.Y))
        : Math.Max(1, Size.X / Extent.X);
    private Vector2 Extent => BackpackHexGrid.Extent(columns, Rows);
    private BackpackHexGrid Grid
    {
        get
        {
            if (!IsBoard) return new(Vector2.Zero, Unit);
            var extent = Extent * Unit;
            float centered = owner.Size.Y * .45f - (GlobalPosition.Y - owner.GlobalPosition.Y) - extent.Y / 2;
            var start = new Vector2((Size.X - extent.X) / 2, Mathf.Clamp(centered, 0, Math.Max(0, Size.Y - extent.Y - 60)));
            return new(start, Unit, layout?.MainOrigin.Y ?? 0);
        }
    }
    private Vector2I Dantian => layout == null ? Vector2I.Zero : Point(layout.Dantian);
    private Vector2 Socket => Grid.Center(new(Dantian.X, Dantian.Y));

    internal void Configure(PlayerCardLoadout window, string area)
    {
        owner = window;
        zone = area;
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

    internal void SetBoard(PlayerLoadoutView value)
    {
        layout = value;
        hoverCell = null;
        columns = value.BoardWidth;
        Rows = value.BoardHeight;
        field = value.FieldCells.Select(cell => new Vector2I(cell.X, cell.Y)).ToHashSet();
        Fill(value.Cards, card => card.BoardPosition);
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
        Rows = Math.Max(6, occupied.Keys.Select(cell => cell.Y + 2).DefaultIfEmpty(6).Max());
        ResizeGrid();
    }

    private void ResizeGrid()
    {
        if (IsBoard)
        {
            var notes = GetNode<Control>("%BoardNotes");
            notes.Position = new Vector2(0, Grid.Start.Y + Extent.Y * Unit + 5);
            notes.Size = new Vector2(Size.X, 0);
        }
        else CustomMinimumSize = new(0, Unit * Extent.Y);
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

    private Vector2I Hit(Vector2 point)
    {
        var cell = Grid.Hit(point);
        return new(cell.X, cell.Y);
    }

    private PlayerLoadoutCardView? CardAt(Vector2 position)
    {
        if (Unit <= 0 || !occupied.TryGetValue(Hit(position), out var card)) return null;
        return card;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && !GetViewport().GuiIsDragging())
        {
            hoverCell = Unit > 0 ? Hit(motion.Position) : null;
            if (CardAt(motion.Position) is { } card) owner.ShowDetails(this, card, false);
            else DetailTips.Hide(this);
            QueueRedraw();
        }

        if (GetViewport().GuiIsDragging() || @event is not InputEventMouseButton button) return;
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
        return BackpackDragPreview.Start(this, new()
        {
            ["player_loadout_actor"] = actorId,
            ["player_loadout_card"] = card.Id,
            ["source"] = zone
        }, card.InitialShape, card.InitialExpansion, card.Rotation, card.Shape[index], Unit);
    }

    private bool ReadDrop(Vector2 point, Variant data, out int id, out Vector2I anchor)
    {
        id = 0;
        anchor = default;
        if (Unit <= 0 || data.VariantType != Variant.Type.Dictionary) return false;
        var payload = data.AsGodotDictionary();
        if (!payload.ContainsKey("player_loadout_actor") || !payload.ContainsKey("player_loadout_card") ||
            !payload.ContainsKey("grab") || !payload.ContainsKey("source")) return false;
        id = payload["player_loadout_card"].AsInt32();
        if (!owner.CanUsePayload(payload["player_loadout_actor"].AsInt32(), id, zone) ||
            !IsBoard && payload["source"].AsString() == "board") return false;
        var hit = Hit(point);
        if (hit.X < 0 || hit.Y < 0 || hit.X >= columns || hit.Y >= Rows) return false;
        var card = owner.FindCard(id);
        if (IsBoard && layout?.MainCardId == null &&
            (point.DistanceTo(Socket) > Unit * .95f || card?.IsGongFa != true)) return false;
        if (card == null) return false;
        if (TargetsMain(hit, card))
        {
            anchor = Dantian;
            return true;
        }
        var grab = payload["grab"].AsVector2I();
        var shape = (card with { Rotation = BackpackDragPreview.RotationOf(data, card.Rotation) }).Shape;
        if (!shape.Contains(new(grab.X, grab.Y))) return false;
        anchor = Point(BackpackDragPreview.GrabAnchor(new(hit.X, hit.Y), shape, layout?.MainOrigin ?? default, data));
        return true;
    }

    // 多格功法的外接框角可能是空的，换主功法只能命中其真实本体或空丹田。
    private bool TargetsMain(Vector2I hit, PlayerLoadoutCardView card) => IsBoard && card.IsGongFa &&
        (layout?.MainCardId == null || occupied.TryGetValue(hit, out var placed) && placed.Id == layout.MainCardId);

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        PreviewDrop(atPosition, data, out _, out _, out _);

    private bool PreviewDrop(Vector2 atPosition, Variant data, out int id, out Vector2I anchor,
        out (bool Success, List<string> Issues)? preparation)
    {
        bool accepts = ReadDrop(atPosition, data, out id, out var dropAnchor);
        anchor = dropAnchor;
        preparation = null;
        if (accepts) BackpackDragPreview.TrackTarget(data, this, Unit);
        previewValid = false;
        preview = [];
        expansionPreview = [];
        expansionAttached = false;
        if (accepts && owner.FindCard(id) is { } card)
        {
            bool atDantian = TargetsMain(Hit(atPosition), card);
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
        QueueRedraw();
        return accepts;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (PreviewDrop(atPosition, data, out int id, out var anchor, out var preparation))
        {
            if (previewValid)
                owner.Place(id, new BackpackPosition(anchor.X + 1, anchor.Y + 1), zone, BackpackDragPreview.RotationOf(data),
                    TargetsMain(Hit(atPosition), owner.FindCard(id)!));
            else if (preparation.HasValue && !preparation.Value.Success)
            {
                ValidationMgr.Instance!.Validate("摆放备战卡", () => preparation.Value);
                owner.ShowPlacementConflict(needsEdge: true);
            }
            else owner.ShowPlacementConflict(false);
        }
        preview = [];
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd) return;
        pressed = null;
        preview = [];
        expansionPreview = [];
        QueueRedraw();
    }

    private Rect2 Box(Vector2I cell) => Grid.Box(new(cell.X, cell.Y));

    internal Vector2 GetCellCenter(BackpackPosition position) => Box(Point(position)).GetCenter();

    public override void _Draw()
    {
        if (owner == null || Size.X <= 0 || Size.Y <= 0) return;
        var grid = Grid;
        if (IsBoard && layout != null)
        {
            // 丹田固定在同一点，剪影比格盘略宽。
            float fit = Math.Min(Socket.Y / .57f, (Size.Y - 60 - Socket.Y) / .43f);
            float side = Math.Max(0, Math.Min(Math.Max(columns, Rows) * Unit * 1.18f, fit));
            Vector2 topLeft = Socket - new Vector2(side * .5f, side * .57f);
            DrawTextureRect(Portrait, new Rect2(topLeft, new Vector2(side, side)), false,
                new Color(1, 1, 1, layout.MainCardId.HasValue ? .28f : .94f));
            if (!layout.MainCardId.HasValue)
            {
                DrawSocket();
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
            grid.Draw(this, cell, IsBoard ? fill : default, IsBoard ? Jade : ShelfLines, IsBoard ? 1.2f : .8f);
            if (tile.IsEquipCell || tile.IsExpansionCell)
                grid.Draw(this, cell, default, tile.IsEquipCell ? Brass : Soul, 1.6f, 3);
        }
        foreach (var (card, anchor) in placements) DrawCard(card, anchor);
        if (layout?.Scan is { } scan)
        {
            BackpackCell? last = null;
            if (preview.Length > 0)
                last = scan.Last(preview.Select(c => new BackpackCell(c.X - layout.FieldOffset.X, c.Y - layout.FieldOffset.Y)));
            else if (hoverCell is { } hit && occupied.TryGetValue(hit, out var focused) && focused.IsField)
                last = focused.LastCell;
            scan.Draw(this, grid, layout.FieldOffset, last);
        }
        foreach (var cell in expansionPreview)
            grid.Draw(this, new(cell.X, cell.Y), expansionAttached ? (previewValid ? new Color(Soul, .24f) : new Color("#bc594c55")) : default,
                previewValid || !expansionAttached ? Soul : new Color("#a34f45"), 1.5f, 2);
        foreach (var cell in preview)
            if (cell.X >= 0 && cell.Y >= 0 && cell.X < columns && cell.Y < Rows)
                grid.Draw(this, new(cell.X, cell.Y), previewValid ? new Color(Jade, .47f) : new Color("#bc594c88"),
                    previewValid ? Jade : new Color("#903f32"), 2, 1);
    }

    private void DrawSocket()
    {
        float radius = Math.Max(18, Unit * .92f);
        DrawCircle(Socket, radius, Paper);
        DrawArc(Socket, radius, 0, Mathf.Tau, 48, Gold, 2, true);
        DrawArc(Socket, radius - 4, 0, Mathf.Tau, 48, Gold, 1, true);
        var left = new Vector2(-12, -7);
        var right = new Vector2(12, -7);
        DrawPolyline([Socket + left, Socket + new Vector2(-4, -8), Socket + new Vector2(0, -5),
            Socket + new Vector2(4, -8), Socket + right, Socket + new Vector2(12, 6),
            Socket + new Vector2(4, 5), Socket + new Vector2(0, 8), Socket + new Vector2(-4, 5),
            Socket + new Vector2(-12, 6), Socket + left], Gold, 1.5f, true);
        DrawLine(Socket + new Vector2(0, -5), Socket + new Vector2(0, 8), Gold, 1.5f, true);
    }

    private void DrawCard(PlayerLoadoutCardView card, Vector2I anchor)
    {
        var cells = Cells(card, anchor).ToHashSet();
        if (cells.Count == 0) return; // 世界卡可能刚在战后移除，等待界面重读。
        bool focused = hoverCell is { } h && cells.Contains(h);
        bool placedInBoard = !IsBoard && card.BoardPosition.HasValue;
        float opacity = placedInBoard ? .48f : 1f;
        bool main = card.Id == layout?.MainCardId;
        bool equipped = IsBoard && card.IsEquipped;
        bool vital = IsBoard && card.IsVital;
        Color tone = equipped ? Brass : vital ? Soul : IsBoard && !card.IsField || main ? Gold : Jade;
        Color fill = main ? Gold : Paper.Lerp(tone, focused ? .43f : equipped || vital ? .28f : .15f);
        var grid = Grid;
        var body = cells.Select(p => new BackpackCell(p.X, p.Y)).ToHashSet();
        foreach (var cell in body)
        {
            grid.Draw(this, cell, new Color(fill, opacity), new Color(tone, opacity), equipped || vital ? 2.5f : 1.6f, joined: body);
            if (equipped) grid.Draw(this, cell, default, new Color(tone, .65f), 1, 3, body);
        }

        var (labelCell, span) = BackpackHexGrid.LabelRow(body);
        var first = grid.Box(labelCell);
        float labelWidth = Unit * span;
        int fontSize = Math.Clamp((int)(Unit * .42f), 11, 21);
        var font = GetThemeDefaultFont();
        var texture = owner.TextureFor(card);
        if (texture != null && !main)
        {
            var boxes = body.Select(grid.Box).ToArray();
            var area = boxes.Aggregate((a, b) => a.Merge(b)).Grow(-3);
            BackpackHexGrid.DrawArt(this, texture, area, boxes, (int)card.Rotation, owner.TransposeArt(card), opacity);
        }
        else
        {
            string label = card.Name;
            while (fontSize > 10 && font.GetStringSize(label, fontSize: fontSize).X > labelWidth - 5) fontSize--;
            while (label.Length > 1 && font.GetStringSize(label, fontSize: fontSize).X > labelWidth - 5)
                label = label[..^1];
            DrawString(font, first.Position + new Vector2(2, grid.Radius + fontSize * .38f), label,
                HorizontalAlignment.Center, labelWidth - 4, fontSize, new Color(main ? Paper : Ink, opacity));
        }
        if (placedInBoard)
            DrawString(font, first.Position + new Vector2(Unit * .35f, Unit * .24f), "◆", fontSize: 9, modulate: Gold);
        if (card.Stack > 1)
            DrawString(font, first.Position + new Vector2(-2, Unit * .92f), $"×{card.Stack}", HorizontalAlignment.Right, Unit - 3, 10, new Color(Ink, opacity));
    }
}

