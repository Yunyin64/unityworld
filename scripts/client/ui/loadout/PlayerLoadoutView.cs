using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

internal enum PlayerLoadoutCategory
{
    All, Technique, Spell, Behavior, Wound, Other,
    Material, SpiritStone, Artifact, Item, EquipmentForm, Pill, Accessory
}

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
    int SpMax,
    BackpackScanPreview? Scan)
{
    private const int InitialBoardRadius = 5;

    internal static BackpackCell MainAnchor(NpcBackpackData layout) => layout.Center;

    internal static BackpackCell GetBoardRadius(NpcBackpackData layout, BackpackCell mainAnchor) => new(
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.X, layout.Width - 1 - mainAnchor.X)),
        Math.Max(InitialBoardRadius, Math.Max(mainAnchor.Y, layout.Height - 1 - mainAnchor.Y)));

    internal static PlayerLoadoutView Read(Npc actor, NpcCardData held, NpcBackpackData layout,
        IReadOnlyList<PlayerLoadoutForm> previews, PlayerLoadoutPositions? positions, IReadOnlySet<int>? returning)
    {
        var main = MainAnchor(layout);
        var radius = GetBoardRadius(layout, main);
        if (held.MainGongFaCardId.HasValue)
        {
            // 合法的条形卡可能只用一端贴边，给实际卡形留出拖放空间。
            int reach = held.AllCards.Where(card => !card.IsZhaoShi)
                .SelectMany(card => card.BaseData.Shape).Select(cell => Math.Max(Math.Abs(cell.X), Math.Abs(cell.Y)) + 1)
                .DefaultIfEmpty(0).Max();
            radius = new(
                Math.Max(radius.X, Math.Max(main.X, layout.Width - 1 - main.X) + reach),
                Math.Max(radius.Y, Math.Max(main.Y, layout.Height - 1 - main.Y) + reach));
        }
        var placed = layout.PlacedCards.ToDictionary(entry => entry.CardId, entry => entry.Position);
        // 换主功法或拆包后，仍显示需要玩家移回有效格的卡。
        foreach (var cell in layout.PlacedCards.Where(entry => entry.Position.HasValue).SelectMany(entry => entry.OccupiedCells))
            radius = new(Math.Max(radius.X, Math.Abs(cell.X - main.X)), Math.Max(radius.Y, Math.Abs(cell.Y - main.Y)));
        var dantian = new BackpackPosition(radius.X + 1, radius.Y + 1);
        var offset = new BackpackCell(radius.X - main.X, radius.Y - main.Y);
        var field = layout.ValidCells.Select(cell => new BackpackCell(cell.X + offset.X, cell.Y + offset.Y)).ToHashSet();
        var special = layout.Cells.Values.Where(cell => cell.IsEquipCell || cell.IsExpansionCell || cell.IsVitalCard)
            .ToDictionary(cell => new BackpackCell(cell.X + offset.X, cell.Y + offset.Y));
        var definition = held.MainGongFaCardId is int mainId
            ? CultivationDefineMgr.Instance.Get(GongFaMgr.Instance.GetById(mainId).DefineId) : null;
        var soulMain = layout.Path == PracticePath.Hun ? definition?.GetBackpackDefinition(held.MainGongFaLevel) : null;
        var scan = definition == null ? null : new BackpackScanPreview(layout, definition, held.MainGongFaLevel);
        var cards = held.AllCards.Select(card =>
        {
            bool isField = held.Field.Contains(card.Id);
            bool isReserve = held.Reserve.Contains(card.Id);
            bool hasEquippedParent = card.IsZhaoShi && held.AllCardIds.Contains(card.ParentCardId) &&
                held.EquippedFaBao.Contains(card.ParentCardId) &&
                EquipMgr.Instance?.GetById(card.ParentCardId)?.FormList?.Contains(card.DefineId) == true;
            bool isArtifact = card.IsFaBao || card.IsEquipCard;
            bool isItem = card.IsItemCard || card.IsItem;
            BackpackPosition? boardPosition = null;
            if ((isField || isReserve) && (!card.IsZhaoShi || hasEquippedParent) &&
                placed.GetValueOrDefault(card.Id) is { } local)
                boardPosition = new(local.X + offset.X, local.Y + offset.Y);
            return new PlayerLoadoutCardView(card, CategoryOf(card, isArtifact, isItem), isArtifact || isItem,
                card.IsZhaoShi, hasEquippedParent, isField, isReserve, boardPosition)
            {
                Rotation = layout.GetRotation(card.Id) ?? BackpackRotation.None,
                ShelfRotation = positions?.ShelfRotations.GetValueOrDefault(card.Id) ?? BackpackRotation.None,
                IsEquipped = held.EquippedFaBao.Contains(card.Id),
                IsVital = isField && card.BaseData.ExpansionCells.Count > 0 && placed.GetValueOrDefault(card.Id) is { X: >= 1, Y: >= 1 } at &&
                    NpcSystemBackpack.IsVitalCard(layout, NpcSystemBackpack.CellsFromPosition(card, at, layout.GetRotation(card.Id) ?? BackpackRotation.None, layout.MainOrigin))
            };
        }).Concat(previews.Where(form => held.Field.Contains(form.Id)).Select(form =>
            new PlayerLoadoutCardView(null, PlayerLoadoutCategory.EquipmentForm, false, true, true, true, false,
                placed.GetValueOrDefault(form.Id) is { } at ? new BackpackPosition(at.X + offset.X, at.Y + offset.Y) : null)
            { Preview = form, Rotation = layout.GetRotation(form.Id) ?? BackpackRotation.None })).ToArray();

        // 修炼只投影已上场及备战的卡，不排两侧卡栏，也不修改紫府的排列偏好。
        if (positions != null)
        {
            var shelfPositions = positions.Shelf;
            foreach (int stale in shelfPositions.Keys.Except(held.AllCardIds).ToArray())
            {
                shelfPositions.Remove(stale);
                positions.ShelfRotations.Remove(stale);
            }
            foreach (var group in Enumerable.Range(0, cards.Length)
                         .Where(i => !cards[i].IsEquipmentForm && (!cards[i].IsPhysical || !cards[i].BoardPosition.HasValue))
                         .GroupBy(i => cards[i].IsPhysical ? PlayerLoadoutCategory.All : cards[i].Category))
            {
                int columns = Math.Max(PlayerCardLoadout.ShelfWidth, group.Max(i => RequiredColumns(cards[i])));
                foreach (int i in group) cards[i] = cards[i] with { ShelfColumns = columns };
                ArrangeShelf(group.Select(i => cards[i] with { Rotation = cards[i].ShelfRotation }), shelfPositions, returning);
            }
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (!card.IsEquipmentForm && (!card.IsPhysical || !card.BoardPosition.HasValue) &&
                    shelfPositions.TryGetValue(card.Id, out var position))
                    cards[i] = card with { ShelfPosition = position };
            }
        }

        // 用草稿已提交的真实占格判断末格，持有栏的独立朝向不会影响盘面。
        if (scan != null)
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (!card.IsField || !card.BoardPosition.HasValue) continue;
                var cells = layout.PlacedCards.First(entry => entry.CardId == card.Id).OccupiedCells;
                cards[i] = card with { LastCell = scan.Last(cells) };
                scan.AddCard(card.Name, cells, card.Card?.GetKeywords() ?? card.Preview!.Definition.Keywords,
                    GameDataMgr.Instance.Keywords.Get);
            }

        return new PlayerLoadoutView(held.MainGongFaCardId, radius.X * 2 + 1, radius.Y * 2 + 1,
            dantian, layout.Path, offset, field, special, soulMain, new(layout.MainOrigin.X + offset.X, layout.MainOrigin.Y + offset.Y),
            cards, cards.Where(card => card.IsField).Sum(card => card.Card?.GetSize() ?? card.Preview!.Shape.Count), actor.GetSpMax(), scan);
    }

    // 编辑坐标有额外留白。用偏移后的格子保留装备位与扩展格标记，颜色由公共盘面决定。
    internal BackpackCell[] BoardField() => FieldCells.Select(cell => SpecialCells.TryGetValue(cell, out var special)
        ? cell with { IsEquipCell = special.IsEquipCell, IsExpansionCell = special.IsExpansionCell }
        : cell).ToArray();

    internal BackpackPiece[] BoardPieces(int actorId, Func<PlayerLoadoutCardView, CardTipData> describe) =>
        Cards.Where(card => card.BoardPosition.HasValue).Select(card =>
            card.Piece(actorId, card.BoardPosition!.Value, MainOrigin, card.Id == MainCardId, false, describe)).ToArray();

    // 修炼准备与紫府共用详情，只有可编辑的紫府提示拆分操作。
    internal CardTipData Describe(PlayerLoadoutCardView card, NpcBackpackData layout, int mainLevel,
        ObserverArtCatalog art, bool editable)
    {
        var definition = card.Preview?.Definition ?? CardDefineMgr.Instance?.Get(card.DefineId);
        var method = card.IsGongFa ? GongFaMgr.Instance?.GetById(card.Id) : null;
        var cultivation = method == null ? null : CultivationDefineMgr.Instance?.Get(method.DefineId);
        var tip = definition == null ? new CardTipData(card.Name, "", art.Card(card.DefineId))
            : CardTipData.Definition(definition, art.Card(card.DefineId), art, card.Shape, cultivation, PlayerLoadoutAttributes.RewardName,
                card.Id == MainCardId ? mainLevel : 1, method?.CurrentPoint);
        bool main = card.Id == MainCardId;
        if (main && cultivation != null)
            tip = tip with { Layout = layout.ToLevelDefinition(mainLevel, cultivation),
                MainRow = layout.MainOrigin.Y };
        var lines = new List<string>();
        if (tip.State.Length > 0) lines.Add(tip.State);
        if (card.Card?.IsResident == true) lines.Add("常驻 · 必须随身出战");
        if (card.Card?.IsFixed == true) lines.Add("固定 · 落位后无法移动");
        if (card.Stack > 0) lines.Add($"堆叠  ×{card.Stack}");
        if (editable && card.Card?.CanSplitStack == true) lines.Add("Shift + 右键拆分");
        lines.AddRange(CardMgr.Instance.GetTraitDefinitions(card.Id)
            .Select(trait => trait.Description).Where(text => !string.IsNullOrWhiteSpace(text)));
        if (card.ParentCardId is int sourceId && sourceId != card.Id &&
            Cards.FirstOrDefault(value => value.Id == sourceId) is { } parent)
            lines.Add($"来源  {parent.Name}");
        if (card.IsPhysical)
        {
            var forms = Cards.Where(form => form.HasEquippedParent && form.ParentCardId == card.Id)
                .Select(form => form.Name).ToArray();
            if (forms.Length > 0) lines.Add($"装备招式  {string.Join("、", forms)}");
        }
        if (card.IsVital) lines.Add("本命物");
        if (card.LastCell is { } last && Scan is { } scan) lines.Add(scan.Describe(last));
        lines.Add(card.Id == MainCardId ? "丹田 · 主功法"
            : card.IsField ? card.IsGongFa ? "功法区 · 副功法" : "功法区"
            : card.BoardPosition.HasValue ? "备战区"
            : card.IsReserve ? "候补 · 待摆放"
            : card.IsPhysical ? "储物袋" : "功法与法术");
        var equip = EquipMgr.Instance?.GetById(card.Id);
        return tip with
        {
            Title = card.Name, Shape = card.Shape, Assets = art, Rotation = card.Rotation,
            IsMain = main, CurrentMode = Scan?.Batches[0].Mode,
            Keywords = card.Card?.GetKeywords() ?? tip.Keywords,
            Mana = card.ManaCost.Select(cost => new KeyValuePair<string, int>(cost.Key.ToString(), cost.Value)).ToArray(),
            State = string.Join("\n", lines),
            Equipment = equip == null ? card.IsEquipped ? "装备中" : "" :
                $"{(card.IsEquipped ? "装备中　" : "")}攻击 {equip.Attack}　防御 {equip.Defend}　速度 {equip.Speed:g}"
        };
    }

    internal bool CanPreviewVital(PlayerLoadoutCardView card) => SoulMain != null && card.Card is { } instance &&
        card.ExpansionCells.Count > 0 && NpcSystemBackpack.CanBeVitalItem(instance.GetKeywords());

    // 预览直接在窗口坐标下使用与实际摆放相同的共边规则。
    internal (List<BackpackCell> Body, List<BackpackCell> Expansion)? GetVitalPreview(
        PlayerLoadoutCardView card, BackpackPosition position)
        => CanPreviewVital(card)
            ? NpcSystemBackpack.JoinVitalItem(SoulMain!, MainOrigin, position, card.Shape, card.ExpansionCells)
            : null;

    internal bool CanChangeVitalSpace(PlayerLoadoutCardView moved,
        (List<BackpackCell> Body, List<BackpackCell> Expansion)? attachment, out IReadOnlySet<BackpackCell> candidateField)
    {
        candidateField = FieldCells;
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
        candidateField = valid;

        foreach (var other in Cards.Where(card => card.Id != moved.Id && card.BoardPosition.HasValue))
        {
            var cells = BackpackCoordinates.GetCells(other.BoardPosition!.Value, other.Shape, MainOrigin);
            if (other.IsField ? cells.Any(cell => !valid.Contains(cell)) : cells.Any(valid.Contains)) return false;
        }
        return true;
    }

    internal BackpackPosition ToBackpackPosition(BackpackPosition display) =>
        new(display.X - FieldOffset.X, display.Y - FieldOffset.Y);

    internal static string CategoryLabel(PlayerLoadoutCategory category) => category switch
    {
        PlayerLoadoutCategory.Technique => "功法",
        PlayerLoadoutCategory.Spell => "法术",
        PlayerLoadoutCategory.Behavior => "行为",
        PlayerLoadoutCategory.Wound => "伤势",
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
            if (card.IsWound) return PlayerLoadoutCategory.Wound;
            if (card.IsBehavior) return PlayerLoadoutCategory.Behavior;
            return card.IsFaShu ? PlayerLoadoutCategory.Spell : PlayerLoadoutCategory.Other;
        }
        if (card.IsPill) return PlayerLoadoutCategory.Pill;
        if (card.IsAccessory) return PlayerLoadoutCategory.Accessory;
        if (card.IsSpiritStone) return PlayerLoadoutCategory.SpiritStone;
        return card.IsMaterial ? PlayerLoadoutCategory.Material : PlayerLoadoutCategory.Item;
    }

    private static int RequiredColumns(PlayerLoadoutCardView card)
    {
        // 错行六边格：只在奇偶两种起始行都放不下时才加列。
        var shape = (card with { Rotation = card.ShelfRotation }).Shape;
        int Width(int row)
        {
            var cells = BackpackCoordinates.GetCells(new(1, row), shape);
            return cells.Count == 0 ? 0 : cells.Max(c => c.X) - cells.Min(c => c.X) + 1;
        }
        return Math.Min(Width(1), Width(2));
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
            var shape = card.Shape;
            if (shape.Count == 0) continue;
            // 货架可以向下延伸，仍按最上方本体格逐行试放，额外检查另一种行奇偶。
            var top = shape.MinBy(cell => (cell.Y, cell.X));
            int lastRow = occupied.Count == 0 ? 1 : occupied.Max(cell => cell.Y) + 2;
            var centers = from row in Enumerable.Range(0, lastRow + 1)
                          from column in Enumerable.Range(0, card.ShelfColumns)
                          select BackpackCoordinates.CenterAt(new(column, row), top);
            var fits = BackpackCoordinates.FindPlacements(centers, shape,
                cell => !OnShelf(card, cell) || occupied.Contains(cell));
            if (fits.Select(p => (BackpackPosition?)p).FirstOrDefault() is not { } at) continue;
            positions[card.Id] = at;
            occupied.UnionWith(BackpackCoordinates.GetCells(at, shape));
        }
    }

    private static bool OnShelf(PlayerLoadoutCardView card, BackpackCell cell) =>
        cell.X >= 0 && cell.X < card.ShelfColumns && cell.Y >= 0;

    internal static IReadOnlyList<BackpackCell>? FitShelf(PlayerLoadoutCardView card, BackpackPosition position)
    {
        if (card.Shape.Count == 0) return null;
        // 错行投影可能比局部形状多占一列，摆架和拖动都检查真实占格。
        var cells = BackpackCoordinates.GetCells(position, card.Shape);
        return cells.All(cell => OnShelf(card, cell)) ? cells : null;
    }
}

