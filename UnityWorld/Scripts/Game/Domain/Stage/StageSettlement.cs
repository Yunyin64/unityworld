using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名参与者在本场留下的事实。只保留值，不持有角色、卡牌或场景引用。</summary>
    public sealed record StageSettlement(int NpcId, int MainGongFaCardId, long GeneratedManaCount,
        IReadOnlyList<StageConsumptionResult> Consumption, IReadOnlyList<StageWoundResult> GainedWounds)
    {
        /// <summary>主功法和其他卡通过「获得修为」动作给出的总点数，未乘修炼速度。</summary>
        public long DirectPracticePoints { get; init; }

        /// <summary>先核对所有参与者，再一起提交消耗和伤口。持卡已变则整批不提交，返回原因。</summary>
        internal static string CommitBackpacks(IEnumerable<(Npc Npc, IReadOnlyList<StageConsumptionResult> Consumption,
            IReadOnlyList<StageWoundResult> GainedWounds)> outcomes, Func<int, int> randomIndex)
        {
            var (commit, issue) = PrepareBackpacks(outcomes, randomIndex);
            if (commit == null) return issue;
            commit();
            return "";
        }

        /// <summary>耗周前核对消耗，成功后由调用方在收功时写回。准备阶段不创建伤势卡、不抽落点。</summary>
        internal static (Action? Commit, string Issue) PrepareBackpacks(
            IEnumerable<(Npc Npc, IReadOnlyList<StageConsumptionResult> Consumption,
                IReadOnlyList<StageWoundResult> GainedWounds)> outcomes, Func<int, int> randomIndex)
        {
            var plans = outcomes.Where(o => o.Consumption.Count > 0 || o.GainedWounds.Count > 0).ToArray();
            foreach (var (npc, consumption, _) in plans)
            {
                if (consumption.Count == 0) continue;
                var held = NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards.ToDictionary(card => card.Id);
                foreach (var entry in consumption)
                {
                    if (!held.TryGetValue(entry.CardId, out var card) || !card.IsConsume ||
                        card.GetStack() != entry.InitialCount || entry.FinalCount < 0 || entry.FinalCount > card.GetStackMax())
                        return (null, $"卡 {entry.CardId} 的消耗次数与当前背包不符，未提交本场结果。");
                }
            }
            return (() => ApplyBackpacks(plans, randomIndex), "");
        }

        private static void ApplyBackpacks(
            (Npc Npc, IReadOnlyList<StageConsumptionResult> Consumption, IReadOnlyList<StageWoundResult> Wounds)[] plans,
            Func<int, int> randomIndex)
        {
            var npcManager = NpcMgr.Instance;
            var backpack = npcManager.BackpackSystem;
            var changes = new List<(Card Card, int Count)>();
            var removedCards = new HashSet<int>();
            var candidates = new List<(Npc Npc, NpcCardData Cards, NpcBackpackData Layout, IReadOnlyList<StageWoundResult> Wounds)>();
            foreach (var (npc, consumption, gainedWounds) in plans)
            {
                // 过周故事可能改变持卡和布局。收功时才复制当前背包，先腾出耗尽卡的占格。
                var cards = npcManager.CardSystem.GetWorldData(npc).CloneSelection();
                var layout = backpack.GetData(npc.Id).Clone();
                var exhausted = new HashSet<int>();
                foreach (var entry in consumption)
                {
                    var card = cards.AllCards.Find(c => c.Id == entry.CardId);
                    if (card == null) continue; // 过周时已移出本人持卡。
                    // 只提交局内的净变化。即使局内用完，同一堆在过周时补进的份数仍属于本人。
                    int count = Math.Clamp(card.GetStack() - entry.InitialCount + entry.FinalCount, 0, card.GetStackMax());
                    if (entry.RemoveFromInventory && (entry.FinalCount != 0 || count == 0))
                    {
                        removedCards.Add(card.Id);
                        exhausted.Add(card.Id);
                        continue;
                    }
                    changes.Add((card, count));
                    // 已装备法宝保持原位。归零仍写回次数，由下一次入场校验处理。
                    if (count == 0 && !cards.EquippedFaBao.Contains(card.Id)) exhausted.Add(card.Id);
                }
                cards.AllCardIds.RemoveAll(removedCards.Contains);
                cards.AllCards.RemoveAll(card => removedCards.Contains(card.Id));
                cards.Field.RemoveAll(exhausted.Contains);
                cards.Reserve.RemoveAll(exhausted.Contains);
                layout.PlacedCards.RemoveAll(entry => exhausted.Contains(entry.CardId));
                candidates.Add((npc, cards, layout, gainedWounds));
            }

            var created = new List<int>();
            try
            {
                foreach (var (_, cards, layout, wounds) in candidates)
                {
                    foreach (var wound in wounds.OrderBy(wound => wound.CardId))
                    {
                        var define = CardDefineMgr.Instance.Get(wound.DefineId);
                        var card = CardMgr.Instance.InstantiateFromDefine(define);
                        created.Add(card.Id);
                        npcManager.CardSystem.GainCard(cards, card);
                        layout.PendingWounds.Add(card.Id, wound.RelativeAnchor);
                    }
                }
                foreach (var (_, cards, layout, _) in candidates)
                    NpcSystemBackpack.PlacePendingWounds(cards, layout, randomIndex);
                // 全部伤口已安置或登记待补位，准备途中出错才撤销新卡。
                created.Clear();
            }
            finally
            {
                foreach (var id in created) CardMgr.Instance.UnregisterCard(id);
            }
            foreach (var (npc, cards, layout, _) in candidates) backpack.Commit(npc, cards, layout);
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
