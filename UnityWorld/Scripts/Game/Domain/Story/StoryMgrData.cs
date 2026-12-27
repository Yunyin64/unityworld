using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>全局叙事调度进度。各人的故事和事件池另由角色系统持有。</summary>
internal sealed class StoryMgrData : IDomainDataBase
{
    /// <summary>已推进的叙事秒数，宿命以此为到期基准。</summary>
    public float CurrentTime { get; set; }
    /// <summary>距上次周期抽取已经过的秒数。</summary>
    public float KarmaTimer { get; set; }
    /// <summary>培养期外的抽取间隔。</summary>
    public float KarmaTriggerInterval { get; set; } = 30f;
    /// <summary>最近一次分配的遭遇编号，包括已结束的故事。</summary>
    public long LastEncounter { get; set; }

    /// <summary>复制调度进度。</summary>
    public IDomainDataBase Clone() => (StoryMgrData)MemberwiseClone();

    /// <summary>输出时钟和遭遇编号。</summary>
    public void Log() => LogMgr.Instance.Dbg("叙事 {0} 秒，周期累计 {1} 秒，最近遭遇 {2}", CurrentTime, KarmaTimer, LastEncounter);
}
