using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

public partial class PlayerCardLoadout
{
    private IReadOnlySet<int>? ApplyPlacement(int cardId, BackpackPosition position, string zone, BackpackRotation? rotation,
        bool main, out List<string> issues)
    {
        issues = [];
        if (actor == null || snapshot == null) return null;
        var card = RequireEditableCard(cardId);
        card = card with { Rotation = rotation ?? card.Rotation };
        if (zone == "board" && draftLayout.PendingWounds.ContainsKey(cardId))
            throw new InvalidOperationException($"{card.Name} 等待自动落位，请先腾出空间。");
        if (zone != "board")
        {
            if (card.ShelfPosition == null || card.IsPhysical != (zone == "bag"))
                throw new InvalidOperationException("这张卡不能放进该卡栏。");
            var cells = PlayerLoadoutView.FitShelf(card, position)?.ToHashSet()
                ?? throw new InvalidOperationException("卡牌越出卡栏。");
            if (snapshot.Cards.Any(other => other.Id != cardId && other.IsPhysical == card.IsPhysical &&
                    (card.IsPhysical || card.Category == other.Category) && other.ShelfPosition is { } at && BackpackCoordinates.GetCells(at, (other with { Rotation = other.ShelfRotation }).Shape).Any(cells.Contains)))
                throw new InvalidOperationException("卡牌与卡栏中的其他卡重叠。");
            positions.Shelf[cardId] = position;
            positions.ShelfRotations[cardId] = card.Rotation;
            return null;
        }

        var cards = draftCards.CloneSelection();
        var layout = draftLayout.Clone();
        var returning = new HashSet<int>();
        if (main && card.IsGongFa)
        {
            if (snapshot.MainCardId == cardId) return null;
            if (cards.MainGongFaCardId is int previous)
            {
                returning.Add(previous);
                TakeDraftCard(cards, layout, previous);
            }
            cards.MainGongFaCardId = cardId;
            cards.MainGongFaLevel = 1;
            var method = GongFaMgr.Instance.GetById(cardId)
                ?? throw new InvalidOperationException("找不到这册功法，无法装入丹田。");
            var cultivation = CultivationDefineMgr.Instance.Get(method.DefineId)
                ?? throw new InvalidOperationException("这门功法缺少布局定义。");
            var previousPath = layout.Path;
            layout.Path = actor.GetNpcType() == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None;
            if (previousPath != PracticePath.None && layout.Path == PracticePath.None) cards.EquippedFaBao.Clear();
            RebuildDraftSpace(cards, layout, cultivation.GetBackpackDefinition(1));
            SetDraftPosition(cards, layout, card with { Rotation = BackpackRotation.None },
                BackpackCoordinates.ToPosition(PlayerLoadoutView.MainAnchor(layout)));
            RefreshDraftEquipment(cards, layout);
            var fixedCards = NpcSystemBackpack.CheckFixedCards(cards, draftLayout, layout);
            if (!fixedCards.Success)
            {
                issues = fixedCards.Issues;
                return null;
            }
        }
        else
        {
            if (!snapshot.MainCardId.HasValue) throw new InvalidOperationException("请先将功法放入丹田。");
            if (snapshot.MainCardId == cardId) throw new InvalidOperationException("主功法固定在丹田。");
            var cells = BackpackCoordinates.GetCells(position, card.Shape, snapshot.MainOrigin);
            var attachment = snapshot.GetVitalPreview(card, position);
            if (!snapshot.CanChangeVitalSpace(card, attachment, out var candidateField))
            {
                issues = ["本命物改形后会让其他卡重叠或失去落点。"];
                return null;
            }
            bool useField = cells.All(candidateField.Contains);
            if (!useField && cells.Any(candidateField.Contains))
            {
                issues = ["卡牌占格与功法区边界重叠。"];
                return null;
            }
            if (!useField && card.IsEquipmentForm)
            {
                issues = ["招式只能在功法区内移动。"];
                return null;
            }

            SetDraftPosition(cards, layout, card, snapshot.ToBackpackPosition(position), useField);
            UpdateDraftLayout(cards, layout, useField ? cardId : null);
            var fixedCards = NpcSystemBackpack.CheckFixedCards(cards, draftLayout, layout);
            if (!fixedCards.Success)
            {
                issues = fixedCards.Issues;
                return null;
            }
            var result = ValidationMgr.Instance!.Validate("摆放卡牌", () => ValidateDraftPlacement(cards, layout, cardId));
            if (!result.Success)
            {
                issues = result.Issues;
                return null;
            }
        }

        draftCards = cards;
        draftLayout = layout;
        return returning;
    }

