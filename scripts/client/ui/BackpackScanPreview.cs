using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>草稿只读取核心格序。不创建战斗、预扣灵元或预测发动结果。</summary>
internal sealed class BackpackScanPreview
{
    internal readonly IReadOnlyList<BackpackScanBatch> Batches;
    internal readonly BackpackCell? Center;
    private readonly IReadOnlyDictionary<BackpackCell, int> order;
    private readonly Dictionary<BackpackCell, (int Batch, int Step)> steps = new();
    private readonly Dictionary<BackpackCell, string> contestEnds = new();
    private readonly HashSet<BackpackCell> eventEnds = new();

    internal BackpackScanPreview(NpcBackpackData layout, CultivationDefine main, int level)
    {
        Batches = StageBackpack.BuildScanBatches(layout, main, level, out order);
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

    // 草稿只读当前目录的关键词定义，不运行局内 Lua。
    internal void AddCard(string name, IEnumerable<BackpackCell> cells, IEnumerable<string> keywords,
        Func<string, KeywordDefine?> getKeyword)
    {
        if (Last(cells) is not { } last) return;
        if (keywords.Any(id => getKeyword(id)?.UsesEventTrigger == true)) eventEnds.Add(last);
        else if (keywords.Any(id => getKeyword(id)?.StartsContest == true)) contestEnds[last] = name;
    }

    internal string Describe(BackpackCell last)
    {
        var (batch, step) = steps[last];
        if (eventEnds.Contains(last))
            return $"末格 {BackpackCoordinates.ToPosition(last)} · 第 {batch + 1} 批第 {step + 1} 格\n满灵后等指定事件，扫到末格不发动";
        var others = contestEnds.Where(p => p.Key != last && steps[p.Key].Batch == batch)
            .OrderBy(p => order[p.Key]).Select(p => $"{p.Value}{BackpackCoordinates.ToPosition(p.Key)}");
        var competition = contestEnds.ContainsKey(last) ? string.Join("、", others) : "";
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
                var edge = cell == end ? UiPalette.Get("scan.end") : cell == batch[0] ? UiPalette.Get("scan.start") : UiPalette.Get("scan.edge");
                grid.Draw(view, at, UiPalette.Get("scan.fill"), edge, cell == end ? 3 : 1.4f, 1.5f);
            }
        }
        if (Center is not { } center) return;
        var mark = grid.Center(new(center.X + offset.X, center.Y + offset.Y)) + Vector2.Down * grid.Width * .26f;
        var size = Vector2.One * Math.Min(14, grid.Width * .29f);
        view.DrawTextureRect(GameBootstrap.Assets.UiImage("scan.origin"), new Rect2(mark - size / 2, size),
            false, UiPalette.Get("detail.value"));
    }
}
