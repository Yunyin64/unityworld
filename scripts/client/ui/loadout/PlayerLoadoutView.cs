using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

internal enum PlayerLoadoutCategory { All, Technique, Spell, Material, SpiritStone, Artifact, Item, EquipmentForm }

/// <summary>把角色当前背包和两侧卡栏投影到功法背包窗口。</summary>
internal sealed record PlayerLoadoutView(
    int? MainCardId,
    int BoardWidth,
    int BoardHeight,
    BackpackPosition Dantian,
    BackpackCell FieldOffset,
    IReadOnlySet<BackpackCell> FieldCells,
    IReadOnlyList<PlayerLoadoutCardView> Cards,
    int UsedSp,
    int SpMax)
{
    private const int InitialBoardRadius = 5;

    internal static BackpackCell GetBoardRadius(NpcBackpackData layout, BackpackCell mainAnchor) => new(
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.X, layout.Width - 1 - mainAnchor.X)),
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.Y, layout.Height - 1 - mainAnchor.Y)));

    internal static PlayerLoadoutView Read(Npc actor, PlayerLoadoutPositions positions, IReadOnlySet<int>? returning)
    {
        var held = NpcMgr.Instance.CardSystem.GetData(actor.Id);
        var layout = actor.GetBackpackSnapshot();
        int mainX = layout.MainCardCells.Count == 0 ? 0 : layout.MainCardCells.Min(cell => cell.X);
        int mainY = layout.MainCardCells.Count == 0 ? 0 : layout.MainCardCells.Min(cell => cell.Y);
        var radius = GetBoardRadius(layout, new(mainX, mainY));
        var dantian = new BackpackPosition(radius.X + 1, radius.Y + 1);
        var offset = new BackpackCell(radius.X - mainX, radius.Y - mainY);
        var field = layout.ValidCells.Select(cell => new BackpackCell(cell.X + offset.X, cell.Y + offset.Y)).ToHashSet();
        var placed = layout.PlacedCards.ToDictionary(entry => entry.CardId, entry => entry.Position);
        ArrangePreparation(held, positions.Preparation, radius, field);
        var cards = held.AllCards.Select(card =>
        {
            bool isField = held.Field.Contains(card.Id);
            bool isForm = card.BaseData.MainKeyword == CardMainKeyword.ZhaoShi;
            bool hasEquippedParent = isForm && held.AllCardIds.Contains(card.ParentCardId) &&
                held.EquippedFaBao.Contains(card.ParentCardId) &&
                EquipMgr.Instance?.GetById(card.ParentCardId)?.FormList?.Contains(card.DefineId) == true;
            bool isArtifact = card.BaseData.MainKeyword == CardMainKeyword.FaBao || card.IsEquipCard;
            bool isItem = card.IsItemCard || card.HasKeyword("Item");
            BackpackPosition? boardPosition = null;
            if (!isForm || hasEquippedParent)
            {
                if (isField && placed.GetValueOrDefault(card.Id) is { } local)
                    boardPosition = new(local.X + offset.X, local.Y + offset.Y);
                else if (held.MainGongFaCardId.HasValue && positions.Preparation.TryGetValue(card.Id, out var prepared))
                    boardPosition = new(prepared.X + dantian.X, prepared.Y + dantian.Y);
            }
            return new PlayerLoadoutCardView(card, CategoryOf(card, isArtifact, isItem), isArtifact || isItem,
                isForm, hasEquippedParent, isField, held.Reserve.Contains(card.Id), boardPosition);
        }).ToArray();

        // 两侧是窗口内排版。返回的物件尝试回原位，但现有占格优先。
        var shelfPositions = positions.Shelf;
        foreach (int stale in shelfPositions.Keys.Except(held.AllCardIds).ToArray()) shelfPositions.Remove(stale);
        foreach (var group in cards.Where(card => !card.IsEquipmentForm && (!card.IsPhysical || !card.BoardPosition.HasValue))
                     .GroupBy(card => card.IsPhysical))
            ArrangeShelf(group, shelfPositions, returning);
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            if (!card.IsEquipmentForm && (!card.IsPhysical || !card.BoardPosition.HasValue) &&
                shelfPositions.TryGetValue(card.Id, out var position))
                cards[i] = card with { ShelfPosition = position };
        }

        return new PlayerLoadoutView(held.MainGongFaCardId, radius.X * 2 + 1, radius.Y * 2 + 1,
            dantian, offset, field, cards, actor.GetFieldSize(), actor.GetSpMax());
    }

    internal BackpackPosition ToFieldPosition(BackpackPosition display) =>
        new(display.X - FieldOffset.X, display.Y - FieldOffset.Y);

    internal BackpackCell ToPreparationCell(BackpackPosition display) =>
        new(display.X - Dantian.X, display.Y - Dantian.Y);

    internal static string CategoryLabel(PlayerLoadoutCategory category) => category switch
    {
        PlayerLoadoutCategory.Technique => "功法",
        PlayerLoadoutCategory.Spell => "法术",
        PlayerLoadoutCategory.Material => "材料",
        PlayerLoadoutCategory.SpiritStone => "灵石",
        PlayerLoadoutCategory.Artifact => "法宝",
        PlayerLoadoutCategory.Item => "物品",
        PlayerLoadoutCategory.EquipmentForm => "招式",
        _ => "全部"
    };

    private static PlayerLoadoutCategory CategoryOf(Card card, bool isArtifact, bool isItem)
    {
        if (card.IsGongFaCard) return PlayerLoadoutCategory.Technique;
        if (isArtifact) return PlayerLoadoutCategory.Artifact;
        if (!isItem) return card.BaseData.MainKeyword == CardMainKeyword.ZhaoShi
            ? PlayerLoadoutCategory.EquipmentForm : PlayerLoadoutCategory.Spell;
        var tags = card.GetTags();
        if (tags.Contains("灵石") || tags.Contains("SpiritStone")) return PlayerLoadoutCategory.SpiritStone;
        return tags.Contains("材料") || tags.Contains("Material") || tags.Contains("怪物素材")
            ? PlayerLoadoutCategory.Material : PlayerLoadoutCategory.Item;
    }

    private static void ArrangePreparation(NpcCardData held, Dictionary<int, BackpackCell> positions,
        BackpackCell radius, IReadOnlySet<BackpackCell> field)
    {
        if (!held.MainGongFaCardId.HasValue)
        {
            positions.Clear();
            return;
        }

        var cards = held.AllCards.Where(card => !held.Field.Contains(card.Id) &&
            card.BaseData.MainKeyword != CardMainKeyword.ZhaoShi).ToArray();
        var occupied = new HashSet<BackpackCell>();
        var remembered = new Dictionary<int, BackpackCell>(positions);
        positions.Clear();
        foreach (var card in cards)
        {
            if (remembered.TryGetValue(card.Id, out var anchor) && CanPlace(card, anchor))
                positions.Add(card.Id, anchor);
        }

        // 旧角色的显式候补可以没有位置。只在当前窗口会话按持有顺序补齐。
        foreach (var card in cards.Where(card => held.Reserve.Contains(card.Id) && !positions.ContainsKey(card.Id)))
        {
            for (int y = -radius.Y; y <= radius.Y && !positions.ContainsKey(card.Id); y++)
            for (int x = -radius.X; x <= radius.X; x++)
            {
                var anchor = new BackpackCell(x, y);
                if (!CanPlace(card, anchor)) continue;
                positions.Add(card.Id, anchor);
                break;
            }
        }

        bool CanPlace(Card card, BackpackCell anchor)
        {
            var display = new BackpackPosition(anchor.X + radius.X + 1, anchor.Y + radius.Y + 1);
            if (display.X < 1 || display.Y < 1 || card.BaseData.Shape.Count == 0) return false;
            var cells = BackpackCoordinates.GetCells(display, card.BaseData.Shape);
            if (cells.Any(cell => cell.X < 0 || cell.Y < 0 || cell.X > radius.X * 2 || cell.Y > radius.Y * 2 ||
                field.Contains(cell) || occupied.Contains(cell))) return false;
            occupied.UnionWith(cells);
            return true;
        }
    }

    private static void ArrangeShelf(IEnumerable<PlayerLoadoutCardView> cards, IDictionary<int, BackpackPosition> positions,
        IReadOnlySet<int>? returning)
    {
        var occupied = new HashSet<BackpackCell>();
        var unplaced = new List<PlayerLoadoutCardView>();
        foreach (var card in cards.OrderBy(card => returning?.Contains(card.Id) == true))
        {
            if (positions.TryGetValue(card.Id, out var position) && FitShelf(card, position) is { } cells &&
                !cells.Any(occupied.Contains))
                occupied.UnionWith(cells);
            else
            {
                positions.Remove(card.Id);
                unplaced.Add(card);
            }
        }

        foreach (var card in unplaced)
        {
            if (FitShelf(card, new(1, 1)) == null) continue;
            int lastRow = occupied.Count == 0 ? 1 : occupied.Max(cell => cell.Y) + 2;
            for (int row = 1; row <= lastRow && !positions.ContainsKey(card.Id); row++)
            for (int column = 1; column <= PlayerCardLoadout.ShelfWidth; column++)
            {
                var position = new BackpackPosition(column, row);
                var cells = FitShelf(card, position);
                if (cells == null || cells.Any(occupied.Contains)) continue;
                positions[card.Id] = position;
                occupied.UnionWith(cells);
                break;
            }
        }
    }

    internal static IReadOnlyList<BackpackCell>? FitShelf(PlayerLoadoutCardView card, BackpackPosition position)
    {
        if (position.X < 1 || position.Y < 1 || card.Shape.Count == 0 || card.Shape.Any(cell =>
            cell.X < 0 || cell.Y < 0 || (long)position.X + cell.X > PlayerCardLoadout.ShelfWidth ||
            (long)position.Y + cell.Y > int.MaxValue)) return null;
        return BackpackCoordinates.GetCells(position, card.Shape);
    }
}

/// <summary>当前客户端会话中该角色的两侧排布和备战锚点。</summary>
internal sealed class PlayerLoadoutPositions
{
    internal Dictionary<int, BackpackPosition> Shelf { get; } = new();
    internal Dictionary<int, BackpackCell> Preparation { get; } = new();
}

/// <summary>窗口使用的卡牌分类和显示坐标。</summary>
internal sealed record PlayerLoadoutCardView(Card Card, PlayerLoadoutCategory Category, bool IsPhysical, bool IsEquipmentForm,
    bool HasEquippedParent, bool IsField, bool IsReserve, BackpackPosition? BoardPosition)
{
    internal int Id => Card.Id;
    internal string DefineId => Card.DefineId;
    internal string Name => string.IsNullOrWhiteSpace(Card.DisplayName) ? DefineId : Card.DisplayName;
    internal int Stack => Card.GetStack();
    internal int? ParentCardId => Card.ParentCardId >= 0 ? Card.ParentCardId : null;
    internal bool IsGongFa => Card.IsGongFaCard;
    internal IReadOnlyList<BackpackCell> Shape => Card.BaseData.Shape;
    internal BackpackPosition? ShelfPosition { get; init; }
}
