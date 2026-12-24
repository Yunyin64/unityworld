using Godot;
using System;

namespace Xianxia.Client.UI.ArtLibrary;

/// <summary>图片画布共用一套视图换算，标点和试摆分别操作各自的坐标。</summary>
public partial class ArtImageCanvas : Control
{
    internal Texture2D? Texture;
    internal Rect2 Bounds;
    internal Rect2 Frame;
    internal bool ShowFrame;
    internal bool Overflow;
    internal bool ShowPose;
    internal bool HideTexture;
    internal Transform2D Pose;
    internal Vector2?[] Points = [null, null];
    internal string[] Labels = ["", ""];
    internal int Selected = -1;
    internal bool EditingPoints;
    internal Action<Rect2I>? Crop;
    internal Action<int, Vector2>? MovePoint;
    internal Action? BeginMove;
    internal Action? EndMove;
    internal Action? HistoryUndo;
    internal Action? HistoryRedo;

    private float zoom = 1;
    private Vector2 pan;
    private bool panning;
    private bool dragging;
    private Vector2? cropStart;
    private Rect2? cropPreview;

    private Vector2 Display(Vector2 point) => point * zoom + pan;
    private Vector2 Pixel(Vector2 position) => (position - pan) / zoom;

    internal void Fit()
    {
        if (!Bounds.HasArea() || Size.X < 1 || Size.Y < 1) return;
        var area = ShowFrame ? Frame.Merge(Bounds) : Bounds;
        zoom = Mathf.Clamp(Mathf.Min((Size.X - 32) / area.Size.X, (Size.Y - 32) / area.Size.Y), .01f, 8f);
        pan = Size / 2 - area.GetCenter() * zoom;
        QueueRedraw();
    }

    /// <summary>按屏幕尺寸绘制棋盘，并使用同一变换绘制贴图、边界和关节。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), UiPalette.Get("surface.canvas"));
        for (int y = 0; y < Size.Y; y += 16)
        for (int x = (y / 16 % 2) * 16; x < Size.X; x += 32)
            DrawRect(new Rect2(x, y, 16, 16), UiPalette.Get("surface.field"));

        if (Texture != null && !HideTexture)
        {
            var view = new Transform2D(new Vector2(zoom, 0), new Vector2(0, zoom), pan);
            DrawSetTransformMatrix(ShowPose ? view * Pose : view);
            DrawTextureRect(Texture, Bounds, false);
            DrawSetTransformMatrix(Transform2D.Identity);
        }

        if (cropPreview is { } preview)
            DrawRect(new Rect2(Display(preview.Position), preview.Size * zoom), UiPalette.Get("status.selection"), false, 2);
        if (ShowFrame)
            DrawRect(new Rect2(Display(Frame.Position), Frame.Size * zoom), Overflow ? UiPalette.Get("status.errorLight") : UiPalette.Get("surface.edge"), false, 2);
        var accent = UiPalette.Get("status.selection");
        if (Points[0] is { } a && Points[1] is { } b)
        {
            Vector2 start = Display(a), end = Display(b);
            DrawLine(start, end, accent, 2, true);
            var dir = (end - start).Normalized();
            if (start.DistanceTo(end) > 16)
            {
                var tip = end - dir * 9;
                DrawColoredPolygon([tip, tip - dir * 10 + dir.Orthogonal() * 5, tip - dir * 10 - dir.Orthogonal() * 5], accent);
            }
        }
        for (int i = 0; i < Points.Length; i++)
        {
            if (Points[i] is not { } point) continue;
            var display = Display(point);
            DrawCircle(display, i == Selected ? 8 : 6, accent, true, -1, true);
            DrawCircle(display, 3, UiPalette.Get("surface.ink"));
            DrawString(GetThemeDefaultFont(), display + new Vector2(10, -10), Labels[i], fontSize: UiPalette.FontSize("body"), modulate: accent);
        }
    }

    /// <summary>滚轮缩放，中键平移，左键移动控制点，方向键以原图像素为步长。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton mouse)
        {
            if (mouse.Pressed && mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Vector2 anchor = Pixel(mouse.Position);
                zoom = Mathf.Clamp(zoom * (mouse.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f), .01f, 64f);
                pan = mouse.Position - anchor * zoom;
            }
            else if (mouse.ButtonIndex == MouseButton.Middle) panning = mouse.Pressed;
            else if (mouse.ButtonIndex == MouseButton.Left && Crop != null)
            {
                if (mouse.Pressed) cropStart = Pixel(mouse.Position);
                else if (cropPreview is { } preview)
                {
                    var area = new Rect2I((Vector2I)preview.Position.Floor(), (Vector2I)preview.End.Ceil() - (Vector2I)preview.Position.Floor());
                    if (area.HasArea()) Crop(area);
                    cropPreview = null;
                    cropStart = null;
                }
                else cropStart = null;
            }
            else if (mouse.ButtonIndex == MouseButton.Left && EditingPoints)
            {
                if (mouse.Pressed)
                {
                    GrabFocus();
                    int hit = Array.FindIndex(Points, p => p.HasValue && Display(p.Value).DistanceTo(mouse.Position) <= 12);
                    if (hit < 0 && !ShowPose && Bounds.HasPoint(Pixel(mouse.Position)))
                        hit = Array.FindIndex(Points, p => !p.HasValue);
                    if (hit < 0) return;
                    Selected = hit;
                    dragging = true;
                    BeginMove?.Invoke();
                    if (!Points[hit].HasValue) MovePoint?.Invoke(hit, Pixel(mouse.Position));
                }
                else if (dragging)
                {
                    dragging = false;
                    EndMove?.Invoke();
                }
            }
            else return;
        }
        else if (input is InputEventMouseMotion cropMotion && cropStart is { } first && Crop != null)
        {
            var end = Pixel(cropMotion.Position);
            cropPreview = new Rect2(first.Min(end), (end - first).Abs());
        }
        else if (input is InputEventMouseMotion motion && (panning || dragging))
        {
            if (panning) pan += motion.Relative;
            if (dragging) MovePoint?.Invoke(Selected, Pixel(motion.Position));
        }
        else if (input is InputEventKey { Pressed: true } key && EditingPoints && !ShowPose)
        {
            if (key.CtrlPressed && key.Keycode is Key.Z or Key.Y)
            {
                if (key.Keycode == Key.Y || key.ShiftPressed) HistoryRedo?.Invoke();
                else HistoryUndo?.Invoke();
            }
            else if (Selected >= 0 && Points[Selected] is { } point)
            {
                var step = key.Keycode switch
                {
                    Key.Left => Vector2.Left, Key.Right => Vector2.Right,
                    Key.Up => Vector2.Up, Key.Down => Vector2.Down, _ => Vector2.Zero
                };
                if (step == Vector2.Zero) return;
                BeginMove?.Invoke();
                MovePoint?.Invoke(Selected, point + step);
                EndMove?.Invoke();
            }
            else return;
        }
        else return;
        QueueRedraw();
        AcceptEvent();
    }
}
