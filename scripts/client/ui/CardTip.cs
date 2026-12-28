using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>按共享场景的区块展示卡牌数据，窗口层统一管理位置和操作。</summary>
public partial class CardTip : PanelContainer
{
    private static readonly Color Ink = UiPalette.Get("text.primary");
    private static readonly Color Paper = UiPalette.Get("surface.paper");
    private static readonly Color Grid = UiPalette.Get("detail.grid");
    private static readonly Color Dantian = UiPalette.Get("detail.method");
    private static readonly Color Equipment = UiPalette.Get("detail.equipment");
    private static readonly Dictionary<string, string> KeywordNames = new(StringComparer.Ordinal)
    {
        ["Active"] = "主动", ["Passive"] = "被动", ["SubPassive"] = "附带被动", ["FaShu"] = "法术", ["FaBao"] = "法宝",
        ["GongFa"] = "功法", ["Behavior"] = "行为", ["ZhaoShi"] = "招式", ["Amount"] = "弹药", ["Consume"] = "消耗",
        ["Resident"] = "常驻", ["Fixed"] = "固定", ["Item"] = "物品", ["Material"] = "材料",
        ["Pill"] = "丹药", ["Wound"] = "伤口", ["Parry"] = "招架", ["Dodge"] = "闪避", ["Shield"] = "盾牌"
    };

    private CardTipData? current;

    internal bool Bind(CardTipData data)
    {
        var prior = current;
        bool sameLayout = ReferenceEquals(prior?.Layout, data.Layout) ||
            prior?.Layout is { } oldLayout && data.Layout is { } newLayout &&
            oldLayout.Width == newLayout.Width && oldLayout.Height == newLayout.Height &&
            oldLayout.Level == newLayout.Level && oldLayout.ScanCenter == newLayout.ScanCenter &&
            oldLayout.ValidCells.SequenceEqual(newLayout.ValidCells) && oldLayout.MainCardCells.SequenceEqual(newLayout.MainCardCells) &&
            oldLayout.EquipmentCells.SequenceEqual(newLayout.EquipmentCells);
        bool sameCharge = prior?.AssignedElements is { } paidElements
            ? data.AssignedElements != null && paidElements.SequenceEqual(data.AssignedElements)
            : data.AssignedElements == null;
        if (prior != null && sameLayout && sameCharge &&
            prior with { Shape = data.Shape, Keywords = data.Keywords, Mana = data.Mana,
                AssignedElements = data.AssignedElements, Layout = data.Layout } == data &&
            prior.Shape.SequenceEqual(data.Shape) && prior.Keywords.SequenceEqual(data.Keywords) && prior.Mana.SequenceEqual(data.Mana))
            return false;
        // 保留上次绘制的布局与逐项充能，避免原地修改被相同引用掩盖。
        current = data with { Layout = data.Layout?.Clone(), AssignedElements = data.AssignedElements?.ToArray() };

        var title = GetNode<Label>("%Title");
        title.Text = data.Title;
        title.CustomMinimumSize = new Vector2(Mathf.Min(156, title.GetThemeFont("font")
            .GetStringSize(data.Title, fontSize: title.GetThemeFontSize("font_size")).X), 0);
        GetNode<TextureRect>("%Image").Texture = data.Art;
        GetNode<Control>("%ImageSlot").Visible = data.Art != null;
        var keywords = GetNode<Control>("%Keywords");
        // 签条和标题在同一个流式容器里，超过一行时自然换行。
        var heading = keywords.GetParent();
        foreach (Node child in heading.GetChildren())
        {
            if (child == title || child == keywords) continue;
            heading.RemoveChild(child);
            child.QueueFree();
        }
        keywords.Hide();
        foreach (string keyword in data.Keywords)
        {
            var definition = CardTipData.Keyword(keyword);
            bool main = definition?.IsMain == true;
            var chip = new PanelContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ThemeTypeVariation = "CardTag"
            };
            string name = string.IsNullOrEmpty(definition?.DisplayName)
                ? KeywordNames.GetValueOrDefault(keyword, keyword) : definition.DisplayName;
            chip.AddChild(new Label
            {
                Text = name, MouseFilter = MouseFilterEnum.Ignore,
                ThemeTypeVariation = main ? "MainKeyword" : "CardKeyword"
            });
            heading.AddChild(chip);
        }

