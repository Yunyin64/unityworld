using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>只画投影后的真实格，不持有定义、实例或战斗状态。消耗的顺序和实付数由调用方提供。</summary>
internal static class SharedCardFace
{
    // null 是装配需求；负数是未知快照，不能画成未充。
    internal readonly record struct Cost(string Element, int Required, int? Current = null);
    private static readonly Color Ink = UiPalette.Get("card.ink"), Paper = UiPalette.Get("text.onSurface"), Brass = UiPalette.Get("card.edge");
    private static readonly Color SelectionPoint = UiPalette.Get("card.selectionPoint");
    private static readonly Color Jade = UiPalette.Get("status.success"), Rust = UiPalette.Get("status.error");
    private static StyleBoxTexture? labelBacking;
    private static int labelGeneration;

    internal static void Draw(Control view, Rect2 bounds, IReadOnlyList<Rect2> cells, string name,
        Texture2D? texture, int rotation, bool transpose, IEnumerable<Cost> costs, float alpha = 1f,
        Color? fill = null, Color? border = null, bool dashed = false, string tag = "", bool selected = false)
    {
        if (cells.Count == 0 || cells[0].Size.X <= 0 || alpha <= 0) return;
        var fees = costs.Where(c => c.Required > 0).ToArray();
        Body(view, bounds, cells, texture, rotation, transpose, alpha, fill ?? Ground(fees), border ?? Brass, dashed, selected);

        // 取真实连续横段，不把凹形卡片的空角或中洞算进可用字宽。
        var grid = new BackpackHexGrid(cells[0].Position, cells[0].Size.X);
        var body = cells.Select(cell => grid.Hit(cell.GetCenter())).ToHashSet();
        var top = body.Min(c => c.Y);
        var (start, count) = BackpackHexGrid.LabelRow(body.Where(c => c.Y == top).ToHashSet());
        var title = grid.Box(start); title.Size = new Vector2(count * grid.Width, title.Size.Y);
        var lower = body.Where(c => c.Y > start.Y).ToHashSet();
        var foot = title;
        if (lower.Count > 0)
        {
            var (end, span) = BackpackHexGrid.LabelRow(lower);
            foot = grid.Box(end); foot.Size = new Vector2(span * grid.Width, foot.Size.Y);
        }
        float w = grid.Width, h = title.Size.Y;
        if (w < 10) return;
        var font = view.GetThemeDefaultFont();
        int nameSize = Math.Clamp((int)(w * .25f), 9, 16);
        int costSize = Math.Clamp((int)(w * .21f), 9, 13);
        bool split = lower.Count > 0;
        bool hasFoot = fees.Length != 0 || tag.Length != 0;
        float gap = Math.Min(h * .16f, Math.Max(nameSize * .66f, h * .13f));
        float nameY = title.GetCenter().Y - (hasFoot || texture != null ? gap : 0);
        float footY = foot.GetCenter().Y + (hasFoot ? gap : 0);
        if (split && texture == null && tag.Length == 0) nameY = title.GetCenter().Y;
        float available = Math.Max(1, title.Size.X - 5);
        float costWidth = foot.Size.X - 5;
        int rows = CostRows(font, fees, costWidth, costSize);
        if (rows > 1 && !split)
        {
            // 狭格多元素独占两行，字在上、费用在下，顶部另给状态留位。
            nameY = title.Position.Y + h * (tag.Length == 0 ? .26f : .35f);
            costSize = Math.Clamp((int)(h * .19f), 8, costSize);
            available = Math.Min(available, title.Size.X * .84f);
        }
        if (!hasFoot && texture == null && font.GetStringSize(name, fontSize: nameSize).X > available)
        {
            int[] breaks = StringInfo.ParseCombiningCharacters(name);
            if (breaks.Length > 1 && w >= 23)
            {
                int middle = breaks[(breaks.Length + 1) / 2];
                Label(view, font, name[..middle], title.GetCenter() - Vector2.Down * gap, available, nameSize, Paper, alpha);
                Label(view, font, name[middle..], title.GetCenter() + Vector2.Down * gap, available, nameSize, Paper, alpha);
                return;
            }
        }
        var nameCenter = new Vector2(title.GetCenter().X, nameY);
        if (texture != null || fill is { A: 0 })
            Backing(view, nameCenter, Math.Min(available, font.GetStringSize(name, fontSize: nameSize).X + 7), nameSize + 2, alpha);
        Label(view, font, name, nameCenter, available, nameSize, Paper, alpha);
        if (fees.Length != 0)
        {
            // 六角形中间半高是完整矩形；单格双行时可下探到 5/6 高，此处只剩 2/3 格宽。
            float topY = foot.Position.Y + h * .25f, bottomY = foot.Position.Y + h * .75f;
            if (!split) topY = Math.Max(topY, nameY + nameSize * .5f + .5f);
            if (!split && rows > 1 && count == 1)
            {
                bottomY = foot.Position.Y + h * (5f / 6);
                costWidth = Math.Min(costWidth, w * .64f);
            }
            float height = Math.Min((costSize + 2) * rows, Math.Max(1, bottomY - topY));
            float y = rows > 1 ? (topY + bottomY) / 2 : Math.Min(footY, bottomY - height / 2);
            DrawCosts(view, font, fees, new(foot.GetCenter().X, y), costWidth, height, costSize, alpha, rows,
                texture != null || fill is { A: 0 });
        }
        if (tag.Length == 0) return;
        // 极小格保留状态字（如“冻”），不让状态盖住实付数。
        var tagAt = new Vector2(foot.GetCenter().X, footY);
        float tagWidth = foot.Size.X - 5;
        int tagSize = Math.Clamp((int)(w * .17f), 9, 12);
        if (fees.Length != 0)
        {
            if (split)
            {
                tagAt = title.GetCenter() + Vector2.Down * gap;
                tagWidth = available;
            }
            else
            {
                tagAt = grid.Center(start) - Vector2.Down * h * .35f;
                tagWidth = w * .44f;
                tagSize = Math.Clamp((int)(w * .15f), 8, 11);
                if (font.GetStringSize(tag, fontSize: tagSize).X > tagWidth && !tag.StartsWith('×')) tag = tag[..1];
            }
        }
        Label(view, font, tag, tagAt, tagWidth, tagSize, tag.StartsWith('冻') ? UiPalette.Get("card.frozen") : UiPalette.Get("text.gold"), alpha);
    }

