using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>按角色的战前配装应用主、副功法的修炼加成。局内召回不等于卸装。</summary>
public sealed class GongFaSystemStat
{
    private readonly Dictionary<int, GongFaStatData> records = new();

    // 存档已有解锁时冻结的条目和领取结果。按领取顺序重建，不能按当前修炼点数推断。
    internal void Register(int id, GongFaRewardData rewards)
    {
        var data = new GongFaStatData();
        foreach (var (node, source) in rewards.Selected)
            if (rewards.Modifiers.TryGetValue(node, out var entries))
                data.Granted.Add(source, entries);
        records.Add(id, data);
    }

    internal GongFaStatData? GetData(int id) => records.GetValueOrDefault(id);
    internal void Unregister(int id) => records.Remove(id);
    internal void Clear() => records.Clear();

    internal void Grant(Npc npc, int id, GongFaRewardData rewards, int node)
    {
        var data = records[id];
        var entries = rewards.Modifiers[node];
        string source = $"gongfa:{id}:{node}";
        var target = NpcMgr.Instance.CardSystem.GetWorldData(npc).Field.Contains(id) ? npc.Stats : null;
        data.Granted.Add(source, entries);
        using var grant = new PendingGrant(data, source, target);
        if (target != null) Apply(target, source, entries);
        rewards.Selected.Add(node, source);
        grant.Completed = true;
    }

    // 同一节点的多项属性必须一起领到，发放中断时还原角色和本册记录。
    private sealed class PendingGrant(GongFaStatData data, string source, StatBlock? target) : IDisposable
    {
        internal bool Completed;

        /// <summary>撤销尚未完成的本次发放。</summary>
        public void Dispose()
        {
            if (Completed) return;
            data.Granted.Remove(source);
            target?.RemoveModifiersBySource(source);
        }
    }

    // 只同步正式配装中增减的功法，挪动位置或主副互换不重复挂载。
    internal void SyncField(StatBlock stats, IReadOnlyCollection<int> before, IReadOnlyCollection<int> after)
    {
        foreach (int id in before)
            if (records.TryGetValue(id, out var removed) && !after.Contains(id)) Unequip(stats, removed);
        foreach (int id in after)
            if (records.TryGetValue(id, out var added) && !before.Contains(id)) Equip(stats, added);
    }

    internal static void Equip(StatBlock stats, GongFaStatData data)
    {
        foreach (var (source, entries) in data.Granted) Apply(stats, source, entries);
    }

    private static void Unequip(StatBlock stats, GongFaStatData data)
    {
        foreach (string source in data.Granted.Keys) stats.RemoveModifiersBySource(source);
    }

    private static void Apply(StatBlock stats, string source, StatModifierEntry[] entries)
    {
        foreach (var item in entries)
            stats.AddModifier(item.StatId, new StatModifier(item.Type, item.Value, source));
    }
}
