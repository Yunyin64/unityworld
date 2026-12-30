using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>组织的独立资料。两个周数都取世界周历，不随个人培养推进。</summary>
    public sealed class SectBaseData : IDomainDataBase
    {
        /// <summary>组织名称。</summary>
        public string Name { get; internal set; } = "";

        /// <summary>组织介绍。</summary>
        public string Description { get; internal set; } = "";

        /// <summary>组织创建时的世界累计周。</summary>
        public long CreatedWeek { get; internal set; }

        /// <summary>正式建宗的世界累计周。未建宗为空，第零周也是有效记录。</summary>
        public long? FoundedWeek { get; internal set; }

        /// <summary>复制名称、介绍和两项独立的时间记录。</summary>
        public SectBaseData Clone() => (SectBaseData)MemberwiseClone();

        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>输出组织资料与创建、建宗时间。</summary>
        public void Log() => LogMgr.Instance.Dbg("组织 {0}（{1}） 创建周 {2}，建宗周 {3}",
            Name, Description, CreatedWeek, FoundedWeek?.ToString() ?? "未建宗");
    }

    public sealed partial class Sect
    {
        /// <summary>组织当前名称。</summary>
        public string Name => BaseData.Name;

        /// <summary>组织当前介绍。</summary>
        public string Description => BaseData.Description;

        /// <summary>组织创建时的世界累计周。</summary>
        public long CreatedWeek => BaseData.CreatedWeek;

        /// <summary>正式建宗时的世界累计周，未建宗为空。</summary>
        public long? FoundedWeek => BaseData.FoundedWeek;
    }
}
