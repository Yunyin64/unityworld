using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC 物品栏数据：从 NPC 的卡牌列表中筛选 Item 卡的查询接口
    /// </summary>
    public class NpcInventoryData : IDomainDataBase
    {
        /// <summary>所属 NPC 的 ID</summary>
        public int NpcId { get; set; }

        /// <summary>获取该 NPC 持有的所有 Item 卡</summary>
        public List<Card> GetAllItems()
        {
            var cardSystem = NpcMgr.Instance?.CardSystem;
            // 初始获卡也能查到持卡数据，此时 NPC 可能还未进入世界实体表。
            if (cardSystem?.Contains(NpcId) != true) return [];
            return cardSystem.GetData(NpcId).AllCards.Where(card => card.IsItemCard).ToList();
        }

        /// <summary>获取该 NPC 持有的所有可消耗 Item 卡</summary>
        public List<Card> GetConsumables()
        {
            return GetAllItems().Where(c => c.IsConsume).ToList();
        }

        /// <summary>浅复制角色物品栏数据</summary>
        public IDomainDataBase Clone()
        {
            return (NpcInventoryData)MemberwiseClone();
        }

        /// <summary>输出角色物品的数量及叠加信息</summary>
        public void Log()
        {
            var items = GetAllItems();
            LogMgr.Instance.Dbg("┌── InventoryData · 物品栏 ─────────────────────");
            LogMgr.Instance.Dbg("│  物品数: {0}", items.Count);
            foreach (var item in items)
            {
                var stack = item.GetStack() > 0 ? $" x{item.GetStack()}" : "";
                LogMgr.Instance.Dbg("│    [{0}] {1}{2}", item.Id, item.DisplayName, stack);
            }
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

    public partial class Npc
    {
        /// <summary>通过物品栏系统查询角色持有的物品卡。</summary>
        public NpcInventoryData InventoryData => NpcMgr.Instance.InventorySystem.GetData(Id);
    }
}
