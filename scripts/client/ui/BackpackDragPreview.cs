using Godot;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>拖动期间保留指针与形状中心的初始偏移，并让轮廓与落点预览使用同一个朝向。</summary>
internal sealed partial class BackpackDragPreview : Control
{
    private Godot.Collections.Dictionary payload = null!;
    private IReadOnlyList<BackpackCell> initial = null!;
    private IReadOnlyList<BackpackCell> expansion = null!;
    internal IReadOnlyList<BackpackCell> Body { get; private set; } = [];
    private BackpackCell grabOffset;
    private float step;
    private Control? target;

    internal static Variant Start(Control source, Godot.Collections.Dictionary data, IReadOnlyList<BackpackCell> body,
        IReadOnlyList<BackpackCell> extra, BackpackRotation rotation, BackpackCell? grab = null, float cellSize = 18)
    {
        if (body.Count == 0) return default;
        var current = BackpackCoordinates.Rotate(body, body, rotation);
        var selected = grab ?? current.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).First();
        var preview = new BackpackDragPreview
        {
            payload = data, initial = body, expansion = extra, step = cellSize,
            grabOffset = selected, MouseFilter = MouseFilterEnum.Ignore
        };
        data["grab"] = new Vector2I(selected.X, selected.Y);
        preview.SetRotation(rotation);
        source.SetDragPreview(preview);
        return data;
    }

    internal static BackpackRotation RotationOf(Variant data, BackpackRotation fallback = BackpackRotation.None) =>
        data.AsGodotDictionary().TryGetValue("rotation", out var value) ? (BackpackRotation)value.AsInt32() : fallback;

    internal static void TrackTarget(Variant data, Control current, float width)
    {
        var payload = data.AsGodotDictionary();
        if (payload.TryGetValue("preview", out var value) && value.AsGodotObject() is BackpackDragPreview drag)
        {
            drag.target = current;
            drag.step = width;
            drag.QueueRedraw();
        }
    }

    // 起拖偏移固定在指针和中心之间，转向不改变偏移。
    internal static BackpackPosition GrabAnchor(BackpackCell hit, BackpackCell origin, Variant data)
    {
        var offset = data.AsGodotDictionary()["grab"].AsVector2I();
        return BackpackCoordinates.CenterAt(hit, new(offset.X, offset.Y), origin);
    }

    private void SetRotation(BackpackRotation rotation)
    {
        Body = BackpackCoordinates.Rotate(initial, initial, rotation);
        payload["rotation"] = (int)rotation;
        payload["preview"] = this;
        QueueRedraw();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Right } button ||
            !GetViewport().GuiIsDragging()) return;
        // 在原生 GUI 处理右键前消费输入，避免取下卡牌或结束正在进行的拖动。
        GetViewport().SetInputAsHandled();
        if (!button.Pressed) return;
        SetRotation((BackpackRotation)(((int)RotationOf(payload) + 1) % 6));
        if (IsInstanceValid(target) && new Rect2(Vector2.Zero, target!.Size).HasPoint(target.GetLocalMousePosition()))
            target._CanDropData(target.GetLocalMousePosition(), payload);
    }

    public override void _Draw()
    {
        BackpackRotation rotation = RotationOf(payload);
        var body = Body;
        var grab = grabOffset;
        var grid = new BackpackHexGrid(-new Vector2(step / 2, step / Mathf.Sqrt(3)), step);
        foreach (var cell in body.Concat(BackpackCoordinates.Rotate(initial, expansion, rotation)))
        {
            var local = BackpackHexGrid.Local(new(cell.X - grab.X, cell.Y - grab.Y));
            grid.Draw(this, local, body.Contains(cell) ? UiPalette.Get("pack.drag") : UiPalette.Get("pack.expansion"), UiPalette.Get("pack.edge"), 1, 1);
        }
    }
}
