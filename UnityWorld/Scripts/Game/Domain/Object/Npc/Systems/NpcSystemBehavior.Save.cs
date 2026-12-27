using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain;

public partial class NpcSystemBehavior
{
    // 主次行为已由 NpcMgr 的标准表读回。等位置表就绪再校验，不重放开始回调。
    internal void Restore(Npc npc, NpcPositionData position)
    {
        var slots = PendingData[npc.Id];
        SaveMgr.ValidateBehavior(npc.Id, position, slots);
        Register(npc, slots);
    }
}
