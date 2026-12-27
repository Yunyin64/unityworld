using System.Text.Json.Serialization;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Card 基础属性数据（简单不变属性）
    /// 从 CardDefine 实例化后不再变化
    /// </summary>
    public class CardBaseData : IDomainDataBase
    {
        // ── 体量与节奏 ────────────────────────────────────────

        /// <summary>由实例本体占格派生的 SP 占用。</summary>
        [JsonIgnore]
        public int Size => Shape.Count;
        /// <summary>用于装配诊断和比较配卡数据的原始形状引用。</summary>
        public string SizeShape { get; set; } = "";
        /// <summary>初始本体的局部轴坐标副本，实例转向只更新摆放记录。</summary>
        public List<BackpackCell> Shape { get; set; } = [];
        /// <summary>初始扩展格副本，始终与本体共用局部原点。</summary>
        public List<BackpackCell> ExpansionCells { get; set; } = [];

        /// <summary>弹药上限</summary>
        public int AmountMax { get; set; } = 0;

        // ── 消耗堆叠 ──────────────────────────────────────────

        /// <summary>世界侧堆叠数量（Consume keyword 时生效）</summary>
        public int Stack { get; set; } = 0;

        /// <summary>堆叠上限</summary>
        public int StackMax { get; set; } = 0;

        // ── 灵元消耗 ──────────────────────────────────────────

        /// <summary>灵元消耗（key=元素类型，value=数量）</summary>
        public Dictionary<ElementType, int> ManaCost { get; set; } = new();

        // ── 标签 ──────────────────────────────────────────────

        /// <summary>
        /// CardDefine 配置的卡牌标签列表
        /// </summary>
        public List<string> Tags { get; set; } = [];

        /// <summary>复制卡牌基础数据及灵元、形状和标签。</summary>
        public CardBaseData Clone()
        {
            var copy = (CardBaseData)MemberwiseClone();
            copy.ManaCost = new Dictionary<ElementType, int>(ManaCost);
            copy.Shape = [.. Shape];
            copy.ExpansionCells = [.. ExpansionCells];
            copy.Tags = new List<string>(Tags);
            return copy;
        }
        /// <summary>通过领域数据接口复制卡牌基础数据</summary>
        IDomainDataBase IDomainDataBase.Clone() => Clone();


        /// <summary>比较堆叠时需要相同的配卡数据，份数由库存单独结算。</summary>
        internal bool MatchesStackDefinition(CardBaseData other) =>
            SizeShape == other.SizeShape &&
            Shape.SequenceEqual(other.Shape) && ExpansionCells.SequenceEqual(other.ExpansionCells) &&
            AmountMax == other.AmountMax && StackMax == other.StackMax &&
            Tags.SequenceEqual(other.Tags) &&
            ManaCost.Count == other.ManaCost.Count && ManaCost.All(cost => other.ManaCost.TryGetValue(cost.Key, out int count) && count == cost.Value);

        // ── IDomainDataBase ───────────────────────────────────

        /// <summary>日志输出</summary>

        public void Log()
        {
            var mana = ManaCost.Count > 0
                ? string.Join(",", ManaCost.Select(kv => $"{kv.Key}:{kv.Value}"))
                : "无";
            LogMgr.Instance.Dbg("┌── BaseData · 基础属性 ──────────────────────");
            LogMgr.Instance.Dbg("│  体量:    {0}", Size);
            LogMgr.Instance.Dbg("│  灵元:    {0}", mana);
            LogMgr.Instance.Dbg("│  标签:    [{0}]", string.Join(", ", Tags));
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

        
    /// <summary>
    /// Card 便捷访问器扩展
    /// </summary>
    public partial class Card
    {
        /// <summary>父卡 Id（招式卡 → 绑定的装备卡 Id，-1 表示无父卡）</summary>
        public int ParentCardId { get; set; } = -1;
        /// <summary>世界卡的基础数据</summary>
        public virtual CardBaseData BaseData => CardMgr.Instance.DataSystem.GetData(Id);

        /// <summary>独立的世界布局快照，编辑候选位置不接触管理器里的原实例。</summary>
        public Card CreateDataSnapshot(int? id = null) => new SnapshotCard(this, id ?? Id);

        private sealed class SnapshotCard : Card
        {
            /// <summary>卡牌快照私有的基础数据</summary>
            private readonly CardBaseData _data;
            /// <summary>快照中的基础数据</summary>
            public override CardBaseData BaseData => _data;
            /// <summary>快照持有独立的关键词数据。</summary>
            public override CardKeywordData KeywordData { get; }
            /// <summary>复制来源卡标识、属性和基础数据创建独立快照</summary>
            public SnapshotCard(Card source, int id)
            {
                Id = id; DefineId = source.DefineId; DisplayName = source.DisplayName;
                ParentCardId = source.ParentCardId; Stats = source.Stats.Snapshot();
                _data = source.BaseData.Clone();
                KeywordData = source.KeywordData.Clone();
            }
        }
        /// <summary>读取卡牌体量</summary>
        public int GetSize() => BaseData.Size;

        /// <summary>读取各元素所需的灵元数量</summary>
        public Dictionary<ElementType, int> GetManaCost() => BaseData.ManaCost;
        /// <summary>读取卡牌弹药容量上限</summary>
        public virtual int GetAmountMax() => BaseData.AmountMax;
        /// <summary>读取当前消耗堆叠数</summary>
        public int GetStack() => BaseData.Stack;
        /// <summary>读取消耗堆叠上限</summary>
        public int GetStackMax() => BaseData.StackMax;
        
        /// <summary>读取卡牌标签列表</summary>
        public List<string> GetTags() => BaseData.Tags;
        
        /// <summary>由配置的五行费用读取本卡单一出手元素。</summary>
        public ElementType GetElementType() => ElementType.FromManaCost(GetManaCost());
    }
    
}
