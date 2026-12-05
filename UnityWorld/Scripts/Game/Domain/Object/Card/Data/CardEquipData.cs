using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Card 侧装备附属数据：提供便捷方法壳子，实际数据问 EquipMgr。
    /// </summary>
    public class CardEquipData : IDomainDataBase
    {
        /// <summary>所属 Card 的 Id（创建时传入）</summary>
        public int CardId { get; set; }

        // ── 便捷查询 ────────────────────────────────────────

        /// <summary>从 EquipMgr 获取装备实例</summary>
        public Equip GetEquip()
            => EquipMgr.Instance?.GetById(CardId);

        // ── IDomainDataBase ─────────────────────────────────

        /// <summary>浅复制卡与装备的关联数据</summary>
        public IDomainDataBase Clone()
        {
            return (CardEquipData)MemberwiseClone();
        }

        /// <summary>记录卡牌编号和关联装备信息</summary>
        public void Log()
        {
            var eq = GetEquip();
            LogMgr.Instance.Dbg("┌── CardEquipData ───────────────────────────");
            LogMgr.Instance.Dbg("│  CardId:    {0}", CardId);
            LogMgr.Instance.Dbg("│  Equip:     {0}", eq?.ToString() ?? "null");
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

    public partial class Card
    {

        /// <summary>装备附属数据（通过 CardMgr.EquipSystem 访问）</summary>
        protected CardEquipData EquipData => CardMgr.Instance.EquipSystem.GetData(Id);
        /// <summary>读取该卡自身的装备实例。</summary>
        public virtual Equip GetEquip() => EquipData.GetEquip();
        /// <summary>是否为装备卡</summary>
        public bool IsEquipCard => EquipMgr.Instance?.GetById(Id) != null;

        /// <summary>是否带有法宝关键词。</summary>
        public bool IsFaBao => HasKeyword("FaBao");

        /// <summary>是否带有招式关键词。</summary>
        public bool IsZhaoShi => HasKeyword("ZhaoShi");

        /// <summary>
        /// 读取装备数据（招式卡用 ParentCardId，装备卡读自身）。
        /// 返回 ContextBase 包含 Attack/Defend/Speed/Amount/DisplayName/Element。
        /// 查不到装备时返回空 ContextBase。
        /// </summary>
        public ContextBase GetEquipData()
        {
            var ctx = new ContextBase();
            // 招式必须读绑定装备，独立装备卡读自身。
            var equipmentCard = IsZhaoShi
                ? FindEquipmentCard(ParentCardId)
                : this;
            if (equipmentCard == null || ReadBoundEquipment(equipmentCard) is not { } equip) return ctx;
            ctx.Set("Attack", equip.Attack);
            ctx.Set("Defend", equip.Defend);
            ctx.Set("Speed", equip.Speed);
            ctx.Set("Amount", equip.Amount);
            ctx.Set("DisplayName", equip.DisplayName);
            ctx.Set("Element", equipmentCard.GetElementType().ToString());
            return ctx;
        }

        /// <summary>按编号查找世界装备卡</summary>
        protected virtual Card FindEquipmentCard(int id) => CardMgr.Instance?.GetById(id);

        /// <summary>读取指定父卡实际关联的装备</summary>
        protected virtual Equip ReadBoundEquipment(Card equipmentCard) => equipmentCard.GetEquip();
    }
}