    // 标题与费用行会改变主图的可用高度；取格和绘制必须使用同一次投影规则。
    internal static (Rect2 Content, BackpackHexGrid Grid, int Rows) ProjectTile(Font font, Rect2 area,
        IReadOnlyList<BackpackCell> shape, Cost[] fees)
    {
        int rows = fees.Length > 0 ? CostRows(font, fees, area.Size.X - 6, 13) : 0;
        var content = new Rect2(area.Position + new Vector2(4, 22), new Vector2(area.Size.X - 8, area.Size.Y - 25 - 16 * rows));
        var grid = shape.Count > 0 && content.HasArea()
            ? BackpackHexGrid.FitCells(content, shape.Select(BackpackHexGrid.Local), content.Size.X) : default;
        return (content, grid, rows);
    }

    // 卡库有独立的名称栏、费用栏和抓取缩略格；中间仍按同一占格裁图。
    internal static void DrawTile(Control view, Rect2 area, string name, Texture2D? texture, bool transpose,
        IReadOnlyList<BackpackCell> shape, Cost[] fees, bool selected)
    {
        var font = view.GetThemeDefaultFont();
        view.DrawStyleBox(GameBootstrap.Assets.UiStyle(selected ? "contest_won" : "contest"), area);
        var (_, grid, rows) = ProjectTile(font, area, shape, fees);
        if (grid.Width > 0)
        {
            var boxes = shape.Select(BackpackHexGrid.Local).Select(grid.Box).ToArray();
            Body(view, boxes.Aggregate((a, b) => a.Merge(b)), boxes, texture, 0, transpose, 1, Ground(fees), Brass, false, false);
        }
        Label(view, font, name, new(area.GetCenter().X, area.Position.Y + 12), area.Size.X - 6, 15, Paper, 1);
        if (fees.Length != 0)
            DrawCosts(view, font, fees, new(area.GetCenter().X, area.End.Y - 3 - 8 * rows),
                area.Size.X - 6, 16 * rows, 13, 1, rows);
    }

    private static Color Ground(Cost[] costs) => costs.Length == 0 ? UiPalette.Get("card.neutralGround") :
        UiPalette.Get("card.ground").Lerp(ObserverArtCatalog.ElementColor(costs[0].Element), .19f);

