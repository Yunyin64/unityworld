using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>组织的初始名称与介绍，成员由入会流程单独登记。</summary>
    public sealed class SectDefine : DefineBase
    {
        /// <summary>玩家可见的组织介绍。</summary>
        public string Description { get; set; } = "";

        /// <summary>独立散布组织中心的条件。地区仍可直接指定组织。</summary>
        public InitialPlacement? InitialPlacement { get; set; }
        /// <summary>每个组织按指定人物模板接收的成员。</summary>
        public List<FixedNpcEntry> FixedMembers { get; set; } = [];
        /// <summary>每个组织独立确定人数的随机成员组。</summary>
        public List<RandomMemberEntry> RandomMembers { get; set; } = [];
    }

    /// <summary>固定成员的模板、人数和距组织中心的最大步数。</summary>
    public sealed class FixedNpcEntry
    {
        /// <summary>指定的人物定义。</summary>
        public string NpcDefineId { get; set; } = "";
        /// <summary>每份模板生成独立人物的数量。</summary>
        public int Count { get; set; } = 1;
        /// <summary>可步行半径，零表示留在中心。</summary>
        public int Radius { get; set; }
    }

    /// <summary>散修和组织成员共用的出生条件，人数与位置由各自的来源决定。</summary>
    public abstract class RandomNpcEntry
    {
        /// <summary>人物种族。</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<NpcTypes.NpcType>))]
        public NpcTypes.NpcType NpcType { get; set; } = NpcTypes.NpcType.Human;
        /// <summary>直接赋予的初始境界。</summary>
        public string RealmId { get; set; } = "";
        /// <summary>初始年龄，单位为年，默认与人物模板一致。</summary>
        public float InitAge { get; set; } = 18;
        /// <summary>保留的培养偏好，不直接授予卡牌。</summary>
        public List<string> Tags { get; set; } = [];
    }

    /// <summary>组织内一组共用出生条件的成员。</summary>
    public sealed class RandomMemberEntry : RandomNpcEntry
    {
        /// <summary>每个组织的最少人数。</summary>
        public int MinCount { get; set; } = 1;
        /// <summary>人数上限，省略时固定为最少人数。</summary>
        public int? MaxCount { get; set; }
        /// <summary>成员距中心的可步行半径。</summary>
        public int Radius { get; set; }
    }

    /// <summary>全图独立散修，选中的每处出生一人。</summary>
    public sealed class IndependentNpcEntry : RandomNpcEntry
    {
        /// <summary>本组的全图落点与数量规则。</summary>
        public required InitialPlacement InitialPlacement { get; set; }
    }
}
