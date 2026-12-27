using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>单张行为卡的已结算次数。持有者从正式持卡关系接回。</summary>
internal sealed class BehaviorCardData : IDomainDataBase
{
    /// <summary>本实例已经成功使用的次数。</summary>
    public int UsageCount { get; set; }

    /// <summary>复制本卡使用记录。</summary>
    public IDomainDataBase Clone() => (BehaviorCardData)MemberwiseClone();

    /// <summary>记录使用次数。</summary>
    public void Log() => LogMgr.Instance.Dbg("使用次数 {0}", UsageCount);
}
