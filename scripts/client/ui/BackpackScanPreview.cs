using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.UI;

/// <summary>草稿只读取核心格序。不创建战斗、预扣灵元或预测发动结果。</summary>
internal sealed class BackpackScanPreview
{
    internal readonly IReadOnlyList<BackpackScanBatch> Batches;
    internal readonly BackpackCell? Center;
    private readonly IReadOnlyDictionary<BackpackCell, int> order;
    private readonly Dictionary<BackpackCell, (int Batch, int Step)> steps = new();
    private readonly Dictionary<BackpackCell, string> activeEnds = new();

    internal BackpackScanPreview(NpcBackpackData layout, CultivationDefine main, int level)
    {
        Batches = CombatBackpack.BuildScanBatches(layout, main, level, out order);
        Center = layout.ToLevelDefinition(level, main).ScanCenter;
        for (int batch = 0; batch < Batches.Count; batch++)
        for (int step = 0; step < Batches[batch].Cells.Count; step++)
            steps.Add(Batches[batch].Cells[step], (batch, step));
    }

    internal static string ModeName(BackpackScanMode mode) => mode switch
    {
        BackpackScanMode.TopDown => "从上到下",
        BackpackScanMode.LeftToRight => "从左到右",
        BackpackScanMode.Outward => "从功法格扩圈",
        _ => ""
    };

    internal string Summary => $"{ModeName(Batches[0].Mode)} · {Batches.Count} 批" +
        (Center is { } center ? $" · 圆心 {BackpackCoordinates.ToPosition(center)}" : "");

    internal BackpackCell? Last(IEnumerable<BackpackCell> cells)
    {
        BackpackCell? last = null;
        foreach (var cell in cells)
        {
            if (!order.ContainsKey(cell)) return null;
            if (!last.HasValue || order[cell] > order[last.Value]) last = cell;
        }
        return last;
    }

    internal void AddActive(string name, IEnumerable<BackpackCell> cells)
    {
        if (Last(cells) is { } last) activeEnds[last] = name;
    }

    internal string Describe(BackpackCell last)
    {
        var (batch, step) = steps[last];
        var others = activeEnds.Where(p => p.Key != last && steps[p.Key].Batch == batch)
            .OrderBy(p => order[p.Key]).Select(p => $"{p.Value}{BackpackCoordinates.ToPosition(p.Key)}");
        var competition = activeEnds.ContainsKey(last) ? string.Join("、", others) : "";
        return $"末格 {BackpackCoordinates.ToPosition(last)} · 第 {batch + 1} 批第 {step + 1} 格" +
            (competition.Length == 0 ? "" : $"\n同批争用　{competition}");
    }

    // 只勾出当前关注的批次与末格，格序留在详情里。
    internal void Draw(Control view, BackpackHexGrid grid, BackpackCell offset, BackpackCell? last)
    {
        if (last is { } end)
        {
            var batch = Batches[steps[end].Batch].Cells;
            foreach (var cell in batch)
            {
                var at = new BackpackCell(cell.X + offset.X, cell.Y + offset.Y);
                var edge = new Color(cell == end ? "ffe19c" : cell == batch[0] ? "3f856c" : "ad8855");
                grid.Draw(view, at, new Color("f7d97d28"), edge, cell == end ? 3 : 1.4f, 1.5f);
            }
        }
        if (Center is not { } center) return;
        var mark = grid.Center(new(center.X + offset.X, center.Y + offset.Y)) + Vector2.Down * grid.Width * .26f;
        view.DrawCircle(mark, Math.Min(6, grid.Width * .13f), new Color("ffda79"));
        view.DrawCircle(mark, Math.Min(3, grid.Width * .06f), new Color("604127"));
    }
}
