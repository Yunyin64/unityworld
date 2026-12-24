using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>管理角色持有、遗传和特质提供的世界侧贡献。</summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>同一 NPC 对同一 <see cref="TraitId"/> 最多持有一个实例。重复授予保留原实例和剩余期限。以后若支持叠层，层数应记在该实例上。</description></item>
    /// <item><description><see cref="AddTrait"/> 成功时立即写入属性修正，<see cref="RemoveTrait"/> 按该特质的来源撤销修正。</description></item>
    /// <item><description>未来接入读档时，先恢复角色的持有特质和附带卡关联，再调用 <see cref="ReapplyAll"/> 按当前定义重建贡献。当前读档流程尚未调用。</description></item>
    /// </list>
    /// </remarks>
    public partial class NpcSystemTrait : NpcSystemBase<NpcTraitData>
    {
        /// <summary>按角色编号存储特质数据。</summary>
        protected override Dictionary<int, NpcTraitData> _dataTable { get; set; } = new();

        private static TraitMgr Traits => TraitMgr.Instance!;
        private static TraitDefine? Find(string id) => Traits.Find(id);

        /// <summary>将 NPC 持有表登记给通用特质管理器。</summary>
        public override void Register(Npc npc, NpcTraitData data)
        {
            Traits.Register(nameof(Npc), npc.Id, npc.Stats, data.Traits);
            base.Register(npc, data);
        }

        /// <summary>释放 NPC 特质及其登记。</summary>
        public override void Unregister(int id)
        {
            TalentMgr.Instance?.Forget(id);
            Traits.Unregister(nameof(Npc), id);
            base.Unregister(id);
        }

        /// <summary>旧秒时步入口。世界周结算统一管理期限。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }

        /// <summary>返回指定持有实例。</summary>
        public Trait? GetTrait(int id, TraitId traitId)
            => Traits.GetTrait(nameof(Npc), id, traitId);

        /// <summary>返回当前持有项的快照。</summary>
        public IReadOnlyCollection<Trait> GetTraits(int id)
            => Traits.GetTraits(nameof(Npc), id);

        /// <summary>按主分类查询当前持有项。</summary>
        public IReadOnlyCollection<Trait> GetTraits(int id, string category)
            => GetTraits(id).Where(item => Same(Find(item.Id)?.Category, category)).ToArray();

        /// <summary>查询角色是否持有指定特质。</summary>
        public bool HasTrait(int id, TraitId traitId) => GetTrait(id, traitId) != null;

        /// <summary>查询任一有效特质是否提供该玩法标记。</summary>
        public bool HasFlag(int id, string flag) => Traits.HasFlag(nameof(Npc), id, flag);

        /// <summary>获取此特质授予 NPC 的卡实例编号。</summary>
        public IReadOnlyList<int> GetGrantedCardIds(int id, TraitId traitId)
            => GetData(id).GrantedCards.TryGetValue(traitId, out var cards) ? cards.AsReadOnly() : [];

        /// <summary>读取亲本传入的特质份数。角色是否实际显现另由持有状态决定。</summary>
        public int GetInheritedCopies(int id, TraitId traitId)
            => _dataTable.TryGetValue(id, out var data) ? data.InheritedCopies.GetValueOrDefault(traitId) : 0;

        /// <summary>授予特质。重复授予时保留已有实例。</summary>
        public bool AddTrait(Npc npc, TraitId traitId) => AddTrait(npc, traitId, false);

        // 只有正式招募的出生上下文可以带入本人的额外份额。脚本和模板始终走常规库存。
        private bool AddTrait(Npc npc, TraitId traitId, bool isEraBonus)
        {
            var define = Find(traitId);
            if (define != null && !ValidateCards(define)) return false;
            // 出生、剧情和模板都走此入口，禁止从名册之外复制已被占满的禀赋。
            if (!isEraBonus && define != null && TalentMgr.Instance?.CanGrant(define) == false) return false;
            if (!Traits.AddTrait(nameof(Npc), npc.Id, traitId)) return false;
            if (isEraBonus) GetTrait(npc.Id, traitId)!.IsEraBonus = true;
            if (define!.Cards.Count > 0)
            {
                var cards = new List<int>();
                GetData(npc.Id).GrantedCards.Add(traitId, cards);
                try
                {
                    foreach (var id in define.Cards) cards.Add(GrantCard(npc, id).Id);
                }
                catch
                {
                    // 授卡中断时撤回已登记的特质、属性修正和前面发出的卡。
                    RemoveTrait(npc, traitId);
                    throw;
                }
            }
            return true;
        }

        // 试战和模板装配也有临时持有表，只有登记入世的角色计入天道库存。
        internal int CountHeld(TraitId id, bool? isEraBonus = null) => NpcMgr.Instance.GetAll().Count(npc =>
            GetTrait(npc.Id, id) is { } held && (isEraBonus == null || held.IsEraBonus == isEraBonus));

        /// <summary>撤销特质提供的实例和数值。</summary>
        public bool RemoveTrait(Npc npc, TraitId traitId)
        {
            if (!Traits.RemoveTrait(nameof(Npc), npc.Id, traitId)) return false;
            // 回收装备卡会同步道途，先撤销持有以免同一特质被重复回收。
            if (GetData(npc.Id).GrantedCards.Remove(traitId, out var cards))
                foreach (int cardId in cards) RevokeCard(npc, cardId);
            return true;
        }

        /// <summary>从已有持有实例重建数值和缺失卡，保留已装配的有效实例。</summary>
        public void ReapplyAll(Npc npc)
        {
            var granted = GetData(npc.Id).GrantedCards;
            foreach (var trait in GetTraits(npc.Id))
            {
                var define = Find(trait.Id);
                if (define == null || !Traits.Validate(nameof(Npc), npc.Stats, define) || !ValidateCards(define)) continue;
                var remaining = granted.GetValueOrDefault(trait.Id)?.ToList() ?? [];
                var linked = new List<int>();
                foreach (string cardId in define.Cards)
                {
                    var existing = npc.GetAllCards().FirstOrDefault(card =>
                        remaining.Contains(card.Id) && Same(card.DefineId, cardId));
                    if (existing != null) remaining.Remove(existing.Id);
                    linked.Add(existing?.Id ?? GrantCard(npc, cardId).Id);
                }
                foreach (int removed in remaining) RevokeCard(npc, removed);
                if (linked.Count == 0) granted.Remove(trait.Id);
                else granted[trait.Id] = linked;
            }
            Traits.ReapplyAll(nameof(Npc), npc.Id);
        }

        internal IEnumerable<TraitDefine> ActiveDefinitions(int id) =>
            Traits.GetDefinitions(nameof(Npc), id);

        internal IEnumerable<TraitDefine> ActiveDefinitions(NpcTraitData data) =>
            data.Traits.Keys.Select(key => Find(key)).OfType<TraitDefine>();

        private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        private static bool ValidateCards(TraitDefine define)
        {
            if (define.Cards.All(id => CardDefineMgr.Instance.Get(id) != null)) return true;
            LogMgr.Instance.Warn("Trait {0} 的 Cards 配置无效。", define.ID);
            return false;
        }

        private static Card GrantCard(Npc npc, string defineId)
        {
            var cultivation = CultivationDefineMgr.Instance?.Get(defineId);
            var card = npc.GainCard(defineId);
            if (cultivation == null) return card;
            try
            {
                npc.AddGongFa(GongFaMgr.Instance.InstantiateFromDefine(card.Id, cultivation));
                return card;
            }
            catch
            {
                RevokeCard(npc, card.Id);
                throw;
            }
        }

        private static void RevokeCard(Npc npc, int cardId) => NpcMgr.Instance.CardSystem.RemoveCard(npc, cardId);
    }

    public partial class Npc
    {
        /// <summary>查询角色是否持有特质。</summary>
        public bool HasTrait(TraitId id) => NpcMgr.Instance?.TraitSystem.HasTrait(Id, id) ?? false;

        /// <summary>查询有效特质提供的玩法标记。</summary>
        public bool HasTraitFlag(string flag) => NpcMgr.Instance?.TraitSystem.HasFlag(Id, flag) ?? false;
    }
}