    private static void Body(Control view, Rect2 bounds, IReadOnlyList<Rect2> cells, Texture2D? texture,
        int rotation, bool transpose, float alpha, Color fill, Color edge, bool dashed, bool selected)
    {
        if (fill.A > 0)
            foreach (var box in cells)
                view.DrawColoredPolygon(BackpackHexGrid.Corners(box), new Color(fill, fill.A * alpha));
        float w = cells[0].Size.X;
        if (texture != null)
            BackpackHexGrid.DrawArt(view, texture, bounds.Grow(-w * .065f), cells, rotation, transpose,
                alpha * (w < 64 && fill.A == 0 ? .7f : .94f));
        float thickness = Math.Clamp(w * .036f, 1.1f, 2f);
        // 实线、虚线均只描外沿，绝不跨过相邻本体格。镜像格心也适用于飞行中的缩放卡面。
        foreach (var cell in cells)
        {
            var points = BackpackHexGrid.Corners(cell);
            for (int i = 0; i < 6; i++)
            {
                var a = points[i]; var b = points[(i + 1) % 6];
                var neighbor = a + b - cell.GetCenter();
                if (cells.Any(other => other.GetCenter().DistanceSquaredTo(neighbor) < w * w * .001f)) continue;
                if (dashed)
                {
                    float dash = Math.Clamp(w * .11f, 2.5f, 6);
                    view.DrawDashedLine(a, b, new Color(Ink, alpha), thickness + 1.8f, dash);
                    view.DrawDashedLine(a, b, new Color(edge, alpha), thickness, dash);
                }
                else
                {
                    view.DrawLine(a, b, new Color(Ink, alpha), thickness + 1.4f, true);
                    view.DrawLine(a, b, new Color(edge, alpha), thickness, true);
                }
                if (!selected) continue;
                var inset = (cell.GetCenter() - (a + b) / 2).Normalized() * Math.Min(3, w * .08f);
                if (dashed) view.DrawDashedLine(a + inset, b + inset, UiPalette.Get("status.selection"), 2.2f, Math.Clamp(w * .11f, 2.5f, 6));
                else view.DrawLine(a + inset, b + inset, UiPalette.Get("status.selection"), 2.2f, true);
                view.DrawCircle(a + inset, 1.8f, SelectionPoint);
            }
        }
    }

    private static void Backing(Control view, Vector2 center, float width, float height, float alpha)
    {
        if (width < 6) return;
        // 飞行中的卡面逐次调透明度，整批绘制复用一份副本，避免修改公共皮肤。
        var assets = GameBootstrap.Assets;
        if (labelBacking == null || labelGeneration != assets.Generation)
        {
            labelBacking = (StyleBoxTexture)assets.UiStyle("card_label").Duplicate();
            labelGeneration = assets.Generation;
        }
        labelBacking.ModulateColor = new Color(Ink, alpha * .78f);
        var size = new Vector2(width, height);
        view.DrawStyleBox(labelBacking, new Rect2(center - size / 2, size));
    }

    private static void Label(Control view, Font font, string text, Vector2 center, float width, int size, Color color, float alpha)
    {
        if (width < 6 || text.Length == 0) return;
        while (size > 9 && font.GetStringSize(text, fontSize: size).X > width) size--;
        if (font.GetStringSize(text, fontSize: size).X > width)
        {
            var breaks = StringInfo.ParseCombiningCharacters(text);
            int n = breaks.Length - 1;
            while (n > 1 && font.GetStringSize(text[..breaks[n]] + "…", fontSize: size).X > width) n--;
            if (n > 0) text = text[..breaks[n]] + (n > 1 ? "…" : "");
        }
        var at = (center + new Vector2(-width / 2, size * .37f)).Round();
        view.DrawStringOutline(font, at, text, HorizontalAlignment.Center, width, size, size > 11 ? 3 : 2, new Color(Ink, alpha));
        view.DrawString(font, at, text, HorizontalAlignment.Center, width, size, new Color(color, alpha));
    }

    private static string CostText(Cost fee, float width)
    {
        string key = fee.Element == "None" && width < 52 ? "通" : ObserverArtCatalog.CostName(fee.Element);
        return fee.Current switch
        {
            null => $"{key}×{fee.Required}",
            < 0 => $"{key}?/{fee.Required}",
            _ => $"{key}{fee.Current}/{fee.Required}"
        };
    }

    private static int CostRows(Font font, Cost[] fees, float width, int size) => fees.Length > 1 &&
        fees.Any(fee => font.GetStringSize(CostText(fee, width), fontSize: size).X + 2 > width / fees.Length) ? 2 : 1;

