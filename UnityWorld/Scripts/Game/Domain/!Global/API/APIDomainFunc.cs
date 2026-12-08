using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public class APIDomainFunc
    {
        /// <summary>卡牌范围名对应的取目标函数</summary>
        private Dictionary<string, Func<APIContext, List<CombatCard>>> _cardFuncs = new();
        /// <summary>角色范围名对应的取目标函数</summary>
        private Dictionary<string, Func<APIContext, List<CombatNpc>>> _npcFuncs = new();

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
            _cardFuncs["Up"] = ctx => GetDirectionalCards(ctx.SourceCard, "Up", "Any");
            _cardFuncs["Down"] = ctx => GetDirectionalCards(ctx.SourceCard, "Down", "Any");
            _cardFuncs["Left"] = ctx => GetDirectionalCards(ctx.SourceCard, "Left", "Any");
            _cardFuncs["Right"] = ctx => GetDirectionalCards(ctx.SourceCard, "Right", "Any");
            _cardFuncs["Adjacent"] = ctx => GetDirectionalCards(ctx.SourceCard, "Adjacent", "Any");
            _cardFuncs["Selected"] = ctx => ctx.CardTargets.Where(card => card.Owner != null &&
                ReferenceEquals(card.Scene, ctx.Scene) && card.Owner.Backpack.Placements.ContainsKey(card.Id)).Distinct().ToList();

            // Npc
            _npcFuncs["Self"] = GetSelfNpc;
            _npcFuncs["Target"] = GetTargetNpc;
            _npcFuncs["Selected"] = ctx => ctx.NpcTargets.Distinct().ToList();
        }

        // ── Card ──────────────────────────────────────────
        /// <summary>按来源卡的方位及关键词查找目标卡</summary>
        internal static List<CombatCard> GetDirectionalCards(CombatCard source, string direction, string keyword)
        {
            var owner = source?.Owner;
            if (owner == null || !owner.Backpack.Placements.TryGetValue(source.Id, out var reference)) return new();
            return owner.GetField().Where(card => card != source && (keyword == "Any" || card.GetKeywords().Contains(keyword)))
                .Where(card => CombatBackpack.HasSharedEdge(reference, owner.Backpack.GetCardCells(card.Id), direction))
                .OrderBy(card => owner.Backpack.GetCardPosition(card.Id)?.Y)
                .ThenBy(card => owner.Backpack.GetCardPosition(card.Id)?.X).ThenBy(card => card.Id).ToList();
        }


        /// <summary>取上下文中的来源卡</summary>
        private List<CombatCard> GetSelfCard(APIContext ctx)
        {
            if (ctx.SourceCard == null) return new();
            return new() { ctx.SourceCard };
        }

        /// <summary>从施术者场上随机取一张卡</summary>
        private List<CombatCard> GetRandomCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var cards = caster.GetField().OrderBy(c => c.Id).ToList();
            if (cards.Count == 0) return new();
            var idx = caster.Scene.Soul.Random(0, cards.Count);
            return new() { cards[idx] };
        }

        /// <summary>取施术者场上除来源卡以外的卡</summary>
        private List<CombatCard> GetOtherCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var source = ctx.SourceCard;
            return caster.GetField().Where(c => c != source).ToList();
        }

        /// <summary>取施术者场上的全部卡</summary>
        private List<CombatCard> GetAllCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            return caster.GetField();
        }

        /// <summary>取对手场上的全部卡</summary>
        private List<CombatCard> GetTargetAllCard(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var target = caster.GetTarget();
            if (target == null) return new();
            return target.GetField();
        }

        /// <summary>从对手场上随机取一张卡</summary>
        private List<CombatCard> GetTargetRandomCard(APIContext ctx)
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
        private List<CombatNpc> GetSelfNpc(APIContext ctx)
        {
            if (ctx.Caster == null) return new();
            return new() { ctx.Caster };
        }

        /// <summary>取施术者当前的对手</summary>
        private List<CombatNpc> GetTargetNpc(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return new();
            var target = caster.GetTarget();
            if (target == null) return new();
            return new() { target };
        }

        // ── 分发 ──────────────────────────────────────────

        /// <summary>按已注册的范围名选卡</summary>
        public List<CombatCard> GetTargetCard(string key, APIContext ctx)
        {
            if (_cardFuncs.TryGetValue(key, out var func))
                return func(ctx);
            LogMgr.Instance.Warn("[APIDomainFunc] 未注册的 Card Domain: '{0}'", key);
            return new();
        }

        /// <summary>按已注册的范围名选角色</summary>
        public List<CombatNpc> GetTargetNpc(string key, APIContext ctx)
        {
            if (_npcFuncs.TryGetValue(key, out var func))
                return func(ctx);
            LogMgr.Instance.Warn("[APIDomainFunc] 未注册的 Npc Domain: '{0}'", key);
            return new();
        }
    }
}
