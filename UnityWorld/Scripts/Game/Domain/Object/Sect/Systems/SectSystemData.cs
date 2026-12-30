using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>按组织编号管理基础资料，只有新建时才从定义和世界周历取初值。</summary>
    public sealed class SectSystemData : SectSystemBase<SectBaseData>
    {
        internal SectBaseData CreateData(SectDefine define) => new()
        {
            Name = define.DisplayName,
            Description = define.Description,
            CreatedWeek = WorldTime.CurrentDate.ElapsedWeeks
        };
    }
}
