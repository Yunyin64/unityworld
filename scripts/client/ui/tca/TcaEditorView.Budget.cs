using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.UI.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Tca;

public partial class TcaEditorView
{
    private int? filterSize;
    private readonly HashSet<int> selectedTotals = [];
    private bool equalCost;
    private bool shapeLocked;
    private bool costLocked;
    private bool withinBudget;
    private IReadOnlyCollection<int>? AllowedTotals => equalCost || selectedTotals.Count == 0 ? null : selectedTotals;

    private (double Space, double Adjustment, double Total) CurrentBudget()
    {
        if (filterSize.HasValue && card.GetSize(catalog.GetShape) != filterSize)
            throw new InvalidDataException($"请选择 {filterSize} 格的形状。");
        return effectMgr.CalculateBudget(card, AllowedTotals, equalCost);
    }

    private void RefreshBudget()
    {
        var label = GetNode<Label>("%Budget");
        withinBudget = false;
        try
        {
            var price = CurrentBudget();
            double? left = price.Total - effects?.Score;
            withinBudget = left >= 0;
            string difference = !left.HasValue ? "效果待补" : left < 0
                ? $"超出 {FormatScore(-left.Value)} 分" : $"剩余 {FormatScore(left.Value)} 分";
            label.Text = $"空间 {FormatScore(price.Space)}    费用 {price.Adjustment:+0.##;-0.##;0}    预算 {FormatScore(price.Total)}    ·    {difference}";
        }
        catch (InvalidDataException error) { label.Text = error.Message; }
        label.AddThemeColorOverride("font_color", withinBudget ? UiPalette.Get("status.success") : Red);
        UpdateAdopt();
    }

    private void DrawCost(bool shape, bool cost)
    {
        // 结果完整时才写入，避免形状已变而费用抽取失败。
        var drawn = effectMgr.DrawCost(random, filterSize, AllowedTotals, equalCost, card.Keywords.Contains("Passive"),
            shape && !shapeLocked ? null : card.SizeShape,
            cost && !costLocked ? null : TcaCost.FromManaCost(card.ManaCost));
        card.SizeShape = drawn.ShapeId;
        card.ManaCost = drawn.Cost.ToManaCost();
        RenderProperties();
        MarkPropertiesEdited();
        Notice("已更新成本，保留当前牌效。");
    }