/// <summary>当前客户端会话中该角色的两侧栏位排布。</summary>
internal sealed class PlayerLoadoutPositions
{
    internal Dictionary<int, BackpackPosition> Shelf { get; } = new();
    internal Dictionary<int, BackpackRotation> ShelfRotations { get; } = new();

    internal void CopyFrom(PlayerLoadoutPositions other)
    {
        Shelf.Clear();
        ShelfRotations.Clear();
        foreach (var (id, rotation) in other.ShelfRotations) ShelfRotations.Add(id, rotation);
        foreach (var (id, position) in other.Shelf) Shelf.Add(id, position);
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
    internal BackpackCell? LastCell { get; init; }
    internal IReadOnlyList<BackpackCell> InitialShape => Card?.BaseData?.Shape ?? Preview?.Shape ?? [];
    internal IReadOnlyList<BackpackCell> InitialExpansion => Card?.BaseData.ExpansionCells ?? [];
    internal IReadOnlyList<BackpackCell> Shape => BackpackCoordinates.Rotate(InitialShape, InitialShape, Rotation);
    internal IReadOnlyList<BackpackCell> ExpansionCells => BackpackCoordinates.Rotate(InitialShape, InitialExpansion, Rotation);
    internal IReadOnlyDictionary<ElementType, int> ManaCost => Card?.GetManaCost() ?? ElementType.ToDic(Preview!.Definition.ManaCost);
    internal int ShelfColumns { get; init; } = PlayerCardLoadout.ShelfWidth;
    internal BackpackPosition? ShelfPosition { get; init; }
    internal bool IsEquipped { get; init; }
    internal bool IsVital { get; init; }

    internal BackpackPiece Piece(int actorId, BackpackPosition anchor, BackpackCell origin, bool main, bool shelf,
        Func<PlayerLoadoutCardView, CardTipData> describe)
    {
        var body = Shape;
        IReadOnlyList<BackpackCell> cells = body.Count == 0 ? [] : BackpackCoordinates.GetCells(anchor, body, origin);
        var face = new BackpackFace(DefineId, Name, (int)Rotation,
            ManaCost.Select(cost => KeyValuePair.Create(cost.Key.ToString(), cost.Value)).ToArray())
        {
            IsMain = main, IsVital = IsVital, IsEquipped = IsEquipped, Stack = Stack,
            IsWound = Card?.IsWound == true, IsReserve = BoardPosition.HasValue && IsReserve && !IsField,
            OnShelf = shelf && BoardPosition.HasValue
        };
        return new BackpackPiece($"{actorId}/{Id}", cells, face, () => describe(this)) { LastCell = LastCell };
    }
}

/// <summary>窗口里按法宝和招式序号识别的预览条目。</summary>
internal sealed record PlayerLoadoutForm(int Id, int ParentId, int Slot, CardDefine Definition, IReadOnlyList<BackpackCell> Shape);
