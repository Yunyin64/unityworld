using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>卡面按实际占格裁切，需求份额决定暗亮区域，不推导战斗规则。</summary>
internal static class ObserverCardPainter
{
    private static readonly string[] ElementOrder = { "Jin", "Mu", "Shui", "Huo", "Tu" };
    public static void Draw(Control view, ObserverArtCatalog art, CardSnapshot card, Rect2 bounds,
        IReadOnlyList<Rect2> cells, int mainRow, float alpha = 1, float flash = 0)
    {
        if (cells.Count == 0) return;
        var requirements = card.RequiredElements.OrderBy(e => e.Element == "None").ThenBy(e => Array.IndexOf(ElementOrder, e.Element))
            .SelectMany(e => Enumerable.Repeat(e.Element, Math.Max(0, e.Amount))).ToArray();
        var assigned = card.AssignedElements.GroupBy(e => e).ToDictionary(g => g.Key, g => g.Count());
        if (requirements.Length == 0)
            foreach (var cell in cells) view.DrawColoredPolygon(BackpackHexGrid.Corners(cell), new Color(card.IsWound ? new Color("aa7068") : new Color("b6b08b"), alpha));
        float left = bounds.Position.X;
        for (int part = 0; part < requirements.Length; part++)
        {
            string element = requirements[part];
            // 指定色已优先分配，剩余的基础五行按实付颜色点亮通用份额。
            if (element == "None") element = ElementOrder.FirstOrDefault(e => assigned.GetValueOrDefault(e) > 0) ?? "None";
            bool lit = assigned.TryGetValue(element, out int count) && count > 0;
            if (lit) assigned[element] = count - 1;
            Color color = Bright(element);
            if (!lit) color = color.Lerp(new Color("586875"), 0.72f).Darkened(0.12f);
            float right = AreaCut(cells, bounds, (float)(part + 1) / requirements.Length);
            foreach (var cell in cells)
            {
                var slice = ObserverCardSurface.Slice(cell, left, right);
                if (slice.Length > 0) view.DrawColoredPolygon(slice, new Color(color, alpha));
            }
            left = right;
        }
        // 卡图随整张牌转向，用格子比例留边，避免小格被固定像素的标题区挤空。
        var artArea = bounds.Grow(-cells[0].Size.X * .09f);
        var texture = art.Card(card.DefineId);
        if (texture != null) BackpackHexGrid.DrawArt(view, texture, artArea, cells, card.Rotation, art.CardTranspose(card.DefineId), alpha * .84f);
        // 缺图时仍保留实际形状、元素底色及名称，不额外跨空洞画占位图。
        foreach (var cell in cells)
        {
            if (flash > 0) view.DrawColoredPolygon(BackpackHexGrid.Corners(cell), new Color(1, 0.97f, 0.63f, flash * alpha * 0.7f));
            if (card.IsFrozen)
            {
                view.DrawLine(cell.GetCenter() - cell.Size * .26f, cell.GetCenter() + cell.Size * .26f, new Color("a7e6ff", alpha * 0.55f), 1);
            }
        }
        Color outline = card.IsVital ? new Color("83c8b4") : card.IsEquipped ? new Color("f1c56f") :
            card.IsMain ? new Color("f8df9a") : new Color("637c83");
        foreach (var edge in ObserverCardSurface.Outline(card.Cells, cells, mainRow))
        {
            if (card.IsEquipped || card.IsVital) view.DrawLine(edge.From, edge.To, new Color("334941", alpha), 4, true);
            view.DrawLine(edge.From, edge.To, new Color(outline, alpha), card.IsMain || card.IsEquipped || card.IsVital ? 2 : 1, true);
            if (card.IsFrozen) view.DrawLine(edge.From, edge.To, new Color("91dbff", alpha), 2);
        }
        var font = view.GetThemeDefaultFont();
        var nameArea = LabelArea(cells, false);
        var nameAt = nameArea.Position + new Vector2(2, nameArea.Size.Y * .42f);
        string name = ObserverArtCatalog.CardName(card.Name, card.DefineId);
        float labelWidth = nameArea.Size.X - 4;
        int size = 13;
        while (size > 10 && font.GetStringSize(name, fontSize: size).X > labelWidth) size--;
        if (font.GetStringSize(name, fontSize: size).X > labelWidth)
        {
            // 只缩短绘制用的文本，详情始终保留全名。按字素截断可保留整字和组合字符。
            var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(name);
            int end = Math.Min(boundaries.Length - 1, Math.Max(0, (int)labelWidth));
            while (end > 0 && font.GetStringSize(name[..boundaries[end]] + "…", fontSize: size).X > labelWidth) end--;
            name = name[..boundaries[end]] + "…";
        }
        view.DrawStringOutline(font, nameAt, name, HorizontalAlignment.Center, labelWidth, size, 3, new Color("263c43", alpha));
        view.DrawString(font, nameAt, name, HorizontalAlignment.Center, labelWidth, size, new Color("f5f0d7", alpha));
        string tag = card.IsFrozen ? "冻结" : card.IsMain ? "主功法" : card.IsWound ? "伤口" :
            card.IsEquipped ? "装备" : card.IsVital ? "本命" : "";
        if (tag.Length == 0) return;
        var tagArea = LabelArea(cells, true);
        var at = tagArea.Position + new Vector2(2, tagArea.Size.Y * .73f);
        int tagSize = Math.Clamp((int)((tagArea.Size.X - 4) / tag.Length), 9, 12);
        view.DrawStringOutline(font, at, tag, HorizontalAlignment.Center, tagArea.Size.X - 4, tagSize, 2, new Color("263c43", alpha));
        view.DrawString(font, at, tag, HorizontalAlignment.Center, tagArea.Size.X - 4, tagSize, new Color("f5f0d7", alpha));
    }

