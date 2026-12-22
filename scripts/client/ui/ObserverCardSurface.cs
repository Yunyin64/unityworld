using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>按六向共边剔除内部描线。每个矩形仅提供对应六边格的外框。</summary>
internal static class ObserverCardSurface
{
    internal static IEnumerable<(Vector2 From, Vector2 To)> Outline(IReadOnlyList<CellSnapshot> occupied,
        IReadOnlyList<Rect2> boxes, int mainRow)
    {
        var body = occupied.Select(cell => new BackpackCell(cell.X, cell.Y)).ToHashSet();
        for (int i = 0; i < occupied.Count; i++)
        {
            var cell = new BackpackCell(occupied[i].X, occupied[i].Y);
            var vertices = BackpackHexGrid.Corners(boxes[i]);
            for (int side = 0; side < 6; side++)
                if (!body.Contains(BackpackCoordinates.Neighbor(cell, side, new(0, mainRow))))
                    yield return (vertices[side], vertices[(side + 1) % 6]);
        }
    }

    // 飞入点取离整张卡重心最近的真格心。缺口或中空处不能作为落点。
    internal static Vector2 Anchor(BackpackHexGrid grid, IReadOnlyList<PresentationCell> cells)
    {
        var centers = cells.Select(c => grid.Center(new(c.X, c.Y))).ToArray();
        var mean = centers.Aggregate(Vector2.Zero, (sum, p) => sum + p) / centers.Length;
        return centers.MinBy(p => p.DistanceSquaredTo(mean));
    }

    // 尖顶六边形上下边均为折线。直接取两侧截高，跨中轴时再补上下顶点。
    // 分界与格边重合时不提交零宽多边形，避免相邻色块出现细缝。
    internal static Vector2[] Slice(Rect2 cell, float left, float right)
    {
        var center = cell.GetCenter();
        left = Math.Max(left, cell.Position.X);
        right = Math.Min(right, cell.End.X);
        if (right - left < .001f) return [];
        if (Math.Abs(left - center.X) < .001f) left = center.X;
        if (Math.Abs(right - center.X) < .001f) right = center.X;
        float Half(float x) => cell.Size.Y * .5f * (1 - Math.Abs(x - center.X) / cell.Size.X);
        var a = new Vector2(left, center.Y - Half(left));
        var b = new Vector2(right, center.Y - Half(right));
        var c = new Vector2(right, center.Y + Half(right));
        var d = new Vector2(left, center.Y + Half(left));
        return left < center.X && center.X < right
            ? [a, new(center.X, cell.Position.Y), b, c, new(center.X, cell.End.Y), d]
            : [a, b, c, d];
    }
}
