namespace UnityWorld.Game.Domain
{
    /// <summary>处理组织名册变更，并将成员的培养请求交给培养管理器。</summary>
    public sealed class SectSystemMember : SectSystemBase<SectMemberData>
    {
        internal bool TryAddMember(int sectId, Npc npc)
        {
            // 试战装配也有实例号，只有正式登记的本人可以加入。
            if (!ReferenceEquals(NpcMgr.Instance.GetById(npc.Id), npc)) return false;
            var members = GetData(sectId).Members;
            if (members.Contains(npc.Id)) return false;
            members.Add(npc.Id);
            return true;
        }

        internal bool RemoveMember(int sectId, int npcId) => GetData(sectId).Members.Remove(npcId);

        internal void RemoveNpc(int npcId)
        {
            foreach (var sect in SectMgr.Instance.GetAll())
                RemoveMember(sect.Id, npcId);
        }

        internal Train? StartTraining(int sectId, int npcId, string defineId)
        {
            if (!GetData(sectId).Members.Contains(npcId)) return null;
            return TrainMgr.Instance.Create(NpcMgr.Instance.GetById(npcId), defineId: defineId);
        }
    }

    public sealed partial class Sect
    {
        /// <summary>接收已经登记的修士，重复加入返回失败，不自动开始培养。</summary>
        public bool TryAddMember(Npc npc) => SectMgr.Instance.MemberSystem.TryAddMember(Id, npc);

        /// <summary>只解除成员关系，不注销修士或改变其位置。</summary>
        public bool RemoveMember(int npcId) => SectMgr.Instance.MemberSystem.RemoveMember(Id, npcId);

        /// <summary>为本组织成员开启培养或继续原来的轮次，非成员返回空。</summary>
        public Train? StartTraining(int npcId, string defineId = "default") =>
            SectMgr.Instance.MemberSystem.StartTraining(Id, npcId, defineId);
    }
}
