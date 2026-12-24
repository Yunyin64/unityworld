using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public static partial class CombatBaseFunc
    {
        /// <summary>解析时序操作的目标角色范围</summary>
        private static List<CombatNpc> TimeTargets(APIContext ctx)
        {
            var targets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);
            return ctx.NpcTargets = targets.DistinctBy(n => n.Id).OrderBy(n => n.Id).ToList();
        }

        /// <summary>充能增加整包扫描进度，单位为正常速度下的 Tick。</summary>
        [APIFunc("Charge", APIType.Action, "整包充能，增加基准Tick进度（不受速度倍率影响）", Scope.CombatCard, "Domain:NpcDomain", "ProgressTicks:Int")]
        public static APIContext Charge(APIContext ctx)
        {
            if (ctx.Caster == null) return ctx;
            int ticks = ctx.GetValue("ProgressTicks", 10);
            foreach (var npc in TimeTargets(ctx))
            {
                npc.Backpack.Charge(ticks);
                npc.Log($"充能 基准Tick={Math.Max(0, ticks)} 进度={npc.Backpack.ScanProgress}");
            }
            return ctx;
        }

        /// <summary>冻结不计时、不叠加，下一次完整扫描跳过并解冻。</summary>
        [APIFunc("Freeze", APIType.Action, "冻结至下次完整扫描", Scope.CombatCard, "Domain:CardDomain", "?FreezeKeyword:String")]
        public static APIContext Freeze(APIContext ctx)
        {
            // 限定 Active 的法术应在随机抽选前排除法宝，未指定时沿用全部可扫描卡。
            string keyword = ctx.GetStringValue("FreezeKeyword");
            ctx.Set("FreezeKeyword", "");
            if (ctx.Caster == null) return ctx;
            var domain = ctx.GetStringValue("Domain");
            var random = domain == "Random" || domain == "TargetRandom";
            var range = domain == "Random" ? "All" : domain == "TargetRandom" ? "TargetAll" : domain;
            var cards = APIMgr.Instance.GetTargetCard(range, ctx).DistinctBy(c => c.Id)
                .Where(c => keyword.Length == 0 || c.GetKeywords().Contains(keyword))
                .Where(c => !c.IsFrozen && c.HasScanOpportunity && (!c.HasConsume || c.ConsumeStack > 0) && !c.IsFreezeImmune())
                .OrderBy(c => c.Id).ToList();
            if (random && cards.Count > 0) cards = [cards[ctx.Scene.Soul.Random(0, cards.Count)]];
            ctx.CardTargets = cards;
            foreach (var card in cards)
                if (card.Freeze()) card.Owner.Log($"冻结 {card.DisplayName}#{card.Id}，下次完整扫描跳过并解冻");
            return ctx;
        }

        /// <summary>立即解除指定卡牌的冻结。</summary>
        [APIFunc("ThawCard", APIType.Action, "解除指定卡牌的冻结", Scope.CombatCard, "Domain:CardDomain")]
        public static APIContext ThawCard(APIContext ctx)
        {
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
                card.Thaw();
            return ctx;
        }

        /// <summary>使指定卡牌定身，持续到解除或召回。</summary>
        [APIFunc("RootCard", APIType.Action, "使指定卡牌无法滑移，持续到解除或召回", Scope.CombatCard, "Domain:CardDomain")]
        public static APIContext RootCard(APIContext ctx)
        {
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
                card.Root();
            return ctx;
        }

        /// <summary>立即解除指定卡牌的定身。</summary>
        [APIFunc("UnrootCard", APIType.Action, "解除指定卡牌已有的定身", Scope.CombatCard, "Domain:CardDomain")]
        public static APIContext UnrootCard(APIContext ctx)
        {
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
                card.ClearRoot();
            return ctx;
        }

        /// <summary>使指定卡牌在本场战斗中免疫新施加的定身。</summary>
        [APIFunc("GrantRootImmunity", APIType.Action, "使指定卡牌本场免疫新施加的定身", Scope.CombatCard, "Domain:CardDomain")]
        public static APIContext GrantRootImmunity(APIContext ctx)
        {
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
                card.GrantRootImmunity();
            return ctx;
        }

        /// <summary>减速为整包半速，DurationTicks 是真实战斗 Tick，同类加时。</summary>
        [APIFunc("Slow", APIType.Action, "整包半速，持续真实Tick，同类加时", Scope.CombatCard, "Domain:NpcDomain", "DurationTicks:Int")]
        public static APIContext Slow(APIContext ctx)
        {
            if (ctx.Caster == null) return ctx;
            int ticks = ctx.GetValue("DurationTicks", 10);
            foreach (var npc in TimeTargets(ctx))
            {
                npc.Backpack.AddSlow(ticks);
                npc.Log($"减速 剩余真实Tick={npc.Backpack.SlowTicks}");
            }
            return ctx;
        }

        /// <summary>加速为整包双速，DurationTicks 是真实战斗 Tick，同类加时。</summary>
        [APIFunc("Haste", APIType.Action, "整包双速，持续真实Tick，同类加时", Scope.CombatCard, "Domain:NpcDomain", "DurationTicks:Int")]
        public static APIContext Haste(APIContext ctx)
        {
            if (ctx.Caster == null) return ctx;
            int ticks = ctx.GetValue("DurationTicks", 10);
            foreach (var npc in TimeTargets(ctx))
            {
                npc.Backpack.AddHaste(ticks);
                npc.Log($"加速 剩余真实Tick={npc.Backpack.HasteTicks}");
            }
            return ctx;
        }

        /// <summary>使目标背包眩晕，停止自然推进，仍可通过充能扫描。</summary>
        [APIFunc("Stun", APIType.Action, "使背包眩晕，停止自然推进，仍可通过充能扫描", Scope.CombatCard, "Domain:NpcDomain", "DurationTicks:Int")]
        public static APIContext Stun(APIContext ctx)
        {
            int ticks = ctx.GetValue("DurationTicks", 0);
            if (ctx.Caster == null || ticks <= 0) return ctx;
            foreach (var npc in TimeTargets(ctx))
                npc.Backpack.AddStun(ticks);
            return ctx;
        }

        /// <summary>校验属性受支持后向目标卡添加属性修正</summary>
        [APIFunc("AddCardStatBuff", APIType.Action, "给目标卡牌添加永久属性修正", Scope.CombatCard, "Domain:CardDomain", "StatId:String", "Value:Float")]
        public static APIContext AddCardStatBuff(APIContext ctx)
        {
            string statId = ctx.GetValue("StatId", "");
            CombatStatValidation.RequireRegisteredStat(statId, nameof(Card));
            if (ctx.Caster == null || string.IsNullOrEmpty(statId)) return ctx;
            ctx.CardTargets = APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx);
            float value = ctx.GetValue("Value", 0f);
            foreach (var card in ctx.CardTargets)
                card.AddCardBuff(CardModifier.StatBuff("StatBuff_" + statId + "_" + card.Id, statId, value));
            return ctx;
        }
    }
}
