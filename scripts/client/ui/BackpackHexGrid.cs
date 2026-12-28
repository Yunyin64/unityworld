using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>尖顶背包格。Width 是相邻两格心的横向间距，奇偶行以原主包为准。</summary>
internal readonly record struct BackpackHexGrid(Vector2 Start, float Width, int MainRow = 0)
{
    private const float Root3 = 1.7320508f;
    internal float Radius => Width / Root3;
    internal float RowStep => Width * (Root3 / 2);
    internal Vector2 CellSize => new(Width, Radius * 2);

    internal static Vector2 Extent(int columns, int rows) =>
        new(columns + (rows > 1 ? .5f : 0), (1.5f * rows + .5f) / Root3);

    internal static BackpackHexGrid Fit(Rect2 area, int columns, int rows, int mainRow = 0)
    {
        var extent = Extent(columns, rows);
        float width = Math.Max(1, Math.Min(area.Size.X / extent.X, area.Size.Y / extent.Y));
        var start = area.GetCenter() - extent * width / 2;
        if (rows == 1 && (mainRow & 1) != 0) start.X -= width / 2;
        return new(start, width, mainRow);
    }

    internal Vector2 Center(BackpackCell cell) => Start + new Vector2(
        (cell.X + .5f + ((cell.Y - MainRow) & 1) * .5f) * Width, Radius + cell.Y * RowStep);

    internal Rect2 Box(BackpackCell cell) => new(Center(cell) - CellSize / 2, CellSize);

    // 只比较上下两行各自最近的格心。等距时归上行，同行边界归右格，先定格再查是否有效。
    internal BackpackCell Hit(Vector2 point)
    {
        int row = Mathf.FloorToInt((point.Y - Start.Y - Radius) / RowStep);
        float x = (point.X - Start.X) / Width;
        int parity = (row - MainRow) & 1;
        var a = new BackpackCell(Mathf.FloorToInt(x - parity * .5f), row);
        var b = new BackpackCell(Mathf.FloorToInt(x - (1 - parity) * .5f), row + 1);
        return point.DistanceSquaredTo(Center(a)) <= point.DistanceSquaredTo(Center(b)) ? a : b;
    }

    // 形状定义是局部轴坐标，允许扩展格带负数。按真实轮廓居中，不裁掉错出的半格。
    internal static BackpackCell Local(BackpackCell axial) => BackpackCoordinates.FromAxial((axial.X, axial.Y));

    internal static BackpackHexGrid FitCells(Rect2 area, IEnumerable<BackpackCell> cells, float maxWidth, int mainRow = 0)
    {
        var unit = new BackpackHexGrid(Vector2.Zero, 1, mainRow);
        var bounds = cells.Select(unit.Box).Aggregate((a, b) => a.Merge(b));
        float width = Math.Min(maxWidth, Math.Min(area.Size.X / bounds.Size.X, area.Size.Y / bounds.Size.Y));
        return new(area.GetCenter() - bounds.GetCenter() * width, width, mainRow);
    }

    // 第 i 条边与领域层 Neighbor 的第 i 个邻格共用，从右边开始顺时针。
    internal static Vector2[] Corners(Rect2 box)
    {
        var c = box.GetCenter();
        float x = box.Size.X / 2, y = box.Size.Y / 4;
        return [c + new Vector2(x, -y), c + new Vector2(x, y), c + new Vector2(0, 2 * y),
            c + new Vector2(-x, y), c + new Vector2(-x, -y), c + new Vector2(0, -2 * y)];
    }

    internal void Draw(CanvasItem view, BackpackCell cell, Color fill, Color edge = default,
        float stroke = 1, float inset = 0, IReadOnlySet<BackpackCell>? joined = null)
    {
        var points = Corners(Box(cell).Grow(-inset));
        if (fill.A > 0) view.DrawColoredPolygon(points, fill);
        if (edge.A == 0) return;
        for (int i = 0; i < 6; i++)
        {
            if (joined?.Contains(BackpackCoordinates.Neighbor(cell, i, new(0, MainRow))) == true) continue;
            view.DrawLine(points[i], points[(i + 1) % 6], edge, stroke, true);
        }
    }

    internal void DrawOrigin(CanvasItem view, BackpackCell cell)
    {
        var extent = Vector2.One * (Width * .39f);
        view.DrawTextureRect(GameBootstrap.Assets.UiImage("shape.origin"),
            new Rect2(Center(cell) - extent, extent * 2), false, UiPalette.Get("shape.center"));
    }

    // 卡名只占用连续一段，不能跨过 L 形缺口或别的卡牌。
    internal static (BackpackCell First, int Count) LabelRow(IReadOnlySet<BackpackCell> cells)
    {
        return cells.Where(c => !cells.Contains(new(c.X - 1, c.Y))).Select(c =>
        {
            int count = 1;
            while (cells.Contains(new(c.X + count, c.Y))) count++;
            return (c, count);
        }).OrderByDescending(r => r.count).ThenBy(r => r.c.Y).ThenBy(r => r.c.X).First();
    }

    // 贴图按整张卡缩放，逐格裁切到真实轮廓。素材横竖修正与实例的六档朝向独立。
    internal static void DrawArt(CanvasItem view, Texture2D texture, Rect2 area, IEnumerable<Rect2> cells,
        int rotation, bool transpose, float alpha)
    {
        float angle = rotation * Mathf.Tau / 6 - (transpose ? Mathf.Pi / 2 : 0);
        var source = texture.GetSize();
        var axis = Vector2.Right.Rotated(angle).Abs();
        var extent = axis * source.X + new Vector2(axis.Y, axis.X) * source.Y;
        float scale = Math.Min(area.Size.X / extent.X, area.Size.Y / extent.Y);
        if (scale <= 0) return;
        var size = source * scale;
        var transform = new Transform2D(angle, area.GetCenter());
        var inverse = transform.AffineInverse();
        var half = size / 2;
        Vector2[] quad = [transform * -half, transform * new Vector2(half.X, -half.Y),
            transform * half, transform * new Vector2(-half.X, half.Y)];
        // 画多边形时 Godot 使用整张纹理的 UV，图集必须先换算到实际裁片。
        var atlas = texture as AtlasTexture;
        var sheet = atlas?.Atlas ?? texture;
        var region = atlas?.Region ?? new Rect2(Vector2.Zero, source);
        var sheetSize = sheet.GetSize();
        foreach (var cell in cells)
        foreach (var part in Geometry2D.IntersectPolygons(quad, Corners(cell)))
        {
            var uv = part.Select(p => (region.Position + ((inverse * p) / size + Vector2.One / 2) * region.Size) / sheetSize).ToArray();
            view.DrawColoredPolygon(part, new Color(Colors.White, alpha), uv, sheet);
        }
    }
}
