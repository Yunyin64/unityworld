using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>按功法实例处理节点解锁、候选抽取和一次性领取。</summary>
    public class GongFaSystemReward
    {
        private readonly Dictionary<int, GongFaRewardData> records = new();

        internal void Register(int id, GongFaRewardData data) => records.Add(id, data);

        // 按节点序号保存，同一门槛可以对应多个独立的领取结果。
        internal void Save(IEnumerable<int> bookIds) => SaveMgr.Write(nameof(GongFaMgr), nameof(GongFaMgr.Rewards),
            bookIds.ToDictionary(id => id, id => records[id]));

        internal static Dictionary<int, GongFaRewardData> Load() =>
            SaveMgr.ReadTable<GongFaRewardData>(nameof(GongFaMgr), nameof(GongFaMgr.Rewards));
        internal void Unregister(int id) => records.Remove(id);
        internal void Clear() => records.Clear();

        internal GongFaRewardData? GetData(int id)
        {
            if (!records.TryGetValue(id, out var data)) return null;
            return data.Clone();
        }

        internal static string[] DrawCandidates(IReadOnlyList<string> matches, IEnumerable<Card> owned, SoulData soul, int count)
        {
            // 入池定义在加载时已经去重且非空。先限制张数，避免多抽或在小池中重复。
            count = Math.Min(matches.Count, Math.Max(1, count));
            var ownedIds = owned.Select(card => card.DefineId).ToHashSet(StringComparer.Ordinal);
            var result = new List<string>(count);
            // 定义缓存已经按 ID 排序。优先抽未拥有，缺额才从已拥有组补足。
            foreach (var group in matches.GroupBy(ownedIds.Contains).OrderBy(group => group.Key))
            {
                var remaining = group.ToList();
                while (result.Count < count && remaining.Count > 0)
                {
                    int i = remaining.Count == 1 ? 0 : soul.Random(0, remaining.Count);
                    result.Add(remaining[i]);
                    remaining.RemoveAt(i);
                }
                if (result.Count == count) break;
            }
            return result.ToArray();
        }

        internal void Unlock(Npc npc, GongFa method, CultivationPointDefine point, int node, SoulData soul)
        {
            var data = records[method.Id];
            if (data.Selected.ContainsKey(node)) return;
            bool manual = NpcMgr.Instance.CultivationSystem.GetData(npc.Id).ChoosesCultivationRewards;
            if (point.Type == CultivationPointType.Modifier)
            {
                data.Modifiers.TryAdd(node, [.. point.StatModifiers]);
                if (!manual) GrantModifier(npc, method, data, node);
                return;
            }
            if (!data.Candidates.TryGetValue(node, out var ids))
            {
                ids = point.Type == CultivationPointType.Card
                    ? [point.RefId]
                    : DrawCandidates(point.MatchingCardIds,
                        NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards, soul,
                        (int)npc.Stats.GetReadOnly("GongFaDrawBase") + CultivationMgr.InsightBonus(npc.GetWuXing()));
                data.Candidates.Add(node, ids);
            }
            // 自动领取直接使用本次解锁的候选，玩家提交时才需要重验持有关系和选择。
            if (!manual) GrantCard(npc, data, node, ids[soul.Random(0, ids.Length)]);
        }

        // 仅限初次授法尚未完成时撤回。同册的常规卸下、移除不会走这里。
        internal void RollbackInitialModifiers(Npc npc, int methodId)
        {
            var data = records[methodId];
            foreach (int node in data.Modifiers.Keys)
                if (data.Selected.TryGetValue(node, out string source))
                    npc.Stats.RemoveModifiersBySource(source);
        }

        private GongFaRewardData? Pending(Npc npc, GongFa method, int node)
        {
            if (WorldMgr.IsSavingOrLoading) return null;
            // 未入世的装配实例也能领取，但不能拿另一局的同编号角色代领。
            if (!ReferenceEquals(GongFaMgr.Instance.GetById(method.Id), method) ||
                !records.TryGetValue(method.Id, out var data) || !data.IsPending(node) ||
                (NpcMgr.Instance.GetById(npc.Id) is { } owner && !ReferenceEquals(owner, npc)) ||
                NpcMgr.Instance.CultivationSystem.GetCultivation(npc.Id) is not { } cultivation ||
                !cultivation.GongFaData.AllSlotCardIds.Contains(method.Id) ||
                !NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCardIds.Contains(method.Id)) return null;
            return data;
        }

        internal bool TryClaimModifier(Npc npc, GongFa method, int node)
        {
            var data = Pending(npc, method, node);
            if (data == null || !data.Modifiers.TryGetValue(node, out var entries) ||
                CultivationDefineMgr.Instance.Get(method.DefineId)?.Points is not { } points ||
                node >= points.Length || points[node].Type != CultivationPointType.Modifier ||
                CultivationDefineMgr.ModifierIssue(points[node]) != null || !entries.SequenceEqual(points[node].StatModifiers))
                return false;

            GrantModifier(npc, method, data, node);
            return true;
        }

        private static void GrantModifier(Npc npc, GongFa method, GongFaRewardData data, int node)
        {
            // 来源只用于追溯本次发放。换书和卸下功法不撤销已经学会的属性。
            string source = $"gongfa:{method.Id}:{node}";
            try
            {
                foreach (var item in data.Modifiers[node])
                    npc.Stats.AddModifier(item.StatId, new StatModifier(item.Type, item.Value, source));
                data.Selected.Add(node, source);
            }
            finally
            {
                if (!data.Selected.ContainsKey(node)) npc.Stats.RemoveModifiersBySource(source);
            }
        }

        internal bool TryClaim(Npc npc, GongFa method, int node, string cardId)
        {
            var data = Pending(npc, method, node);
            if (data == null || !data.Candidates.TryGetValue(node, out var ids) ||
                !ids.Contains(cardId, StringComparer.Ordinal)) return false;

            GrantCard(npc, data, node, cardId);
            return true;
        }

        private static void GrantCard(Npc npc, GongFaRewardData data, int node, string cardId)
        {
            // 只有正常获得卡牌才提交领取；失败保留这一批候选供重试。
            var granted = npc.GainCard(cardId);
            data.Selected.Add(node, cardId);
            data.GrantedCardIds.Add(node, granted.Id);
        }
    }
}
