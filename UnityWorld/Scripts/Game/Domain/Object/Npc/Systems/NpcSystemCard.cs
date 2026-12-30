using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC卡牌/能力系统
    /// </summary>
    public class NpcSystemCard : NpcSystemBase<NpcCardData>
    {
        /// <summary>按角色编号保存的持卡数据</summary>
        protected override Dictionary<int, NpcCardData> _dataTable { get; set ; } = new();

        private string[] initialCardIds = [];

        /// <summary>加载所有角色出生时获得的普通卡定义，保留配置顺序和重复条目。</summary>
        internal void LoadInitialCardIds(JsonElement settings) =>
            initialCardIds = settings.EnumerateArray().Select(entry => entry.GetString()!).ToArray();

        /// <summary>提交持卡或整套装配，补齐模板候选中尚未登记持有者的行为实例。</summary>
        public override void Register(Npc npc, NpcCardData data)
        {
            data.NpcId = npc.Id;
            foreach (var card in data.AllCards) card.GetBehaviorCard()?.Attach(npc.Id);
            _dataTable.TryGetValue(npc.Id, out var previous);
            GongFaMgr.Instance.Stats.SyncField(npc.Stats, previous?.Field ?? [], data.Field);
            base.Register(npc, data);
        }

        /// <summary>
        /// NPC 诞生时注册持卡数据，依次发放全局初始卡和自身来源指定的卡牌。
        /// </summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            var cardData = new NpcCardData();
            Register(npc, cardData);

            foreach (var id in initialCardIds) npc.GainCard(id);
            if (context.AssemblySource == NpcAssemblySource.Template) return;

            foreach (var id in context.Get<string[]>("InitialCardIds") ?? []) npc.GainCard(id);
            foreach (var entry in context.Get<List<InitEquipEntry>>("InitEquip") ?? [])
                npc.GainEquip(entry.CardID, entry.EquipID);
        }

        /// <summary>从定义创建卡牌并记入角色的持卡数据</summary>
        public Card GainCard(NpcCardData data, string cardDefineId) =>
            GainCard(data, CardMgr.Instance.InstantiateFromDefine(CardDefineMgr.Instance.Get(cardDefineId)));

        /// <summary>登记一张现有的卡及其实例编号</summary>
        public Card GainCard(NpcCardData data, Card card)
        {
            if (data.NpcId is int npcId) card.GetBehaviorCard()?.Attach(npcId);
            data.AllCardIds.Add(card.Id);
            data.AllCards.Add(card);
            return card;
        }

        /// <summary>验证形状、资源总数；被动卡也必须占用正数格子。</summary>
        public static (bool Success, List<string> Issues) ValidateCard(Card card)
        {
            var data = card.BaseData;
            // 卡自身的形状、资源和关键词约束统一由卡牌系统维护。
            var issues = new List<string>();
            var mana = data.ManaCost.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value);
            foreach (var key in mana.Keys)
                if (!ElementType.IsKnownCostKey(key))
                    issues.Add($"费用键 {key} 未注册。");
            foreach (var keyword in card.GetKeywords())
                if (string.IsNullOrWhiteSpace(keyword) || GameDataMgr.Instance.Keywords.Get(keyword) == null)
                    issues.Add($"关键词 {keyword} 未注册。");
            if (card.IsAmount && data.AmountMax <= 0)
                issues.Add("弹药上限必须为正数。");
            if (card.IsConsume && (card.GetStack() <= 0 || card.GetStack() > card.GetStackMax()))
                issues.Add($"消耗卡剩余 {card.GetStack()}/{card.GetStackMax()}，不能加入备战。");

            var shape = data.Shape;
            if (!ShapeDefine.HasValidBody(shape))
                issues.Add($"形状 {data.SizeShape} 必须有本体格，且无重复。");
            else if (!ShapeDefine.HasValidExpansion(shape, data.ExpansionCells))
                issues.Add($"形状 {data.SizeShape} 的扩展格缺失、重复或与本体重叠。");
            var main = card.MainKeyword;
            if (main != "Passive" && (mana.Count == 0 || mana.Values.Any(n => n <= 0)))
                issues.Add("付费卡至少需要一份灵元，且各项需求须为正数。");
            if (card.IsZhaoShi && main != "Active" && !(card.StartsContest && GameDataMgr.Instance.Keywords.Get(main).UsesEventTrigger))
                issues.Add("招式需要主动主词或能提交拼点的响应牌。");
            if (issues.Count == 0) return (true, []);
            return (false, [$"卡 {card.DefineId}/{card.Id}：" + string.Join("；", issues)]);
        }

        internal static bool CanSelect(Card card) =>
            !card.IsConsume || card.GetStack() > 0 && card.GetStack() <= card.GetStackMax();

        /// <summary>取得可修改的世界卡数据，战斗子类不能经由此入口修改世界。</summary>
        internal NpcCardData GetWorldData(Npc npc)
        {
            npc.EnsureWorldCardOperation();
            return GetData(npc.Id);
        }

        /// <summary>移除指定持卡及其专属招式。只有失去当前主功法才撤销道途。</summary>
        public void RemoveCard(Npc npc, int cardId)
        {
            var data = GetWorldData(npc);
            var card = data.AllCards.SingleOrDefault(held => held.Id == cardId);
            if (card == null) return;

            var manager = NpcMgr.Instance;
            bool lostMain = data.MainGongFaCardId == cardId;
            // 卸装时保留的招式仍属于这件装备，失去装备时一并注销。
            var removed = data.AllCards.Where(c => c.ParentCardId == cardId && c.IsZhaoShi)
                .Select(c => c.Id).ToHashSet();
            removed.Add(cardId);
            data = manager.BackpackSystem.DetachLostCards(npc, data, card, removed);
            data.AllCardIds.RemoveAll(removed.Contains);
            data.AllCards.RemoveAll(c => removed.Contains(c.Id));
            npc.GongFaData.AllSlotCardIds.RemoveAll(removed.Contains);
            npc.GongFaData.ActiveSlotCardIds.RemoveAll(removed.Contains);
            npc.PracticeData.NowGongFaCardIds.RemoveAll(removed.Contains);
            foreach (int id in removed) CardMgr.Instance.UnregisterCard(id);

            if (lostMain) manager.CultivationSystem.SyncPracticePath(npc, PracticePath.None);
        }

        /// <summary>更新上场标记；已选主功法时要求背包已有卡位。</summary>
        public (bool Success, List<string> Issues) AssignToField(Npc npc, int cardId)
        {
            var data = GetWorldData(npc);
            var card = data.AllCards.SingleOrDefault(held => held.Id == cardId);
            if (card == null) return (false, [$"未持有卡 {cardId}。"]);
            if (!CanSelect(card)) return (false, [$"消耗卡 {card.DefineId}/{card.Id} 剩余 {card.GetStack()}/{card.GetStackMax()}，不能上场。"]);
            if (data.MainGongFaCardId != null && (data.Reserve.Contains(cardId) ||
                NpcMgr.Instance.BackpackSystem.GetData(npc.Id).GetPosition(cardId) == null))
                return (false, ["背包卡请通过 PlaceBackpackCard 显式指定位置。"]);
            data.Reserve.Remove(cardId);
            if (!data.Field.Contains(cardId))
            {
                data.Field.Add(cardId);
                if (GongFaMgr.Instance.Stats.GetData(cardId) is { } learned)
                    GongFaSystemStat.Equip(npc.Stats, learned);
            }
            return (true, []);
        }

        /// <summary>将持有卡标记为候补，并通知背包卸下其位置。</summary>
        public (bool Success, List<string> Issues) AssignToReserve(Npc npc, int cardId)
        {
            var data = GetWorldData(npc);
            var card = data.AllCards.SingleOrDefault(held => held.Id == cardId);
            if (card == null) return (false, [$"未持有卡 {cardId}。"]);
            if (card.IsGongFaCard) return (false, ["功法不能放入备战区。"]);
            if (!CanSelect(card)) return (false, [$"消耗卡 {card.DefineId}/{card.Id} 剩余 {card.GetStack()}/{card.GetStackMax()}，不能加入备战。"]);
            // 收回失败时不能让同一张牌同时留在场上和候补中。
            var result = NpcMgr.Instance.BackpackSystem.RemovePlacement(npc, cardId);
            if (!result.Success) return result;
            GetWorldData(npc).Reserve.Add(cardId);
            return result;
        }

        /// <summary>清除上场和候补标记，同时卸下位置，持有关系不变。</summary>
        public (bool Success, List<string> Issues) UnassignCard(Npc npc, int cardId) =>
            NpcMgr.Instance.BackpackSystem.RemovePlacement(npc, cardId);

        /// <summary>按 Field 标记统计持有卡的总 Size。</summary>
        public int GetFieldSize(NpcCardData data)
        {
            int size = 0;
            foreach (var cardId in data.Field)
            {
                var card = data.AllCards.Find(c => c.Id == cardId);
                if (card != null) size += card.GetSize();
            }
            return size;
        }

        /// <summary>汇总角色持有的全部卡牌体量</summary>
        public int GetAllCardSize(NpcCardData data)
        {
            int size = 0;
            foreach (var card in data.AllCards)
            {
                size += card.GetSize(); 
            }
            return size;
        }

        /// <summary>保留角色持卡系统的时步入口</summary>
        public override void OnTick(Npc npc, float deltaTime)
        {
            // TODO: 卡牌系统逻辑
        }

        /// <summary>
        /// 获得法宝并绑定装备实例。招式在装备时发放。
        /// </summary>
        public Card GainEquip(NpcCardData data, string cardDefineId, string equipDefineId)
        {
            var equip = Equip.FromDefine(EquipDefineMgr.Instance.Get(equipDefineId));
            var card = CardMgr.Instance.InstantiateFromDefine(CardDefineMgr.Instance.Get(cardDefineId));
            equip.Id = card.Id;
            try { EquipMgr.Instance.Add(card.Id, equip); }
            catch
            {
                CardMgr.Instance.UnregisterCard(card.Id);
                throw;
            }

            GainCard(data, card);
            return card;
        }

        /// <summary>装备法宝并返回整套招式，复用同一父装备已有的卡实例。</summary>
        public (bool Success, List<string> Issues) EquipFaBao(NpcCardData data, int fabaoCardId, out List<Card> forms)
        {
            forms = [];
            var equip = EquipMgr.Instance.GetById(fabaoCardId);
            if (equip == null || !data.AllCardIds.Contains(fabaoCardId))
                return (false, [$"不能装备未持有或没有装备实例的卡 {fabaoCardId}。"]);
            if (equip.FormList == null)
                return (false, [$"装备 {equip.DefineId}/{equip.Id} 的招式清单无效。"]);

            // 所有招式都合法才创建实例。同名招式按清单顺序逐张复用，不能重复使用同一实例。
            var held = data.AllCards.Where(card => card.Id != fabaoCardId && card.ParentCardId == fabaoCardId &&
                card.IsZhaoShi).ToList();
            var missing = new List<(int Index, CardDefine Define)>();
            foreach (var defineId in equip.FormList)
            {
                if (string.IsNullOrWhiteSpace(defineId))
                    return (false, [$"装备 {equip.DefineId}/{equip.Id} 的招式 ID 不能为空。"]);
                var form = held.Find(card => card.DefineId == defineId);
                if (form != null) held.Remove(form);
                else
                {
                    var define = CardDefineMgr.Instance.Get(defineId);
                    if (define?.Keywords?.Contains("ZhaoShi") != true)
                        return (false, [$"装备 {equip.DefineId}/{equip.Id} 缺少有效招式 {defineId}。"]);
                    missing.Add((forms.Count, define));
                }
                forms.Add(form);
            }

            var created = new List<Card>();
            try
            {
                foreach (var (index, define) in missing)
                {
                    var form = CardMgr.Instance.InstantiateFromDefine(define);
                    created.Add(form);
                    form.ParentCardId = fabaoCardId;
                    forms[index] = form;
                }
            }
            catch
            {
                foreach (var form in created) CardMgr.Instance.UnregisterCard(form.Id);
                throw;
            }
            foreach (var form in created) GainCard(data, form);
            if (!data.EquippedFaBao.Contains(fabaoCardId)) data.EquippedFaBao.Add(fabaoCardId);
            return (true, []);
        }

        /// <summary>
        /// 卸装法宝（移除标记）
        /// </summary>
        public void UnequipFaBao(NpcCardData data, int fabaoCardId)
        {
            data.EquippedFaBao.Remove(fabaoCardId);
        }
    }

    public partial class Npc
    {
        /// <summary>世界卡牌和装配写入口的共同保护，防止局内角色误改世界。</summary>
        internal void EnsureWorldCardOperation()
        {
            if (this is StageNpc)
                throw new InvalidOperationException("局内请操作 StageBackpack/StageCard，不能通过 NPC 入口修改世界持有卡或装配。");
        }

        /// <summary>复制本场所选卡和装备。进入场景前须先校验完整配装。</summary>
        public NpcCardData GetStageCardSnapshot() => GetStageCardSnapshot(card => card.CreateDataSnapshot());

        internal NpcCardData GetStageCardSnapshot(Func<Card, Card> copyCard)
        {
            var snapshot = CardData.CloneSelectedCards(copyCard);
            snapshot.EquippedFaBao = NpcSystemBackpack.ResolveEquipment(BackpackData, CardData);
            return snapshot;
        }
        /// <summary>读取卡数据中的上场标记。</summary>
        public List<int> GetFieldIds() => [.. CardData.Field];
        /// <summary>读取明确选定的候补标记。</summary>
        public List<int> GetReserveIds() => [.. CardData.Reserve];
        /// <summary>获取上场卡的 SP 占用。</summary>
        public int GetFieldSize() => NpcMgr.Instance.CardSystem.GetFieldSize(CardData);
        /// <summary>将卡标记为上场。</summary>
        public (bool Success, List<string> Issues) AssignToField(int cardId) => NpcMgr.Instance.CardSystem.AssignToField(this, cardId);
        /// <summary>将卡标记为候补。</summary>
        public (bool Success, List<string> Issues) AssignToReserve(int cardId) => NpcMgr.Instance.CardSystem.AssignToReserve(this, cardId);
        /// <summary>取消上场和候补选择。</summary>
        public (bool Success, List<string> Issues) UnassignCard(int cardId) => NpcMgr.Instance.CardSystem.UnassignCard(this, cardId);

        /// <summary>从定义创建新卡并加入本角色的持有列表</summary>
        public Card GainCard(string cardDefineId)
        {
            EnsureWorldCardOperation();
            var define = CardDefineMgr.Instance.Get(cardDefineId)
                ?? throw new InvalidOperationException($"找不到卡定义 {cardDefineId}。");
            if (define.Keywords?.Contains("Item") == true && define.Keywords.Contains("Consume"))
                return NpcMgr.Instance.InventorySystem.GainItem(this, define, 1);
            return NpcMgr.Instance.CardSystem.GainCard(CardData, CardMgr.Instance.InstantiateFromDefine(define));
        }

        /// <summary>获得若干份普通物品。已有闲置同种堆优先接收。</summary>
        public Card GainCard(string cardDefineId, int count)
        {
            EnsureWorldCardOperation();
            var define = CardDefineMgr.Instance.Get(cardDefineId)
                ?? throw new InvalidOperationException($"找不到卡定义 {cardDefineId}。");
            if (count <= 0 || define.Keywords?.Contains("Item") != true || !define.Keywords.Contains("Consume"))
                throw new InvalidOperationException($"获得物品 {cardDefineId} 失败：按份获得需要 Item、Consume 和正数份数。");
            return NpcMgr.Instance.InventorySystem.GainItem(this, define, count);
        }
        /// <summary>把现有卡加入本角色的持有列表</summary>
        public void GainCard(Card card)
        {
            EnsureWorldCardOperation();
            if (card?.IsTemp == true) throw new InvalidOperationException($"临时卡 {card.DefineId} 只能在战斗中使用。");
            NpcMgr.Instance.CardSystem.GainCard(CardData, card);
        }
        /// <summary>从本角色移除卡并同步备战数据</summary>
        public void RemoveCard(Card card)
        {
            EnsureWorldCardOperation();
            NpcMgr.Instance.CardSystem.RemoveCard(this, card.Id);
        }
        /// <summary>汇总本角色所有持有卡的体量</summary>
        public int GetAllCardSize() => NpcMgr.Instance.CardSystem.GetAllCardSize(CardData);
        /// <summary>装备法宝并补齐该装备实例的持有招式。</summary>
        public (bool Success, List<string> Issues) EquipFaBao(int fabaoCardId)
        {
            EnsureWorldCardOperation();
            if (BackpackData.Path == PracticePath.None)
                return NpcMgr.Instance.CardSystem.EquipFaBao(CardData, fabaoCardId, out _);
            if (BackpackData.GetPosition(fabaoCardId) is not { } at ||
                !NpcSystemBackpack.ResolveEquipment(BackpackData, CardData).Contains(fabaoCardId))
                return (false, ["法宝必须覆盖装备格才能装备。"]);
            return PlaceBackpackCard(fabaoCardId, at.X, at.Y);
        }

        public (bool Success, List<string> Issues) UnequipFaBao(int fabaoCardId)
        {
            EnsureWorldCardOperation();
            if (BackpackData.Path != PracticePath.None)
                return (false, ["请将法宝移出装备格来卸装。"]);
            NpcMgr.Instance.CardSystem.UnequipFaBao(CardData, fabaoCardId);
            return (true, []);
        }

        /// <summary>获得法宝（Card + Equip），返回 Card 实例</summary>
        public Card GainEquip(string cardDefineId, string equipDefineId)
        {
            EnsureWorldCardOperation();
            return NpcMgr.Instance.CardSystem.GainEquip(CardData, cardDefineId, equipDefineId);
        }

        /// <summary>
        /// 测试用：将所有持有卡牌全部塞入运转池（Field）。
        /// 装备自带招式已在获得或装备时发放。
        /// </summary>
        public (bool Success, List<string> Issues) AssignAllToField()
        {
            EnsureWorldCardOperation();
            if (CardData.MainGongFaCardId != null)
                return (false, ["背包布局必须逐张显式摆放，不能 AssignAllToField。"]);
            foreach (var card in CardData.AllCards)
                if (!NpcSystemCard.CanSelect(card))
                    return (false, [$"消耗卡 {card.DefineId}/{card.Id} 剩余 {card.GetStack()}/{card.GetStackMax()}，不能上场。"]);
            GongFaMgr.Instance.Stats.SyncField(Stats, CardData.Field, CardData.AllCardIds);
            foreach (var cardId in CardData.AllCardIds)
                if (!CardData.Field.Contains(cardId)) CardData.Field.Add(cardId);
            CardData.Reserve.Clear();
            return (true, []);
        }
    }
}
