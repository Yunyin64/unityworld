using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>按卡号登记关键词，统一处理主词校验和词表变更。</summary>
    public sealed class CardSystemKeyword : CardSystemBase<CardKeywordData>
    {
        protected override Dictionary<int, CardKeywordData> _dataTable { get; set; } = new();

        /// <summary>编辑器和世界各自使用当前目录，未启动 Lua 时也能校验主词。</summary>
        public static bool TryGetMain(IEnumerable<string>? keywords, Func<string, KeywordDefine?> getKeyword,
            out string main, out string error)
        {
            main = "";
            foreach (var keyword in keywords ?? [])
            {
                if (string.IsNullOrEmpty(keyword) || getKeyword(keyword)?.IsMain != true) continue;
                if (main.Length > 0 && main != keyword)
                {
                    error = $"Main Keyword 冲突：{main}、{keyword}。每张卡必须恰好有一个 Main。";
                    main = "";
                    return false;
                }
                main = keyword;
            }

            error = main.Length > 0 ? "" : "缺少 Main Keyword。每张卡必须恰好有一个 Main。";
            return main.Length > 0;
        }

        /// <summary>按卡牌定义初始化世界卡、临时卡或装配草稿。</summary>
        public CardKeywordData CreateData(CardDefine define)
        {
            var data = new CardKeywordData();
            Assign(data, define.Keywords.ToArray(), CardDefine.RequireMainKeyword(define.ID, define.Keywords));
            return data;
        }

        /// <summary>初始化整张卡的词表。主词校验通过后才替换原有数据。</summary>
        public void Initialize(Card card, IEnumerable<string> keywords)
        {
            var words = keywords.ToArray();
            Assign(card.KeywordData, words, CardDefine.RequireMainKeyword(card.DefineId, words), card is StageCard);
            if (card is not StageCard && ReferenceEquals(CardMgr.Instance?.GetById(card.Id), card))
                CardMgr.Instance.WoundSystem.Sync(card);
        }

        internal bool TryRestore(CardKeywordData data, out string error)
        {
            if (!TryGetMain(data.Keywords, GameDataMgr.Instance.Keywords.Get, out var main, out error)) return false;
            Assign(data, data.Keywords.ToArray(), main);
            return true;
        }

        private static void Assign(CardKeywordData data, string[] keywords, string main, bool inStage = false)
        {
            // 世界和装配按定义校验，局内按本场实际注册的 Lua 行为判断。
            var contest = inStage
                ? keywords.Any(KeywordMgr.Instance.StartsContest)
                : keywords.Any(id => GameDataMgr.Instance.Keywords.Get(id)?.StartsContest == true);
            data.Keywords = Array.AsReadOnly(keywords);
            data.MainKeyword = main;
            data.StartsContest = contest;
        }

        // 入场时可能已有 Mod 覆盖了关键词行为，按本场实际生效的注册表更新。
        internal void RefreshContest(Card card)
            => card.KeywordData.StartsContest = card.GetKeywords().Any(KeywordMgr.Instance.StartsContest);

        /// <summary>追加附加词。重复添加已存在的词不改变派发顺序。</summary>
        public void AddKeyword(Card card, string keyword)
        {
            if (card.HasKeyword(keyword)) return;
            Initialize(card, card.GetKeywords().Append(keyword));
        }

        /// <summary>移除附加词，保留决定本卡生命周期的主词。</summary>
        public bool RemoveKeyword(Card card, string keyword)
        {
            if (card.MainKeyword == keyword || !card.HasKeyword(keyword)) return false;
            Assign(card.KeywordData, [.. card.GetKeywords().Where(word => word != keyword)], card.MainKeyword, card is StageCard);
            if (keyword == "Wound" && card is not StageCard && ReferenceEquals(CardMgr.Instance?.GetById(card.Id), card))
                CardMgr.Instance.WoundSystem.Unregister(card.Id);
            return true;
        }

        /// <summary>关键词只在词表变更时更新。</summary>
        public override void OnTick(Card card, float deltaTime) { }
    }

    public partial class Card
    {
        /// <summary>为本卡追加一个关键词。</summary>
        public void AddKeyword(string keyword) => CardMgr.Instance.KeywordSystem.AddKeyword(this, keyword);

        /// <summary>移除本卡的附加词，主词或不存在的词返回 false。</summary>
        public bool RemoveKeyword(string keyword) => CardMgr.Instance.KeywordSystem.RemoveKeyword(this, keyword);
    }
}
