using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

internal enum PlayerLoadoutCategory { All, Technique, Spell, Material, SpiritStone, Artifact, Item, EquipmentForm, Pill, Accessory, Other }

/// <summary>把角色当前背包和两侧卡栏投影到功法背包窗口。</summary>
internal sealed record PlayerLoadoutView(
    int? MainCardId,
    int BoardWidth,
    int BoardHeight,
    BackpackPosition Dantian,
    PracticePath Path,
    BackpackCell FieldOffset,
    IReadOnlySet<BackpackCell> FieldCells,
    IReadOnlyDictionary<BackpackCell, BackpackCell> SpecialCells,
    BackpackLevelDefine? SoulMain,
    BackpackCell MainOrigin,
    IReadOnlyList<PlayerLoadoutCardView> Cards,
    int UsedSp,
    int SpMax)
{
    private const int InitialBoardRadius = 5;

    internal static BackpackCell MainAnchor(NpcBackpackData layout) => layout.MainCardCells.Count == 0
        ? new(0, 0)
        : new(layout.MainCardCells.Min(cell => cell.X), layout.MainCardCells.Min(cell => cell.Y));

    internal static BackpackCell GetBoardRadius(NpcBackpackData layout, BackpackCell mainAnchor) => new(
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.X, layout.Width - 1 - mainAnchor.X)),
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.Y, layout.Height - 1 - mainAnchor.Y)));

    internal static PlayerLoadoutView Read(Npc actor, NpcCardData held, NpcBackpackData layout,
        IReadOnlyList<PlayerLoadoutForm> previews, PlayerLoadoutPositions positions, IReadOnlySet<int>? returning)
    {
        var main = MainAnchor(layout);
        var radius = GetBoardRadius(layout, main);
        var placed = layout.PlacedCards.ToDictionary(entry => entry.CardId, entry => entry.Position);
        // 换主功法或拆包后，仍显示需要玩家移回有效格的卡。
        foreach (var card in held.AllCards)
        {
            IEnumerable<BackpackCell> cells;
            if (layout.PlacedCards.Find(entry => entry.CardId == card.Id) is { Position: not null } entry)
                cells = entry.OccupiedCells.Select(cell => new BackpackCell(cell.X - main.X, cell.Y - main.Y));
            else if (positions.Preparation.TryGetValue(card.Id, out var prepared))
                cells = prepared.OccupiedCells;
            else continue;
            foreach (var cell in cells)
                radius = new(Math.Max(radius.X, Math.Abs(cell.X)), Math.Max(radius.Y, Math.Abs(cell.Y)));
        }
        var dantian = new BackpackPosition(radius.X + 1, radius.Y + 1);
        var offset = new BackpackCell(radius.X - main.X, radius.Y - main.Y);
        var field = layout.ValidCells.Select(cell => new BackpackCell(cell.X + offset.X, cell.Y + offset.Y)).ToHashSet();
        var special = layout.Cells.Values.Where(cell => cell.IsEquipCell || cell.IsExpansionCell || cell.IsVitalCard)
            .ToDictionary(cell => new BackpackCell(cell.X + offset.X, cell.Y + offset.Y));
        var soulMain = layout.Path == PracticePath.Hun && held.MainGongFaCardId is int mainId &&
            GongFaMgr.Instance.GetById(mainId) is { } method
            ? CultivationDefineMgr.Instance.Get(method.DefineId)?.GetBackpackDefinition(held.MainGongFaLevel)
            : null;
        ArrangePreparation(held, positions.Preparation, radius, field);
        var cards = held.AllCards.Select(card =>
        {
            bool isField = held.Field.Contains(card.Id);
            bool hasEquippedParent = card.IsZhaoShi && held.AllCardIds.Contains(card.ParentCardId) &&
                held.EquippedFaBao.Contains(card.ParentCardId) &&
                EquipMgr.Instance?.GetById(card.ParentCardId)?.FormList?.Contains(card.DefineId) == true;
            bool isArtifact = card.IsFaBao || card.IsEquipCard;
            bool isItem = card.IsItemCard || card.IsItem;
            BackpackPosition? boardPosition = null;
            if (!card.IsZhaoShi || hasEquippedParent)
            {
                if (isField && placed.GetValueOrDefault(card.Id) is { } local)
                    boardPosition = new(local.X + offset.X, local.Y + offset.Y);
                else if (held.MainGongFaCardId.HasValue && positions.Preparation.TryGetValue(card.Id, out var prepared))
                    boardPosition = new(prepared.Anchor.X + dantian.X, prepared.Anchor.Y + dantian.Y);
            }
            return new PlayerLoadoutCardView(card, CategoryOf(card, isArtifact, isItem), isArtifact || isItem,
                card.IsZhaoShi, hasEquippedParent, isField, held.Reserve.Contains(card.Id), boardPosition)
            {
                Rotation = layout.GetRotation(card.Id) ?? positions.Preparation.GetValueOrDefault(card.Id)?.Rotation ?? BackpackRotation.None,
                ShelfRotation = positions.ShelfRotations.GetValueOrDefault(card.Id),
                IsEquipped = held.EquippedFaBao.Contains(card.Id),
                IsVital = isField && card.BaseData.ExpansionCells.Count > 0 && placed.GetValueOrDefault(card.Id) is { X: >= 1, Y: >= 1 } at &&
                    NpcSystemBackpack.IsVitalCard(layout, NpcSystemBackpack.CellsFromPosition(card, at, layout.GetRotation(card.Id) ?? BackpackRotation.None))
            };
        }).Concat(previews.Where(form => held.Field.Contains(form.Id)).Select(form =>
            new PlayerLoadoutCardView(null, PlayerLoadoutCategory.EquipmentForm, false, true, true, true, false,
                placed.GetValueOrDefault(form.Id) is { } at ? new BackpackPosition(at.X + offset.X, at.Y + offset.Y) : null)
            { Preview = form, Rotation = layout.GetRotation(form.Id) ?? BackpackRotation.None })).ToArray();

        // 两侧是窗口内排版。返回的物件尝试回原位，但现有占格优先。
        var shelfPositions = positions.Shelf;
        foreach (int stale in shelfPositions.Keys.Except(held.AllCardIds).ToArray())
        {
            shelfPositions.Remove(stale);
            positions.ShelfRotations.Remove(stale);
        }
        foreach (var group in cards.Where(card => !card.IsEquipmentForm && (!card.IsPhysical || !card.BoardPosition.HasValue))
                     .GroupBy(card => card.IsPhysical ? PlayerLoadoutCategory.All : card.Category))
            ArrangeShelf(group.Select(card => card with { Rotation = card.ShelfRotation }), shelfPositions, returning);
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            if (!card.IsEquipmentForm && (!card.IsPhysical || !card.BoardPosition.HasValue) &&
                shelfPositions.TryGetValue(card.Id, out var position))
                cards[i] = card with { ShelfPosition = position };
        }

        return new PlayerLoadoutView(held.MainGongFaCardId, radius.X * 2 + 1, radius.Y * 2 + 1,
            dantian, layout.Path, offset, field, special, soulMain, new(layout.MainOrigin.X + offset.X, layout.MainOrigin.Y + offset.Y),
            cards, cards.Where(card => card.IsField).Sum(card => card.Card?.GetSize() ?? card.Preview!.Shape.Count), actor.GetSpMax());
    }

    internal bool CanPreviewVital(PlayerLoadoutCardView card) => SoulMain != null && card.Card is { } instance &&
        card.ExpansionCells.Count > 0 && NpcSystemBackpack.CanBeVitalItem(instance.BaseData.Keywords);

    // 预览直接在窗口坐标下使用与实际摆放相同的共边规则。
    internal (List<BackpackCell> Body, List<BackpackCell> Expansion)? GetVitalPreview(
        PlayerLoadoutCardView card, BackpackPosition position)
        => CanPreviewVital(card)
            ? NpcSystemBackpack.JoinVitalItem(SoulMain!, MainOrigin, position, card.Shape, card.ExpansionCells)
            : null;

    internal bool CanChangeVitalSpace(PlayerLoadoutCardView moved, (List<BackpackCell> Body, List<BackpackCell> Expansion)? attachment)
    {
        if (SoulMain == null || (!moved.IsVital && !attachment.HasValue)) return true;
        var valid = SoulMain.GetValidCells().Select(cell => new BackpackCell(cell.X + MainOrigin.X, cell.Y + MainOrigin.Y))
            .ToHashSet();
        foreach (var other in Cards.Where(card => card.IsVital && card.Id != moved.Id && card.BoardPosition.HasValue))
            if (GetVitalPreview(other, other.BoardPosition!.Value) is { } joined)
            {
                valid.UnionWith(joined.Body);
                valid.UnionWith(joined.Expansion);
            }
        if (attachment is { } added)
        {
            valid.UnionWith(added.Body);
            valid.UnionWith(added.Expansion);
        }

        foreach (var other in Cards.Where(card => card.Id != moved.Id && card.BoardPosition.HasValue))
        {
            var cells = BackpackCoordinates.GetCells(other.BoardPosition!.Value, other.Shape);
            if (other.IsField ? cells.Any(cell => !valid.Contains(cell)) : cells.Any(valid.Contains)) return false;
        }
        return true;
    }

    internal BackpackPosition ToFieldPosition(BackpackPosition display) =>
        new(display.X - FieldOffset.X, display.Y - FieldOffset.Y);

    internal BackpackCell ToPreparationCell(BackpackPosition display) =>
        new(display.X - Dantian.X, display.Y - Dantian.Y);

    internal static string CategoryLabel(PlayerLoadoutCategory category) => category switch
    {
        PlayerLoadoutCategory.Technique => "功法",
        PlayerLoadoutCategory.Spell => "法术",
        PlayerLoadoutCategory.Pill => "丹药",
        PlayerLoadoutCategory.Accessory => "饰品",
        PlayerLoadoutCategory.Material => "材料",
        PlayerLoadoutCategory.SpiritStone => "灵石",
        PlayerLoadoutCategory.Artifact => "法宝",
        PlayerLoadoutCategory.Item => "物品",
        PlayerLoadoutCategory.EquipmentForm => "招式",
        PlayerLoadoutCategory.Other => "其他",
        _ => "全部"
    };

    private static PlayerLoadoutCategory CategoryOf(Card card, bool isArtifact, bool isItem)
    {
        if (card.IsGongFaCard) return PlayerLoadoutCategory.Technique;
        if (isArtifact) return PlayerLoadoutCategory.Artifact;
        if (!isItem)
        {
            if (card.IsZhaoShi) return PlayerLoadoutCategory.EquipmentForm;
            return card.IsFaShu ? PlayerLoadoutCategory.Spell : PlayerLoadoutCategory.Other;
        }
        if (card.IsPill) return PlayerLoadoutCategory.Pill;
        if (card.IsAccessory) return PlayerLoadoutCategory.Accessory;
        if (card.IsSpiritStone) return PlayerLoadoutCategory.SpiritStone;
        return card.IsMaterial ? PlayerLoadoutCategory.Material : PlayerLoadoutCategory.Item;
    }

    private static void ArrangePreparation(NpcCardData held, Dictionary<int, NpcBackpackData.PreparedCard> positions,
        BackpackCell radius, IReadOnlySet<BackpackCell> field)
    {
        if (!held.MainGongFaCardId.HasValue)
        {
            positions.Clear();
            return;
        }

        var cards = held.AllCards.Where(card => !held.Field.Contains(card.Id) &&
            !card.IsZhaoShi).ToArray();
        var occupied = new HashSet<BackpackCell>();
        var remembered = new Dictionary<int, NpcBackpackData.PreparedCard>(positions);
        positions.Clear();
        foreach (var card in cards)
        {
            if (!remembered.TryGetValue(card.Id, out var placement)) continue;
            positions.Add(card.Id, placement);
            occupied.UnionWith(placement.OccupiedCells.Select(cell => new BackpackCell(cell.X + radius.X, cell.Y + radius.Y)));
        }

        // 旧角色的显式候补可以没有位置。只在当前窗口会话按持有顺序补齐。
        foreach (var card in cards.Where(card => held.Reserve.Contains(card.Id) && !positions.ContainsKey(card.Id)))
        {
            for (int y = -radius.Y; y <= radius.Y && !positions.ContainsKey(card.Id); y++)
            for (int x = -radius.X; x <= radius.X; x++)
            {
                var anchor = new BackpackCell(x, y);
                var cells = card.BaseData.Shape.Select(cell => new BackpackCell(anchor.X + cell.X, anchor.Y + cell.Y)).ToArray();
                if (!CanPlace(cells)) continue;
                positions.Add(card.Id, new(anchor, BackpackRotation.None, cells));
                break;
            }
        }

        bool CanPlace(BackpackCell[] relative)
        {
            if (relative.Length == 0) return false;
            var cells = relative.Select(cell => new BackpackCell(cell.X + radius.X, cell.Y + radius.Y)).ToArray();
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
    internal Dictionary<int, BackpackRotation> ShelfRotations { get; } = new();
    internal Dictionary<int, NpcBackpackData.PreparedCard> Preparation { get; } = new();

    internal void CopyFrom(PlayerLoadoutPositions other)
    {
        Shelf.Clear();
        ShelfRotations.Clear();
        Preparation.Clear();
        foreach (var (id, rotation) in other.ShelfRotations) ShelfRotations.Add(id, rotation);
        foreach (var (id, position) in other.Shelf) Shelf.Add(id, position);
        foreach (var (id, position) in other.Preparation) Preparation.Add(id, position);
    }
}

/// <summary>窗口使用的卡牌分类和显示坐标。</summary>
internal sealed record PlayerLoadoutCardView(Card? Card, PlayerLoadoutCategory Category, bool IsPhysical, bool IsEquipmentForm,
    bool HasEquippedParent, bool IsField, bool IsReserve, BackpackPosition? BoardPosition)
{
    internal PlayerLoadoutForm? Preview { get; init; }
    internal int Id => Card?.Id ?? Preview!.Id;
    internal string DefineId => Card?.DefineId ?? Preview!.Definition.ID;
    internal string Name => (Card?.DisplayName ?? Preview?.Definition.DisplayName) is { Length: > 0 } name ? name : DefineId;
    internal int Stack => Card?.BaseData?.Stack ?? 0;
    internal int? ParentCardId => Card is { ParentCardId: >= 0 } instance ? instance.ParentCardId : Preview?.ParentId;
    internal bool IsGongFa => Card?.IsGongFaCard == true;
    internal BackpackRotation Rotation { get; init; }
    internal BackpackRotation ShelfRotation { get; init; }
    internal IReadOnlyList<BackpackCell> InitialShape => Card?.BaseData?.Shape ?? Preview?.Shape ?? [];
    internal IReadOnlyList<BackpackCell> InitialExpansion => Card?.BaseData.ExpansionCells ?? [];
    internal IReadOnlyList<BackpackCell> Shape => BackpackCoordinates.Rotate(InitialShape, InitialShape, Rotation);
    internal IReadOnlyList<BackpackCell> ExpansionCells => BackpackCoordinates.Rotate(InitialShape, InitialExpansion, Rotation);
    internal IReadOnlyDictionary<ElementType, int> ManaCost => Card?.GetManaCost() ?? ElementType.ToDic(Preview!.Definition.ManaCost);
    internal BackpackPosition? ShelfPosition { get; init; }
    internal bool IsEquipped { get; init; }
    internal bool IsVital { get; init; }
}

/// <summary>窗口里按法宝和招式序号识别的预览条目。</summary>
internal sealed record PlayerLoadoutForm(int Id, int ParentId, int Slot, CardDefine Definition, IReadOnlyList<BackpackCell> Shape);
