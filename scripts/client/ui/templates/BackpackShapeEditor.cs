using Godot;
using System;
using System.IO;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Templates;

/// <summary>制卡器和 TCA 共用的背包画布。画布中心固定，编辑全程保留局部轴坐标。</summary>
internal static class BackpackShapeEditor
{
    internal static void Open(Control owner, TemplateCatalog catalog, CardDefine card, ShapeDefine? source,
        Action<TemplateCatalog, string> saved)
    {
        var shape = source == null ? new ShapeDefine { Type = ShapeType.Backpack } : TemplateJson.Clone(source);
        var body = catalog.GetShape(card.SizeShape) is { Type: ShapeType.Card } cardShape ? cardShape.Cells : [];
        var dialog = new Window
        {
            Title = "背包形状", Exclusive = true, Transient = true, Size = new(760, 650),
            MinSize = new(540, 460), WrapControls = true
        };
        owner.AddChild(dialog);
        dialog.CloseRequested += dialog.QueueFree;
        var root = new VBoxContainer();
        dialog.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 14);
        var header = new HFlowContainer();
        root.AddChild(header);
        var id = new LineEdit { Text = shape.ID, PlaceholderText = "形状 ID", CustomMinimumSize = new(160, 34) };
        var name = new LineEdit { Text = shape.DisplayName, PlaceholderText = "显示名称", CustomMinimumSize = new(170, 34) };
        header.AddChild(id);
        header.AddChild(name);
        var equipment = new CheckButton { Text = "标记装备格" };
        header.AddChild(equipment);
        var refs = source == null ? [] : TemplateCardStore.References(catalog, source.ID)
            .Select(pair => $"{pair.Method.DisplayName} ({pair.Method.ID}) · {pair.Level} 级").ToArray();
        var references = new ScrollContainer { CustomMinimumSize = new(0, 52) };
        root.AddChild(references);
        FlowText(references, refs.Length == 0 ? "尚无功法引用" : "原地保存会影响 " + string.Join("、", refs), 15);
        var board = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, ClipContents = true,
            MouseDefaultCursorShape = Control.CursorShape.Cross };
        root.AddChild(board);
        var status = FlowText(root, "", 16);
        FlowText(root, "左键增删格子，勾选后切换装备。圆环是原点，青色为主卡，金色为装备，红色为冲突。", 14);
        var footer = new HFlowContainer();
        root.AddChild(footer);
        float span = shape.Cells.Concat(body).Select(c => Math.Max(Math.Abs(c.X + c.Y * .5f), Math.Abs(c.Y)))
            .DefaultIfEmpty(0).Max();
        float width = Math.Clamp(190 / (span + 1), 3, 42);
        BackpackHexGrid Grid() => new(board.Size / 2 - new Vector2(width / 2, width / Mathf.Sqrt(3)), width);
        bool Marked(BackpackCell c) => shape.CellOverrides.Any(m => m.X == c.X && m.Y == c.Y);
        void Refresh()
        {
            string error = body.Count == 0 ? "请先选择主卡卡形" :
                body.Any(c => !shape.Cells.Contains(c) || Marked(c)) ? "主卡越界或压住装备格" : "主卡可放入";
            status.Text = $"有效 {shape.Cells.Count} 格 · 装备 {shape.CellOverrides.Count} 格 · {error}";
            board.QueueRedraw();
        }
        board.Draw += () =>
        {
            var grid = Grid();
            int rows = (int)(board.Size.Y / grid.RowStep / 2) + 1;
            int cols = (int)(board.Size.X / width / 2) + 1;
            for (int y = -rows; y <= rows; y++)
            for (int x = -cols; x <= cols; x++)
            {
                var cell = new BackpackCell(x, y);
                var (q, r) = BackpackCoordinates.ToAxial(cell);
                var local = new BackpackCell(q, r);
                bool active = shape.Cells.Contains(local);
                var color = body.Contains(local)
                    ? active && !Marked(local) ? UiPalette.Get("shape.first") : new Color("b94448")
                    : Marked(local) ? UiPalette.Get("detail.equipment") : active ? UiPalette.Get("shape.cell") : Colors.Transparent;
                grid.Draw(board, cell, color, UiPalette.Get("pack.edge"), 1, 1);
            }
            board.DrawArc(grid.Center(default), width * .39f, 0, Mathf.Tau, 36, UiPalette.Get("detail.value"), 2);
            if (width >= 36) board.DrawString(board.GetThemeDefaultFont(), grid.Center(default) + new Vector2(-18, 5),
                "0,0", HorizontalAlignment.Center, 36, 13, Colors.White);
        };
        board.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click) return;
            var (x, y) = BackpackCoordinates.ToAxial(Grid().Hit(click.Position));
            var cell = new BackpackCell(x, y);
            if (equipment.ButtonPressed)
            {
                if (!shape.Cells.Contains(cell)) { status.Text = "请先画出该格，再标记装备。"; return; }
                if (shape.CellOverrides.RemoveAll(m => m.X == x && m.Y == y) == 0)
                    shape.CellOverrides.Add(new() { X = x, Y = y, IsEquipCell = true });
            }
            else if (shape.Cells.Remove(cell)) shape.CellOverrides.RemoveAll(m => m.X == x && m.Y == y);
            else shape.Cells.Add(cell);
            Refresh();
        };
        void Save(bool copy)
        {
            shape.ID = id.Text.Trim();
            shape.DisplayName = name.Text.Trim();
            try
            {
                var next = TemplateCardStore.SaveShape(catalog, shape, copy ? null : source?.ID);
                dialog.QueueFree();
                saved(next, shape.ID);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                status.Text = ex.Message;
            }
        }
        FlowButton(footer, "缩小", () => { width = Math.Max(3, width * .8f); board.QueueRedraw(); });
        FlowButton(footer, "放大", () => { width = Math.Min(80, width * 1.25f); board.QueueRedraw(); });
        FlowButton(footer, "取消", dialog.QueueFree);
        if (source != null) FlowButton(footer, "另存为新 ID", () => Save(true));
        FlowButton(footer, source == null ? "保存新形状" : "保存共用形状", () => Save(false));
        Refresh();
        dialog.PopupCenteredClamped(new(760, 650), .95f);
    }
}
