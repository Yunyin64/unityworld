using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>一轮培养的独立日期。由 TrainMgr 按培养实例号持有，角色引用只保存编号。</summary>
internal sealed class TrainData : IDomainDataBase
{
    /// <summary>本轮培养使用的定义。</summary>
    public required string DefineId { get; init; }
    /// <summary>本轮修士的实例编号。</summary>
    public required int NpcId { get; init; }
    /// <summary>开始时的个人周历位置。</summary>
    public required long StartWeek { get; init; }
    /// <summary>最后一次已结算的个人周历位置。</summary>
    public required long CurrentWeek { get; set; }

    /// <summary>复制本轮记录。</summary>
    public IDomainDataBase Clone() => (TrainData)MemberwiseClone();

    /// <summary>输出角色及本轮日期。</summary>
    public void Log() => LogMgr.Instance.Dbg("培养 {0} 修士 {1} 周 {2} → {3}", DefineId, NpcId, StartWeek, CurrentWeek);
}
