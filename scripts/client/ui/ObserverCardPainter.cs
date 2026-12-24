using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>战斗与整备共用卡面。只有实时快照可以点亮费用、显示冻结和释放。</summary>
internal readonly record struct BackpackFace(string DefineId, string Name, int Rotation,
    IEnumerable<KeyValuePair<string, int>> Mana)
{
    internal bool IsMain { get; init; }
    internal bool IsVital { get; init; }
    internal bool IsEquipped { get; init; }
    internal bool IsWound { get; init; }
    internal bool IsReserve { get; init; }
    internal bool OnShelf { get; init; }
    internal int Stack { get; init; }
    internal CardSnapshot? Live { get; init; }

    internal static BackpackFace From(CardSnapshot card) => new(card.DefineId, card.Name, card.Rotation,
        card.RequiredElements.Select(e => KeyValuePair.Create(e.Element, e.Amount)))
    {
        IsMain = card.IsMain, IsVital = card.IsVital, IsEquipped = card.IsEquipped,
        IsWound = card.IsWound, Live = card
    };
}

/// <summary>按每张实例快照分配显示份额。几何、图像、名称和费用标识交给统一卡面。</summary>
internal static class ObserverCardPainter
{
    private static readonly string[] ElementOrder = { "Jin", "Mu", "Shui", "Huo", "Tu" };
    private readonly record struct Segment(string Element, bool Lit);

    internal static SharedCardFace.Cost[] Costs(CardSnapshot card) => Costs(BackpackFace.From(card).Mana, card.AssignedElements);

    internal static SharedCardFace.Cost[] Costs(IEnumerable<KeyValuePair<string, int>> mana,
        IReadOnlyList<string>? assigned) => Project(mana, assigned, null);

    private static SharedCardFace.Cost[] Project(IEnumerable<KeyValuePair<string, int>> mana,
        IReadOnlyList<string>? assigned, List<Segment>? segments, bool preview = false)
    {
        // null / 不完整不是零。只有可靠的空清单才能画成 0/N。
        bool known = assigned != null && !assigned.Any(string.IsNullOrWhiteSpace);
        var paid = known ? assigned!.GroupBy(e => e).ToDictionary(g => g.Key, g => g.Count()) : new Dictionary<string, int>();
        var costs = new List<SharedCardFace.Cost>();
        foreach (var group in mana.Where(e => e.Value > 0).GroupBy(e => e.Key)
            .OrderBy(g => g.Key == "None").ThenBy(g => Array.IndexOf(ElementOrder, g.Key)))
        {
            int required = group.Sum(e => e.Value), current = 0;
            for (int part = 0; part < required; part++)
            {
                // 指定元素先占份额，通用槽只取其余实付颜色。相同元素绝不重复计数。
                string element = group.Key == "None"
                    ? ElementOrder.FirstOrDefault(key => paid.GetValueOrDefault(key) > 0) ?? "None"
                    : group.Key;
                bool lit = paid.GetValueOrDefault(element) > 0;
                if (lit)
                {
                    paid[element]--;
                    current++;
                }
                segments?.Add(new Segment(element, lit));
            }
            costs.Add(new SharedCardFace.Cost(group.Key, required, preview ? null : known ? current : -1));
        }
        return costs.ToArray();
    }

    public static void Draw(Control view, ObserverArtCatalog art, CardSnapshot card, Rect2 bounds,
        IReadOnlyList<Rect2> cells, int mainRow, float alpha = 1, float flash = 0) =>
        Draw(view, art, BackpackFace.From(card), bounds, cells, mainRow, alpha, flash);

