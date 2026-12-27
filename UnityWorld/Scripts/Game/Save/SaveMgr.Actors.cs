using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    internal static void ValidatePositions(IReadOnlyDictionary<int, NpcPositionData> positions)
    {
        var assigned = new HashSet<(int, long)>();
        foreach (var (id, position) in positions)
        {
            if (!position.IsPlaced)
            {
                if (position.BirthOrder != -1)
                    throw new InvalidDataException($"未落地修士 {id} 带有入位面序号 {position.BirthOrder}。");
                continue;
            }
            var plane = PlaneMgr.Instance.GetPlaneById(position.PlaneId);
            // 封印中的位面仍然保留其成员。通行变化由下一次实际行动处理。
            if (plane == null || !plane.HasTile(position.TileId) || position.BirthOrder < 0 ||
                position.BirthOrder >= plane.NpcData.NextBirthOrder ||
                !assigned.Add((position.PlaneId, position.BirthOrder)))
                throw new InvalidDataException($"修士 {id} 在位面 {position.PlaneId} 的位置 {position.TileId} 或序号 {position.BirthOrder} 无效。");
        }
    }

    internal static void ValidateBehavior(int id, NpcPositionData position, NpcBehaviorData slots)
    {
        if (slots.SecondaryBehaviors == null || slots.SecondaryBehaviors.Any(action => action == null || action.IsWeeklyManaged))
            throw new InvalidDataException($"修士 {id} 的次要行为无效。");

        var primary = slots.PrimaryBehavior;
        foreach (var action in slots.SecondaryBehaviors.Prepend(primary).OfType<BehaviorData>())
        {
            string path = $"NpcMgr.BehaviorSystem[{id}] {action.BehaviorId}";
            if (string.IsNullOrWhiteSpace(action.BehaviorId) || action.ElapsedTime < 0 || action.Duration < 0 ||
                action.StoryEntries == null || action.StoryEntries.Any(entry =>
                    entry == null || entry.StoryTags == null || !Enum.IsDefined(entry.Trigger)))
                throw new InvalidDataException($"{path} 的计时或故事触发记录无效。");
            if (!action.IsWeeklyManaged) continue;
            if (!position.IsPlaced || action.PlaneId != position.PlaneId || action.FromTile != position.TileId ||
                action.Duration.HasValue || action.BehaviorId is not (BehaviorMgr.MoveId or
                    BehaviorMgr.ExploreId or BehaviorMgr.WorkId))
                throw new InvalidDataException($"{path} 的周行动与落地记录不符。");
        }

        if (primary is { IsWeeklyManaged: true, BehaviorId: BehaviorMgr.MoveId })
        {
            if (position.TargetTile is not TileId target || position.TileId.DistanceTo(target) != 1 ||
                position.Progress is < 0 or >= NpcSystemPosition.AdjacentDistance || position.ProcessedWeeks < 0)
                throw new InvalidDataException($"NpcMgr.PositionSystem[{id}] 行程目标或进度无效。");
        }
        else if (position.TargetTile != null || position.Progress != 0 || position.ProcessedWeeks != 0)
            throw new InvalidDataException($"NpcMgr.PositionSystem[{id}] 没有对应移动行为的行程。");
    }

    internal static Dictionary<int, Dictionary<string, StatBlock.SavedEntry>> ReadStats(string manager, IReadOnlySet<int> ids)
    {
        var stats = ReadTable<Dictionary<string, StatBlock.SavedEntry>>(manager, "Stats", ids);
        foreach (var (owner, entries) in stats)
            foreach (var (key, entry) in entries)
            {
                if (entry?.Modifiers == null || StatDefineMgr.Instance.Get(key) == null ||
                    entry.Modifiers.Any(modifier => !Enum.IsDefined(modifier.Type) ||
                        modifier.SourceId?.StartsWith("trait:", StringComparison.Ordinal) == true))
                    throw new InvalidDataException($"{manager}.Stats[{owner}] 属性 {key} 缺少定义或含无效来源。");
            }
        return stats;
    }

    internal static void ValidateTraits(string type, int id, StatBlock stats, Dictionary<TraitId, Trait> traits)
    {
        foreach (var (key, trait) in traits)
        {
            var define = TraitMgr.Instance.Find(key.Value);
            if (trait == null || key != trait.Id || trait.OwnerType != type || trait.OwnerId != id ||
                trait.RemainingWeeks is < -1 or 0 || trait.IsExpired || define == null ||
                !TraitMgr.Instance.Validate(type, stats, define))
                throw new InvalidDataException($"{type}[{id}] 特质 {key.Value} 的定义、归属或期限无效。");
        }
    }

    internal static void ValidateGrants(int npcId, NpcCardData held, NpcTraitData data)
    {
        var cards = held.AllCards.ToDictionary(card => card.Id);
        foreach (var key in data.GrantedCards.Keys)
            if (!data.Traits.ContainsKey(key))
                throw new InvalidDataException($"修士 {npcId} 存在已移除特质 {key.Value} 的授卡记录。");
        foreach (var key in data.Traits.Keys)
        {
            var granted = data.GrantedCards.GetValueOrDefault(key) ?? [];
            var expected = TraitMgr.Instance.Find(key.Value)!.Cards;
            if (granted.Count != expected.Count)
                throw new InvalidDataException($"修士 {npcId} 的特质 {key.Value} 授卡数量不符。");
            for (int i = 0; i < granted.Count; i++)
                if (!cards.TryGetValue(granted[i], out var card) || card.DefineId != expected[i])
                    throw new InvalidDataException($"修士 {npcId} 的特质 {key.Value} 缺少对应的持有卡 {granted[i]}。");
        }
    }

    internal static Dictionary<int, SoulData> ReadNpcSouls()
    {
        var souls = ReadTable<SoulData>(nameof(NpcMgr), "Souls");
        var issued = current!.World.IssuedIds.ToHashSet();
        var cards = CardIndex;
        foreach (var (id, soul) in souls)
            if (id != soul.Guid || !issued.Contains(id) || cards.ContainsKey(id))
                throw new InvalidDataException($"NpcMgr.Souls[{id}] 身份与灵魂、发号或卡牌记录冲突。");
        if (!souls.ContainsKey(current.World.PlayerId))
            throw new InvalidDataException($"NpcMgr.Souls 缺少受控修士 {current.World.PlayerId}。");
        return souls;
    }

    // 附属管理器可能比 CardMgr 先 Load，只读档案中的身份，暂不查询卡牌实例。
    internal static IEnumerable<(int Id, string DefineId, T Data)> ReadAttachments<T>(string manager, string member)
    {
        var cards = CardIndex;
        foreach (var (id, data) in ReadTable<T>(manager, member))
        {
            if (!cards.TryGetValue(id, out var card))
                throw new InvalidDataException($"{manager}.{member}[{id}] 缺少对应的世界卡。");
            if (data is BehaviorCardData { UsageCount: < 0 } or GongFaData { CurrentPoint: < 0 })
                throw new InvalidDataException($"{manager}.{member}[{id}] 次数或进度为负数。");
            yield return (id, card.DefineId, data);
        }
    }

    internal static T RequireDefinition<T>(T? definition, int id, string name) where T : DefineBase =>
        definition ?? throw new InvalidDataException($"实例 {id} 缺少 {typeof(T).Name} 定义「{name}」。");

    internal static void ValidateAttachments(CardMgr cards)
    {
        foreach (var card in cards.GetAll())
        {
            var item = ItemMgr.Instance.GetById(card.Id);
            if (card.GetKeywords().Contains("Item") != (item != null) || item != null && item.DefineId != card.DefineId)
                throw new InvalidDataException($"ItemMgr 物品与卡 {card.Id}「{card.DefineId}」不匹配。");
            if (card.GetKeywords().Contains("Behavior") != card.IsBehaviorCard)
                throw new InvalidDataException($"BehaviorCardMgr 行为与卡 {card.Id}「{card.DefineId}」不匹配。");
            if (card.ParentCardId != card.Id && (!card.IsZhaoShi || EquipMgr.Instance.GetById(card.ParentCardId) == null))
                throw new InvalidDataException($"CardMgr 招式 {card.Id} 缺少对应装备 {card.ParentCardId}。");
        }
    }

    internal static void RestorePlacements(Npc npc, NpcCardData cards, NpcBackpackData layout, NpcCultivationData cultivation)
    {
        var held = cards.AllCards.ToDictionary(card => card.Id);
        foreach (var card in cards.AllCards)
            if (!held.ContainsKey(card.ParentCardId))
                throw new InvalidDataException($"修士 {npc.Id} 的卡 {card.Id} 未持有对应父卡 {card.ParentCardId}。");
        var books = cultivation.GongFaData;
        var practice = cultivation.PracticeData;
        if (!string.IsNullOrEmpty(practice.CurrentRealmId) && !RealmDefineMgr.Instance.Contains(practice.CurrentRealmId))
            throw new InvalidDataException($"修士 {npc.Id} 的境界 {practice.CurrentRealmId} 不存在。");
        foreach (int id in books.AllSlotCardIds.Concat(books.ActiveSlotCardIds).Concat(practice.NowGongFaCardIds))
            if (!held.ContainsKey(id) || GongFaMgr.Instance.GetById(id) == null || !books.AllSlotCardIds.Contains(id))
                throw new InvalidDataException($"修士 {npc.Id} 引用了未持有的功法 {id}。");
        foreach (int id in layout.PendingWounds.Keys)
            if (!held.TryGetValue(id, out var wound) || !wound.IsWound)
                throw new InvalidDataException($"修士 {npc.Id} 的待腾位伤势 {id} 无效。");
        foreach (var entry in layout.PlacedCards)
        {
            if (!held.TryGetValue(entry.CardId, out var card) || !Enum.IsDefined(entry.Rotation))
                throw new InvalidDataException($"修士 {npc.Id} 的摆位卡 {entry.CardId} 或转向无效。");
            if (entry.Position is { } position)
                entry.OccupiedCells = NpcSystemBackpack.CellsFromPosition(card, position, entry.Rotation, layout.MainOrigin);
        }
        // 使用现有校验的待腾位规则，但绝不调用实际找位和领卡流程。
        var result = ValidationMgr.Instance.Backpack.ValidateLoadout(npc, layout, cards, allowEmpty: true, replenishWounds: true);
        if (!result.Success)
            throw new InvalidDataException($"修士 {npc.Id} 的紫府摆位无效：{string.Join("、", result.Issues)}");
        if (cards.MainGongFaCardId.HasValue && !NpcSystemBackpack.MatchesSpace(npc, layout, cards))
            throw new InvalidDataException($"修士 {npc.Id} 的主功法、紫府中心或扩展格不匹配。");
    }

    internal static void ValidateRewards(int id, CultivationDefine define, GongFaRewardData data)
    {
        foreach (int node in data.Nodes.Concat(data.Selected.Keys).Concat(data.GrantedCardIds.Keys).Distinct())
        {
            string path = $"GongFaMgr.Rewards[{id}] 节点 {node}";
            if (node < 0 || node >= define.Points.Length ||
                data.Candidates.ContainsKey(node) == data.Modifiers.ContainsKey(node))
                throw new InvalidDataException($"{path} 不存在或奖励类型冲突。");
            var point = define.Points[node];
            if (data.Modifiers.TryGetValue(node, out var modifiers))
            {
                if (point.Type != CultivationPointType.Modifier || modifiers == null ||
                    !modifiers.SequenceEqual(point.StatModifiers) ||
                    data.GetSelected(node) is string source && source != $"gongfa:{id}:{node}")
                    throw new InvalidDataException($"{path} 的属性条目或来源无效。");
            }
            else
            {
                var candidates = data.Candidates[node];
                if (point.Type == CultivationPointType.Modifier || candidates == null || candidates.Length == 0 ||
                    candidates.Any(key => string.IsNullOrEmpty(key) || !CardDefineMgr.Instance.Contains(key)))
                    throw new InvalidDataException($"{path} 缺少有效候选或卡牌定义。");
            }
            if (!data.HasValidClaim(node) || data.GetGrantedCardId(node) is int issued &&
                !current!.World.IssuedIds.Contains(issued))
                throw new InvalidDataException($"{path} 的选择与历史发卡编号不一致。");
        }
    }

    internal static Dictionary<int, SaveModel.CardRecord> ReadCards(CardMgr manager)
    {
        var cards = CardIndex;
        var ids = cards.Keys.ToHashSet();
        ReadAllTables(manager, ids);
        var issued = current!.World.IssuedIds.ToHashSet();
        foreach (var (id, row) in cards)
        {
            if (!issued.Contains(id) || manager.GongFaSystem.PendingData[id].CardId != id ||
                manager.EquipSystem.PendingData[id].CardId != id || manager.ItemSystem.PendingData[id].CardId != id)
                throw new InvalidDataException($"CardMgr 卡 {id} 的发号记录或附属表编号不一致。");
            var data = manager.DataSystem.PendingData[id];
            var keywordData = manager.KeywordSystem.PendingData[id];
            if (keywordData.Keywords == null || keywordData.Keywords.Contains("Temp") || keywordData.Keywords.Any(key =>
                    string.IsNullOrEmpty(key) || !GameDataMgr.Instance.Keywords.Contains(key)) ||
                data.ManaCost == null || data.Tags == null || !ShapeDefine.HasValidBody(data.Shape) ||
                !ShapeDefine.HasValidExpansion(data.Shape, data.ExpansionCells))
                throw new InvalidDataException($"CardMgr 卡 {id}「{row.DefineId}」的关键词或实例数据无效。");
            if (!manager.KeywordSystem.TryRestore(keywordData, out var issue))
                throw new InvalidDataException($"CardMgr 卡 {id}「{row.DefineId}」{issue}");
        }
        return cards;
    }

    internal static void RequireRows<T>(IReadOnlySet<int> ids, IReadOnlyDictionary<int, T> rows, string path)
    {
        foreach (int id in ids)
            if (!rows.ContainsKey(id)) throw new InvalidDataException($"{path} 缺少实例 {id}。");
        foreach (int id in rows.Keys)
            if (!ids.Contains(id)) throw new InvalidDataException($"{path} 存在未登记的实例 {id}。");
    }
}
