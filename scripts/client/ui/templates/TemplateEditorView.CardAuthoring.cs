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

public partial class TemplateEditorView
{
    private CardDefine? authoredCard;
    private BackpackPosition? authoredPosition;
    private (TemplateDraft Draft, string CardId, BackpackPosition Position)? pendingAuthoredPlacement;
    private readonly Dictionary<string, (CardDefine Original, CardDefine Draft)> existingCardEdits = new(StringComparer.Ordinal);

    private void ToggleCardAuthoring()
    {
        if (_catalogSession.Current == null) return;
        if (authoredCard != null)
        {
            ConfirmLeaveCard(() => { });
            return;
        }
        authoredCard = new CardDefine { Keywords = ["Passive"] };
        _cardLibrary.ShowShapeLibrary(Catalog.Shapes);
        SelectAuthoredCard();
        ShowNotice("从形状库拖一块形状到背包。");
    }

    private void ApplyCardShape(string id, BackpackPosition anchor)
    {
        if (authoredCard == null || Catalog.GetShape(id)?.Cells is not { Count: > 0 } cells) return;
        authoredCard.SizeShape = id;
        authoredCard.Size = cells.Count;
        authoredPosition = anchor;
        SelectAuthoredCard();
        ShowNotice($"已选择 {id} · 占 {cells.Count} 格");
    }

    private void SelectAuthoredCard()
    {
        _selectedEntryId = null;
        _selectedCardId = null;
        detailsTabs.CurrentTab = 1;
        RefreshSelection();
    }

    private void RemoveAuthoredPreview()
    {
        authoredPosition = null;
        SelectAuthoredCard();
        ShowNotice("已收起新卡预览，仍可编辑或保存卡牌。");
    }

    private void RefreshAuthoringPreview() =>
        _loadout.SetAuthoringPreview(authoredCard != null, authoredCard, authoredPosition, _validation?.Template);

    private void BuildCardAuthoringForm(CardDefine card, CardDefine? original = null)
    {
        if (original == null && string.IsNullOrEmpty(card.SizeShape))
        {
            FlowText(cardDetails, "拖入形状后编辑卡牌属性。", 18);
            return;
        }
        string heading = original == null ? "新卡" : "编辑卡牌";
        string shape = string.IsNullOrEmpty(card.SizeShape) ? "" : $" · {card.SizeShape}";
        FlowText(cardDetails, $"{heading}{shape} · 占 {card.Size} 格", 21);
        var id = new LineEdit { Text = card.ID, PlaceholderText = "留空自动生成", Editable = original == null };
        Row(cardDetails, "卡牌 ID", id);
        if (original == null) id.TextChanged += value => card.ID = value;

        Button? revert = null;
        void Changed()
        {
            if (original == null) return;
            existingCardEdits[card.ID] = (original, card);
            if (revert != null) revert.Disabled = false;
        }

        var name = new LineEdit { Text = card.DisplayName };
        Row(cardDetails, "名称", name);
        name.TextChanged += value =>
        {
            card.DisplayName = value;
            if (original == null) RefreshAuthoringPreview();
            Changed();
        };

        var description = new TextEdit { Text = card.Desc, CustomMinimumSize = new Vector2(0, 78) };
        Row(cardDetails, "描述", description);
        description.TextChanged += () => { card.Desc = description.Text; Changed(); };

        var rarity = new OptionButton();
        foreach (string title in new[] { "普通", "非常规", "稀有", "传说" }) rarity.AddItem(title);
        rarity.Select(card.Rarity is >= 0 and <= 3 ? card.Rarity : -1);
        Row(cardDetails, "稀有度", rarity);
        rarity.ItemSelected += index => { card.Rarity = (int)index; Changed(); };

        // CD 保留在 CardDefine 和游戏机制中。日常制卡界面不展示、不编辑，也不拿它做界面判断。
        BuildManaCostEditor(card, Changed);

        var keywords = new Button { CustomMinimumSize = new Vector2(0, 32) };
        Row(cardDetails, "关键词", keywords);
        BindKeywordMenu(keywords, () => Catalog.KeywordIds, card.Keywords, "选择关键词",
            id => Catalog.GetKeyword(id)?.Script, Changed, requireMain: true);

        Control actions = cardDetails;
        if (original != null)
        {
            actions = new HBoxContainer();
            cardDetails.AddChild(actions);
        }
        var save = FlowButton(actions, "保存卡牌", () =>
        {
            if (original != null) SaveExistingCard(original, card);
            else if (ReferenceEquals(authoredCard, card)) SaveAuthoredCard();
        }, true);
        if (original == null) return;
        save.TooltipText = "保存卡牌定义到 NewCard.json，所有使用该 ID 的模板都会读取这份定义。";
        revert = FlowButton(actions, "还原修改", () =>
        {
            existingCardEdits.Remove(card.ID);
            RefreshCardDetails(_draft);
        });
        revert.Disabled = !existingCardEdits.ContainsKey(card.ID);
    }

