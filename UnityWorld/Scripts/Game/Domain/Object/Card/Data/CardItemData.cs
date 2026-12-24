using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Card 侧物品附属数据：提供便捷方法壳子，实际数据问 ItemMgr。
    /// </summary>
    public class CardItemData : IDomainDataBase
    {
        /// <summary>所属 Card 的 Id（创建时传入）</summary>
        public int CardId { get; set; }

        // ── 便捷查询 ────────────────────────────────────────

        /// <summary>从 ItemMgr 获取物品实例</summary>
        public Item GetItem()
            => ItemMgr.Instance?.GetById(CardId);

        // ── IDomainDataBase ─────────────────────────────────

        /// <summary>浅复制卡与物品的关联数据</summary>
        public IDomainDataBase Clone()
        {
            return (CardItemData)MemberwiseClone();
        }

        /// <summary>记录卡牌编号和关联物品信息</summary>
        public void Log()
        {
            var item = GetItem();
            LogMgr.Instance.Dbg("┌── CardItemData ────────────────────────────");
            LogMgr.Instance.Dbg("│  CardId:    {0}", CardId);
            LogMgr.Instance.Dbg("│  Item:      {0}", item?.ToString() ?? "null");
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

    public partial class Card
    {
        /// <summary>物品附属数据（通过 CardMgr.ItemSystem 访问）</summary>
        protected CardItemData ItemData => CardMgr.Instance.ItemSystem.GetData(Id);

        /// <summary>是否为物品卡</summary>
        public bool IsItemCard => ItemMgr.Instance?.GetById(Id) != null;

        /// <summary>是否带有物品关键词，预览卡也可使用。</summary>
        public bool IsItem => HasKeyword("Item");

        /// <summary>是否带有消耗关键词。</summary>
        public bool IsConsume => HasKeyword("Consume");

        /// <summary>是否带有弹药关键词。</summary>
        public bool IsAmount => HasKeyword("Amount");

        /// <summary>是否带有丹药关键词。</summary>
        public bool IsPill => HasKeyword("Pill");

        /// <summary>是否带有饰品关键词。</summary>
        public bool IsAccessory => HasKeyword("Accessory");

        /// <summary>是否带有材料关键词。</summary>
        public bool IsMaterial => HasKeyword("Material");

        /// <summary>是否带有灵石关键词。</summary>
        public bool IsSpiritStone => HasKeyword("SpiritStone");

        /// <summary>是否为可拆分的普通物品堆。独立状态的卡按原实例保存。</summary>
        public bool CanSplitStack => IsItem && IsConsume && GetStack() > 1 &&
            !IsWound && !IsTemp && !IsEquipCard && !IsGongFaCard && !IsBehaviorCard &&
            !Stats.HasInstanceChanges && CardMgr.Instance.GetTraitDefinitions(Id).Count == 0;

        /// <summary>获取物品实例</summary>
        public Item GetItem() => ItemData.GetItem();
    }
}
