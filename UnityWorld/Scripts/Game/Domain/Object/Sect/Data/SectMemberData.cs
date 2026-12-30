using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>按加入顺序记录修士编号。人物和培养实例由各自的管理器持有。</summary>
    public sealed class SectMemberData : IDomainDataBase
    {
        internal List<int> Members { get; private set; } = [];

        /// <summary>名册编号快照。存读档两端均复制集合，不向外暴露内部列表。</summary>
        [JsonRequired]
        public int[] NpcIds
        {
            get => [.. Members];
            internal set => Members = [.. value];
        }

        /// <summary>复制名册，副本持有独立的编号列表。</summary>
        public SectMemberData Clone() => new() { Members = [.. Members] };

        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>输出成员人数和修士编号。</summary>
        public void Log() => LogMgr.Instance.Dbg("成员 {0} 人 [{1}]", Members.Count, string.Join(", ", Members));
    }

    public sealed partial class Sect
    {
        /// <summary>当前名册中的修士数。</summary>
        public int MemberCount => MemberData.Members.Count;

        /// <summary>指定修士是否在本组织名册中。</summary>
        public bool HasMember(int npcId) => MemberData.Members.Contains(npcId);

        /// <summary>取得按加入顺序排列的只读成员快照。</summary>
        public IReadOnlyList<int> GetMemberIds() => Array.AsReadOnly(MemberData.NpcIds);
    }
}
