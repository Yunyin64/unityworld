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
    private CultivationDefine? authoredCultivation;
    private BackpackPosition? authoredPosition;
    private BackpackRotation authoredRotation;
    private (TemplateDraft Draft, string CardId, BackpackPosition Position, BackpackRotation Rotation)? pendingAuthoredPlacement;
    private readonly Dictionary<string, ExistingCardEdit> existingCardEdits = new(StringComparer.Ordinal);

    private sealed class ExistingCardEdit
    {
        internal CardDefine Original { get; }
        internal CardDefine Card { get; }
        internal CultivationDefine? OriginalCultivation { get; }
        internal CultivationDefine? Cultivation { get; set; }

        internal ExistingCardEdit(CardDefine original, CultivationDefine? originalCultivation)
        {
            Original = original;
            Card = TemplateJson.Clone(original);
            OriginalCultivation = originalCultivation;
            if (originalCultivation == null) return;
            Cultivation = TemplateJson.Clone(originalCultivation);
            if (Cultivation.BackpackLevels.FirstOrDefault(level => level.Level == 1) is not { } firstLevel) return;
            Cultivation.BackpackWidth = firstLevel.Width;
            Cultivation.BackpackHeight = firstLevel.Height;
        }
    }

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

    private void ApplyCardShape(string id, BackpackPosition anchor, BackpackRotation rotation)
    {
        if (authoredCard == null || Catalog.GetShape(id)?.Cells is not { Count: > 0 } cells) return;
        authoredCard.SizeShape = id;
        authoredRotation = rotation;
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
        authoredRotation = BackpackRotation.None;
        SelectAuthoredCard();
        ShowNotice("已收起新卡预览，仍可编辑或保存卡牌。");
    }

    private void RefreshAuthoringPreview() =>
        _loadout.SetAuthoringPreview(authoredCard != null, authoredCard, authoredPosition, authoredRotation, _validation?.Template);

    private void BuildCardAuthoringForm(CardDefine card, ExistingCardEdit? edit = null)
    {
        if (edit == null && string.IsNullOrEmpty(card.SizeShape))
        {
            FlowText(cardDetails, "拖入形状后编辑卡牌属性。", 18);
            return;
        }
        string heading = edit == null ? "新卡" : "编辑卡牌";
        string shape = string.IsNullOrEmpty(card.SizeShape) ? "" : $" · {card.SizeShape}";
        string size = card.GetSize(Catalog.GetShape) is { } count ? $" · 占 {count} 格" : "";
        FlowText(cardDetails, $"{heading}{shape}{size}", 21);
        var id = new LineEdit { Text = card.ID, PlaceholderText = "留空自动生成", Editable = edit == null };
        Row(cardDetails, "卡牌 ID", id);
        if (edit == null) id.TextChanged += value => card.ID = value;

        Button? revert = null;
        void Changed()
        {
            if (edit == null) return;
            existingCardEdits[card.ID] = edit;
            if (revert != null) revert.Disabled = false;
        }

        var name = new LineEdit { Text = card.DisplayName };
        Row(cardDetails, "名称", name);
        name.TextChanged += value =>
        {
            card.DisplayName = value;
            if (edit == null) RefreshAuthoringPreview();
            Changed();
        };

        var description = new TextEdit { Text = card.Desc, CustomMinimumSize = new Vector2(0, 78) };
        Row(cardDetails, "效果", description);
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
            Catalog.GetKeyword, () =>
            {
                Changed();
                RefreshAuthoringSections(card, edit, Changed);
            }, requireMain: true);

        Control actions = cardDetails;
        if (edit != null)
        {
            actions = new HBoxContainer();
            cardDetails.AddChild(actions);
        }
        var save = FlowButton(actions, "保存卡牌", () =>
        {
            if (edit != null) SaveExistingCard(edit);
            else if (ReferenceEquals(authoredCard, card)) SaveAuthoredCard();
        }, true);
        RefreshAuthoringSections(card, edit, Changed);
        if (edit == null) return;
        save.TooltipText = "保存卡牌定义到 NewCard.json，所有使用该 ID 的模板都会读取这份定义。";
        revert = FlowButton(actions, "还原修改", () =>
        {
            existingCardEdits.Remove(card.ID);
            RefreshCardDetails(_draft);
        });
        revert.Disabled = !existingCardEdits.ContainsKey(card.ID);
    }

    private void RefreshAuthoringSections(CardDefine? card = null, ExistingCardEdit? edit = null, Action? changed = null)
    {
        var mount = _cardLibrary.AuthoringSections;
        Clear(mount);
        if (card != null && changed != null && (edit?.OriginalCultivation != null || card.Keywords.Contains("GongFa")))
        {
            var cultivation = edit == null
                ? authoredCultivation ??= new CultivationDefine { PathType = PracticePath.Ling, RealmLevel = 1 }
                : edit.Cultivation ??= new CultivationDefine { PathType = PracticePath.Ling, RealmLevel = 1 };
            BuildCultivationEditor(mount, card, cultivation, edit?.OriginalCultivation, changed);
        }
        ((Control)mount.GetParent()).Visible = mount.GetChildCount() > 0;
    }

    private void BuildCultivationEditor(VBoxContainer mount, CardDefine card, CultivationDefine cultivation,
        CultivationDefine? original, Action changed)
    {
        FlowText(mount, "功法数据", 21);
        var fields = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fields.AddThemeConstantOverride("h_separation", 16);
        fields.AddThemeConstantOverride("v_separation", 6);
        mount.AddChild(fields);

        var path = new OptionButton { Name = "CultivationPath", FitToLongestItem = false };
        path.AddItem("灵修", (int)PracticePath.Ling);
        path.AddItem("武修", (int)PracticePath.Wu);
        path.AddItem("魂修", (int)PracticePath.Hun);
        if (original?.PathType == PracticePath.None) path.AddItem("无道途", (int)PracticePath.None);
        path.Select(path.GetItemIndex((int)cultivation.PathType));
        path.ItemSelected += index => { cultivation.PathType = (PracticePath)path.GetItemId((int)index); changed(); };
        Row(fields, "道途", path).CustomMinimumSize = new(196, 0);
        var realm = NumberField("境界等级", 0, int.MaxValue, 1, cultivation.RealmLevel, value => cultivation.RealmLevel = (int)value);
        realm.TooltipText = "0 表示通用，可跨境界修炼。";
        NumberField("修炼上限", 1, int.MaxValue, 1, cultivation.MaxPoint, value => cultivation.MaxPoint = (int)value);
        NumberField("完整度", 0, 1, 0.01, cultivation.Completeness, value => cultivation.Completeness = (float)value);
        var width = NumberField("背包宽", 1, 100, 1, cultivation.BackpackWidth, value => cultivation.BackpackWidth = (int)value);
        var height = NumberField("背包高", 1, 100, 1, cultivation.BackpackHeight, value => cultivation.BackpackHeight = (int)value);
        var hint = FlowText(mount, "", 15);
        void RefreshLayoutHint()
        {
            try
            {
                var layout = TemplateCardStore.BuildCultivationLayout(card, cultivation, Catalog, original);
                var first = BackpackCoordinates.ToPosition(new BackpackCell(
                    layout.MainCardCells.Min(cell => cell.X), layout.MainCardCells.Min(cell => cell.Y)));
                hint.Text = $"一级背包 {layout.Width}×{layout.Height} · 主功法从第 {first.X} 列、第 {first.Y} 行起占 {layout.MainCardCells.Count} 格";
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.IO.InvalidDataException)
            {
                hint.Text = exception.Message;
            }
        }
        width.ValueChanged += _ => RefreshLayoutHint();
        height.ValueChanged += _ => RefreshLayoutHint();
        RefreshLayoutHint();
        BuildCultivationRewards(mount, cultivation, changed);

        SpinBox NumberField(string label, double min, double max, double step, double value, Action<double> assign)
        {
            var input = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = value };
            Row(fields, label, input).CustomMinimumSize = new(196, 0);
            input.ValueChanged += newValue => { assign(newValue); changed(); };
            return input;
        }
    }

    private void BuildCultivationRewards(VBoxContainer mount, CultivationDefine cultivation, Action changed)
    {
        var header = new HBoxContainer();
        mount.AddChild(header);
        FlowText(header, "修炼奖励节点", 18, false);
        var scroll = new ScrollContainer
        {
            Name = "CultivationRewards",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mount.AddChild(scroll);
        scroll.AddChild(rows);

        void RefreshRewards()
        {
            Clear(rows);
            var points = cultivation.Points ?? [];
            scroll.Visible = points.Length > 0;
            scroll.CustomMinimumSize = new Vector2(0, Math.Min(points.Length, 3) * 38);
            foreach (var point in points)
            {
                var row = new HBoxContainer();
                rows.AddChild(row);
                bool cardReward = point.Type == CultivationPointType.Card;
                var threshold = new SpinBox
                {
                    Name = "RewardThreshold",
                    MinValue = 0,
                    MaxValue = int.MaxValue,
                    Step = 1,
                    Value = point.Threshold,
                    Suffix = "点",
                    Editable = cardReward,
                    TooltipText = "修炼达到多少点时发放奖励"
                };
                row.AddChild(threshold);
                threshold.ValueChanged += value => { point.Threshold = (int)value; changed(); };

                string reward = cardReward && !string.IsNullOrEmpty(point.RefId) && Catalog.GetCard(point.RefId) is { } definition
                    ? DefinitionName(definition) : "缺失 · " + point.RefId;
                var choose = FlowButton(row, cardReward ? reward : $"{point.Type} · {point.RefId}", () =>
                    ShowCultivationRewardPicker(point.RefId, id =>
                    {
                        point.RefId = id;
                        changed();
                        RefreshRewards();
                    }), height: 32);
                choose.Name = "RewardCard";
                choose.TooltipText = cardReward ? $"更换奖励卡牌 [{point.RefId}]" : point.RefId;
                choose.Disabled = !cardReward;
                var remove = new Button { Text = "×", TooltipText = "移除节点", CustomMinimumSize = new Vector2(32, 32) };
                row.AddChild(remove);
                remove.Pressed += () =>
                {
                    cultivation.Points = points.Where(existing => !ReferenceEquals(existing, point)).ToArray();
                    changed();
                    RefreshRewards();
                };
            }
        }

        var add = new Button { Text = "＋ 添加卡牌奖励", Name = "AddCultivationReward" };
        header.AddChild(add);
        add.Pressed += () => ShowCultivationRewardPicker("", id =>
        {
            var point = new CultivationPointDefine { Type = CultivationPointType.Card, RefId = id };
            cultivation.Points = [.. (cultivation.Points ?? []), point];
            changed();
            RefreshRewards();
            scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, rows.GetChild<Control>(rows.GetChildCount() - 1));
        });
        RefreshRewards();
    }

    private void ShowCultivationRewardPicker(string current, Action<string> selected)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "选择奖励卡牌",
            OkButtonText = "选定卡牌",
            CancelButtonText = "取消"
        };
        var body = new VBoxContainer();
        var search = new LineEdit { Name = "RewardSearch", PlaceholderText = "搜索卡牌名称或 ID" };
        var list = new ItemList { Name = "RewardCardList", SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddChild(search);
        body.AddChild(list);
        dialog.AddChild(body);
        AddChild(dialog);

        var cards = Catalog.Cards.OrderBy(DefinitionName, StringComparer.Ordinal).ToArray();
        void RefreshResults(string text)
        {
            list.Clear();
            string query = text.Trim();
            foreach (var card in cards)
            {
                string name = DefinitionName(card);
                if (!name.Contains(query, StringComparison.OrdinalIgnoreCase) && !card.ID.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;
                int index = list.AddItem($"{name}  [{card.ID}]");
                list.SetItemMetadata(index, card.ID);
                if (card.ID == current) list.Select(index);
            }
            if (list.ItemCount == 1) list.Select(0);
            dialog.GetOkButton().Disabled = list.GetSelectedItems().Length == 0;
        }
        void Confirm()
        {
            if (list.GetSelectedItems() is not [int index]) return;
            selected(list.GetItemMetadata(index).AsString());
            dialog.Hide();
            dialog.QueueFree();
        }
        search.TextChanged += RefreshResults;
        search.TextSubmitted += _ => Confirm();
        list.ItemSelected += _ => dialog.GetOkButton().Disabled = false;
        list.ItemActivated += _ => Confirm();
        dialog.Confirmed += Confirm;
        dialog.Canceled += dialog.QueueFree;
        RefreshResults("");
        TemplateDialogLayout.Show(dialog, new Vector2I(500, 430));
        search.GrabFocus();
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

    private void SaveExistingCard(ExistingCardEdit edit)
    {
        var card = edit.Card;
        string path;
        try
        {
            var definition = TemplateJson.Clone(card);
            definition.DisplayName = definition.DisplayName.Trim();
            var cultivation = edit.OriginalCultivation != null || card.Keywords.Contains("GongFa") ? edit.Cultivation : null;
            path = TemplateCardStore.Save(Catalog, definition, edit.Original, cultivation, edit.OriginalCultivation);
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
        var rotation = authoredRotation;
        string path;
        string savedId;
        try
        {
            var definition = TemplateJson.Clone(card);
            definition.ID = definition.ID.Trim();
            if (definition.ID.Length == 0)
                definition.ID = TemplateDocumentConverter.UniqueId("card_new",
                    Catalog.Cards.Select(existing => existing.ID).Concat(Catalog.Cultivations.Select(existing => existing.ID)));
            definition.DisplayName = definition.DisplayName.Trim();
            path = TemplateCardStore.Save(Catalog, definition,
                cultivation: definition.Keywords.Contains("GongFa") ? authoredCultivation : null);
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
        authoredCultivation = null;
        authoredPosition = null;
        authoredRotation = BackpackRotation.None;
        string result = $"已保存「{card.DisplayName.Trim()}」[{savedId}]";
        if (!_catalogSession.Refresh(_dataRoot, Catalog.Appearance))
        {
            if (!_readOnly && _draft is { } draft && position is { } anchor)
                pendingAuthoredPlacement = (draft, savedId, anchor, rotation);
            result += " · 请刷新目录：" + _catalogSession.LastError;
        }
        else
        {
            _cardLibrary.ReconcileFilters(Catalog);
            result += KeepAuthoredCardInBackpack(savedId, position, rotation);
        }
        _notice = result + " · " + path;
        RefreshEditor();
        return true;
    }

    private string KeepAuthoredCardInBackpack(string cardId, BackpackPosition? position, BackpackRotation rotation)
    {
        if (position == null) return " · 已加入卡库";
        if (_draft == null || _readOnly) return " · 已加入卡库，个人模板可装配";
        if (!_draft.TryAddCard(Catalog, cardId, position, out var error, rotation))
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
        authoredCultivation = null;
        authoredPosition = null;
        authoredRotation = BackpackRotation.None;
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
