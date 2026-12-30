using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using Xianxia.Client.UI.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Tca;

public partial class TcaEditorView
{
    private readonly List<(CardDefine? Card, TcaTemplate? Template)> variants = [];

    private static void DisableVariantItem(ItemList list, int index)
    {
        list.SetItemDisabled(index, true);
        // Godot 4.7 的 ItemList 绘制禁用项时会将文字 alpha 减半。只补偿文字，图标仍由引擎压暗。
        var color = UiPalette.Get("text.muted");
        list.SetItemCustomFgColor(index, new Color(color, color.A * 2f));
    }

    private void ShowVariants(bool show)
    {
        var results = GetNode<ItemList>("%VariantList");
        var toggle = GetNode<Button>("%VariantToggle");
        toggle.Visible = variants.Count > 0;
        toggle.Text = show ? "查看已存样本" : $"查看批量结果 · {variants.Count} 条";
        results.Visible = show;
        sampleScroll.Visible = !show;
        clearSamples.Visible = !show;
        sampleCount.Text = show ? $"批量 {variants.Count} 条" : $"{samples.Count} 条";
    }

    private void OpenVariant(int index)
    {
        var draft = variants[index];
        if (draft.Card == null || draft.Template == null) return;
        card = TemplateJson.Clone(draft.Card);
        cultivation = null;
        selectedId = null;
        effects = effectMgr.Evaluate(TemplateJson.Clone(draft.Template));
        MarkEdited();
        RenderProperties();
        RenderEffects();
        Notice("已载入独立草稿。核对卡名和牌效后点「确定」保存样本。");
    }

    private void OpenBatch()
    {
        var panel = GetNode<Panel>("%BatchPanel");
        var form = GetNode<VBoxContainer>("%BatchForm");
        void ShowBatch(bool visible)
        {
            GetNode<Panel>("%EffectPanel").Visible = !visible;
            GetNode<Panel>("%ReservedPanel").Visible = !visible;
            panel.Visible = visible;
        }
        Clear(form);
        var header = new HBoxContainer();
        form.AddChild(header);
        FlowText(header, "批量制卡", 23, false);
        var close = new Button { Name = "CloseBatch", Text = "返回拼装" };
        header.AddChild(close);
        close.Pressed += () => ShowBatch(false);

        // 只滚动批量参数和选项。返回与生成始终留在面板内。
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, FollowFocus = true };
        form.AddChild(scroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(body);
        FlowText(body, "选择一个基础效果。指定的参数保持不变，自动档位按每张卡的预算分配。", 16);

        var ports = new List<(TcaMode Mode, APIType Kind, string Id, string Name)>();
        foreach (var (mode, kind) in new[] { (TcaMode.Contest, APIType.Contest), (TcaMode.Action, APIType.Action), (TcaMode.Aura, APIType.Aura) })
        {
            var empty = new TcaTemplate { Effects = [new TcaEffect { Mode = mode, Slots = [new() { Kind = kind }] }] };
            foreach (var item in effectMgr.Evaluate(empty).SlotResults[0][0].TemplateChoices)
                ports.Add((mode, kind, item.Id, item.Name));
        }
        if (ports.Count == 0) throw new InvalidDataException("没有可以独立生成的基础效果。");
        var port = new OptionButton { Name = "BatchPort", FitToLongestItem = false, ClipText = true };
        foreach (var item in ports) port.AddItem($"{item.Name}   ·   {item.Kind}   ·   {item.Id}");
        CardAuthoringFields.Row(body, "基础效果", port);
        var original = effects?.Template.Effects.FirstOrDefault()?.Slots.LastOrDefault();
        port.Select(Math.Max(0, ports.FindIndex(p => p.Id == original?.TemplateId)));
        var parameters = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddChild(parameters);
        var held = new TcaSlot();
        var costs = effectMgr.Costs;
        var shapes = effectMgr.GetShapes(filterSize);
        var choices = new List<TcaCost>();
        var selected = new HashSet<TcaCost>();
        var tabs = new Dictionary<int, Button>();
        int currentFee = -1;
        body.AddChild(new HSeparator());
        var feeBar = new HFlowContainer { Name = "FeeTabs" };
        body.AddChild(feeBar);
        var hint = FlowText(body, "先选总费用，再点选下方组合。切换费用会保留已选项。", 16);
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 10);
        body.AddChild(columns);