        GetNode<Control>("%ShapeRow").Visible = data.Shape.Count != 0;
        if (data.Shape.Count > 0)
        {
            GetNode<Label>("%ShapeLabel").Text = data.Rotation is { } rotation ? $"形状  {(int)rotation * 60}°" : "形状";
            PaintGrid(GetNode<Control>("%Shape"), data.Shape.Select(BackpackHexGrid.Local).ToArray());
        }

        var mana = GetNode<Control>("%Mana");
        ClearChildren(mana);
        GetNode<Control>("%ManaRow").Visible = data.Mana.Count != 0;
        // 与卡面共用指定／通用份额的分配，详情仍按传入的需求顺序展示。
        var charged = data.AssignedElements == null ? null : ObserverCardPainter.Costs(data.Mana, data.AssignedElements)
            .ToDictionary(cost => cost.Element, cost => cost.Current);
        GetNode<Label>("%ManaLabel").Text = charged == null ? "灵元需求" : "灵元充能";
        foreach (var cost in data.Mana)
        {
            var item = new HBoxContainer { Name = $"Cost_{cost.Key}", MouseFilter = MouseFilterEnum.Ignore };
            // 通用费用没有对应的五行灵元，使用与卡面相同的通用标识。
            var icon = cost.Key == "None" ? GameBootstrap.Assets.UiImage("cost.None.full") : data.Assets?.Mana(cost.Key);
            if (icon != null)
                item.AddChild(new TextureRect
                {
                    Texture = icon, SelfModulate = cost.Key == "None" ? Ink : Colors.White,
                    CustomMinimumSize = new Vector2(19, 19), MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                });
            string name = ObserverArtCatalog.CostName(cost.Key);
            string amount = charged?.GetValueOrDefault(cost.Key) switch
            {
                null => $"×{cost.Value}",
                < 0 => $"?/{cost.Value}",
                int paid => $"{paid}/{cost.Value}"
            };
            var label = MakeLabel($"{name} {amount}", Ink, 16);
            label.Name = "Amount";
            item.AddChild(label);
            mana.AddChild(item);
        }

        GetNode<Control>("%BackpackRow").Visible = data.Layout != null;
        if (data.Layout is { } layout)
        {
            PaintGrid(GetNode<Control>("%Backpack"), layout.GetValidCells(), layout, data.MainRow);
            GetNode<Label>("%BackpackLabel").Text = $"背包布局\n{layout.Width} × {layout.Height}";
            var legend = new List<string> { "丹田" };
            if (layout.ScanCenter.HasValue) legend.Add("扫描中心");
            if (layout.EquipmentCells.Any()) legend.Add("装备格");
            GetNode<Label>("%EquipmentLegend").Text = string.Join("\n", legend);
        }

