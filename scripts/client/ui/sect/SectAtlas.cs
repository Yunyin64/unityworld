using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Domain;
using Hex = Xianxia.Client.Exploration.ExplorationHexProjection;

namespace Xianxia.Client.UI.SectWorld;

/// <summary>玩家组织查看主位面的镜头。点击只报告所指的格子或组织，地图不下达行动。</summary>
public partial class SectAtlas : Control
{
    internal event Action<TileId>? TilePressed;
    internal event Action<TileId?>? HoverChanged;
    internal event Action<string>? ScaleChanged;
    internal event Action<int>? SectPressed;

    private const float DetailEdge = 31f;
    private const float MaxEdge = 108f;
    private SectAtlasData data = null!;
    private TileId selected;
    private TileId? hovered, clicked;
    private IReadOnlyList<TileId> route = [];
    private bool regions = true, sects = true, sites = true, people = true;
    private bool fitting;
    private MouseButton dragButton;
    private bool dragging;
    private Vector2 pressAt, pressFocus;

    // 镜头位置使用边长为 1 的探索投影坐标。放大、平移与反查始终走同一套六边形。
    private Vector2 focus;
    private float edge;
    private Vector2 Origin => Size * .5f - focus * edge;
    private float FitEdge => Mathf.Clamp(Mathf.Min((Size.X - 36) / worldBounds.Size.X,
        (Size.Y - 36) / worldBounds.Size.Y), .1f, MaxEdge);
    private Vector2 Project(TileId tile) => Origin + Hex.Project(tile, edge);
    private string ScaleName => fitting ? "全境" : edge < 7 ? "山河" : edge < 18 ? "州郡" :
        edge < DetailEdge ? "山川" : "地格";

