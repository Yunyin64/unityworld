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
        ShowNotice($"已选择 {id} · 占 {cells.Count} 格 · 装配 {(int)rotation * 60}°，入库保留初始朝向");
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
        string facing = edit == null && authoredPosition.HasValue ? $" · 预览 {(int)authoredRotation * 60}°" : "";
        FlowText(cardDetails, $"{heading}{shape}{size}{facing}", 21);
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

        CardAuthoringFields.AddName(cardDetails, card, () =>
        {
            if (edit == null) RefreshAuthoringPreview();
            Changed();
        });

        var description = new TextEdit { Text = card.Desc, CustomMinimumSize = new Vector2(0, 78) };
        Row(cardDetails, "效果", description);
        description.TextChanged += () => { card.Desc = description.Text; Changed(); };

        CardAuthoringFields.AddProperties(cardDetails, Catalog, card, Changed,
            () => RefreshAuthoringSections(card, edit, Changed));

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
                ? authoredCultivation ??= CultivationAuthoringFields.CreateDraft()
                : edit.Cultivation ??= CultivationAuthoringFields.CreateDraft();
            CultivationAuthoringFields.Add(mount, Catalog, card, cultivation, edit?.OriginalCultivation, changed);
        }
        ((Control)mount.GetParent()).Visible = mount.GetChildCount() > 0;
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
