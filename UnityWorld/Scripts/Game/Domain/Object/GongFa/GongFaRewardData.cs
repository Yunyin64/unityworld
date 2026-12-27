using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>一本功法已解锁节点的候选和实际领取结果，键为定义内从零开始的节点序号。</summary>
    public class GongFaRewardData : IDomainDataBase
    {
        // 对外只给快照，候选数组也必须复制，防止调用者改变下一次领取校验。
        internal Dictionary<int, string[]> Candidates { get; } = new();
        // 按值留存解锁时的整组属性，领取前核对本册同一节点。
        internal Dictionary<int, StatModifierEntry[]> Modifiers { get; } = new();
        internal Dictionary<int, string> Selected { get; } = new();
        // 同名法术可以有多张，界面需要知道这一册、这一节点实际发给了哪一张。
        internal Dictionary<int, int> GrantedCardIds { get; } = new();

        /// <summary>已解锁的奖励节点序号。</summary>
        public IEnumerable<int> Nodes => Candidates.Keys.Concat(Modifiers.Keys).Order();

        /// <summary>该条目已解锁且尚未完成领取。</summary>
        public bool IsPending(int node) =>
            (Candidates.ContainsKey(node) || Modifiers.ContainsKey(node)) && !Selected.ContainsKey(node);

        /// <summary>读取本节点已经抽定的候选。</summary>
        public IReadOnlyList<string> GetCandidates(int node) =>
            Candidates.TryGetValue(node, out var ids) ? Array.AsReadOnly(ids) : Array.Empty<string>();

        /// <summary>已领的卡定义 ID 或属性修正来源，待领时为空。</summary>
        public string? GetSelected(int node) => Selected.GetValueOrDefault(node);

        /// <summary>读取领取当时的卡实例编号。待领时为空，卡牌离手后仍保留领取记录。</summary>
        public int? GetGrantedCardId(int node) => GrantedCardIds.TryGetValue(node, out int id) ? id : null;

        // 已发卡号只证明当时领过。即使卡牌后来离手，也不能退回待领或要求它仍在持卡表里。
        internal bool HasValidClaim(int node)
        {
            if (!Selected.TryGetValue(node, out var selected)) return !GrantedCardIds.ContainsKey(node);
            if (Modifiers.ContainsKey(node)) return !GrantedCardIds.ContainsKey(node);
            return Candidates.TryGetValue(node, out var ids) && ids.Contains(selected) &&
                GrantedCardIds.TryGetValue(node, out int id) && id > 0;
        }

        /// <summary>复制全部节点和候选数组。</summary>
        public GongFaRewardData Clone()
        {
            var copy = new GongFaRewardData();
            foreach (var (node, ids) in Candidates) copy.Candidates.Add(node, [.. ids]);
            foreach (var (node, entries) in Modifiers) copy.Modifiers.Add(node, [.. entries]);
            foreach (var (node, id) in Selected) copy.Selected.Add(node, id);
            foreach (var (node, id) in GrantedCardIds) copy.GrantedCardIds.Add(node, id);
            return copy;
        }

        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>记录候选与领取情况。</summary>
        public void Log()
        {
            foreach (var (node, ids) in Candidates)
                LogMgr.Instance.Dbg("功法节点 {0} 候选 [{1}]，领取 {2}", node + 1, string.Join(", ", ids), GetSelected(node) ?? "待领");
            foreach (var (node, entries) in Modifiers)
                LogMgr.Instance.Dbg("功法节点 {0} 属性 [{1}]，领取 {2}", node + 1,
                    string.Join(", ", entries.Select(item => $"{item.StatId} {item.Type} {item.Value}")), GetSelected(node) ?? "待领");
        }
    }
}
