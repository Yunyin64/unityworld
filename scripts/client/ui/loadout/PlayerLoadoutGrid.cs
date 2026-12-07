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
        ? Math.Min(Size.X * .70f / columns, Math.Max(0, Size.Y - 48) / Rows)
        : Size.X / columns;
    private Vector2 Start
    {
        get
        {
            if (!IsBoard) return Vector2.Zero;
            float height = Rows * Unit;
            float stageTop = GlobalPosition.Y - owner.GlobalPosition.Y;
            float centered = owner.Size.Y * .45f - stageTop - height / 2;
            return new((Size.X - columns * Unit) / 2, Mathf.Clamp(centered, 0, Math.Max(0, Size.Y - height - 44)));
        }
    }
    private Vector2I Dantian => layout == null ? Vector2I.Zero : Point(layout.Dantian);
    private Vector2 Socket => Start + (new Vector2(Dantian.X, Dantian.Y) + Vector2.One / 2) * Unit;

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
            notes.Position = new Vector2(0, Start.Y + Rows * Unit + 8);
            notes.Size = new Vector2(Size.X, 0);
        }
        else CustomMinimumSize = new(0, Math.Max(1, Unit) * Rows);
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
    private static IEnumerable<Vector2I> Cells(PlayerLoadoutCardView card, Vector2I anchor) =>
        card.Shape.Select(cell => anchor + new Vector2I(cell.X, cell.Y));

    private Vector2I Hit(Vector2 point) =>
        new(Mathf.FloorToInt((point.X - Start.X) / Unit), Mathf.FloorToInt((point.Y - Start.Y) / Unit));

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

        if (@event is not InputEventMouseButton button) return;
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
        var grab = Hit(atPosition) - Point(anchor.Value);
        return BackpackDragPreview.Start(this, new()
        {
            ["player_loadout_actor"] = actorId,
            ["player_loadout_card"] = card.Id,
            ["source"] = zone
        }, card.InitialShape, card.InitialExpansion, card.Rotation, new BackpackCell(grab.X, grab.Y), Unit);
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
        anchor = IsBoard && hit == Dantian && card?.IsGongFa == true
            ? Dantian : hit - payload["grab"].AsVector2I();
        if (IsBoard && layout?.MainCardId == null) anchor = Dantian;
        return true;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        PreviewDrop(atPosition, data, out _, out _, out _);

    private bool PreviewDrop(Vector2 atPosition, Variant data, out int id, out Vector2I anchor,
        out (bool Success, List<string> Issues)? preparation)
    {
        bool accepts = ReadDrop(atPosition, data, out id, out var dropAnchor);
        anchor = dropAnchor;
        preparation = null;
        if (accepts) BackpackDragPreview.TrackTarget(data, this);
        previewValid = false;
        preview = [];
        expansionPreview = [];
        expansionAttached = false;
        if (accepts && owner.FindCard(id) is { } card)
        {
            bool atDantian = IsBoard && dropAnchor == Dantian && card.IsGongFa;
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
                expansionPreview = card.ExpansionCells.Select(cell => dropAnchor + new Vector2I(cell.X, cell.Y)).ToArray();
            // 拿掉旧本命再加上本次接合，普通上场和贴边备战都按候选格判断。
            bool fitsBoard = !IsBoard;
            if (IsBoard && !atDantian && layout != null && layout.CanChangeVitalSpace(card, attachment, out var candidateField))
            {
                var cells = preview.Select(cell => new BackpackCell(cell.X, cell.Y)).ToArray();
                fitsBoard = cells.All(candidateField.Contains);
                if (!fitsBoard && !card.IsEquipmentForm && !cells.Any(candidateField.Contains))
                {
                    preparation = ValidationMgr.Instance!.Backpack.ValidatePreparationPlacement(candidateField, cells);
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
                owner.Place(id, new BackpackPosition(anchor.X + 1, anchor.Y + 1), zone, BackpackDragPreview.RotationOf(data));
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

    private Rect2 Box(Vector2I cell) => new(Start + new Vector2(cell.X, cell.Y) * Unit, new Vector2(Unit, Unit));

    internal Vector2 GetCellCenter(BackpackPosition position) => Box(Point(position)).GetCenter();

    public override void _Draw()
    {
        if (owner == null || Unit <= 0) return;
        if (IsBoard && layout != null)
        {
            // 丹田固定在同一点，剪影比格盘略宽。
            float side = Math.Max(columns, Rows) * Unit * 1.18f;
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
            var cell = new Vector2I(x, y);
            var box = Box(cell);
            bool active = field.Contains(cell);
            if (IsBoard && !active) continue;
            var tile = layout?.SpecialCells.GetValueOrDefault(new BackpackCell(x, y)) ?? default;
            if (active) DrawRect(box, tile.IsExpansionCell ? new Color("#dbeae0") :
                tile.IsEquipCell ? new Color("#ecddba") : new Color(Paper, .77f));
            DrawRect(active ? box : box.Grow(-.5f), active ? Jade : ShelfLines, false, active ? 1.4f : 1);
            if (tile.IsEquipCell || tile.IsExpansionCell)
            {
                var mark = box.Position + new Vector2(4, 4);
                var color = tile.IsEquipCell ? Brass : Soul;
                DrawPolyline([mark + new Vector2(0, 7), mark, mark + new Vector2(7, 0)], color, 1.5f, true);
                if (tile.IsEquipCell) DrawRect(box.Grow(-3), color, false, 1);
            }
        }
        foreach (var (card, anchor) in placements) DrawCard(card, anchor);
        foreach (var cell in expansionPreview)
        {
            var box = Box(cell).Grow(-2);
            if (expansionAttached)
            {
                DrawRect(box, previewValid ? new Color(Soul, .2f) : new Color("#bc594c55"));
                DrawRect(box, previewValid ? Soul : new Color("#a34f45"), false, 1.5f);
            }
            else DrawRect(box, new Color(Soul, .42f), false, 1);
        }
        foreach (var cell in preview)
            if (cell.X >= 0 && cell.X < columns && cell.Y >= 0 && cell.Y < Rows)
                DrawRect(Box(cell).Grow(-2), previewValid ? new Color(Jade, .47f) : new Color("#bc594c88"));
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
        float gap = Mathf.Clamp(Unit * .07f, 1.5f, 3.5f);
        foreach (var cell in cells)
        {
            var box = Box(cell);
            bool left = !cells.Contains(cell + Vector2I.Left), right = !cells.Contains(cell + Vector2I.Right);
            bool up = !cells.Contains(cell + Vector2I.Up), down = !cells.Contains(cell + Vector2I.Down);
            // 只内缩一张卡的外缘，长剑和 L 形本体内部保持连贯。
            var start = box.Position + new Vector2(left ? gap : 0, up ? gap : 0);
            var end = box.End - new Vector2(right ? gap : 0, down ? gap : 0);
            DrawRect(new Rect2(start, end - start), new Color(fill, opacity));
            float width = equipped || vital ? 2 : 1.25f;
            void Edge(Vector2 from, Vector2 to, Vector2 inward)
            {
                DrawLine(from, to, new Color(tone, opacity), width, true);
                if (equipped) DrawLine(from + inward * 3, to + inward * 3, new Color(tone, .55f), 1, true);
            }
            if (up) Edge(start, new(end.X, start.Y), Vector2.Down);
            if (left) Edge(start, new(start.X, end.Y), Vector2.Right);
            if (right) Edge(new(end.X, start.Y), end, Vector2.Left);
            if (down) Edge(new(start.X, end.Y), end, Vector2.Up);
            if (vital && up && left)
            {
                var corner = start + Vector2.One * 8;
                DrawArc(corner, 4, Mathf.Pi, Mathf.Pi * 1.5f, 8, Soul, 1.3f, true);
            }
        }

        var runs = cells.Where(cell => !cells.Contains(cell + Vector2I.Left))
            .Select(start =>
            {
                int length = 1;
                while (cells.Contains(start + new Vector2I(length, 0))) length++;
                return (start, length);
            });
        var (labelCell, span) = runs.OrderByDescending(run => run.length).ThenBy(run => run.start.Y).ThenBy(run => run.start.X).First();
        var first = Box(labelCell);
        float labelWidth = Unit * span;
        int fontSize = Math.Clamp((int)(Unit * .42f), 11, 21);
        var font = GetThemeDefaultFont();
        var texture = owner.TextureFor(card);
        if (texture != null && !main)
        {
            var textureSize = texture.GetSize();
            float scale = (Unit - 6) / Math.Max(textureSize.X, textureSize.Y);
            var size = textureSize * Math.Max(.01f, scale);
            var center = first.Position + new Vector2(labelWidth / 2, Unit / 2);
            DrawSetTransform(center, (int)card.Rotation * Mathf.Pi / 2);
            DrawTextureRect(texture, new Rect2(-size / 2, size), false, new Color(1, 1, 1, opacity));
            DrawSetTransform(Vector2.Zero);
        }
        else
        {
            string label = card.Name;
            while (fontSize > 10 && font.GetStringSize(label, fontSize: fontSize).X > labelWidth - 5) fontSize--;
            while (label.Length > 1 && font.GetStringSize(label, fontSize: fontSize).X > labelWidth - 5)
                label = label[..^1];
            DrawString(font, first.Position + new Vector2(2, Unit * .66f), label,
                HorizontalAlignment.Center, labelWidth - 4, fontSize, new Color(main ? Paper : Ink, opacity));
        }
        if (placedInBoard)
            DrawString(font, first.Position + new Vector2(2, 8), "◆", fontSize: 9, modulate: Gold);
        if (card.Stack > 1)
            DrawString(font, first.Position + new Vector2(1, Unit - 2), $"×{card.Stack}", HorizontalAlignment.Right, Unit - 3, 10, new Color(Ink, opacity));
    }
}