    private Action RenderCostControls()
    {
        var shapes = effectMgr.GetShapes();
        var costs = effectMgr.Costs;
        var sizes = shapes.Select(s => s.Cells.Count).Distinct().Order().ToArray();
        var filters = new HFlowContainer();
        CardAuthoringFields.Row(propertyFields, "抽取范围", filters);
        var size = new OptionButton { Name = "SizeFilter", SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false };
        filters.AddChild(size);
        size.AddItem("全部占格");
        foreach (int n in sizes) size.AddItem($"{n} 格");
        size.Select(Array.IndexOf(sizes, filterSize ?? 0) + 1);
        size.ItemSelected += i => Run(() =>
        {
            filterSize = i == 0 ? null : sizes[i - 1];
            RenderProperties();
            RefreshBudget();
        });

        var totals = new MenuButton { Name = "CostTotals", Flat = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, Disabled = equalCost };
        foreach (var style in new[] { "normal", "hover", "pressed", "disabled" })
            totals.AddThemeStyleboxOverride(style, GetThemeStylebox(style, "Button"));
        filters.AddChild(totals);
        var menu = totals.GetPopup();
        menu.HideOnCheckableItemSelection = false;
        var fees = costs.Patterns.Select(r => r.Total).Distinct().Order().ToArray();
        menu.AddCheckItem("全部费用");
        foreach (int fee in fees) menu.AddCheckItem($"{fee} 费");
        void UpdateTotals()
        {
            totals.TooltipText = equalCost ? "跟随占格" : selectedTotals.Count == 0 ? "全部费用" : string.Join("、", selectedTotals.Order()) + " 费";
            totals.Text = !equalCost && selectedTotals.Count > 2 ? $"已选 {selectedTotals.Count} 档" : totals.TooltipText;
            menu.SetItemChecked(0, selectedTotals.Count == 0);
            for (int i = 0; i < fees.Length; i++) menu.SetItemChecked(i + 1, selectedTotals.Contains(fees[i]));
        }
        UpdateTotals();
        menu.IndexPressed += index =>
        {
            if (index == 0) selectedTotals.Clear();
            else if (!selectedTotals.Add(fees[index - 1])) selectedTotals.Remove(fees[index - 1]);
            UpdateTotals();
            RefreshBudget();
        };
        var equal = new CheckBox { Name = "EqualCost", Text = "等量", ButtonPressed = equalCost, TooltipText = "总费等于占格" };
        filters.AddChild(equal);
        equal.Toggled += on => Run(() => { equalCost = on; RenderProperties(); RefreshBudget(); });

        var shapePicker = new OptionButton { Name = "CardShape", FitToLongestItem = false, ClipText = true };
        var popupPaper = GetThemeStylebox("panel", "PopupMenu");
        shapePicker.GetPopup().AddThemeStyleboxOverride("panel", popupPaper);
        var available = shapes.Where(s => !filterSize.HasValue || s.Cells.Count == filterSize).ToArray();
        foreach (var shape in available)
            shapePicker.AddIconItem(CardTip.ShapeIcon(shape),
                $"{DefinitionName(shape)}  ·  {shape.Cells.Count} 格   {shape.Score:0.##} 分   权重 {shape.Weight}");
        shapePicker.Select(Array.FindIndex(available, s => s.ID == card.SizeShape));
        // 收起时只显示图标和名称，菜单与悬停提示保留完整的占格、分值和权重。
        if (shapePicker.Selected >= 0)
        {
            shapePicker.TooltipText = shapePicker.GetItemText(shapePicker.Selected);
            shapePicker.Text = DefinitionName(available[shapePicker.Selected]);
        }
        shapePicker.ItemSelected += index => Run(() =>
        {
            card.SizeShape = available[index].ID;
            RenderProperties();
            MarkPropertiesEdited();
        });
        CardAuthoringFields.Row(propertyFields, "形状", shapePicker);

        var grade = new OptionButton { Name = "TotalFee", FitToLongestItem = false };
        var palette = new OptionButton { Name = "Palette", FitToLongestItem = false, ClipText = true };
        grade.GetPopup().AddThemeStyleboxOverride("panel", popupPaper);
        palette.GetPopup().AddThemeStyleboxOverride("panel", popupPaper);
        palette.GetPopup().MaxSize = new Vector2I(0, 480);
        CardAuthoringFields.Row(propertyFields, "总费用", grade);
        CardAuthoringFields.Row(propertyFields, "费用组合", palette);
        var colors = new List<TcaCost>();
        var allowed = new List<int>();
        void SyncCost()
        {
            grade.Clear();
            palette.Clear();
            palette.TooltipText = "";
            colors.Clear();
            allowed.Clear();
            bool passive = card.Keywords.Contains("Passive");
            grade.Disabled = passive;
            palette.Disabled = true;
            if (passive)
            {
                grade.AddItem("零费");
                palette.AddItem("常驻被动");
                return;
            }

            // 手选先限定总费，再列出这个费档下的具体配色，包含允许手选的零权重行。
            foreach (int fee in fees)
            {
                if (equalCost ? fee != card.GetSize(catalog.GetShape) : AllowedTotals != null && !AllowedTotals.Contains(fee)) continue;
                grade.AddItem($"{fee} 费");
                allowed.Add(fee);
            }
            int current = allowed.FindIndex(fee => fee == card.ManaCost.Values.Sum(n => (long)n));
            grade.Select(current);
            if (current < 0) { grade.Text = "选择总费用"; return; }
            foreach (var row in costs.Patterns.Where(row => row.Total == allowed[current]).OrderByDescending(row => row.Generic))
            foreach (var color in costs.EnumerateCosts(row.ID))
            {
                colors.Add(color);
                palette.AddItem($"{color}     ·    修正 {row.Score:+0.##;-0.##;0}    结构权重 {row.Weight}");
            }
            palette.Disabled = colors.Count == 0;
            palette.Select(-1);
            try { palette.Select(colors.IndexOf(TcaCost.FromManaCost(card.ManaCost))); }
            catch (InvalidDataException) { /* 未定价的手填费用由预算栏说明。 */ }
            if (palette.Selected >= 0)
            {
                palette.TooltipText = palette.GetItemText(palette.Selected);
                palette.Text = colors[palette.Selected].ToString();
            }
        }
        menu.IndexPressed += _ => SyncCost();
        SyncCost();
        grade.ItemSelected += index => Run(() =>
        {
            // 换费档优先预选纯通用，随后可直接改选任一具体组合。
            var row = costs.Patterns.Where(r => r.Total == allowed[(int)index]).MaxBy(r => r.Generic)!;
            card.ManaCost = costs.EnumerateCosts(row.ID)[0].ToManaCost();
            RenderProperties();
            MarkPropertiesEdited();
        });
        palette.ItemSelected += index => Run(() =>
        {
            card.ManaCost = colors[(int)index].ToManaCost();
            RenderProperties();
            MarkPropertiesEdited();
        });

        // 窄栏按功能分行，两个锁定选项和三个抽取操作分别保持在一起。
        var options = new HFlowContainer();
        propertyFields.AddChild(options);
        var locks = new HBoxContainer();
        var draws = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        options.AddChild(locks);
        options.AddChild(draws);
        var keepShape = new CheckBox { Name = "LockShape", Text = "锁形状", ButtonPressed = shapeLocked };
        var keepCost = new CheckBox { Name = "LockCost", Text = "锁费用", ButtonPressed = costLocked };
        var drawShape = new Button { Name = "DrawShape", Text = "抽形状", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var drawCost = new Button { Name = "DrawCost", Text = "抽费用", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var both = new Button { Name = "DrawBoth", Text = "抽取成本", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        locks.AddChild(keepShape);
        locks.AddChild(keepCost);
        draws.AddChild(drawShape);
        draws.AddChild(drawCost);
        draws.AddChild(both);
        void ApplyLocks()
        {
            drawShape.Disabled = shapeLocked;
            drawCost.Disabled = costLocked || card.Keywords.Contains("Passive");
            both.Disabled = drawShape.Disabled && drawCost.Disabled;
        }
        ApplyLocks();
        keepShape.Toggled += on => { shapeLocked = on; ApplyLocks(); };
        keepCost.Toggled += on => { costLocked = on; ApplyLocks(); };
        drawShape.Pressed += () => Run(() => DrawCost(true, false));
        drawCost.Pressed += () => Run(() => DrawCost(false, true));
        both.Pressed += () => Run(() => DrawCost(true, true));
        return () => { SyncCost(); ApplyLocks(); };
    }
}
