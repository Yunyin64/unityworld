using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public class APIDomainFunc
    {
        /// <summary>卡牌范围名对应的取目标函数</summary>
        private Dictionary<string, Func<APIContext, List<StageCard>>> _cardFuncs = new();
        /// <summary>角色范围名对应的取目标函数</summary>
        private Dictionary<string, Func<APIContext, List<StageNpc>>> _npcFuncs = new();

        /// <summary>注册内置角色和卡牌取目标规则</summary>
        public APIDomainFunc()
        {
            // Card（按优先级排序：自身 → 己方 → 对方）
            _cardFuncs["Self"] = GetSelfCard;
            _cardFuncs["Random"] = GetRandomCard;
            _cardFuncs["Other"] = GetOtherCard;
            _cardFuncs["All"] = GetAllCard;
            _cardFuncs["TargetAll"] = GetTargetAllCard;
            _cardFuncs["TargetRandom"] = GetTargetRandomCard;
            foreach (var side in StageBackpack.FixedDirections)
            {
                var name = side.ToString();
                _cardFuncs[name] = ctx => GetDirectionalCards(ctx.SourceCard, name, "Any");
            }
            _cardFuncs["Adjacent"] = ctx => GetDirectionalCards(ctx.SourceCard, "Adjacent", "Any");
            _cardFuncs["Selected"] = ctx => ctx.CardTargets.Where(card => card.Owner != null &&
                ReferenceEquals(card.Scene, ctx.Scene) && card.Owner.Backpack.Placements.ContainsKey(card.Id)).Distinct().ToList();

            // Npc
            _npcFuncs["Self"] = GetSelfNpc;
            _npcFuncs["Target"] = GetTargetNpc;
            _npcFuncs["Selected"] = ctx => ctx.NpcTargets.Distinct().ToList();
        }

        // ── Card ──────────────────────────────────────────
        /// <summary>按来源卡的方位、关键词及目标的实际占格数查找共边卡。</summary>
        internal static List<StageCard> GetDirectionalCards(StageCard source, string direction, string keyword, string size = "Any")
        {
            var owner = source?.Owner;
            if (owner == null || !owner.Backpack.Placements.TryGetValue(source.Id, out var reference)) return new();
            return owner.GetField().Where(card => card != source && (keyword == "Any" || card.GetKeywords().Contains(keyword)))
                .Where(card =>
                {
                    var cells = owner.Backpack.GetCardCells(card.Id);
                    return MatchesSize(cells.Count) && owner.Backpack.HasSharedEdge(reference, cells, direction);
                })
                .OrderBy(card => owner.Backpack.GetCardPosition(card.Id)?.Y)
                .ThenBy(card => owner.Backpack.GetCardPosition(card.Id)?.X).ThenBy(card => card.Id).ToList();

            bool MatchesSize(int count) => size switch
            {
                "Any" => true,
                "1" => count == 1,
                "2" => count == 2,
                "3" => count == 3,
                ">1" => count > 1,
                ">2" => count > 2,
                ">3" => count > 3,
                "<3" => count < 3,
                _ => false
            };
        }


        /// <summary>取上下文中的来源卡</summary>
        private List<StageCard> GetSelfCard(APIContext ctx)
        {
            if (ctx.SourceCard == null) return new();
            return new() { ctx.SourceCard };
        }

        /// <summary>从施术者场上随机取一张卡</summary>
        private List<StageCard> GetRandomCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var cards = caster.GetField().OrderBy(c => c.Id).ToList();
            if (cards.Count == 0) return new();
            var idx = caster.Scene.Soul.Random(0, cards.Count);
            return new() { cards[idx] };
        }

        /// <summary>取施术者场上除来源卡以外的卡</summary>
        private List<StageCard> GetOtherCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var source = ctx.SourceCard;
            return caster.GetField().Where(c => c != source).ToList();
        }

        /// <summary>取施术者场上的全部卡</summary>
        private List<StageCard> GetAllCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            return caster.GetField();
        }

        /// <summary>取对手场上的全部卡</summary>
        private List<StageCard> GetTargetAllCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var target = caster.GetTarget();
            if (target == null) return new();
            return target.GetField();
        }

        /// <summary>从对手场上随机取一张卡</summary>
        private List<StageCard> GetTargetRandomCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var target = caster.GetTarget();
            if (target == null) return new();
            var cards = target.GetField();
            if (cards.Count == 0) return new();
            var idx = caster.Scene.Soul.Random(0, cards.Count);
            return new() { cards[idx] };
        }

        // ── Npc ──────────────────────────────────────────

        /// <summary>取上下文中的施术者</summary>
        private List<StageNpc> GetSelfNpc(APIContext ctx)
        {
            if (ctx.Caster == null) return new();
            return new() { ctx.Caster };
        }

        /// <summary>取施术者当前的对手</summary>
        private List<StageNpc> GetTargetNpc(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var target = caster.GetTarget();
            if (target == null) return new();
            return new() { target };
        }

        // ── 分发 ──────────────────────────────────────────

        /// <summary>按已注册的范围名选卡</summary>
        public List<StageCard> GetTargetCard(string key, APIContext ctx)
        {
            if (_cardFuncs.TryGetValue(key, out var func))
                return func(ctx);
            LogMgr.Instance.Warn("[APIDomainFunc] 未注册的 Card Domain: '{0}'", key);
            return new();
        }

        /// <summary>按已注册的范围名选角色</summary>
        public List<StageNpc> GetTargetNpc(string key, APIContext ctx)
        {
            if (_npcFuncs.TryGetValue(key, out var func))
                return func(ctx);
            LogMgr.Instance.Warn("[APIDomainFunc] 未注册的 Npc Domain: '{0}'", key);
            return new();
        }
    }
}
