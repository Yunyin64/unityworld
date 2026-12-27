using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>一册功法自己的进度，门槛的抽取和领取由奖励系统持有。</summary>
internal sealed class GongFaData : IDomainDataBase
{
    /// <summary>已经结算的修炼点数。</summary>
    public int CurrentPoint { get; set; }

    /// <summary>复制本册进度。</summary>
    public IDomainDataBase Clone() => (GongFaData)MemberwiseClone();

    /// <summary>记录本册进度。</summary>
    public void Log() => LogMgr.Instance.Dbg("修炼点 {0}", CurrentPoint);
}
