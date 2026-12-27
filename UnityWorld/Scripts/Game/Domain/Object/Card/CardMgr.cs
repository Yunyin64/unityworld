using System.Collections;
using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Tag;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Card 管理器
    /// 负责持有运行时生成的所有 Card 实例，提供从 Define 实例化的入口，
    /// 以及卡组组合和动态生成功能
    /// </summary>
    public class CardMgr : DomainMgrBase<Card>,ISoulBase
    {
        /// <summary>当前卡牌管理器</summary>
        public static CardMgr Instance { get; private set; }

        // ── 子系统 ────────────────────────────────────────
        /// <summary>通用卡牌数据系统</summary>
        public CardSystemData DataSystem { get; } = new();
        /// <summary>卡牌关键词系统。</summary>
        public CardSystemKeyword KeywordSystem { get; } = new();
        /// <summary>由正式卡的伤势关键词重建的附属数据。</summary>
        [SaveTable(SaveTableMode.Derived)]
        public CardSystemWound WoundSystem { get; } = new();
        /// <summary>功法卡附属数据系统</summary>
        public CardSystemGongFa GongFaSystem { get; } = new();
        /// <summary>装备卡附属数据系统</summary>
        public CardSystemEquip EquipSystem { get; } = new();
        /// <summary>物品卡附属数据系统</summary>
        public CardSystemItem ItemSystem { get; } = new();

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul { get; set; }      
        /// <summary>管理器持有的随机源</summary>
        private readonly Rng _rng = new();

        /// <summary>卡牌数据的 JSON 序列化选项</summary>
        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>按种子初始化实体数据并登记管理器</summary>
        public CardMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        // ── 从 Define 实例化 ──────────────────────────────────
        /// <summary>按定义创建并注册世界卡实例。</summary>
        public Card InstantiateFromDefine(CardDefine cardDefine, int? stack = null)
            => RegisterCard(cardDefine.ID, cardDefine.DisplayName, CreateBaseData(cardDefine),
                KeywordSystem.CreateData(cardDefine), stack);

        /// <summary>从已校验的物品堆复制一张独立卡，沿用来源卡的配卡数据。</summary>
        internal Card CreateSplit(Card source, int stack)
            => RegisterCard(source.DefineId, source.DisplayName, source.BaseData.Clone(), source.KeywordData.Clone(), stack);

        private Card RegisterCard(string defineId, string name, CardBaseData data, CardKeywordData keywordData, int? stack)
        {
            var keywords = keywordData.Keywords;
            if (keywords.Contains("Temp"))
                throw new InvalidOperationException($"临时卡 {defineId} 只能在战斗中生成。");
            var isItem = keywords.Contains("Item");
            var isConsume = keywords.Contains("Consume");
            if (stack == null && isItem && isConsume) stack = 1;
            if (stack.HasValue) data.Stack = stack.Value;
            // 物品定义校验通过后再分配编号和注册运行数据。
            var itemDefine = isItem
                ? ItemDefineMgr.Instance.Get(defineId) ?? throw new InvalidOperationException($"物品「{name}」({defineId}) 缺少同 ID 的 ItemDefine。")
                : null;
            var cardid = Soul.NewId();
            var card = new Card
            {
                Id = cardid,
                DefineId = defineId,
                DisplayName = name,
                ParentCardId = cardid,
                Stats = StatMgr.Instance.CreateBlock(cardid, typeof(Card)),
            };
            DataSystem.Register(card, data);
            KeywordSystem.Register(card, keywordData);
            WoundSystem.Sync(card);
            GongFaSystem.Register(card, new CardGongFaData { CardId = card.Id });
            EquipSystem.Register(card, new CardEquipData { CardId = card.Id });
            ItemSystem.Register(card, new CardItemData { CardId = card.Id });
            TraitMgr.Instance!.Register(nameof(Card), card.Id, card.Stats, []);

            try
            {
                if (itemDefine != null)
                    ItemMgr.Instance.InstantiateFromDefine(card.Id, itemDefine);
                // 只在世界卡首次登记时创建行为。装配草稿和 StageCard 副本不重复绑定。
                if (card.IsBehavior)
                    BehaviorMgr.Instance.BindCard(card);
                Add(card.Id, card);
                return card;
            }
            catch
            {
                UnregisterCard(card.Id);
                throw;
            }
        }

        /// <summary>把配置转换为独立的卡牌基础数据。</summary>
        internal static CardBaseData CreateBaseData(CardDefine cardDefine)
        {
            return new CardBaseData
            {
                SizeShape = cardDefine.SizeShape,
                Shape = cardDefine.GetShape(out var expansionCells),
                ExpansionCells = expansionCells,
                AmountMax = cardDefine.AmountMax,
                StackMax = cardDefine.StackMax,
                Stack = cardDefine.Keywords.Contains("Consume") ? cardDefine.StackMax : 0,
                ManaCost = ElementType.ToDic(cardDefine.ManaCost),
                Tags = [.. cardDefine.Tags],
            };
        }

        /// <summary>注销指定卡实例的所有注册项与属性块。</summary>
        public void UnregisterCard(int cardId)
        {
            TraitMgr.Instance!.Unregister(nameof(Card), cardId);
            WoundSystem.Unregister(cardId);
            KeywordSystem.Unregister(cardId);
            DataSystem.Unregister(cardId); GongFaSystem.Unregister(cardId);
            EquipSystem.Unregister(cardId); ItemSystem.Unregister(cardId);
            GongFaMgr.Instance?.Remove(cardId); EquipMgr.Instance?.Remove(cardId); ItemMgr.Instance?.Remove(cardId);
            BehaviorCardMgr.Instance?.Remove(cardId);
            StatMgr.Instance.RemoveBlock(cardId, typeof(Card));
            Remove(cardId);
        }

        /// <summary>给已登记的世界卡牌授予特质。</summary>
        public bool AddTrait(int cardId, TraitId traitId) => TraitMgr.Instance!.AddTrait(nameof(Card), cardId, traitId);

        /// <summary>移除世界卡牌的特质并撤销属性贡献。</summary>
        public bool RemoveTrait(int cardId, TraitId traitId) => TraitMgr.Instance!.RemoveTrait(nameof(Card), cardId, traitId);

        /// <summary>读取世界卡牌持有的定义，供展示和玩法读取。</summary>
        public IReadOnlyList<TraitDefine> GetTraitDefinitions(int cardId) => TraitMgr.Instance!.GetDefinitions(nameof(Card), cardId);

        /// <summary>
        /// 从 CardDefine 实例化一张 Card，加入管理并返回。
        /// 找不到 CardDefine 时记录错误并返回 null。
        /// </summary>
        public Card InstantiateFromDefine(string cardDefineId)
        {
            var cardDefine = CardDefineMgr.Instance?.Get(cardDefineId);
            if (cardDefine == null)
            {
                LogMgr.Instance.Err("[CardMgr] 找不到 CardDefine：{0}", cardDefineId);
                return null;
            }
            return InstantiateFromDefine(cardDefine);
        }


        // ── 卡组组合（原 CardSystemDeck）────────────────────────

        /// <summary>保留按主题组合卡组的入口，当前返回空列表</summary>
        /// <param name="themeTags">卡组主题 TagBag（重复表示浓度）</param>
        /// <param name="matchType">匹配类型</param>
        /// <param name="matchDegree">匹配度</param>
        /// <param name="deckSize">卡组张数</param>
        public List<Card> BuildDeck(
            List<string> themeTags,
            TagMatchType matchType,
            float matchDegree,
            int deckSize)
        {
            // TODO: 实现 Deck 组合逻辑
            // 复用 TagMgr.Match，输入已有 Card 的 TagBag
            return [];
        }

        // ── 生命周期 ──────────────────────────────────────────

        /// <summary>保留管理器初始化入口</summary>
        public override void Init() { }

        /// <summary>保留世界启动回调</summary>
        public override void Begin() { }

        /// <summary>保留时步回调</summary>
        public override void Tick(float deltaTime) { }

        /// <summary>保留帧更新回调</summary>
        public override void Update() { }

        /// <summary>保留渲染回调</summary>
        public override void Render(float dt) { }

        /// <summary>释放当前卡牌管理器实例</summary>
        public override void End()
        {
            WoundSystem.Clear();
            Instance = null;
        }

        /// <summary>实例身份与各系统表使用相同的正式卡号，保留同一模板的不同实例。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.Write(nameof(CardMgr), nameof(Soul), Soul);
            var ids = SaveMgr.FormalCardIds(this);
            SaveMgr.Write(nameof(CardMgr), "Stats", ids.ToDictionary(id => id, id => GetById(id).Stats.SaveEntries()));
            SaveMgr.Write(nameof(CardMgr), "Traits", ids.ToDictionary(id => id,
                id => TraitMgr.Instance.GetTraits(nameof(Card), id).ToDictionary(trait => trait.Id)));
            SaveMgr.Write(nameof(CardMgr), SaveMgr.CardRecords, ids.ToDictionary(id => id, id =>
            {
                var card = GetById(id);
                return new SaveModel.CardRecord { DefineId = card.DefineId, ParentCardId = card.ParentCardId };
            }));
            SaveMgr.WriteAllTables(this);
            yield break;
        }

        /// <summary>按原号接入卡和系统记录，物品、功法、装备和行为实例各由自己的管理器恢复。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(CardMgr), nameof(Soul));
            var records = SaveMgr.ReadCards(this);
            var ids = records.Keys.ToHashSet();
            var stats = SaveMgr.ReadStats(nameof(CardMgr), ids);
            var traits = SaveMgr.ReadTable<Dictionary<TraitId, Trait>>(nameof(CardMgr), "Traits", ids);
            foreach (var (id, row) in records)
            {
                var card = new Card
                {
                    Id = id, DefineId = row.DefineId, ParentCardId = row.ParentCardId,
                    DisplayName = CardDefineMgr.Instance.Get(row.DefineId).DisplayName,
                    Stats = StatMgr.Instance.CreateBlock(id, typeof(Card))
                };
                card.Stats.RestoreEntries(stats[id]);
                DataSystem.Register(card, DataSystem.PendingData[id]);
                KeywordSystem.Register(card, KeywordSystem.PendingData[id]);
                WoundSystem.Sync(card);
                GongFaSystem.Register(card, GongFaSystem.PendingData[id]);
                EquipSystem.Register(card, EquipSystem.PendingData[id]);
                ItemSystem.Register(card, ItemSystem.PendingData[id]);
                SaveMgr.ValidateTraits(nameof(Card), id, card.Stats, traits[id]);
                TraitMgr.Instance.Register(nameof(Card), id, card.Stats, traits[id]);
                TraitMgr.Instance.ReapplyAll(nameof(Card), id);
                Add(id, card);
            }
            yield break;
        }

        /// <summary>各管理器都已装配后核对物品、行为和招式的真实绑定。</summary>
        public override void AfterLoad() => SaveMgr.ValidateAttachments(this);

        /// <summary>日志输出（输出Name、Desc、存的数据信息的数量与概括）</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("[CardMgr] Card管理器 | Cards={0}", _allEntities.Count);
        }
    }

}