        var generate = new Button { Name = "GenerateVariants", Text = "生成所选组合", ThemeTypeVariation = "SelectedButton" };
        (ItemList List, Label Title, Button All, Button Clear) Selection(string name, string caption, bool feeList)
        {
            var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            columns.AddChild(column);
            var row = new HBoxContainer();
            column.AddChild(row);
            var title = FlowText(row, caption, 16);
            var all = new Button { Name = name + "All", Text = "全选" };
            var clear = new Button { Name = name + "Clear", Text = "清空" };
            row.AddChild(all);
            row.AddChild(clear);
            var list = new ItemList { Name = name, ThemeTypeVariation = "EditorList", SelectMode = ItemList.SelectModeEnum.Toggle,
                CustomMinimumSize = new(0, 150), SizeFlagsVertical = SizeFlags.ExpandFill };
            list.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("editor"));
            list.AddThemeConstantOverride("v_separation", 6);
            column.AddChild(list);
            if (feeList)
            {
                list.MaxColumns = 3;
                list.FixedColumnWidth = 160;
            }
            else list.FixedIconSize = new Vector2I(48, 24);
            all.Pressed += () =>
            {
                for (int i = 0; i < list.ItemCount; i++)
                    if (!list.IsItemDisabled(i)) list.Select(i, false);
                if (feeList) selected.UnionWith(choices);
            };
            clear.Pressed += () =>
            {
                list.DeselectAll();
                if (feeList) selected.ExceptWith(choices);
            };
            return (list, title, all, clear);
        }
        var (shapeList, _, shapeAll, shapeClear) = Selection("BatchShapes", "形状", false);
        var (costList, heading, feeAll, feeClear) = Selection("BatchCosts", "费用组合", true);
        foreach (var button in new[] { shapeAll, shapeClear, feeAll, feeClear }) button.Pressed += UpdateCounts;
        costList.MultiSelected += (index, on) =>
        {
            if (on) selected.Add(choices[(int)index]);
            else selected.Remove(choices[(int)index]);
            UpdateCounts();
        };
        shapeList.MultiSelected += (_, _) => UpdateCounts();

        void UpdateCounts()
        {
            foreach (var (fee, button) in tabs)
            {
                int count = selected.Count(v => v.ToManaCost().Values.Sum() == fee);
                button.Text = count == 0 ? $"{fee} 费" : $"{fee} 费 · {count}";
                button.ThemeTypeVariation = currentFee == fee ? "SelectedButton" : "Button";
            }
            heading.Text = currentFee < 0 ? "费用组合" : $"{currentFee} 费  {choices.Count(selected.Contains)}/{choices.Count}";
            feeAll.Disabled = feeClear.Disabled = currentFee < 0;
            hint.Text = currentFee < 0 ? "先选总费用，再点选下方组合。切换费用会保留已选项。"
                : $"共选 {selected.Count} 种费用组合。全选与清空只影响当前费档。";
            generate.Disabled = selected.Count == 0 || shapeList.GetSelectedItems().Length == 0;
        }

        void ShowFee(int fee)
        {
            currentFee = fee;
            choices.Clear();
            costList.Clear();
            if (fee == 0) choices.Add(default);
            else if (fee > 0)
            {
                if (costLocked) choices.Add(TcaCost.FromManaCost(card.ManaCost));
                else foreach (var row in costs.Patterns.Where(row => row.Total == fee).OrderByDescending(row => row.Generic))
                    choices.AddRange(costs.EnumerateCosts(row.ID));
            }
            foreach (var item in choices)
            {
                int index = costList.AddItem(item.ToString());
                costList.SetItemTooltip(index, item.ToString());
                if (selected.Contains(item)) costList.Select(index, false);
            }
            UpdateCounts();
        }

        foreach (var shape in shapes)
        {
            int i = shapeList.AddItem($"{DefinitionName(shape)}  ·  {shape.Cells.Count} 格   {shape.Score:0.##} 分",
                CardTip.ShapeIcon(shape));
            shapeList.SetItemTooltip(i, shapeList.GetItemText(i));
            if (!shapeLocked || card.SizeShape == shape.ID) shapeList.Select(i, false);
            else DisableVariantItem(shapeList, i);
        }

        void SetPort()
        {
            port.TooltipText = port.GetItemText(port.Selected);
            Clear(parameters);
            var current = ports[port.Selected];
            held = new TcaSlot { Kind = current.Kind, TemplateId = current.Id };
            var template = new TcaTemplate { Effects = [new TcaEffect { Mode = current.Mode, Slots = [held] }] };
            var slot = effectMgr.Evaluate(template).SlotResults[0][0];
            foreach (var group in slot.ParameterChoices.GroupBy(option => option.ParameterName))
            {
                string key = group.Key;
                var options = group.ToArray();
                var picker = new OptionButton { Name = "Batch" + key, FitToLongestItem = false, ClipText = true };
                picker.AddItem("自动分配");
                foreach (var option in options)
                {
                    string text = TcaEffectText.ParameterText(option.Value, option.Label);
                    picker.AddItem(string.IsNullOrEmpty(text) || text == option.Value.ToString() ? option.Value.ToString() : $"{text}   {option.Value}");
                }
                int initial = options[0].Value.ValueKind == JsonValueKind.Number ? 0 : 1;
                if (initial != 0 && original?.TemplateId == held.TemplateId && original.Parameters.TryGetValue(key, out var value))
                    initial = Math.Max(1, Array.FindIndex(options, o => o.Value.ToString() == value.ToString()) + 1);
                void Choose(long index)
                {
                    picker.TooltipText = picker.GetItemText((int)index);
                    if (index == 0) held.Parameters.Remove(key);
                    else held.Parameters[key] = options[index - 1].Value;
                }
                picker.Select(initial);
                Choose(initial);
                picker.ItemSelected += Choose;
                CardAuthoringFields.Row(parameters, key, picker);
            }
            selected.Clear();
            tabs.Clear();
            Clear(feeBar);
            FlowText(feeBar, "总费用", 17, false).SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            IEnumerable<int> totals = costs.Patterns.Select(r => r.Total).Distinct().Order()
                .Where(n => (AllowedTotals == null || AllowedTotals.Contains(n)) &&
                    (!equalCost || shapes.Any(s => s.Cells.Count == n)));
            if (held.Kind == APIType.Aura) { totals = [0]; selected.Add(default); }
            else if (costLocked)
            {
                var fixedCost = TcaCost.FromManaCost(card.ManaCost);
                totals = [costs.Find(fixedCost).Total];
                selected.Add(fixedCost);
            }
            foreach (int fee in totals)
            {
                var tab = new Button { Name = $"Fee{fee}", CustomMinimumSize = new Vector2(75, 32) };
                feeBar.AddChild(tab);
                tabs.Add(fee, tab);
                tab.Pressed += () => ShowFee(fee);
            }
            ShowFee(tabs.Count == 1 ? tabs.Keys.Single() : -1);
        }
        port.ItemSelected += _ => Run(SetPort);
        SetPort();
        form.AddChild(generate);
        generate.Pressed += () => Run(() =>
        {
            var ids = shapeList.GetSelectedItems().Where(i => !shapeList.IsItemDisabled(i)).Select(i => shapes[i].ID);
            IEnumerable<TcaCost> fees = selected.OrderBy(v => v.ToManaCost().Values.Sum()).ThenBy(v => v.ToString());
            if (shapeLocked) ids = ids.Where(id => id == card.SizeShape);
            if (filterSize.HasValue) ids = ids.Where(id => catalog.GetShape(id)?.Cells.Count == filterSize);
            if (held.Kind != APIType.Aura)
            {
                if (AllowedTotals != null) fees = fees.Where(v => AllowedTotals.Contains(v.ToManaCost().Values.Sum()));
                if (costLocked) fees = fees.Where(v => v == TcaCost.FromManaCost(card.ManaCost));
            }
            var results = effectMgr.DrawVariants(held, ids, fees, equalCost);
            if (results.Count == 0) throw new InvalidDataException("所选形状和费用没有合法组合。");
            var list = GetNode<ItemList>("%VariantList");
            list.Clear();
            variants.Clear();
            // 同形状的数百种费用只用一张格图。
            var icons = shapes.ToDictionary(s => s.ID, s => (Icon: CardTip.ShapeIcon(s), Name: DefinitionName(s)));
            foreach (var result in results)
            {
                string title = $"{icons[result.ShapeId].Name}  ·  {result.Cost}";
                if (result.Result == null)
                {
                    variants.Add((null, null));
                    int failed = list.AddItem($"{title}   {result.Error}", icons[result.ShapeId].Icon);
                    list.SetItemTooltip(failed, $"{title}\n{result.Error}");
                    DisableVariantItem(list, failed);
                    continue;
                }
                var draft = new CardDefine
                {
                    SizeShape = result.ShapeId, ManaCost = result.Cost.ToManaCost(),
                    DisplayName = string.IsNullOrWhiteSpace(card.DisplayName) ? ports[port.Selected].Name : card.DisplayName,
                    Keywords = held.Kind == APIType.Aura ? ["Passive"] : ["Active", "FaShu"],
                    Rarity = card.Rarity, Desc = TcaEffectText.Describe(result.Result).Description
                };
                TcaCardProperties.Prepare(draft, result.Result.Template, catalog);
                variants.Add((draft, result.Result.Template));
                int index = list.AddItem($"{title}    {result.Result.Score:0.##} / {result.Budget:0.##} 分", icons[result.ShapeId].Icon);
                list.SetItemTooltip(index, $"{list.GetItemText(index)}\n{draft.Desc}");
            }
            ShowBatch(false);
            ShowVariants(true);
            int first = variants.FindIndex(item => item.Card != null);
            if (first >= 0) { list.Select(first); OpenVariant(first); }
            Notice($"共 {results.Count} 组，{variants.Count(item => item.Card != null)} 张可用。点左侧结果查看并编辑。");
        });
        ShowBatch(true);
    }
}
