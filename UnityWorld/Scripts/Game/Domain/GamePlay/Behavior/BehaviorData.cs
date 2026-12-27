using UnityWorld.Core;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

/// <summary>角色行为槽中的一次行动。归属由角色表确定，行程等玩法进度由对应系统保存。</summary>
public sealed class BehaviorData : IDomainDataBase
{
    /// <summary>行为标识。同一标识可以供秒制卡和周行动使用。</summary>
    public required string BehaviorId { get; init; }

    /// <summary>由世界或培养逐周推进，秒更新不处理它。</summary>
    public bool IsWeeklyManaged { get; init; }

    /// <summary>跨周行动开始时的位面。</summary>
    public int PlaneId { get; init; }

    /// <summary>跨周行动开始时的格子，用于核对行程是否仍然有效。</summary>
    public TileId FromTile { get; init; }

    /// <summary>计时上限，按本次行动的秒或周计。没有固定时长的行动由玩法决定完成时机。</summary>
    public float? Duration { get; init; }

    /// <summary>限时行为的已过时间。行程按位置数据中的已走周数计时。</summary>
    public float ElapsedTime { get; internal set; }

    /// <summary>是否达到计时上限。</summary>
    public bool IsFinished => Duration is float limit && ElapsedTime >= limit;

    /// <summary>启动时取得的触发规则与一次性触发记录。消耗掉来源卡后仍可继续。</summary>
    public List<BehaviorStoryEntry> StoryEntries { get; init; } = [];

    /// <summary>只记录本行为是否使用独立随机源。读档后为未决定的结果重新取数。</summary>
    public bool UsesRandom { get; private set; }

    private Rng? random;
    internal Rng? Random
    {
        get => UsesRandom ? (random ??= WorldTime.NewRandom()) : null;
        init
        {
            random = value;
            UsesRandom = value != null;
        }
    }

    /// <summary>复制行动和各条触发记录，不共享可变的标签、计时标记或随机源。</summary>
    public BehaviorData Clone() => new()
    {
        BehaviorId = BehaviorId, IsWeeklyManaged = IsWeeklyManaged, PlaneId = PlaneId, FromTile = FromTile,
        Duration = Duration, ElapsedTime = ElapsedTime, UsesRandom = UsesRandom,
        StoryEntries = StoryEntries.Select(entry => entry.Clone()).ToList()
    };

    IDomainDataBase IDomainDataBase.Clone() => Clone();

    /// <summary>输出行动与触发记录。</summary>
    public void Log()
    {
        LogMgr.Instance.Dbg("行为 {0} 已过 {1}{2}", BehaviorId, ElapsedTime, IsWeeklyManaged ? "周" : "秒");
        foreach (var entry in StoryEntries) entry.Log();
    }

    /// <summary>返回行为标识。</summary>
    public override string ToString() => BehaviorId;
}
