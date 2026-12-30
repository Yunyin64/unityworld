using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>按共享场景的区块展示卡牌数据，窗口层统一管理位置和操作。</summary>
public partial class CardTip : PanelContainer
{
    private static readonly PackedScene Field = GD.Load<PackedScene>("res://scenes/ui/CardTipField.tscn");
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
        ["Pill"] = "丹药", ["Wound"] = "伤口", ["Shield"] = "盾牌", ["SpiritStone"] = "灵石", ["Accessory"] = "饰品",
        ["Armor"] = "护甲", ["Shoes"] = "鞋履", ["Flexible"] = "灵活", ["FuLu"] = "符箓", ["Temp"] = "临时", ["Contest"] = "拼点"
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
        // 留存实际绘制的内容，防止同一张卡的关键词、形状或充能原地变化后仍显示旧值。
        current = data with
        {
            Layout = data.Layout?.Clone(), AssignedElements = data.AssignedElements?.ToArray(),
            Shape = data.Shape.ToArray(), Keywords = data.Keywords.ToArray(), Mana = data.Mana.ToArray()
        };

        var title = GetNode<Label>("%Title");
        title.Text = data.Title;
        title.CustomMinimumSize = new Vector2(Mathf.Min(156, title.GetThemeFont("font")
            .GetStringSize(data.Title, fontSize: title.GetThemeFontSize("font_size")).X), 0);
        GetNode<TextureRect>("%Image").Texture = data.Art;
        GetNode<Control>("%ImageSlot").Visible = data.Art != null;
        // 关键词和当前状态跟随标题换行，数值留在下方的独立字段中。
        var heading = GetNode<HFlowContainer>("%Heading");
        foreach (Node child in heading.GetChildren())
        {
            if (child == title) continue;
            heading.RemoveChild(child);
            child.QueueFree();
        }
        void Tag(string name, string text, string style)
        {
            var chip = new PanelContainer
            {
                Name = name,
                MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ThemeTypeVariation = "CardTag"
            };
            chip.AddChild(new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = style });
            heading.AddChild(chip);
        }
        foreach (string keyword in data.Keywords.Distinct())
        {
            if (keyword == "Amount" && (data.AmmoRemaining.HasValue || data.AmmoCapacity.HasValue)) continue;
            var definition = CardTipData.Keyword(keyword);
            string name = string.IsNullOrEmpty(definition?.DisplayName)
                ? KeywordNames.GetValueOrDefault(keyword, ObserverArtCatalog.ContestName(keyword)) : definition.DisplayName;
            Tag($"Keyword{heading.GetChildCount()}", name, definition?.IsMain == true ? "MainKeyword" : "CardKeyword");
        }
        if (data.IsEquipped) Tag("Equipped", "装备中", "PositiveCaption");
        if (data.IsVital) Tag("Vital", "本命物", "AccentBody");
        if (data.IsActive) Tag("Active", "已激活", "PositiveCaption");
        if (data.IsWaiting) Tag("Waiting", "满灵待命", "PositiveCaption");
        if (data.IsFrozen) Tag("Frozen", "冻结", "EmphasisNote");

        GetNode<Control>("%ShapeRow").Visible = data.Shape.Count != 0;
        // 各入口传入的都是实际朝向的占格，形状本身即可表达旋转。
        if (data.Shape.Count > 0)
            PaintGrid(GetNode<Control>("%Shape"), data.Shape.Select(BackpackHexGrid.Local).ToArray());

        var mana = GetNode<Control>("%Mana");
        ClearChildren(mana);
        // 与卡面共用指定／通用份额的分配，详情仍按传入的需求顺序展示。
        var charged = data.AssignedElements == null ? null : ObserverCardPainter.Costs(data.Mana, data.AssignedElements)
            .ToDictionary(cost => cost.Element, cost => cost.Current);
        foreach (var cost in data.Mana)
        {
            if (cost.Value <= 0) continue;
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
        GetNode<Control>("%ManaRow").Visible = mana.GetChildCount() > 0;

        BindFields(data);
        GetNode<Control>("%BackpackRow").Visible = data.Layout != null;
        if (data.Layout is { } layout)
            PaintGrid(GetNode<Control>("%Backpack"), layout.GetValidCells(), layout, data.MainRow, data.ScanMode);

        GetNode<Control>("%EffectPanel").Visible = SetText("%Description", data.Description);
        GetNode<Control>("%GongFaStats").Visible = SetText("%GongFaStatsText", data.GongFaStats);
        bool hasReward = SetText("%Reward", data.Reward);
        GetNode<Control>("%RewardLabel").Visible = hasReward;
        var progress = GetNode<ProgressBar>("%Progress");
        progress.Visible = data.Points.HasValue && data.MaxPoints > 0;
        GetNode<Control>("%ProgressRow").Visible = progress.Visible;
        GetNode<Control>("%GrowthDivider").Visible = progress.Visible || hasReward;
        if (progress.Visible)
        {
            int points = data.Points!.Value;
            GetNode<Label>("%Cultivation").Text = $"{points}/{data.MaxPoints}";
            progress.Value = 100.0 * points / data.MaxPoints;
        }
        return true;
    }

    private void BindFields(CardTipData data)
    {
        var counts = GetNode<HFlowContainer>("%Counts");
        var equipment = GetNode<HFlowContainer>("%Equipment");
        var details = GetNode<VBoxContainer>("%Details");
        ClearChildren(counts);
        ClearChildren(equipment);
        ClearChildren(details);

        if (data.Stack > 1) AddField(counts, "Quantity", "数量", $"×{data.Stack}");
        if (data.AmmoRemaining is int ammo)
            AddField(counts, "Ammo", "弹药", data.AmmoCapacity is int max ? $"{ammo}/{max}" : ammo.ToString());
        else if (data.AmmoCapacity is int capacity)
            AddField(counts, "Ammo", "弹药", capacity.ToString());
        if (data.UseCount > 0) AddField(counts, "Uses", "使用", $"{data.UseCount} 次");
        if (data.Equipment is { } stats)
        {
            AddField(equipment, "Attack", "攻击", stats.Attack.ToString());
            AddField(equipment, "Defend", "防御", stats.Defend.ToString());
            AddField(equipment, "Speed", "速度", $"{stats.Speed:g}");
        }
        AddField(details, "Forms", "招式", data.Forms);
        AddField(details, "Source", "来源", data.Source);
        AddField(details, "Traits", "特质", data.Traits);
        AddField(details, "Hint", "提示", data.Hint);
        if (data.CanSplit && data.Stack > 1) AddField(details, "Split", "拆分", "Shift + 右键");
        counts.Visible = counts.GetChildCount() > 0;
        equipment.Visible = equipment.GetChildCount() > 0;
        details.Visible = details.GetChildCount() > 0;
    }

    private static void AddField(Container group, string key, string caption, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var row = Field.Instantiate<HBoxContainer>();
        row.Name = key;
        row.GetNode<Label>("Caption").Text = caption;
        var value = row.GetNode<Label>("Value");
        value.Text = text;
        // 数值字段整项换行，说明类字段可在标题右侧折行。
        if (group is HFlowContainer)
        {
            value.AutowrapMode = TextServer.AutowrapMode.Off;
            value.ThemeTypeVariation = "PositiveReading";
        }
        group.AddChild(row);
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
        BackpackLevelDefine? layout = null, int mainRow = 0, BackpackScanMode? scanMode = null)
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
        if (layout?.ScanCenter is { } origin)
        {
            // 扩圈沿第一圈六个邻格的格心连线，错行和扩包偏移与底图保持一致。
            host.AddChild(new Line2D
            {
                Name = "ScanRing", Closed = true, Antialiased = true,
                DefaultColor = UiPalette.Get("sweep.direction"), Width = 2,
                Position = -bounds.Position,
                Points = Enumerable.Range(0, 6).Select(i =>
                    grid.Center(BackpackCoordinates.Neighbor(origin, i, new(0, mainRow)))).ToArray()
            });
        }
        else if (layout != null && scanMode is BackpackScanMode.LeftToRight or BackpackScanMode.TopDown)
        {
            // 只标出起扫的一排格子。逐行扫画顶排横线，逐列扫画左列竖线。
            bool rows = scanMode == BackpackScanMode.TopDown;
            int Batch(BackpackCell cell) => rows ? cell.Y : cell.X;
            int first = cells.Min(Batch);
            var band = cells.Where(cell => Batch(cell) == first).Select(grid.Box).Aggregate((a, b) => a.Merge(b));
            var middle = band.GetCenter() - bounds.Position;
            var axis = rows ? Vector2.Right : Vector2.Down;
            var half = axis * (band.Size.Dot(axis) / 2 - grid.Width * .25f);
            host.AddChild(new Line2D
            {
                Name = "ScanLine", DefaultColor = UiPalette.Get("sweep.direction"), Width = 2, Antialiased = true,
                Points = [middle - half, middle + half]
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
    internal BackpackScanMode? ScanMode { get; init; }
    internal int MainRow { get; init; }
    internal bool IsEquipped { get; init; }
    internal bool IsVital { get; init; }
    internal bool IsActive { get; init; }
    internal bool IsWaiting { get; init; }
    internal bool IsFrozen { get; init; }
    internal int Stack { get; init; }
    internal bool CanSplit { get; init; }
    internal int UseCount { get; init; }
    internal int? AmmoRemaining { get; init; }
    internal int? AmmoCapacity { get; init; }
    internal StageEquipmentValue? Equipment { get; init; }
    internal string Forms { get; init; } = "";
    internal string Source { get; init; } = "";
    internal string Traits { get; init; } = "";
    internal string Hint { get; init; } = "";
    internal string GongFaStats { get; init; } = "";
    internal string Reward { get; init; } = "";
    internal int? Points { get; init; }
    internal int MaxPoints { get; init; }

    // 只展示本册实际领到的加成。相同进度的两册功法可以有不同的领取结果。
    internal static string FormatGongFaStats(IReadOnlyList<StatModifierEntry>? entries) =>
        entries is { Count: > 0 }
            ? string.Join("\n", entries.Select(item => DetailTips.StatAmount(item.StatId, item.Type, item.Value)))
            : "";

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
        // 无实例进度的图鉴、模板预览仍列完整奖励，已持有功法在进度条上查看和领取。
        if (method != null && points == null)
        {
            var milestones = method.Points.GroupBy(node => node.Threshold).OrderBy(group => group.Key);
            reward = string.Join("\n", milestones.Select(group =>
                $"{group.Key} · {string.Join("、", group.Select(rewardName))}"));
        }
        return new CardTipData(ObserverArtCatalog.CardName(card.DisplayName, card.ID), card.Desc, art)
        {
            Keywords = card.Keywords, Shape = shape, Mana = card.ManaCost.ToArray(),
            Assets = assets, Layout = layout, ScanMode = method?.ScanMode,
            AmmoCapacity = card.Keywords.Contains("Amount") && card.AmountMax > 0 ? card.AmountMax : null,
            Reward = reward, Points = points, MaxPoints = method?.MaxPoint ?? 0
        };
    }
}
