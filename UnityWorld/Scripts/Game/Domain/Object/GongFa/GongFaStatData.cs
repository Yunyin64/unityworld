using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>一册功法已领到的修炼加成。按节点来源保留整组修正，未领取的条目不参与装备结算。</summary>
public sealed class GongFaStatData : IDomainDataBase
{
    internal Dictionary<string, StatModifierEntry[]> Granted { get; } = new();

    /// <summary>按领取顺序取得用于卡牌详情的独立条目。</summary>
    public IReadOnlyList<StatModifierEntry> GetModifiers() => Granted.Values.SelectMany(entries => entries).ToArray();

    /// <summary>复制本册各来源的修炼加成。</summary>
    public GongFaStatData Clone()
    {
        var copy = new GongFaStatData();
        foreach (var (source, entries) in Granted) copy.Granted.Add(source, [.. entries]);
        return copy;
    }

    IDomainDataBase IDomainDataBase.Clone() => Clone();

    /// <summary>输出本册已学加成及其领取来源。</summary>
    public void Log()
    {
        foreach (var (source, entries) in Granted)
            LogMgr.Instance.Dbg("修炼加成 {0} [{1}]", source,
                string.Join(", ", entries.Select(item => $"{item.StatId} {item.Type} {item.Value}")));
    }
}