    private void BuildManaCostEditor(CardDefine card, Action changed)
    {
        var baseElements = new[] { ElementType.Jin, ElementType.Mu, ElementType.Shui, ElementType.Huo, ElementType.Tu, ElementType.None };
        var elementNames = baseElements.Select(element => element.ToString())
            .ToDictionary(id => id, ObserverArtCatalog.CostName, StringComparer.Ordinal);
        foreach (var element in Catalog.ExtraElements)
            elementNames.TryAdd(element.ID, DefinitionName(element));

        var editor = new VBoxContainer { Name = "ManaCostEditor" };
        Row(cardDetails, "灵元需求", editor);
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

    private void SaveExistingCard(CardDefine original, CardDefine card)
    {
        string path;
        try
        {
            var definition = TemplateJson.Clone(card);
            definition.DisplayName = definition.DisplayName.Trim();
            path = TemplateCardStore.Save(Catalog, definition, original);
        }
        catch (Exception exception)
        {
            ShowNotice("卡牌保存失败：" + exception.Message);
            return;
        }

        existingCardEdits.Remove(card.ID);
        _notice = $"已保存「{card.DisplayName.Trim()}」[{card.ID}]";
        if (_catalogSession.Refresh(_dataRoot, Catalog.Appearance))
            _cardLibrary.ReconcileFilters(Catalog);
        else
            _notice += " · 请刷新目录：" + _catalogSession.LastError;
        _notice += " · " + path;
        RefreshEditor();
    }

    private void ConfirmExitWithCardEdits(Action next)
    {
        if (existingCardEdits.Count == 0) { next(); return; }
        if (_leaveDialogOpen) return;
        _leaveDialogOpen = true;
        var dialog = new ConfirmationDialog
        {
            Title = "有卡牌属性尚未保存",
            OkButtonText = "放弃并离开",
            CancelButtonText = "继续编辑"
        };
        AddChild(dialog);
        var ids = string.Join("、", existingCardEdits.Keys);
        var message = TemplateDialogLayout.AddScrollableText(dialog, $"这些卡牌尚未保存：{ids}");
        void Close()
        {
            _leaveDialogOpen = false;
            dialog.Hide();
            dialog.QueueFree();
        }
        dialog.Canceled += Close;
        dialog.Confirmed += () => { Close(); next(); };
        TemplateDialogLayout.Show(dialog, compactMessage: message);
    }

    private bool SaveAuthoredCard(bool keepAuthoring = true)
    {
        if (authoredCard is not { } card) return false;
        var position = authoredPosition;
        string path;
        string savedId;
        try
        {
            var definition = TemplateJson.Clone(card);
            definition.ID = definition.ID.Trim();
            if (definition.ID.Length == 0)
                definition.ID = TemplateDocumentConverter.UniqueId("card_new", Catalog.Cards.Select(existing => existing.ID));
            definition.DisplayName = definition.DisplayName.Trim();
            path = TemplateCardStore.Save(Catalog, definition);
            savedId = definition.ID;
            _selectedEntryId = null;
            _selectedCardId = savedId;
        }
        catch (Exception exception)
        {
            ShowNotice("卡牌保存失败：" + exception.Message);
            return false;
        }

        // 卡定义已经提交。清空制卡表单，刷新成功后才把新定义引用写入人物草稿。
        authoredCard = keepAuthoring ? new CardDefine { Keywords = ["Passive"] } : null;
        authoredPosition = null;
        string result = $"已保存「{card.DisplayName.Trim()}」[{savedId}]";
        if (!_catalogSession.Refresh(_dataRoot, Catalog.Appearance))
        {
            if (!_readOnly && _draft is { } draft && position is { } anchor)
                pendingAuthoredPlacement = (draft, savedId, anchor);
            result += " · 请刷新目录：" + _catalogSession.LastError;
        }
        else
        {
            _cardLibrary.ReconcileFilters(Catalog);
            result += KeepAuthoredCardInBackpack(savedId, position);
        }
        _notice = result + " · " + path;
        RefreshEditor();
        return true;
    }

    private string KeepAuthoredCardInBackpack(string cardId, BackpackPosition? position)
    {
        if (position == null) return " · 已加入卡库";
        if (_draft == null || _readOnly) return " · 已加入卡库，个人模板可装配";
        if (!_draft.TryAddCard(Catalog, cardId, position, out var error))
            return " · 已加入卡库，未装配：" + error;

        if (string.IsNullOrEmpty(authoredCard?.SizeShape))
        {
            _selectedEntryId = _draft.Entries.Last().EntryId;
            _selectedCardId = null;
            _problemCells = Array.Empty<BackpackPosition>();
        }
        return " · 已留在背包";
    }

    private void EndCardAuthoring()
    {
        authoredCard = null;
        authoredPosition = null;
        _notice = "";
        _cardLibrary.ShowShapeLibrary(null);
        RefreshSelection();
    }

    private void ConfirmLeaveCard(Action next)
    {
        if (_leaveDialogOpen) return;
        if (string.IsNullOrEmpty(authoredCard?.SizeShape))
        {
            if (authoredCard != null) EndCardAuthoring();
            next();
            return;
        }

        _leaveDialogOpen = true;
        var dialog = new ConfirmationDialog
        {
            Title = "新卡尚未保存",
            OkButtonText = "保存并继续",
            CancelButtonText = "继续编辑",
            DialogHideOnOk = false
        };
        AddChild(dialog);
        var message = TemplateDialogLayout.AddScrollableText(dialog, "保存这张新卡，还是放弃当前制卡草稿？");
        var discard = dialog.AddButton("放弃新卡", false, "discard");
        void Close()
        {
            _leaveDialogOpen = false;
            dialog.Hide();
            dialog.QueueFree();
        }
        dialog.Canceled += Close;
        dialog.Confirmed += () =>
        {
            if (SaveAuthoredCard(keepAuthoring: false)) { Close(); next(); }
            else TemplateDialogLayout.SetMessage(dialog, message, _notice);
        };
        discard.Pressed += () =>
        {
            EndCardAuthoring();
            Close();
            next();
        };
        TemplateDialogLayout.Show(dialog, compactMessage: message);
    }
}