        string scan = "";
        if (data.ScanMode is { } mode && data.Layout != null)
        {
            scan = (data.IsMain ? "出战扫法　" : "任主功法时　") + BackpackScanPreview.ModeName(mode);
            if (data.Layout.ScanCenter is { } center) scan += $" · 圆心 {BackpackCoordinates.ToPosition(center)}";
            if (!data.IsMain && data.CurrentMode is { } active)
                scan += $"\n当前背包　{BackpackScanPreview.ModeName(active)}";
        }
        SetText("%ScanMode", scan);
        GetNode<Control>("%EffectPanel").Visible = SetText("%Description", data.Description);
        SetText("%State", data.State);
        SetText("%Equipment", data.Equipment);
        SetText("%Cultivation", data.Cultivation);
        bool hasReward = SetText("%Reward", data.Reward);
        var progress = GetNode<ProgressBar>("%Progress");
        progress.Visible = data.Points.HasValue && data.MaxPoints > 0;
        GetNode<Control>("%GrowthDivider").Visible = progress.Visible || hasReward;
        if (progress.Visible) progress.Value = 100.0 * data.Points!.Value / data.MaxPoints;
        return true;
    }

    private bool SetText(string path, string text)
    {
        var label = GetNode<Label>(path);
        label.Text = text;
        label.Visible = !string.IsNullOrWhiteSpace(text);
        return label.Visible;
    }

    // TCA 的菜单与列表只能接受纹理。与卡库共用形状投影，浅色表示扩展格。
    internal static Texture2D ShapeIcon(ShapeDefine shape)
    {
        var body = shape.Cells.Select(BackpackHexGrid.Local).ToHashSet();
        var extra = shape.ExpansionCells.Select(BackpackHexGrid.Local).ToHashSet();
        var grid = BackpackHexGrid.FitCells(new Rect2(1, 1, 78, 38), body.Concat(extra), 18);
        using var image = Image.CreateEmpty(80, 40, false, Image.Format.Rgba8);
        for (int y = 0; y < 40; y++)
        for (int x = 0; x < 80; x++)
        {
            var pixel = new Vector2(x + .5f, y + .5f);
            var cell = grid.Hit(pixel);
            bool solid = body.Contains(cell);
            if (!solid && !extra.Contains(cell)) continue;
            var delta = (pixel - grid.Center(cell)).Abs();
            float inset = grid.Width / 2 - Math.Max(delta.X, delta.X / 2 + delta.Y * .8660254f);
            if (inset > .3f) image.SetPixel(x, y, inset < 1.3f ? Ink : solid ? Grid : UiPalette.Get("detail.expansion"));
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static void PaintGrid(Control host, IReadOnlyCollection<BackpackCell> cells,
        BackpackLevelDefine? layout = null, int mainRow = 0)
    {
        ClearChildren(host);
        var extent = layout?.ScanCenter is { } pivot ? cells.Append(pivot) : cells;
        var grid = BackpackHexGrid.FitCells(new Rect2(0, 0, 116, 98), extent, layout == null ? 18 : 16, mainRow);
        var bounds = extent.Select(grid.Box).Aggregate((a, b) => a.Merge(b));
        host.CustomMinimumSize = bounds.Size.Ceil();
        var equipment = layout?.EquipmentCells.ToHashSet();
        if (layout?.ScanCenter is { } center && !cells.Contains(center))
        {
            var icon = GameBootstrap.Assets.UiImage("scan.origin");
            host.AddChild(new Sprite2D
            {
                Name = "Center", Texture = icon, SelfModulate = UiPalette.Get("detail.value"),
                Position = grid.Center(center) - bounds.Position, Scale = Vector2.One * (grid.Width * .62f) / icon.GetSize()
            });
        }
        foreach (var cell in cells.OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            var color = layout == null ? Grid : layout.MainCardCells.Contains(cell) ? Dantian :
                equipment!.Contains(cell) ? Equipment : Paper;
            var tile = new Polygon2D
            {
                Name = $"Cell_{cell.X}_{cell.Y}",
                Polygon = BackpackHexGrid.Corners(grid.Box(cell).Grow(-Math.Min(.8f, grid.Width * .08f))),
                Color = color, Position = -bounds.Position, Antialiased = true
            };
            host.AddChild(tile);
            if (layout?.ScanCenter == cell)
            {
                // 扫描中心的形状可整图替换；位置来自该功法自己的盘面配置。
                var icon = GameBootstrap.Assets.UiImage("scan.origin");
                tile.AddChild(new Sprite2D
                {
                    Name = "Center", Texture = icon, SelfModulate = UiPalette.Get("detail.value"),
                    Position = grid.Center(cell), Scale = Vector2.One * (grid.Width * .62f) / icon.GetSize()
                });
            }
        }
    }

    private static Label MakeLabel(string text, Color color, int size)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}

/// <summary>各入口为共享场景提供的标题、规则、格图和实例展示值。</summary>
internal sealed record CardTipData(string Title, string Description, Texture2D? Art = null)
{
    // 独立回放没有运行中的世界，仍从同一份词表读名称与主词身份。
    private static readonly Lazy<KeywordDefineMgr> OfflineKeywords = new(() =>
    {
        var words = new KeywordDefineMgr(System.IO.Path.Combine(GameBootstrap.ResolveDataRoot(), "Data", "KeywordDefines.json"));
        words.Load();
        return words;
    });

    internal static KeywordDefine? Keyword(string id) => (GameDataMgr.Instance?.Keywords ?? OfflineKeywords.Value).Get(id);

    internal IReadOnlyList<string> Keywords { get; init; } = [];
    internal IReadOnlyList<BackpackCell> Shape { get; init; } = [];
    internal IReadOnlyList<KeyValuePair<string, int>> Mana { get; init; } = [];
    // null 表示战前或没有可信快照，只列需求；空列表才表示确认未充。
    internal IReadOnlyList<string>? AssignedElements { get; init; }
    internal ObserverArtCatalog? Assets { get; init; }
    internal BackpackLevelDefine? Layout { get; init; }
    internal BackpackRotation? Rotation { get; init; }
    internal BackpackScanMode? ScanMode { get; init; }
    internal BackpackScanMode? CurrentMode { get; init; }
    internal bool IsMain { get; init; }
    internal int MainRow { get; init; }
    internal string State { get; init; } = "";
    internal string Equipment { get; init; } = "";
    internal string Cultivation { get; init; } = "";
    internal string Reward { get; init; } = "";
    internal int? Points { get; init; }
    internal int MaxPoints { get; init; }

    internal static CardTipData Definition(CardDefine card, Texture2D? art, ObserverArtCatalog? assets,
        IReadOnlyList<BackpackCell> shape, CultivationDefine? method, Func<CultivationPointDefine, string> rewardName,
        int level = 1, int? points = null, Func<string, ShapeDefine?>? findShape = null)
    {
        BackpackLevelDefine? layout = null;
        if (method != null)
        {
            // 编辑器可预览尚未通过校验的功法，几何诊断仍由模板编辑入口处理。
            try { layout = method.GetBackpackDefinition(level, card, findShape ?? ShapeDefineMgr.Instance.Get); }
            catch (InvalidOperationException) { }
        }

        string reward = "";
        if (method != null && method.Points.Length > 0)
        {
            var milestones = method.Points.GroupBy(node => node.Threshold).OrderBy(group => group.Key);
            if (points is int current)
            {
                var next = milestones.FirstOrDefault(group => group.Key > current);
                if (next != null) reward = $"下一节点　{next.Key} · {string.Join("、", next.Select(rewardName))}";
            }
            else
                reward = string.Join("\n", milestones.Select(group =>
                    $"{group.Key} · {string.Join("、", group.Select(rewardName))}"));
        }
        return new CardTipData(ObserverArtCatalog.CardName(card.DisplayName, card.ID), card.Desc, art)
        {
            Keywords = card.Keywords, Shape = shape, Mana = card.ManaCost.ToArray(),
            Assets = assets, Layout = layout, ScanMode = method?.ScanMode,
            State = card.Keywords.Contains("Amount") ? $"弹药上限　{card.AmountMax}" : "",
            Cultivation = method == null || points == null ? "" : points >= method.MaxPoint
                ? $"修行进度　{points}/{method.MaxPoint}　已修满" : $"修行进度　{points}/{method.MaxPoint}",
            Reward = reward, Points = points, MaxPoints = method?.MaxPoint ?? 0
        };
    }
}
