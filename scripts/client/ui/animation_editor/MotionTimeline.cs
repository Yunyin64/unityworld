using Godot;
using System;

namespace Xianxia.Client.UI;

/// <summary>在同一时间轴上分别操作播放头、起帧和末帧。</summary>
public partial class MotionTimeline : Control
{
    internal event Action<int, int>? FrameChanged;
    internal int Last, Start, End, Current;
    internal bool Available, ShowRange;
    private int dragLane = -1;
    private const float Padding = 14;

    /// <summary>显示选段和当前帧，三个手柄在各自的可点击轨道。</summary>
    public override void _Draw()
    {
        var rail = UiPalette.Get("surface.edge");
        var accent = UiPalette.Get("status.selection");
        float x = PositionOf(Current);
        DrawLine(new(Padding, 37), new(Size.X - Padding, 37), rail, 2);
        if (!Available) return;
        if (ShowRange)
        {
            float start = PositionOf(Start);
            float end = PositionOf(End);
            DrawLine(new(start, 18), new(end, 18), accent, 3);
            DrawRect(new Rect2(start - 4, 5, 8, 14), accent);
            DrawRect(new Rect2(end - 4, 19, 8, 9), accent);
        }
        DrawLine(new(x, 30), new(x, 53), UiPalette.Get("status.accent"), 3);
        DrawCircle(new(x, 37), 5, UiPalette.Get("status.accent"));
    }

    /// <summary>时间轴接受拖动与左右键逐帧定位。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (!Available) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                GrabFocus();
                dragLane = !ShowRange || button.Position.Y >= 29 ? 0 : button.Position.Y < 18 ? 1 : 2;
                MoveHandle(button.Position.X);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                dragLane = -1;
                break;
            case InputEventMouseMotion motion when dragLane >= 0:
                MoveHandle(motion.Position.X);
                break;
            case InputEventKey { Pressed: true } key when key.Keycode is Key.Left or Key.Right:
                FrameChanged?.Invoke(0, Current + (key.Keycode == Key.Left ? -1 : 1));
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    private float PositionOf(int frame) => Padding + (Size.X - Padding * 2) * frame / Math.Max(1, Last);

    private void MoveHandle(float x) => FrameChanged?.Invoke(dragLane,
        Mathf.RoundToInt(Mathf.Clamp((x - Padding) / Math.Max(1, Size.X - Padding * 2), 0, 1) * Last));
}