    /// <summary>完全剪裁到画布窗口内，外部面板不参与地图的点选和拖拽。</summary>
    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        MouseForcePassScrollEvents = false;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        Resized += ResizeView;
        MouseExited += () => SetHover(null);
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree()) return;
            dragButton = default;
            dragging = false;
            SetHover(null);
        };
    }

    internal void Bind(SectAtlasData value)
    {
        bool newWorld = !ReferenceEquals(data?.Plane, value.Plane);
        data = value;
        clicked = null;
        if (newWorld)
        {
            BakeTerrain();
            selected = data.Origin;
            focus = Hex.Project(selected, 1);
            edge = Mathf.Max(11, FitEdge);
            fitting = false;
            route = [];
        }
        RefreshPlaces();
        ShowMembers(null);
        RefreshAura();
        SetHover(null);
        ResizeView();
    }

    internal void SetLayers(bool regions, bool sects, bool sites, bool people)
    {
        (this.regions, this.sects, this.sites, this.people) = (regions, sects, sites, people);
        QueueRedraw();
    }

    internal void SetRoute(IReadOnlyList<TileId> route)
    {
        this.route = route;
        // 长途规划要同时看得见人、绕行的地形和目标，短程沿用当前比例。
        if (route.Count > 1 && !fitting) Frame(route, edge);
        QueueRedraw();
    }

    private void Frame(IReadOnlyList<TileId> points, float preferredEdge)
    {
        var bounds = new Rect2(Hex.Project(points[0], 1), Vector2.Zero);
        foreach (var point in points) bounds = bounds.Expand(Hex.Project(point, 1));
        var span = bounds.Size + new Vector2(2, Hex.RowSpacing);
        float fit = Mathf.Min((Size.X - 112) / span.X, (Size.Y - 112) / span.Y);
        if (fit <= FitEdge) FitWorld();
        else
        {
            fitting = false;
            edge = Mathf.Min(preferredEdge, fit);
            focus = bounds.GetCenter();
            CameraChanged();
        }
    }

    internal void SelectTile(TileId tile)
    {
        selected = tile;
        QueueRedraw();
    }

    internal void FocusTile(TileId tile, bool closeUp)
    {
        selected = tile;
        if (closeUp) edge = Mathf.Max(edge, 60);
        if (closeUp || !fitting) focus = Hex.Project(tile, 1);
        fitting = edge <= FitEdge;
        CameraChanged();
    }

    internal void FitWorld()
    {
        fitting = true;
        focus = worldBounds.GetCenter();
        edge = FitEdge;
        CameraChanged();
    }

    internal void ZoomStep(int delta) => ZoomAt(Size * .5f, delta);

    private void ResizeView()
    {
        if (data == null) return;
        if (fitting || edge <= FitEdge) FitWorld();
        else CameraChanged();
    }

    private void ZoomAt(Vector2 anchor, int steps)
    {
        float next = Mathf.Clamp(edge * Mathf.Pow(1.36f, steps), FitEdge, MaxEdge);
        if (next <= FitEdge) { FitWorld(); return; }
        // 保持鼠标下的地图位置不动。按钮缩放以窗口中心为锚。
        focus = LimitFocus(focus + (anchor - Size * .5f) * (1 / edge - 1 / next));
        edge = next;
        fitting = false;
        CameraChanged();
    }

    private void CameraChanged()
    {
        SetHover(null);
        ScaleChanged?.Invoke(ScaleName);
        QueueRedraw();
    }

    private void Pan(Vector2 at)
    {
        if (fitting) return;
        focus = LimitFocus(pressFocus - (at - pressAt) / edge);
        QueueRedraw();
    }

    private Vector2 LimitFocus(Vector2 target)
    {
        // 主地图是 odd-r 矩形。只按斜投影的外接框限制，会让镜头滑到四角的空白区。
        float q = target.X / 1.5f;
        float r = target.Y / Hex.RowSpacing - q * .5f;
        float column = Math.Clamp(q + r * .5f, 0, data.Plane.Width - .5f);
        r = Math.Clamp(r, 0, data.Plane.Height - 1);
        q = column - r * .5f;
        return new Vector2(q * 1.5f, (r + q * .5f) * Hex.RowSpacing);
    }

    private TileId? CellAt(Vector2 point)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)) return null;
        var tile = Hex.Unproject(point - Origin, edge);
        return data.Plane.Tiles.ContainsKey(tile) ? tile : null;
    }

    private void SetHover(TileId? tile)
    {
        if (hovered == tile) return;
        hovered = tile;
        HoverChanged?.Invoke(tile);
        QueueRedraw();
    }

    /// <summary>滚轮随指针变焦，拖动移图。松开时确认单击，避免拖图途中选中经过的地格。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (data == null) return;
        if (input is InputEventMouseMotion motion)
        {
            if (dragButton != default && (dragging || motion.Position.DistanceSquaredTo(pressAt) > 25))
            {
                dragging = true;
                SetHover(null);
                Pan(motion.Position);
                return;
            }
            var banner = BannerAt(motion.Position);
            MouseDefaultCursorShape = banner.HasValue ? CursorShape.PointingHand : CursorShape.Arrow;
            SetHover(banner?.Tile ?? CellAt(motion.Position));
            return;
        }
        if (input is not InputEventMouseButton mouse) return;
        AcceptEvent();
        if (mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (mouse.Pressed && dragButton == default)
                ZoomAt(mouse.Position, mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
            return;
        }
        if (mouse.ButtonIndex is not (MouseButton.Left or MouseButton.Middle or MouseButton.Right)) return;
        if (mouse.Pressed)
        {
            if (mouse.ButtonIndex == MouseButton.Left && mouse.DoubleClick)
            {
                // 首击后详情栏可能展开，原指针下的地格已经改变。以首次确认的格子为准。
                if (clicked == selected) FocusTile(selected, true);
                return;
            }
            dragButton = mouse.ButtonIndex;
            dragging = false;
            pressAt = mouse.Position;
            pressFocus = focus;
            return;
        }
        if (mouse.ButtonIndex != dragButton) return;
        dragButton = default;
        if (dragging || mouse.ButtonIndex != MouseButton.Left)
        {
            dragging = false;
            return;
        }
        clicked = null;
        if (BannerAt(mouse.Position) is { } mark) SectPressed?.Invoke(mark.Id);
        else if (CellAt(mouse.Position) is { } cell)
        {
            clicked = cell;
            SelectTile(cell);
            TilePressed?.Invoke(cell);
        }
    }

    /// <summary>地貌、地标、路线和标注按层绘制。没有逐格节点或每帧刷新。</summary>
    public override void _Draw()
    {
        if (data == null || !Size.IsFinite() || Size.X <= 0 || Size.Y <= 0) return;
        PaintTerrain();
        PaintSites();
        PaintRoute();
        Highlight(selected, Gold);
        if (hovered is { } cell && cell != selected) Highlight(cell, JadeWhite);
        PaintLabels();
    }
}