    private IReadOnlySet<int>? RemovePlacement(int cardId)
    {
        if (actor == null || snapshot == null) return null;
        var card = RequireEditableCard(cardId);
        if (card.BoardPosition == null) return null;
        if (card.IsEquipmentForm) throw new InvalidOperationException("招式随法宝收回。");

        var cards = draftCards.CloneSelection();
        var layout = draftLayout.Clone();
        var returning = new HashSet<int> { cardId };
        if (snapshot.MainCardId == cardId)
        {
            returning.UnionWith(cards.Field);
            returning.UnionWith(cards.Reserve);
            cards.MainGongFaCardId = null;
            cards.MainGongFaLevel = 1;
            cards.Field.Clear();
            cards.Reserve.Clear();
            cards.EquippedFaBao.Clear();
            layout = new NpcBackpackData { PendingWounds = new(layout.PendingWounds) };
        }
        else
        {
            TakeDraftCard(cards, layout, cardId);
            if (card.IsField) UpdateDraftLayout(cards, layout);
        }

        var fixedCards = NpcSystemBackpack.CheckFixedCards(cards, draftLayout, layout);
        if (!fixedCards.Success)
        {
            notice.Text = string.Join(System.Environment.NewLine, fixedCards.Issues);
            return null;
        }
        draftCards = cards;
        draftLayout = layout;
        return returning;
    }

    private static void TakeDraftCard(NpcCardData cards, NpcBackpackData layout, int cardId)
    {
        cards.Field.Remove(cardId);
        cards.Reserve.Remove(cardId);
        layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
    }

    private static void SetDraftPosition(NpcCardData cards, NpcBackpackData layout, PlayerLoadoutCardView card,
        BackpackPosition position, bool isField = true)
    {
        var group = isField ? cards.Field : cards.Reserve;
        (isField ? cards.Reserve : cards.Field).Remove(card.Id);
        if (!group.Contains(card.Id)) group.Add(card.Id);
        if (!isField) cards.EquippedFaBao.Remove(card.Id);
        if (card.Card is { } instance)
        {
            NpcSystemBackpack.SetPosition(layout, instance, position, card.Rotation);
            return;
        }
        // 新装备招式在保存时才有正式实例。草稿先按定义保存几何。
        var entry = layout.PlacedCards.Find(item => item.CardId == card.Id);
        if (entry == null)
        {
            entry = new NpcBackpackEntry { CardId = card.Id };
            layout.PlacedCards.Add(entry);
        }
        entry.Position = position;
        entry.Rotation = card.Rotation;
        entry.OccupiedCells = DraftCells(position, card.Shape, layout.MainOrigin).OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
    }

    private static (bool Success, List<string> Issues) ValidateDraftPlacement(NpcCardData cards, NpcBackpackData layout, int movedCardId)
    {
        var issues = new List<string>();
        var field = layout.ValidCells.ToHashSet();
        var occupied = new HashSet<BackpackCell>();
        foreach (var entry in layout.PlacedCards)
        {
            if (cards.Field.Contains(entry.CardId))
            {
                if (entry.OccupiedCells.Any(cell => !field.Contains(cell)))
                    issues.Add("此摆放会让卡牌超出有效空间或失去落点。");
            }
            else if (entry.CardId == movedCardId)
                issues.AddRange(ValidationMgr.Instance!.Backpack.ValidatePreparationPlacement(field, entry.OccupiedCells, layout.MainOrigin).Issues);
            else if (entry.OccupiedCells.Any(field.Contains))
                issues.Add("此摆放会与外围备战卡重叠。");
            if (occupied.Overlaps(entry.OccupiedCells)) issues.Add("卡牌实际占格重叠。");
            occupied.UnionWith(entry.OccupiedCells);
        }
        return (issues.Count == 0, issues);
    }

    private void UpdateDraftLayout(NpcCardData cards, NpcBackpackData layout, int? movedCardId = null)
    {
        if (layout.Path == PracticePath.Hun && cards.MainGongFaCardId is int mainId)
        {
            var method = GongFaMgr.Instance.GetById(mainId);
            var main = CultivationDefineMgr.Instance.Get(method.DefineId).GetBackpackDefinition(cards.MainGongFaLevel);
            RebuildDraftSpace(cards, layout, main, movedCardId);
        }
        RefreshDraftEquipment(cards, layout);
    }