    // 标签也选择实际连续占格；L 形底部的冻结标识不能横跨空洞。
    private static Rect2 LabelArea(IReadOnlyList<Rect2> cells, bool bottom)
    {
        float y = bottom ? cells.Max(c => c.Position.Y) : cells.Min(c => c.Position.Y);
        var row = cells.Where(c => Math.Abs(c.Position.Y - y) < 0.1f).OrderBy(c => c.Position.X).ToArray();
        var best = row[0];
        var current = best;
        foreach (var cell in row.Skip(1))
        {
            if (cell.Position.X - current.End.X < cell.Size.X * 0.2f) current = current.Merge(cell);
            else current = cell;
            if (current.Size.X > best.Size.X) best = current;
        }
        return best;
    }

    // 横向面积分位使 L 形等非矩形卡的需求份额相等，空洞不绘制。
    internal static float AreaCut(IReadOnlyList<Rect2> cells, Rect2 bounds, float fraction)
    {
        if (fraction <= 0) return bounds.Position.X;
        if (fraction >= 1) return bounds.End.X;
        float target = cells.Sum(c => c.Size.X * c.Size.Y) * fraction;
        float lo = bounds.Position.X, hi = bounds.End.X;
        for (int i = 0; i < 18; i++)
        {
            float mid = (lo + hi) * 0.5f;
            float area = cells.Sum(c =>
            {
                float t = Mathf.Clamp((mid - c.Position.X) / c.Size.X, 0, 1);
                float d = Math.Min(t, 1 - t);
                float fractionAtCut = d * (1 + d) * (2f / 3);
                return (t <= .5f ? fractionAtCut : 1 - fractionAtCut) * c.Size.X * c.Size.Y;
            });
            if (area < target) lo = mid; else hi = mid;
        }
        return (lo + hi) * 0.5f;
    }

    private static Color Bright(string element) => element switch
    {
        "Shui" => new Color("37b9f5"), "Jin" => new Color("f3cf65"), "Mu" => new Color("65db86"),
        "Huo" => new Color("fb986a"), "Tu" => new Color("d8af65"), _ => new Color("9dcddd")
    };
}