    private static void DrawCosts(Control view, Font font, Cost[] fees, Vector2 at, float width, float height,
        int size, float alpha, int rows, bool backing = false)
    {
        if (width <= 0 || height <= 0) return;
        var labels = fees.Select(fee => CostText(fee, width)).ToArray();
        int perRow = (labels.Length + rows - 1) / rows;
        float slot = width / perRow, line = height / rows;
        while (size > 9 && labels.Any(s => font.GetStringSize(s, fontSize: size).X + 2 > slot)) size--;
        var widths = labels.Select(s => font.GetStringSize(s, fontSize: size).X).ToArray();
        float widest = widths.Max();
        float icon = widest + size + 6 <= slot ? size + 2 : 0;
        slot = Math.Min(slot, widest + icon + 5);
        // 费用不是可省略的标题。每项保持完整的元素和分子/分母，极窄时整行等比缩放。
        float scale = Math.Min(1, Math.Min(slot / (widest + icon + 2), line / (size + 2)));
        for (int i = 0; i < fees.Length; i++)
        {
            int row = i / perRow, count = Math.Min(perRow, fees.Length - row * perRow);
            var center = at + new Vector2((i % perRow - (count - 1) * .5f) * slot, (row - (rows - 1) * .5f) * line);
            if (backing) Backing(view, center, slot, line, alpha);
            var tone = new Color(ObserverArtCatalog.ElementColor(fees[i].Element).Lerp(Colors.White, .28f), alpha);
            if (icon > 0)
                Mark(view, center - Vector2.Right * (widths[i] / 2 + 1) * scale, size * .38f * scale, fees[i], tone);
            view.DrawSetTransform(center, 0, Vector2.One * scale);
            var origin = new Vector2((icon - widths[i]) / 2, size * .37f);
            view.DrawStringOutline(font, origin, labels[i], HorizontalAlignment.Left, -1, size, 2, new Color(Ink, alpha));
            view.DrawString(font, origin, labels[i], HorizontalAlignment.Left, -1, size, tone);
            view.DrawSetTransform(Vector2.Zero);
        }
    }

    private static void Mark(Control view, Vector2 center, float radius, Cost cost, Color color)
    {
        string key = cost.Element is "Jin" or "Mu" or "Shui" or "Huo" or "Tu" ? cost.Element : "None";
        var size = Vector2.One * (radius * 2 + 1);
        var rect = new Rect2(center - size / 2, size);
        var solid = GameBootstrap.Assets.UiImage("cost." + key + ".full");
        bool charged = cost.Current > 0;
        view.DrawTextureRect(solid, rect, false, charged ? color : new Color(Ink, color.A));
        if (!charged)
            view.DrawTextureRect(GameBootstrap.Assets.UiImage("cost." + key + ".empty"), rect, false, color);
    }

    /// <summary>合法格打勾，失败时仅把确定有冲突的格画上斜纹；其余预览格保留轮廓。</summary>
    internal static void Landing(Control view, BackpackHexGrid grid, BackpackCell cell, bool valid, string issue = "")
    {
        float w = grid.Width;
        if (w < 5) return;
        bool conflict = !valid && issue.Length != 0;
        var color = valid ? Jade : conflict ? Rust : UiPalette.Get("placement.other");
        grid.Draw(view, cell, new Color(color, conflict ? .46f : .22f), color, 2, 1);
        var center = grid.Center(cell);
        if (valid)
        {
            var sizeMarker = Vector2.One * (w * .55f);
            view.DrawTextureRect(GameBootstrap.Assets.UiImage("placement.valid"),
                new Rect2(center - sizeMarker / 2, sizeMarker), false);
        }
        if (!conflict) return;
        var p = BackpackHexGrid.Corners(grid.Box(cell).Grow(-2));
        int stripes = Math.Clamp((int)(w / 9), 2, 10);
        for (int i = 1; i < stripes * 2; i++)
        {
            int side = i / stripes;
            float t = (float)(i % stripes) / stripes;
            var from = p[4 - side].Lerp(p[3 - side], t);
            var to = p[(5 + side) % 6].Lerp(p[side], t);
            view.DrawLine(from, to, UiPalette.Get("placement.stripe"), 1.7f, true);
        }
        int size = Math.Clamp((int)(w * .31f), 9, 15);
        var band = new Vector2(Math.Min(w - 3, issue.Length * size + 8), Math.Min(w * .56f, size + 5));
        view.DrawStyleBox(GameBootstrap.Assets.UiStyle("placement_warning"), new Rect2(center - band / 2, band));
        Label(view, view.GetThemeDefaultFont(), issue, center, w - 4, size, Paper, 1);
    }
}
