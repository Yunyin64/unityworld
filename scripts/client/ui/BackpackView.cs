using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>同一张牌的绘制、命中和详情使用同一组占格。Key 标识实例或模板条目，不能用定义 ID。</summary>
internal sealed record BackpackPiece(string Key, IReadOnlyList<BackpackCell> Cells, BackpackFace Face,
    Func<CardTipData> Describe)
{
    internal bool Hidden { get; set; }
    internal float Flash { get; set; }
    internal BackpackCell? LastCell { get; init; }
}

/// <summary>共用背包场景。宿主提交真实格子和牌，编辑、扫光等专属表现可在格盘前后绘制。</summary>
public partial class BackpackView : Control
{
    /// <summary>装备格的内边线颜色。</summary>
    public Color EquipmentColor { get; set; } = UiPalette.Get("pack.equipment");
    /// <summary>本命扩展格的内边线颜色。</summary>
    public Color ExpansionColor { get; set; } = UiPalette.Get("pack.expanded");

    private readonly Dictionary<BackpackCell, BackpackPiece> occupied = new();
    private readonly HashSet<string> pinned = new();
    private IReadOnlyCollection<BackpackCell> field = [];
    private IReadOnlyList<BackpackPiece> pieces = [];
    private ObserverArtCatalog art = null!;
    private Func<BackpackHexGrid>? fit;
    private BackpackHexGrid basis;
    private Control? editor;
    private Vector2? pointer;
    private string? pressed;
    private float zoom = 1;
    private Vector2 pan;

    internal BackpackPiece? Hovered { get; private set; }
    internal string? SelectedKey { get; set; }
    internal string? MovingKey { get; set; }
    internal bool IsShelf { get; set; }
    internal Func<float>? ZoomLimit { get; set; }
    internal Func<BackpackCell, string>? CellHint { get; set; }
    internal Func<InputEventMouse, bool>? EditorInput { get; set; }
    internal Action<BackpackPiece>? OpenDetails { get; set; }
    internal event Action? DrawBackground;
    internal event Action? DrawOverlay;
    internal event Action? GridChanged;

    // 每次绘制、拖放、命中和战斗飞行都从这里拿同一套坐标。缩放以指针下的格为支点。
    internal BackpackHexGrid Grid
    {
        get
        {
            if (zoom == 1) return basis;
            var center = Size / 2;
            return basis with { Start = center + (basis.Start - center) * zoom + pan, Width = basis.Width * zoom };
        }
    }

    /// <summary>所有界面沿用战斗的格底和描边。外围装饰交给各自的页面。</summary>
    public override void _Ready()
    {
        Resized += Refit;
        MouseExited += ClearHover;
        VisibilityChanged += CloseIfHidden;
    }

    internal void Configure(ObserverArtCatalog catalog, Func<BackpackHexGrid> layout)
    {
        art = catalog;
        fit = layout;
    }

    // 只有紫府和模板接收拖放。两者均与盘面同原点，直接调用与原生拖放必须走同一条路径。
    internal void EnableEditing(Control host) => editor = host;

