using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>按共享场景的区块展示卡牌数据，窗口层统一管理位置和操作。</summary>
public partial class CardTip : PanelContainer
{
    private static readonly Color Ink = new("514935");
    private static readonly Color Paper = new("efe1c0");
    private static readonly Color Grid = new("baa480");
    private static readonly Color Dantian = new("c96f60");
    private static readonly Color Equipment = new("cfa66a");
    private static readonly Dictionary<string, string> KeywordNames = new(StringComparer.Ordinal)
    {
        ["Active"] = "主动", ["Passive"] = "被动", ["SubPassive"] = "附带被动", ["FaShu"] = "法术", ["FaBao"] = "法宝",
        ["GongFa"] = "功法", ["ZhaoShi"] = "招式", ["Amount"] = "弹药", ["Consume"] = "消耗",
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
            oldLayout.ValidCells.SequenceEqual(newLayout.ValidCells) && oldLayout.MainCardCells.SequenceEqual(newLayout.MainCardCells) &&
            oldLayout.EquipmentCells.SequenceEqual(newLayout.EquipmentCells);
        if (prior != null && sameLayout &&
            prior with { Shape = data.Shape, Keywords = data.Keywords, Mana = data.Mana, Layout = data.Layout } == data &&
            prior.Shape.SequenceEqual(data.Shape) && prior.Keywords.SequenceEqual(data.Keywords) && prior.Mana.SequenceEqual(data.Mana))
            return false;
        current = data;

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
            bool main = keyword is "Active" or "Passive" or "FaBao";
            var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            chip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(main ? "365447" : "d9c9a6"),
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                CornerRadiusTopLeft = 2,
                CornerRadiusTopRight = 2,
                CornerRadiusBottomLeft = 2,
                CornerRadiusBottomRight = 2
            });
            chip.AddChild(MakeLabel(KeywordNames.GetValueOrDefault(keyword, keyword),
                main ? new Color("f8eedc") : Ink, 14));
            heading.AddChild(chip);
        }

        var shape = GetNode<GridContainer>("%Shape");
        GetNode<Control>("%ShapeRow").Visible = data.Shape.Count != 0;
        if (data.Shape.Count > 0)
        {
            var (width, height, cells) = ShapeGrid(data.Shape);
            PaintGrid(shape, width, height, cells, [], []);
        }

        var mana = GetNode<Control>("%Mana");
        ClearChildren(mana);
        GetNode<Control>("%ManaRow").Visible = data.Mana.Count != 0;
        foreach (var cost in data.Mana)
        {
            var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            var icon = data.Assets?.Mana(cost.Key);
            if (icon != null)
                item.AddChild(new TextureRect
                {
                    Texture = icon, CustomMinimumSize = new Vector2(19, 19), MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                });
            item.AddChild(MakeLabel(icon == null ? $"{ObserverArtCatalog.CostName(cost.Key)} ×{cost.Value}" : $"{cost.Value}", Ink, 16));
            mana.AddChild(item);
        }

        GetNode<Control>("%BackpackRow").Visible = data.Layout != null;
        if (data.Layout is { } layout)
        {
            PaintGrid(GetNode<GridContainer>("%Backpack"), layout.Width, layout.Height, layout.GetValidCells(),
                layout.MainCardCells.ToHashSet(), layout.EquipmentCells.ToHashSet());
            GetNode<Label>("%BackpackLabel").Text = $"背包布局\n{layout.Width} × {layout.Height}";
            GetNode<Label>("%EquipmentLegend").Visible = layout.EquipmentCells.Any();
        }

        GetNode<Control>("%EffectPanel").Visible = SetText("%Description", data.Description);
        SetText("%State", data.State);
        SetText("%Equipment", data.Equipment);
        SetText("%Cultivation", data.Cultivation);
        SetText("%Reward", data.Reward);
        var progress = GetNode<ProgressBar>("%Progress");
        progress.Visible = data.Points.HasValue && data.MaxPoints > 0;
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

    private static (int Width, int Height, HashSet<BackpackCell> Cells) ShapeGrid(IReadOnlyList<BackpackCell> shape)
    {
        int left = shape.Min(cell => cell.X);
        int top = shape.Min(cell => cell.Y);
        return (shape.Max(cell => cell.X) - left + 1, shape.Max(cell => cell.Y) - top + 1,
            shape.Select(cell => new BackpackCell(cell.X - left, cell.Y - top)).ToHashSet());
    }

    // 下拉菜单和列表只接受纹理。沿用卡面格图的本体坐标和空洞，用暗边适配浅色纸面。
    internal static Texture2D ShapeIcon(IReadOnlyList<BackpackCell> shape)
    {
        var (width, height, cells) = ShapeGrid(shape);
        int step = Math.Max(1, Math.Min(16, Math.Min(80 / width, 40 / height)));
        using var image = Image.CreateEmpty(80, 40, false, Image.Format.Rgba8);
        int left = (image.GetWidth() - width * step) / 2;
        int top = (image.GetHeight() - height * step) / 2;
        foreach (var cell in cells)
        {
            var box = new Rect2I(left + cell.X * step, top + cell.Y * step, Math.Max(1, step - 2), Math.Max(1, step - 2));
            image.FillRect(box, Ink);
            if (step > 4) image.FillRect(box.Grow(-1), Grid);
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static void PaintGrid(GridContainer grid, int width, int height, HashSet<BackpackCell> valid,
        HashSet<BackpackCell> main, HashSet<BackpackCell> equipment)
    {
        ClearChildren(grid);
        grid.Columns = width;
        int side = Math.Clamp(112 / Math.Max(width, height), 4, 16);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            BackpackCell cell = new(x, y);
            Color color = main.Contains(cell) ? Dantian : equipment.Contains(cell) ? Equipment :
                valid.Contains(cell) ? Grid : Colors.Transparent;
            grid.AddChild(new ColorRect
            {
                Color = main.Count > 0 && color == Grid ? Paper : color,
                CustomMinimumSize = new Vector2(side, side), MouseFilter = MouseFilterEnum.Ignore
            });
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
    internal IReadOnlyList<string> Keywords { get; init; } = [];
    internal IReadOnlyList<BackpackCell> Shape { get; init; } = [];
    internal IReadOnlyList<KeyValuePair<string, int>> Mana { get; init; } = [];
    internal ObserverArtCatalog? Assets { get; init; }
    internal BackpackLevelDefine? Layout { get; init; }
    internal string State { get; init; } = "";
    internal string Equipment { get; init; } = "";
    internal string Cultivation { get; init; } = "";
    internal string Reward { get; init; } = "";
    internal int? Points { get; init; }
    internal int MaxPoints { get; init; }

    internal static CardTipData Definition(CardDefine card, Texture2D? art, ObserverArtCatalog? assets,
        IReadOnlyList<BackpackCell> shape, CultivationDefine? method, Func<CultivationPointDefine, string> rewardName,
        int level = 1, int? points = null)
    {
        BackpackLevelDefine? layout = null;
        if (method != null)
        {
            // 编辑器可预览尚未通过校验的功法，几何诊断仍由模板编辑入口处理。
            try { layout = method.GetBackpackDefinition(level); }
            catch (InvalidOperationException) { }
        }

        string reward = "";
        if (method != null && points is int current && current < method.MaxPoint)
        {
            var next = method.Points.Where(node => node.Threshold > current).MinBy(node => node.Threshold);
            if (next != null) reward = $"下一节点　{next.Threshold} · {rewardName(next)}";
        }
        else if (method != null && points == null && method.Points.Length > 0)
            reward = string.Join("\n", method.Points.OrderBy(node => node.Threshold)
                .Select(node => $"{node.Threshold} · {rewardName(node)}"));
        return new CardTipData(ObserverArtCatalog.CardName(card.DisplayName, card.ID), card.Desc, art)
        {
            Keywords = card.Keywords, Shape = shape, Mana = card.ManaCost.ToArray(),
            Assets = assets, Layout = layout,
            State = card.Keywords.Contains("Amount") ? $"弹药上限　{card.AmountMax}" : "",
            Cultivation = method == null || points == null ? "" : points >= method.MaxPoint
                ? $"修行进度　{points}/{method.MaxPoint}　已修满" : $"修行进度　{points}/{method.MaxPoint}",
            Reward = reward, Points = points, MaxPoints = method?.MaxPoint ?? 0
        };
    }
}
