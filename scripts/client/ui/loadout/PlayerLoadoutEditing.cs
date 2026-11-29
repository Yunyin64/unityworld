using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.UI;

public partial class PlayerCardLoadout
{
    // 先在窗口里构造并检查完整候选，成功后才替换现有世界配装。
    private IReadOnlySet<int>? ApplyPlacement(int cardId, BackpackPosition position, string zone)
    {
        if (actor == null || snapshot == null) return null;
        var card = RequireEditableCard(cardId);
        if (zone != "board")
        {
            if (card.ShelfPosition == null || card.IsPhysical != (zone == "bag"))
                throw new InvalidOperationException("这张卡不能放进该卡栏。");
            var cells = PlayerLoadoutView.FitShelf(card, position)?.ToHashSet()
                ?? throw new InvalidOperationException("卡牌越出卡栏。");
            if (snapshot.Cards.Any(other => other.Id != cardId && other.IsPhysical == card.IsPhysical &&
                    other.ShelfPosition is { } at && BackpackCoordinates.GetCells(at, other.Shape).Any(cells.Contains)))
                throw new InvalidOperationException("卡牌与卡栏中的其他卡重叠。");
            positions.Shelf[cardId] = position;
            return null;
        }

        bool selectMain = position == snapshot.Dantian && card.IsGongFa;
        if (selectMain && snapshot.MainCardId == cardId) return null;
        if (!selectMain && !snapshot.MainCardId.HasValue)
            throw new InvalidOperationException("请先将功法放入丹田。");
        if (snapshot.MainCardId == cardId)
            throw new InvalidOperationException("主功法固定在丹田。");

        var cards = NpcMgr.Instance.CardSystem.GetData(actor.Id).CloneSelection();
        var layout = actor.GetBackpackSnapshot();
        var preparation = positions.Preparation.Where(pair => cards.AllCardIds.Contains(pair.Key) &&
                !cards.Field.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        preparation.Remove(cardId);
        var returning = new HashSet<int>();
        if (selectMain)
        {
            if (card.Card.HasKeyword("Consume"))
                throw new InvalidOperationException("主功法不能使用消耗次数。");

            var previousAnchor = MainAnchor(layout);
            if (cards.MainGongFaCardId is int oldId)
            {
                returning.Add(oldId);
                cards.Field.Remove(oldId);
                layout.PlacedCards.RemoveAll(entry => entry.CardId == oldId);
            }
            var method = card.Card.GetGongFa();
            var cultivation = CultivationDefineMgr.Instance.Get(method.DefineId)
                ?? throw new InvalidOperationException("这门功法缺少布局定义。");
            var definition = cultivation.GetBackpackDefinition(1);
            layout.Width = definition.Width;
            layout.Height = definition.Height;
            layout.ValidCells = definition.GetValidCells().OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
            layout.MainCardCells = [.. definition.MainCardCells];
            var mainAnchor = MainAnchor(layout);
            cards.MainGongFaCardId = cardId;
            cards.MainGongFaLevel = 1;
            // 新功法的原点可能不同，保留其他上场卡相对于丹田的位置。
            foreach (var entry in layout.PlacedCards)
                if (entry.CardId != cardId && entry.Position is { } local)
                    entry.Position = new(local.X - previousAnchor.X + mainAnchor.X, local.Y - previousAnchor.Y + mainAnchor.Y);
            SetFieldPosition(cards, layout, cardId, BackpackCoordinates.ToPosition(mainAnchor));
        }
        else
        {
            if (position.X < 1 || position.Y < 1 || card.Shape.Count == 0 || card.Shape.Any(cell =>
                    (long)position.X + cell.X > snapshot.BoardWidth || (long)position.Y + cell.Y > snapshot.BoardHeight))
                throw new InvalidOperationException("卡牌越出格盘。");

            var cells = BackpackCoordinates.GetCells(position, card.Shape);
            if (cells.All(snapshot.FieldCells.Contains))
                SetFieldPosition(cards, layout, cardId, snapshot.ToFieldPosition(position));
            else
            {
                if (cells.Any(snapshot.FieldCells.Contains))
                    throw new InvalidOperationException("一张卡不能跨过功法区和备战区的边界。");
                cards.Field.Remove(cardId);
                layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
                preparation[cardId] = snapshot.ToPreparationCell(position);
            }
        }

        ValidatePlacement(actor, cards, layout, preparation);
        CommitPlacement(actor, cards, layout);
        positions.Preparation.Clear();
        foreach (var (id, at) in preparation) positions.Preparation[id] = at;
        return returning;
    }

    private IReadOnlySet<int>? RemovePlacement(int cardId)
    {
        if (actor == null || snapshot == null) return null;
        var card = RequireEditableCard(cardId);
        if (card.BoardPosition == null) return null;

        var cards = NpcMgr.Instance.CardSystem.GetData(actor.Id).CloneSelection();
        var layout = actor.GetBackpackSnapshot();
        var returning = new HashSet<int> { cardId };
        if (cards.MainGongFaCardId == cardId)
        {
            returning.UnionWith(cards.Field);
            returning.UnionWith(positions.Preparation.Keys);
            cards.MainGongFaCardId = null;
            cards.MainGongFaLevel = 1;
            cards.Field.Clear();
            layout = new NpcBackpackData();
        }
        else
        {
            cards.Field.Remove(cardId);
            layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
        }
        cards.Reserve.RemoveAll(returning.Contains);
        CommitPlacement(actor, cards, layout);
        foreach (int id in returning) positions.Preparation.Remove(id);
        return returning;
    }

    private PlayerLoadoutCardView RequireEditableCard(int cardId)
    {
        if (actor == null || actor is CombatNpc || !ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor))
            throw new InvalidOperationException("只能更改当前世界中角色的战前功法背包。");
        if (!actor.GetAllCardIds().Contains(cardId)) throw new InvalidOperationException("未持有这张卡。");
        var card = FindCard(cardId) ?? throw new InvalidOperationException("未持有这张卡。");
        if (card.IsEquipmentForm)
            throw new InvalidOperationException("招式由对应装备提供，请操作它所属的装备。");
        return card;
    }

