using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Templates;

/// <summary>角色模板编辑器与 TCA 工作台共用的卡牌属性表单。</summary>
internal static class CardAuthoringFields
{
    internal static void AddName(Control parent, CardDefine card, Action changed)
    {
        var name = new LineEdit { Name = "CardName", Text = card.DisplayName };
        Row(parent, "名称", name);
        name.TextChanged += value => { card.DisplayName = value; changed(); };
    }

    internal static void AddProperties(Control parent, TemplateCatalog catalog, CardDefine card, Action changed,
        Action? keywordsChanged = null)
    {
        var rarity = new OptionButton { Name = "CardRarity" };
        foreach (string title in new[] { "普通", "非常规", "稀有", "传说" }) rarity.AddItem(title);
        rarity.Select(card.Rarity is >= 0 and <= 3 ? card.Rarity : -1);
        Row(parent, "稀有度", rarity);
        rarity.ItemSelected += index => { card.Rarity = (int)index; changed(); };

        BuildManaCostEditor(parent, catalog, card, changed);
        var keywords = new Button { Name = "CardKeywords", CustomMinimumSize = new Vector2(0, 32) };
        Row(parent, "关键词", keywords);
        BindKeywordMenu(keywords, () => catalog.KeywordIds, card.Keywords, "选择关键词",
            catalog.GetKeyword, () => { changed(); keywordsChanged?.Invoke(); }, requireMain: true);
    }

    internal static HBoxContainer Row(Control parent, string label, Control input)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(row);
        var title = FlowText(row, label, 16, false);
        title.CustomMinimumSize = new Vector2(88, 32);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        input.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(input);
        return row;
    }

    private static void BuildManaCostEditor(Control parent, TemplateCatalog catalog, CardDefine card, Action changed)
    {
        var baseElements = new[] { ElementType.Jin, ElementType.Mu, ElementType.Shui, ElementType.Huo, ElementType.Tu, ElementType.None };
        var elementNames = baseElements.Select(element => element.ToString())
            .ToDictionary(id => id, ObserverArtCatalog.CostName, StringComparer.Ordinal);
        foreach (var element in catalog.ExtraElements)
            elementNames.TryAdd(element.ID, DefinitionName(element));

        var editor = new VBoxContainer { Name = "ManaCostEditor" };
        Row(parent, "灵元需求", editor);
        var rows = new VBoxContainer { Name = "ManaCostRows" };
        editor.AddChild(rows);
        var add = new OptionButton { Name = "AddManaCost", FitToLongestItem = false };
        editor.AddChild(add);

        void RefreshCosts()
        {
            Clear(rows);
            foreach (var cost in card.ManaCost)
            {
                string elementId = cost.Key;
                string label = elementNames.GetValueOrDefault(elementId, elementId);
                var row = new HBoxContainer();
                rows.AddChild(row);
                var element = FlowText(row, label, 16, false);
                element.ClipText = true;
                element.TooltipText = elementId;

                var minus = new Button { Text = "−", CustomMinimumSize = new Vector2(32, 30), TooltipText = $"减少{label}灵元" };
                var amount = new Label { CustomMinimumSize = new Vector2(38, 30), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var plus = new Button { Text = "+", CustomMinimumSize = new Vector2(32, 30), TooltipText = $"增加{label}灵元" };
                var remove = new Button { Text = "×", CustomMinimumSize = new Vector2(32, 30), TooltipText = $"移除{label}需求" };
                row.AddChild(minus);
                row.AddChild(amount);
                row.AddChild(plus);
                row.AddChild(remove);

                void UpdateAmount()
                {
                    int count = card.ManaCost[elementId];
                    amount.Text = count.ToString(CultureInfo.InvariantCulture);
                    minus.Disabled = count <= 1;
                    plus.Disabled = count == int.MaxValue;
                }
                UpdateAmount();
                minus.Pressed += () => { card.ManaCost[elementId]--; UpdateAmount(); changed(); };
                plus.Pressed += () => { card.ManaCost[elementId]++; UpdateAmount(); changed(); };
                remove.Pressed += () => { card.ManaCost.Remove(elementId); RefreshCosts(); changed(); };
            }

            add.Clear();
            add.AddItem("＋ 添加灵元");
            add.SetItemDisabled(0, true);
            foreach (var element in elementNames.Where(element => !card.ManaCost.ContainsKey(element.Key)))
            {
                add.AddItem(element.Value);
                add.SetItemMetadata(add.ItemCount - 1, element.Key);
            }
            add.Select(0);
            add.Disabled = add.ItemCount == 1;
        }

        add.ItemSelected += index =>
        {
            if (index <= 0) return;
            card.ManaCost.TryAdd(add.GetItemMetadata((int)index).AsString(), 1);
            RefreshCosts();
            changed();
        };
        RefreshCosts();
    }

}
