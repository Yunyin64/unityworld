using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名参与者在本场留下的事实。只保留值，不持有角色、卡牌或场景引用。</summary>
    public sealed record StageSettlement(int NpcId, int MainGongFaCardId, long GeneratedManaCount,
        IReadOnlyList<StageConsumptionResult> Consumption, IReadOnlyList<StageWoundResult> GainedWounds)
    {
        /// <summary>由卡牌直接产生的修炼点数，不包含按主功法规则计算的生成灵元收益。</summary>
        public long DirectPracticePoints { get; init; }

        /// <summary>先准备所有背包的变更，再一起提交。战斗和闭关按同一规则扣除消耗、安置伤口。</summary>
        internal static void CommitBackpacks(IEnumerable<(Npc Npc, IReadOnlyList<StageConsumptionResult> Consumption,
            IReadOnlyList<StageWoundResult> GainedWounds)> outcomes, Func<int, int> randomIndex)
        {
            var changes = new List<(Card Card, int Count)>();
            var candidates = new List<(Npc Npc, NpcCardData Cards, NpcBackpackData Layout)>();
            var created = new List<int>();
            var removedCards = new List<int>();
            var npcManager = NpcMgr.Instance;
            var backpack = npcManager.BackpackSystem;
            try
            {
                foreach (var (npc, consumption, gainedWounds) in outcomes)
                {
                    if (consumption.Count == 0 && gainedWounds.Count == 0) continue;
                    var cards = npcManager.CardSystem.GetWorldData(npc).CloneSelection();
                    var layout = backpack.GetData(npc.Id).Clone();
                    var held = cards.AllCards.ToDictionary(card => card.Id);
                    var exhausted = new HashSet<int>();
                    foreach (var entry in consumption)
                    {
                        if (!held.TryGetValue(entry.CardId, out var card) || !card.IsConsume ||
                            card.GetStack() != entry.InitialCount || entry.FinalCount < 0 || entry.FinalCount > card.GetStackMax())
                            throw new InvalidOperationException($"卡 {entry.CardId} 的世界消耗数据在局内运转期间发生变化。");
                        if (entry.RemoveFromInventory)
                        {
                            removedCards.Add(card.Id);
                            exhausted.Add(card.Id);
                            cards.AllCardIds.Remove(card.Id);
                            cards.AllCards.Remove(card);
                            continue;
                        }
                        changes.Add((card, entry.FinalCount));
                        // 已装备法宝保持原位。归零仍写回次数，由下一次入场校验处理。
                        if (entry.FinalCount == 0 && !cards.EquippedFaBao.Contains(card.Id))
                            exhausted.Add(card.Id);
                    }

                    // 消耗殆尽先腾出原占格，供新伤落位。
                    cards.Field.RemoveAll(exhausted.Contains);
                    cards.Reserve.RemoveAll(exhausted.Contains);
                    layout.PlacedCards.RemoveAll(entry => exhausted.Contains(entry.CardId));
                    foreach (var wound in gainedWounds.OrderBy(wound => wound.CardId))
                    {
                        var define = CardDefineMgr.Instance.Get(wound.DefineId)
                            ?? throw new InvalidOperationException($"缺少待提交的伤口定义 {wound.DefineId}。");
                        var card = CardMgr.Instance.InstantiateFromDefine(define);
                        created.Add(card.Id);
                        npcManager.CardSystem.GainCard(cards, card);
                        layout.PendingWounds.Add(card.Id, wound.RelativeAnchor);
                    }
                    candidates.Add((npc, cards, layout));
                }

                // 所有参与者的输入都已核对，再抽取补位坐标并发布结果。
                foreach (var (_, cards, layout) in candidates)
                    NpcSystemBackpack.PlacePendingWounds(cards, layout, randomIndex);
            }
            catch
            {
                foreach (var id in created) CardMgr.Instance.UnregisterCard(id);
                throw;
            }
            foreach (var (npc, cards, layout) in candidates) backpack.Commit(npc, cards, layout);
            foreach (var (card, count) in changes) card.BaseData.Stack = count;
            foreach (var id in removedCards) CardMgr.Instance.UnregisterCard(id);
        }
    }

    /// <summary>新增的非临时伤口。锚点相对主包原点记录，世界侧可按自己的布局重新投影。</summary>
    public sealed record StageWoundResult(int CardId, string DefineId, BackpackCell? RelativeAnchor);

    /// <summary>记录原卡本次入场、耗用后和正式结算后的次数。</summary>
    /// <param name="CardId">所属世界卡实例 ID。</param>
    /// <param name="InitialCount">入场时的次数。</param>
    /// <param name="RemainingCount">本场实际耗用后剩余的次数。</param>
    /// <param name="FinalCount">计入准备后的世界回写次数。</param>
    public sealed record StageConsumptionResult(int CardId, int InitialCount, int RemainingCount, int FinalCount)
    {
        /// <summary>卡牌规则是否请求正式结算时移除原卡。</summary>
        internal bool RemoveFromInventory { get; init; }
    }
}
