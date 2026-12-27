using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>查询角色物品并处理库存补堆。</summary>
    public class NpcSystemInventory : NpcSystemBase<NpcInventoryData>
    {
        protected override Dictionary<int, NpcInventoryData> _dataTable { get; set; } = new();

        /// <summary>登记角色的物品栏查询入口。</summary>
        public override void OnEntityBorn(BirthContext context)
            => Register(context.MainNpc, new NpcInventoryData { NpcId = context.MainNpc.Id });

        /// <summary>角色物品栏的时步入口。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }

        // 调用方已确认是本人持有且有余量的消耗品。末份走完整移除，避免在配装里留下空堆。
        internal void ConsumeOne(Npc npc, Card card)
        {
            if (card.GetStack() == 1) npc.RemoveCard(card);
            else card.BaseData.Stack--;
        }

        /// <summary>获得指定数量的普通物品，优先补入闲置库存。返回第一个接收份数的实例。</summary>
        internal Card GainItem(Npc npc, CardDefine define, int count)
        {
            var cardSystem = NpcMgr.Instance.CardSystem;
            var data = cardSystem.GetWorldData(npc);
            var layout = NpcMgr.Instance.BackpackSystem.GetData(npc.Id);
            var template = CardMgr.CreateBaseData(define);

            var filled = new List<(Card Card, int Count)>();
            foreach (var card in npc.InventoryData.GetConsumables())
            {
                if (count == 0) break;
                if (card.DefineId != define.ID || card.DisplayName != define.DisplayName || card.GetStack() >= template.StackMax ||
                    data.Field.Contains(card.Id) || data.Reserve.Contains(card.Id) || data.EquippedFaBao.Contains(card.Id) ||
                    layout.PendingWounds.ContainsKey(card.Id) ||
                    card.IsEquipCard || card.IsGongFaCard || card.IsBehaviorCard || card.ParentCardId != card.Id ||
                    card.Stats.HasInstanceChanges || CardMgr.Instance.GetTraitDefinitions(card.Id).Count != 0 ||
                    !card.GetKeywords().SequenceEqual(define.Keywords) || !card.BaseData.MatchesStackDefinition(template))
                    continue;
                int added = Math.Min(count, template.StackMax - card.GetStack());
                filled.Add((card, added));
                count -= added;
            }

            var created = new List<Card>();
            try
            {
                while (count > 0)
                {
                    // 无法分堆的配置保留本次获得量，装配时报告原份数与上限。
                    int added = template.StackMax > 0 ? Math.Min(count, template.StackMax) : count;
                    created.Add(CardMgr.Instance.InstantiateFromDefine(define, added));
                    count -= added;
                }
            }
            catch
            {
                foreach (var card in created) CardMgr.Instance.UnregisterCard(card.Id);
                throw;
            }

            foreach (var (card, amount) in filled) card.BaseData.Stack += amount;
            foreach (var card in created) cardSystem.GainCard(data, card);
            return filled.Count > 0 ? filled[0].Card : created[0];
        }
    }
}
