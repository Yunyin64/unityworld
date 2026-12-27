using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>由 NPC 持有的行为槽。主槽为空时允许选择下一次主行为。</summary>
public sealed class NpcBehaviorData : IDomainDataBase
{
    /// <summary>唯一主行为。</summary>
    public BehaviorData? PrimaryBehavior { get; internal set; }

    /// <summary>可并行推进的次要行为，保留加入顺序。</summary>
    public List<BehaviorData> SecondaryBehaviors { get; private set; } = [];

    /// <summary>主行为槽是否空闲。</summary>
    public bool IsIdle => PrimaryBehavior == null;

    /// <summary>复制两个行为槽及其触发状态。</summary>
    public NpcBehaviorData Clone() => new()
    {
        PrimaryBehavior = PrimaryBehavior?.Clone(),
        SecondaryBehaviors = SecondaryBehaviors.Select(action => action.Clone()).ToList()
    };

    IDomainDataBase IDomainDataBase.Clone() => Clone();

    /// <summary>输出当前主次行为。</summary>
    public void Log()
    {
        LogMgr.Instance.Dbg("主行为：{0}，次要行为：{1}", PrimaryBehavior?.BehaviorId ?? "无", SecondaryBehaviors.Count);
        PrimaryBehavior?.Log();
        foreach (var action in SecondaryBehaviors) action.Log();
    }
}

public partial class Npc
{
    /// <summary>读取角色当前的主行为。</summary>
    public BehaviorData? GetPrimaryBehavior() => BehaviorData.PrimaryBehavior;

    /// <summary>按加入顺序读取角色当前的次要行为。</summary>
    public IReadOnlyList<BehaviorData> GetSecondaryBehaviors() => BehaviorData.SecondaryBehaviors.AsReadOnly();
}
