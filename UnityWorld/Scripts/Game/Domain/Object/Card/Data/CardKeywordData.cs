using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>单张卡的有序关键词及由当前词表解析的发动信息。</summary>
    public sealed class CardKeywordData : IDomainDataBase
    {
        /// <summary>按词表顺序派发回调。写入统一经过 CardSystemKeyword。</summary>
        [JsonInclude]
        public IReadOnlyList<string> Keywords { get; internal set; } = [];

        /// <summary>决定整卡生命周期的唯一主词，读档时重新解析。</summary>
        [JsonIgnore]
        public string MainKeyword { get; internal set; } = "";

        /// <summary>生效的关键词中是否有允许主动发动时提交拼点的词。</summary>
        [JsonIgnore]
        public bool StartsContest { get; internal set; }

        /// <summary>复制本卡的关键词数据，世界卡、草稿和局内卡独立持有。</summary>
        public CardKeywordData Clone() => new()
        {
            Keywords = Array.AsReadOnly(Keywords.ToArray()),
            MainKeyword = MainKeyword,
            StartsContest = StartsContest
        };

        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>记录本卡的主词、拼点资格和完整词表。</summary>
        public void Log() => LogMgr.Instance.Dbg("关键词 [{0}] 主词 {1} 发起拼点 {2}",
            string.Join(", ", Keywords), MainKeyword, StartsContest);
    }

    public partial class Card
    {
        /// <summary>本卡的关键词数据，局内卡和草稿使用各自的副本。</summary>
        public virtual CardKeywordData KeywordData => CardMgr.Instance.KeywordSystem.GetData(Id);

        /// <summary>按实际派发顺序读取本卡的只读关键词列表。</summary>
        public IReadOnlyList<string> GetKeywords() => KeywordData.Keywords;

        /// <summary>检查本卡是否含指定关键词。</summary>
        public bool HasKeyword(string keyword) => GetKeywords().Contains(keyword);

        /// <summary>决定本卡生命周期的主词。</summary>
        public string MainKeyword => KeywordData.MainKeyword;

        /// <summary>主动发动时是否可以提交拼点。</summary>
        public bool StartsContest => KeywordData.StartsContest;

        /// <summary>由主词的 Lua 生命周期决定是否有扫描发动入口。</summary>
        public bool HasScanOpportunity => KeywordMgr.Instance.CanUseAtScan(MainKeyword);

        /// <summary>由主词的 Lua 生命周期决定是否有事件发动入口。</summary>
        public bool HasEventOpportunity => KeywordMgr.Instance.CanUseOnEvent(MainKeyword);

        /// <summary>是否有需要蓄灵的发动入口。</summary>
        public bool HasActiveAbility => HasScanOpportunity || HasEventOpportunity;
    }
    public partial class Card
{
    /// <summary>是否带有法术关键词。</summary>
    public bool IsFaShu => HasKeyword("FaShu");

    /// <summary>是否带有伤口关键词。</summary>
    public bool IsWound => HasKeyword("Wound");

    /// <summary>是否带有临时卡关键词。</summary>
    public bool IsTemp => HasKeyword("Temp");

    /// <summary>是否带有固定关键词。</summary>
    public bool IsFixed => HasKeyword("Fixed");

    /// <summary>是否带有常驻关键词。</summary>
    public bool IsResident => HasKeyword("Resident");
}

}