    private void RebuildDraftSpace(NpcCardData cards, NpcBackpackData layout, BackpackLevelDefine main, int? movedCardId = null)
    {
        var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
        if (layout.Path == PracticePath.Hun)
        {
            foreach (var card in snapshot!.Cards.Where(card => card.IsVital || card.Id == movedCardId))
            {
                if (!cards.Field.Contains(card.Id) || card.Id == cards.MainGongFaCardId || card.ExpansionCells.Count == 0 || card.Card is not { } instance ||
                    !NpcSystemBackpack.CanBeVitalItem(instance.BaseData.Keywords) || layout.GetPosition(card.Id) is not { } at) continue;
                var candidate = card with { Rotation = layout.GetRotation(card.Id) ?? card.Rotation };
                if (NpcSystemBackpack.JoinVitalItem(main, layout.MainOrigin, at, candidate.Shape, candidate.ExpansionCells) is { } joined)
                    attachments.Add(joined);
            }
        }
        var shift = NpcSystemBackpack.ComposeSpace(layout, main, attachments);
        if (shift == default) return;
        foreach (var entry in layout.PlacedCards)
            if (entry.Position is { } at)
            {
                entry.Position = new(at.X + shift.X, at.Y + shift.Y);
                entry.OccupiedCells = entry.OccupiedCells
                    .Select(cell => new BackpackCell(cell.X + shift.X, cell.Y + shift.Y)).ToList();
            }
    }

    private void RefreshDraftEquipment(NpcCardData cards, NpcBackpackData layout)
    {
        var equipped = cards.EquippedFaBao;
        if (layout.Path == PracticePath.Wu)
        {
            var slots = layout.EquipmentCells.ToHashSet();
            var covering = layout.PlacedCards.Where(entry => cards.Field.Contains(entry.CardId) && entry.OccupiedCells.Any(slots.Contains))
                .Select(entry => entry.CardId).ToHashSet();
            equipped = cards.AllCards.Where(card => card.IsEquipCard && covering.Contains(card.Id)).Select(card => card.Id).ToList();
        }
        else if (layout.Path != PracticePath.None) equipped = [];
        cards.EquippedFaBao = equipped;

        var heldForms = cards.AllCards.Where(card => card.IsZhaoShi).ToArray();
        var returning = heldForms.Where(card => !equipped.Contains(card.ParentCardId)).Select(card => card.Id)
            .Concat(previewForms.Where(form => !equipped.Contains(form.ParentId)).Select(form => form.Id)).ToHashSet();
        cards.Field.RemoveAll(returning.Contains);
        layout.PlacedCards.RemoveAll(entry => returning.Contains(entry.CardId));
        if (layout.Path != PracticePath.Wu) return;

        var occupied = layout.PlacedCards.Where(entry => cards.Field.Contains(entry.CardId)).SelectMany(entry => entry.OccupiedCells).ToHashSet();
        foreach (int parentId in equipped)
        {
            var existing = heldForms.Where(card => card.ParentCardId == parentId).ToList();
            var forms = EquipMgr.Instance.GetById(parentId)?.FormList;
            if (forms == null) continue; // 保存时按装备实例报告缺失的清单。
            for (int slot = 0; slot < forms.Count; slot++)
            {
                PlayerLoadoutCardView card;
                if (existing.Find(card => card.DefineId == forms[slot]) is { } held)
                {
                    existing.Remove(held);
                    card = new PlayerLoadoutCardView(held, PlayerLoadoutCategory.EquipmentForm, false, true, true, true, false, null);
                }
                else
                {
                    var preview = previewForms.Find(form => form.ParentId == parentId && form.Slot == slot);
                    if (preview == null)
                    {
                        var definition = CardDefineMgr.Instance.Get(forms[slot]);
                        if (definition == null) continue; // 保存时报告该装备具体缺少哪张招式。
                        preview = new PlayerLoadoutForm(-previewForms.Count - 1, parentId, slot, definition, definition.GetShape());
                        previewForms.Add(preview);
                    }
                    card = new PlayerLoadoutCardView(null, PlayerLoadoutCategory.EquipmentForm, false, true, true, true, false, null)
                        { Preview = preview };
                }
                int id = card.Id;
                if (layout.GetPosition(id).HasValue) continue;
                var shape = card.Shape;

                // 自动找位只服务预览。招式放不下时保留待摆项，点保存再报错。
                var at = layout.Cells.Values.Select(BackpackCoordinates.ToPosition).FirstOrDefault(position =>
                    DraftCells(position, shape, layout.MainOrigin).All(cell => layout.Cells.ContainsKey((cell.X, cell.Y)) && !occupied.Contains(cell)));
                cards.Reserve.Remove(id);
                if (!cards.Field.Contains(id)) cards.Field.Add(id);
                if (at == default) continue;
                SetDraftPosition(cards, layout, card, at);
                occupied.UnionWith(DraftCells(at, shape, layout.MainOrigin));
            }
        }
    }

