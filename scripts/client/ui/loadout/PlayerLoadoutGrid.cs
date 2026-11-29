using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>两侧卡栏与中央格盘使用相同的形状、命中和拖放逻辑。</summary>
public partial class PlayerLoadoutGrid : Control
{
    private static readonly Color Paper = new("#eee8d9");
    private static readonly Color Outline = new("#b7af98");
    private static readonly Color ShelfLines = new("#cbc3ae");
    private static readonly Color Jade = new("#3f7062");
    private static readonly Color Gold = new("#916641");
    private static readonly Color Ink = new("#263e38");
    private static readonly Texture2D Portrait = GD.Load<Texture2D>("res://assets/art/ui/loadout/cultivator.png");

    private PlayerCardLoadout owner = null!;
    private string zone = "";
    private PlayerLoadoutView? layout;
    private readonly Dictionary<Vector2I, PlayerLoadoutCardView> occupied = new();
    private readonly List<(PlayerLoadoutCardView Card, Vector2I Anchor)> placements = new();
    private HashSet<Vector2I> field = new();
    private int columns = PlayerCardLoadout.ShelfWidth;
    private PlayerLoadoutCategory filter = PlayerLoadoutCategory.All;
    private PlayerLoadoutCardView? pressed;
    private Vector2I? hoverCell;
    private Vector2I[] preview = [];
    private bool previewValid;

    internal int Rows { get; private set; } = 6;
    private bool IsBoard => zone == "board";
    private float Unit => IsBoard
        ? Math.Min(Size.X * .485f / columns, Math.Max(0, Size.Y - 48) / Rows)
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
        filter = category;
        Fill(cards, card => card.ShelfPosition);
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
        foreach (var card in cards)
        {
            if (position(card) is not { } anchor) continue;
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
        if (Unit <= 0 || !occupied.TryGetValue(Hit(position), out var card) || IsDimmed(card)) return null;
        return card;
    }

    private bool IsDimmed(PlayerLoadoutCardView card) =>
        !IsBoard && filter != PlayerLoadoutCategory.All && card.Category != filter;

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
            if (hit != null) owner.TakeOff(hit);
            DetailTips.Hide(this);
            AcceptEvent();
        }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        var card = CardAt(atPosition);
        if (card == null || card.IsEquipmentForm || owner.ActorId is not int actorId ||
            IsBoard && card.Id == layout?.MainCardId)
            return default;
        pressed = null;
        DetailTips.Hide(this);
        var anchor = IsBoard ? card.BoardPosition : card.ShelfPosition;
        if (anchor == null) return default;
        var previewLabel = new Label { Text = card.Name, MouseFilter = MouseFilterEnum.Ignore };
        previewLabel.AddThemeColorOverride("font_color", Ink);
        previewLabel.AddThemeColorOverride("font_shadow_color", Paper);
        previewLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        SetDragPreview(previewLabel);
        return new Godot.Collections.Dictionary
        {
            ["player_loadout_actor"] = actorId,
            ["player_loadout_card"] = card.Id,
            ["grab"] = Hit(atPosition) - Point(anchor.Value),
            ["source"] = zone
        };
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

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        bool accepts = ReadDrop(atPosition, data, out int id, out var anchor);
        preview = [];
        if (accepts && owner.FindCard(id) is { } card)
        {
            preview = Cells(card, anchor).ToArray();
            // 按实际形状绘制预览，提交时再校验完整配装。
            previewValid = IsBoard && anchor == Dantian && card.IsGongFa ||
                preview.All(cell => cell.X >= 0 && cell.Y >= 0 && cell.X < columns && cell.Y < Rows &&
                    (!IsBoard || field.Contains(cell) == field.Contains(anchor)) &&
                    (!occupied.TryGetValue(cell, out var item) || item.Id == id));
        }
        QueueRedraw();
        return accepts;
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (ReadDrop(atPosition, data, out int id, out var anchor))
            owner.Place(id, new BackpackPosition(anchor.X + 1, anchor.Y + 1), zone);
        preview = [];
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd) return;
        pressed = null;
        preview = [];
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
            if (IsBoard && !active)
            {
                DrawDashedLine(box.Position, box.Position + new Vector2(Unit, 0), Outline, 1, 3);
                DrawDashedLine(box.Position, box.Position + new Vector2(0, Unit), Outline, 1, 3);
                if (x == columns - 1) DrawDashedLine(box.Position + new Vector2(Unit, 0), box.End, Outline, 1, 3);
                if (y == Rows - 1) DrawDashedLine(box.Position + new Vector2(0, Unit), box.End, Outline, 1, 3);
            }
            else
            {
                if (active) DrawRect(box, new Color(Paper, .77f));
                DrawRect(active ? box : box.Grow(-.5f), active ? Jade : ShelfLines, false, active ? 1.8f : 1);
            }
        }
        foreach (var (card, anchor) in placements) DrawCard(card, anchor);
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
        bool focused = hoverCell is { } h && cells.Contains(h) && !IsDimmed(card);
        float alpha = IsDimmed(card) ? .22f : 1;
        bool main = card.Id == layout?.MainCardId;
        Color tone = IsBoard && !card.IsField || main ? Gold : Jade;
        Color fill = main ? Gold : Paper.Lerp(tone, focused ? .43f : .21f);
        foreach (var cell in cells)
        {
            var box = Box(cell);
            DrawRect(box.Grow(-.7f), new Color(fill, alpha));
            var right = new Vector2(Unit, 0);
            var down = new Vector2(0, Unit);
            Color line = new(tone, alpha);
            if (!cells.Contains(cell + Vector2I.Up)) DrawLine(box.Position, box.Position + right, line, 1.6f);
            if (!cells.Contains(cell + Vector2I.Left)) DrawLine(box.Position, box.Position + down, line, 1.6f);
            if (!cells.Contains(cell + Vector2I.Right)) DrawLine(box.Position + right, box.End, line, 1.6f);
            if (!cells.Contains(cell + Vector2I.Down)) DrawLine(box.Position + down, box.End, line, 1.6f);
        }

        var labelCell = cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).First();
        var first = Box(labelCell);
        int fontSize = Math.Clamp((int)(Unit * .42f), 11, 21);
        var font = GetThemeDefaultFont();
        var texture = owner.TextureFor(card);
        if (texture != null && !main)
        {
            var textureSize = texture.GetSize();
            float scale = (Unit - 6) / Math.Max(textureSize.X, textureSize.Y);
            var size = textureSize * Math.Max(.01f, scale);
            DrawTextureRect(texture, new Rect2(first.GetCenter() - size / 2, size), false, new Color(1, 1, 1, alpha));
        }
        else
        {
            string label = card.Name;
            while (fontSize > 10 && font.GetStringSize(label, fontSize: fontSize).X > Unit - 3) fontSize--;
            if (font.GetStringSize(label, fontSize: fontSize).X > Unit - 3 && label.Length > 1)
                label = label[..1];
            DrawString(font, first.Position + new Vector2(1, Unit * .66f), label,
                HorizontalAlignment.Center, Unit - 2, fontSize, new Color(main ? Paper : Ink, alpha));
        }
        if (!IsBoard && card.BoardPosition.HasValue)
            DrawString(font, first.Position + new Vector2(2, 8), "◆", fontSize: 9, modulate: new Color(Gold, alpha));
        if (card.Stack > 1)
            DrawString(font, first.Position + new Vector2(1, Unit - 2), $"×{card.Stack}", HorizontalAlignment.Right, Unit - 3, 10, new Color(Ink, alpha));
    }
}