    // 卡面和飞行中的牌共用同一个画法。静态构筑只显示需求，不虚构已充入的灵元数。
    internal static void Draw(Control view, ObserverArtCatalog art, BackpackFace card, Rect2 bounds,
        IReadOnlyList<Rect2> cells, int mainRow, float alpha = 1, float flash = 0, bool selected = false)
    {
        if (cells.Count == 0 || alpha <= 0) return;
        if (card.OnShelf && !selected) alpha *= .74f;
        var segments = new List<Segment>();
        var costs = Project(card.Mana, card.Live?.AssignedElements, segments, preview: card.Live == null);
        if (segments.Count == 0)
        {
            var ground = card.IsWound ? UiPalette.Get("combatCard.wound") : UiPalette.Get("combatCard.base");
            foreach (var cell in cells) view.DrawColoredPolygon(BackpackHexGrid.Corners(cell), new Color(ground, alpha));
        }
        float left = bounds.Position.X;
        for (int part = 0; part < segments.Count; part++)
        {
            var segment = segments[part];
            // 实付段保留五行色相，只有段内细带使用亮色，避免满充整格发光。
            var accent = Bright(segment.Element);
            var color = UiPalette.Get("combatCard.slot").Lerp(accent, segment.Lit ? .24f : .055f);
            float right = AreaCut(cells, bounds, (float)(part + 1) / segments.Count);
            foreach (var cell in cells)
            {
                var slice = ObserverCardSurface.Slice(cell, left, right);
                if (slice.Length == 0) continue;
                view.DrawColoredPolygon(slice, new Color(color, alpha));
                if (!segment.Lit) continue;
                float start = left + (right - left) * .18f;
                var stripe = ObserverCardSurface.Slice(cell, start, start + Mathf.Min(2f, (right - left) * .15f));
                if (stripe.Length > 0) view.DrawColoredPolygon(stripe, new Color(accent, alpha * .78f));
            }
            left = right;
        }

        // 金色脉冲仅由 CardUsed 驱动。扫光、足额、入包、冻结不触发它，也不改变实付数。
        bool frozen = card.Live?.IsFrozen == true;
        string tag = frozen ? "冻结" : flash > 0 ? "释放" : card.IsReserve ? "备战" : card.OnShelf ? "出战" :
            card.IsMain ? "主功法" : card.IsWound ? "伤口" :
            card.IsEquipped ? "装备" : card.IsVital ? "本命" : "";
        if (card.Stack > 1) tag += $"×{card.Stack}";
        Color edge = frozen ? UiPalette.Get("combatCard.frozen") : card.IsReserve ? UiPalette.Get("combatCard.reserve") : card.IsVital ? UiPalette.Get("combatCard.vital") :
            card.IsEquipped ? UiPalette.Get("combatCard.equipped") : card.IsMain ? UiPalette.Get("combatCard.main") : UiPalette.Get("combatCard.edge");
        SharedCardFace.Draw(view, bounds, cells, ObserverArtCatalog.CardName(card.Name, card.DefineId),
            art.Card(card.DefineId), card.Rotation, art.CardTranspose(card.DefineId), costs, alpha,
            fill: Colors.Transparent, border: edge, dashed: card.IsReserve, tag: tag, selected: selected);

        if (card.Live == null || !frozen && flash <= 0) return;
        foreach (var (from, to) in ObserverCardSurface.Outline(card.Live.Cells, cells, mainRow))
        {
            if (flash > 0)
            {
                view.DrawLine(from, to, new Color(UiPalette.Get("combatCard.trigger"), alpha * flash * .72f), 5, true);
                view.DrawLine(from, to, new Color(UiPalette.Get("combatCard.glow"), alpha * flash), 2.4f, true);
            }
            if (frozen)
            {
                // 冰晶沿真实外轮廓断续结霜；不横穿名称或遮住底部的满充数。
                view.DrawLine(from.Lerp(to, .23f), from.Lerp(to, .77f), new Color(UiPalette.Get("combatCard.scan"), alpha), 2.6f, true);
                view.DrawCircle(from, 1.7f, new Color(UiPalette.Get("combatCard.marker"), alpha), true, -1, true);
            }
        }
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
        "Shui" => UiPalette.Get("charge.Shui"), "Jin" => UiPalette.Get("charge.Jin"), "Mu" => UiPalette.Get("charge.Mu"),
        "Huo" => UiPalette.Get("charge.Huo"), "Tu" => UiPalette.Get("charge.Tu"), _ => UiPalette.Get("charge.None")
    };
}
