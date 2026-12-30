using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>世界中的组织。修士加入、离开或结束培养都不改变组织身份。</summary>
    public sealed partial class Sect : GameEntityBase
    {
        /// <summary>本组织的实例编号。</summary>
        public int Id { get; }

        /// <summary>创建本组织所用的定义编号。</summary>
        public string DefineId { get; }

        internal Sect(int id, string defineId)
        {
            Id = id;
            DefineId = defineId;
        }

        private SectBaseData BaseData => SectMgr.Instance.DataSystem.GetData(Id);
        private SectMemberData MemberData => SectMgr.Instance.MemberSystem.GetData(Id);

        /// <summary>显示组织实例编号和名称。</summary>
        public override string ToString() => $"Sect[{Id}] {Name}";

        /// <summary>输出组织身份、基础资料和成员名册。</summary>
        public override void LogAllInfo()
        {
            LogMgr.Instance.Dbg("[Sect] {0} 定义 {1}", Id, DefineId);
            BaseData.Log();
            MemberData.Log();
        }
    }
}
