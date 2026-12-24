using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>按功法实例处理节点解锁、候选抽取和一次性领取。</summary>
    public class GongFaSystemReward
    {
        private readonly Dictionary<int, GongFaRewardData> records = new();

        internal void Register(int id) => records.Add(id, new GongFaRewardData());
        internal void Unregister(int id) => records.Remove(id);
        internal void Clear() => records.Clear();

        internal GongFaRewardData? GetData(int id)
        {
            if (!records.TryGetValue(id, out var data)) return null;
            lock (data) return data.Clone();
        }

        internal static string[] DrawCandidates(IReadOnlyList<string> matches, IEnumerable<Card> owned, SoulData soul)
        {
            var ownedIds = owned.Select(card => card.DefineId).ToHashSet(StringComparer.Ordinal);
            var result = new List<string>(2);
            // 定义缓存已经按 ID 排序。优先抽未拥有，缺额才从已拥有组补足。
            foreach (var group in matches.GroupBy(ownedIds.Contains).OrderBy(group => group.Key))
            {
                var remaining = group.ToList();
                while (result.Count < 2 && remaining.Count > 0)
                {
                    int i = remaining.Count == 1 ? 0 : soul.Random(0, remaining.Count);
                    result.Add(remaining[i]);
                    remaining.RemoveAt(i);
                }
                if (result.Count == 2) break;
            }
            return result.ToArray();
        }

        internal void Unlock(Npc npc, GongFa method, CultivationPointDefine point, int node, SoulData soul)
        {
            var data = records[method.Id];
            lock (data)
            {
                if (data.Selected.ContainsKey(node)) return;
                if (!data.Candidates.TryGetValue(node, out var ids))
                {
                    ids = point.Type == CultivationPointType.Card
                        ? [point.RefId]
                        : DrawCandidates(point.MatchingCardIds,
                            NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards, soul);
                    data.Candidates.Add(node, ids);
                }
                // 玩家的固定卡和抽取卡都在手动领取时入包。
                if (NpcMgr.Instance.CultivationSystem.GetData(npc.Id).ChoosesCultivationRewards) return;

                string id = ids[soul.Random(0, ids.Length)];
                if (!TryClaim(npc, method, node, id))
                    throw new InvalidOperationException($"功法 {method.Id} 节点 {node + 1} 无法授予 {id}。");
            }
        }

        internal bool TryClaim(Npc npc, GongFa method, int node, string cardId)
        {
            if (!ReferenceEquals(GongFaMgr.Instance?.GetById(method.Id), method) ||
                !records.TryGetValue(method.Id, out var data) ||
                NpcMgr.Instance?.CultivationSystem.GetCultivation(npc.Id) is not { } cultivation ||
                !cultivation.GongFaData.AllSlotCardIds.Contains(method.Id) ||
                !NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCardIds.Contains(method.Id)) return false;

            lock (data)
            {
                if (!data.Candidates.TryGetValue(node, out var ids) || data.Selected.ContainsKey(node) ||
                    !ids.Contains(cardId, StringComparer.Ordinal)) return false;

                // 只有正常获得卡牌才提交领取；失败保留这一批候选供重试。
                var granted = npc.GainCard(cardId);
                data.Selected.Add(node, cardId);
                data.GrantedCardIds.Add(node, granted.Id);
                return true;
            }
        }
    }
}