    /// <summary>只有编辑器实际接受拖出卡牌时才收起详情。</summary>
    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (editor == null) return default;
        var data = editor._GetDragData(atPosition);
        if (data.VariantType != Variant.Type.Nil) ClearHover();
        return data;
    }

    /// <summary>包含右键原地旋转后由 BackpackDragPreview 直接请求的重算。</summary>
    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        editor?._CanDropData(atPosition, data) == true;

    /// <summary>拖放只修改宿主自己的编辑草稿。</summary>
    public override void _DropData(Vector2 atPosition, Variant data) => editor?._DropData(atPosition, data);

    internal void Present(IReadOnlyCollection<BackpackCell> cells, IReadOnlyList<BackpackPiece> cards)
    {
        field = cells;
        pieces = cards;
        occupied.Clear();
        foreach (var piece in cards)
            foreach (var cell in piece.Cells)
                occupied[cell] = piece;
        // 固定详情只追踪当前宿主中的同一实例。紫府的固定卡窗口由持卡栏与盘面共用。
        foreach (string key in pinned.ToArray())
        {
            var piece = FindByKey(key);
            if (piece == null || !DetailTips.IsPinned(this, key))
            {
                DetailTips.ClosePinnedCard(this, key);
                pinned.Remove(key);
            }
            else DetailTips.UpdatePinnedCard(this, key, piece.Describe());
        }
        Refit();
    }

    internal void ResetBoard()
    {
        ClearHover();
        ClearPins();
        SelectedKey = MovingKey = null;
        zoom = 1;
        pan = Vector2.Zero;
        Present([], []);
    }

    internal BackpackPiece? Find(BackpackCell cell) =>
        occupied.TryGetValue(cell, out var piece) && !piece.Hidden ? piece : null;

    internal BackpackPiece? FindByKey(string key) => pieces.FirstOrDefault(piece => piece.Key == key);

    // 布局或窗口尺寸变化时才重算一次外接范围，鼠标移动和每帧扫光直接使用缓存。
    internal void Refit()
    {
        if (fit == null) return;
        var next = fit();
        bool changed = next != basis;
        basis = next;
        ClampZoom();
        if (changed && pointer.HasValue && IsInsideTree()) pointer = GetLocalMousePosition();
        RefreshHover();
        if (changed) GridChanged?.Invoke();
        QueueRedraw();
    }

    private void ClampZoom()
    {
        zoom = Mathf.Clamp(zoom, .6f, ZoomLimit?.Invoke() ?? 1.6f);
        // 装配盘面已按有效格限制最大倍率，保持居中。满幅盘面可通过在不同格上滚轮放大查看边缘。
        var span = ZoomLimit != null ? Vector2.Zero : Size * (Mathf.Max(0, zoom - 1) / 2);
        pan = pan.Clamp(-span, span);
    }

    /// <summary>悬停、同卡按下与松开、滚轮缩放、中键复位共用。专属操作先交给编辑器。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouse mouse || fit == null || GetViewport().GuiIsDragging()) return;
        if (EditorInput?.Invoke(mouse) == true)
        {
            pressed = null;
            Hovered = null;
            pointer = null;
            DetailTips.Hide(this);
            QueueRedraw();
            AcceptEvent();
            return;
        }
        pointer = mouse.Position;
        if (mouse is InputEventMouseMotion)
        {
            RefreshHover();
            return;
        }
        if (mouse is not InputEventMouseButton button) return;
        if (!IsShelf && button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.Middle)
        {
            float before = zoom;
            float step = .1f * (button.Factor > 0 ? button.Factor : 1);
            zoom = button.ButtonIndex == MouseButton.Middle ? 1 :
                Mathf.Clamp(zoom + (button.ButtonIndex == MouseButton.WheelUp ? step : -step), .6f, ZoomLimit?.Invoke() ?? 1.6f);
            var anchor = mouse.Position - Size / 2;
            pan = anchor + (pan - anchor) * (zoom / before);
            ClampZoom();
            GridChanged?.Invoke();
            RefreshHover();
            QueueRedraw();
            AcceptEvent();
            return;
        }
        if (button.ButtonIndex != MouseButton.Left) return;
        var hit = PieceAt(mouse.Position);
        if (button.Pressed) pressed = hit?.Key;
        else
        {
            if (hit != null && pressed == hit.Key)
            {
                if (OpenDetails != null) OpenDetails(hit);
                else
                {
                    DetailTips.PinCard(this, hit.Key, hit.Describe());
                    pinned.Add(hit.Key);
                }
            }
            pressed = null;
        }
        AcceptEvent();
        QueueRedraw();
    }

    private BackpackPiece? PieceAt(Vector2 position) =>
        new Rect2(Vector2.Zero, Size).HasPoint(position) && Grid.Width > 0 ? Find(Grid.Hit(position)) : null;

    internal void RefreshHover()
    {
        if (pointer is not { } point || !IsVisibleInTree() || GetViewport().GuiIsDragging()) return;
        var hit = PieceAt(point);
        if (!ReferenceEquals(Hovered, hit)) QueueRedraw();
        Hovered = hit;
        if (hit == null)
        {
            DetailTips.Hide(this);
            TooltipText = Grid.Width > 0 ? CellHint?.Invoke(Grid.Hit(point)) ?? "" : "";
        }
        else
        {
            TooltipText = "";
            DetailTips.ShowCard(this, hit.Key, hit.Describe());
        }
    }

    internal void ClearHover()
    {
        pointer = null;
        pressed = null;
        Hovered = null;
        TooltipText = "";
        DetailTips.Hide(this);
        QueueRedraw();
    }

    private void ClearPins()
    {
        if (pinned.Count == 0) return;
        DetailTips.ClearPinnedCards(this);
        pinned.Clear();
    }

    private void CloseIfHidden()
    {
        if (IsVisibleInTree()) return;
        ClearHover();
        ClearPins();
    }

    /// <summary>卸载前释放本盘面自己的提示和固定详情。</summary>
    public override void _ExitTree()
    {
        DetailTips.Hide(this);
        ClearPins();
    }

    /// <summary>所有盘面都从同一批真实格子与卡牌占格绘制，不使用矩形外接框填补空洞。</summary>
    public override void _Draw()
    {
        if (fit == null || Size.X <= 0 || Size.Y <= 0) return;
        var grid = Grid;
        if (grid.Width <= 0) return;
        DrawBackground?.Invoke();
        // 格位跟真实盘面变化。修炼预览与实战使用同一套格线规则、不同的透明度。
        string appearance = ThemeTypeVariation.ToString() == "PracticeGrid" ? "PracticeGrid" : "CellPanel";
        var fill = GetThemeColor("fill", appearance);
        var border = GetThemeColor("border", appearance);
        int stroke = GetThemeConstant("stroke", appearance);
        foreach (var cell in field)
        {
            if (IsShelf)
            {
                grid.Draw(this, cell, default, UiPalette.Get("pack.surface"), .8f);
                continue;
            }
            // 先铺至六边形边缘，再内缩画线，浅色纸面不会从深色格缝中透出。
            grid.Draw(this, cell, fill);
            grid.Draw(this, cell, default, border, stroke, 1);
            if (!cell.IsExpansionCell && !cell.IsEquipCell) continue;
            var color = cell.IsExpansionCell ? ExpansionColor : EquipmentColor;
            grid.Draw(this, cell, new Color(color, .27f), color, 2, Math.Min(3, grid.Width * .09f));
        }
        foreach (var piece in pieces)
        {
            if (piece.Hidden || piece.Cells.Count == 0) continue;
            bool selected = SelectedKey == piece.Key || MovingKey == piece.Key || pressed == piece.Key ||
                (ReferenceEquals(Hovered, piece) && !GetViewport().GuiIsDragging());
            var boxes = piece.Cells.Select(grid.Box).ToArray();
            ObserverCardPainter.Draw(this, art, piece.Face, boxes.Aggregate((a, b) => a.Merge(b)), boxes,
                grid.MainRow, selected: selected, flash: piece.Flash);
        }
        DrawOverlay?.Invoke();
    }
}