    private static IEnumerable<BackpackCell> DraftCells(BackpackPosition position, IReadOnlyList<BackpackCell> shape, BackpackCell origin)
        => BackpackCoordinates.GetCells(new(position.X - 1, position.Y - 1), shape, shape, origin);

    private void Save() => Save(replenishWounds: false);

    private void Save(bool replenishWounds)
    {
        if (actor == null || !dirty) return;
        try
        {
            var manager = NpcMgr.Instance;
            if (!ReferenceEquals(manager.GetById(actor.Id), actor) ||
                !ReferenceEquals(sourceLayout, manager.BackpackSystem.GetData(actor.Id)) ||
                !ReferenceEquals(sourceCards, manager.CardSystem.GetData(actor.Id)))
                throw new InvalidOperationException("角色的配装已在别处变动，请重新打开功法背包。");

            SyncOwnedCards();
            var newForms = previewForms.Where(form => draftCards.Field.Contains(form.Id))
                .Select(form => (form.Id, form.ParentId, form.Definition.ID));
            var result = manager.BackpackSystem.SaveDraft(actor, draftCards, draftLayout, newForms, replenishWounds, splitSources);
            if (!result.Success)
            {
                if (!replenishWounds) notice.Text = string.Join(System.Environment.NewLine, result.Issues);
                return;
            }
            PositionsByActor.GetValue(actor, _ => new PlayerLoadoutPositions()).CopyFrom(positions);
            BeginDraft(actor);
            Refresh();
            notice.Text = draftLayout.PendingWounds.Count > 0 ? PendingWoundNotice() : "已保存";
        }
        catch (InvalidOperationException error)
        {
            // 自动补伤会等草稿腾出合法空间，手动保存时才展示具体校验错误。
            if (!replenishWounds) notice.Text = error.Message;
        }
    }

    internal void ShowSplit(PlayerLoadoutCardView view)
    {
        if (view.Card?.CanSplitStack != true) return;
        splitDialog?.QueueFree();
        var dialog = new ConfirmationDialog { Title = $"拆分{view.Name}", OkButtonText = "拆分", CancelButtonText = "取消" };
        var amount = new SpinBox { MinValue = 1, MaxValue = view.Stack - 1, Value = 1, CustomMinimumSize = new(220, 0) };
        dialog.AddChild(amount);
        AddChild(dialog);
        splitDialog = dialog;
        dialog.Confirmed += () =>
        {
            try { SplitStack(view.Id, (int)amount.Value); }
            catch (InvalidOperationException error) { notice.Text = error.Message; }
        };
        dialog.PopupCentered();
        amount.GetLineEdit().GrabFocus();
        amount.GetLineEdit().SelectAll();
    }

    internal int SplitStack(int id, int count)
    {
        var card = RequireEditableCard(id).Card;
        if (card?.CanSplitStack != true || count <= 0 || count >= card.GetStack())
            throw new InvalidOperationException("拆出的份数必须大于 0 且小于当前堆。");

        // 招式预览用从 -1 递减的编号，物品预览从另一端递增。
        int newId = int.MinValue + splitSources.Count;
        var remaining = card.CreateDataSnapshot();
        remaining.BaseData.Stack -= count;
        var split = card.CreateDataSnapshot(newId);
        split.BaseData.Stack = count;
        draftCards.AllCards[draftCards.AllCards.IndexOf(card)] = remaining;
        draftCards.AllCards.Add(split);
        draftCards.AllCardIds.Add(newId);
        splitSources.Add(newId, splitSources.GetValueOrDefault(id, id));
        dirty = true;
        Refresh();
        notice.Text = PendingWoundNotice();
        return newId;
    }

    private PlayerLoadoutCardView RequireEditableCard(int cardId)
    {
        if (actor == null || actor is StageNpc || !ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor))
            throw new InvalidOperationException("只能更改当前世界中角色的战前功法背包。");
        return FindCard(cardId) ?? throw new InvalidOperationException("未持有这张卡。");
    }
}