    private static BackpackCell MainAnchor(NpcBackpackData layout) => layout.MainCardCells.Count == 0
        ? new(0, 0)
        : new(layout.MainCardCells.Min(cell => cell.X), layout.MainCardCells.Min(cell => cell.Y));

    private static void SetFieldPosition(NpcCardData cards, NpcBackpackData layout, int cardId, BackpackPosition position)
    {
        cards.Reserve.Remove(cardId);
        if (!cards.Field.Contains(cardId)) cards.Field.Add(cardId);
        var entry = layout.PlacedCards.Find(item => item.CardId == cardId);
        if (entry == null) layout.PlacedCards.Add(new NpcBackpackEntry { CardId = cardId, Position = position });
        else entry.Position = position;
    }

    private static void ValidatePlacement(Npc actor, NpcCardData cards, NpcBackpackData layout,
        IReadOnlyDictionary<int, BackpackCell> preparation)
    {
        var held = cards.AllCards.ToDictionary(card => card.Id);
        var valid = layout.ValidCells.ToHashSet();
        var occupied = new HashSet<BackpackCell>();
        foreach (var entry in layout.PlacedCards)
        {
            if (entry.Position is not { } position) continue;
            var card = held[entry.CardId];
            if (position.X < 1 || position.Y < 1)
                throw new InvalidOperationException($"{card.DisplayName}在 {position} 越出功法区。");
            var cells = BackpackCoordinates.GetCells(position, card.BaseData.Shape);
            if (entry.CardId == cards.MainGongFaCardId && !cells.ToHashSet().SetEquals(layout.MainCardCells))
                throw new InvalidOperationException("主功法形状与丹田固定格不符。");
            if (cells.Any(cell => !valid.Contains(cell)) || cells.Count != card.GetSize())
                throw new InvalidOperationException($"{card.DisplayName}在 {position} 越出功法区或卡形无效。");
            if (cells.Any(cell => !occupied.Add(cell)))
                throw new InvalidOperationException($"{card.DisplayName}在 {position} 与其他卡重叠。");
        }

        int used = NpcMgr.Instance.CardSystem.GetFieldSize(cards);
        int limit = actor.GetSpMax();
        if (used > limit || limit > valid.Count)
            throw new InvalidOperationException($"SP 容量错误：上场占格 {used}，SP 上限 {limit}，功法区 {valid.Count}。");

        var mainAnchor = MainAnchor(layout);
        var radius = PlayerLoadoutView.GetBoardRadius(layout, mainAnchor);
        var preparedCells = new HashSet<BackpackCell>();
        foreach (var (id, offset) in preparation)
        {
            var card = held[id];
            var cells = card.BaseData.Shape.Select(cell => new BackpackCell(offset.X + cell.X, offset.Y + cell.Y));
            if (cells.Any(cell => cell.X < -radius.X || cell.X > radius.X || cell.Y < -radius.Y || cell.Y > radius.Y ||
                    valid.Contains(new(cell.X + mainAnchor.X, cell.Y + mainAnchor.Y)) || !preparedCells.Add(cell)))
                throw new InvalidOperationException($"{card.DisplayName}在备战区越界、压过功法区或与其他备战卡重叠。");
        }

        foreach (int id in cards.Field.Concat(cards.Reserve).Concat(preparation.Keys).Distinct())
        {
            var card = held[id];
            if (card.HasKeyword("Consume") && (card.GetStack() <= 0 || card.GetStack() > card.GetStackMax()))
                throw new InvalidOperationException($"{card.DisplayName}剩余次数无效，不能加入备战。");
        }
    }

    private static void CommitPlacement(Npc actor, NpcCardData cards, NpcBackpackData layout)
    {
        // 只写既有角色状态。战斗初始化仍独立检查完整的上场布局。
        var manager = NpcMgr.Instance;
        manager.CardSystem.Register(actor, cards);
        manager.BackpackSystem.Register(actor, layout);
    }
}
