using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public static partial class CombatBaseFunc
    {
        /// <summary>从己方候补挑选可部署的卡，并按指定方式落位。</summary>
        [APIFunc("Deploy", APIType.Action, "从己方候补部署一张可落位的卡", Scope.CombatCard,
            "Selection:String", "Keyword:String", "Landing:String", "?CardDefineId:String", "?ReserveCard:CombatCard")]
        public static APIContext Deploy(APIContext ctx)
        {
            ctx.Set("Deployed", false);
            if (ctx.Caster is not { } owner) return ctx;

            var direction = CombatBackpack.ReadSlideDirection(ctx.GetObject("Landing") ?? CombatCardSlideType.Random);
            if (direction is not (CombatCardSlideType.Random or CombatCardSlideType.Left or CombatCardSlideType.Right)) return ctx;

            var specified = ctx.GetObject("ReserveCard");
            var defineId = ctx.GetStringValue("CardDefineId");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            IEnumerable<CombatCard> candidates = ctx.GetStringValue("Selection") switch
            {
                "Random" => owner.GetReserve(),
                "Specified" when specified is CombatCard card => [card],
                "Specified" when (specified is null or false) && defineId.Length > 0 =>
                    owner.GetReserve().Where(candidate => candidate.DefineId == defineId),
                _ => []
            };

            var sourceCard = ctx.SourceCard;
            IReadOnlyList<BackpackCell> reference = ReferenceEquals(sourceCard?.Owner, owner)
                ? owner.Backpack.GetCardCells(sourceCard.Id) : [];

            // 每张放得下的牌只参加一次抽选，选中后才从它的落点里取位置。
            var deployable = candidates.Where(card => (keyword == "Any" || card.GetKeywords().Contains(keyword)) && owner.CanDeploy(card))
                .Select(card => (Card: card, Anchors: owner.Backpack.FindPlacementAnchors(card.BaseData.Shape, direction, reference)))
                .Where(candidate => candidate.Anchors.Count > 0)
                .OrderBy(candidate => candidate.Card.Id)
                .ToArray();
            if (deployable.Length == 0) return ctx;

            var chosen = deployable[deployable.Length == 1 ? 0 : owner.Scene.RandomIndex(deployable.Length)];
            int index = direction == CombatCardSlideType.Random && chosen.Anchors.Count > 1
                ? owner.Scene.RandomIndex(chosen.Anchors.Count) : 0;
            ctx.Set("Deployed", owner.TryDeploy(chosen.Card, chosen.Anchors[index]));
            return ctx;
        }

        /// <summary>从己方场上选择一张符合条件的牌并召回候补。</summary>
        [APIFunc("Recall", APIType.Action, "将一张符合条件的己方场上牌召回候补", Scope.CombatCard,
            "Selection:String", "Keyword:String", "?RecallSourceCard:CombatCard")]
        public static APIContext Recall(APIContext ctx)
        {
            ctx.Set("Recalled", false);
            var sourceCard = ctx.Get<CombatCard>("RecallSourceCard");
            // 原始事件的 Caster 和 SourceCard 属于触发者，监听牌需显式传入自己。
            if (sourceCard == null && ctx.EventId != 0) return ctx;
            var owner = sourceCard != null ? sourceCard.Owner : ctx.Caster;
            if (owner == null || (ctx.Scene != null && !ReferenceEquals(ctx.Scene, owner.Scene))) return ctx;

            sourceCard ??= ctx.SourceCard;
            var triggeredBy = ctx.EventId != 0 ? ctx : ctx.TriggerEvent;
            var selection = ctx.GetStringValue("Selection");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            IEnumerable<CombatCard> candidates = selection switch
            {
                "Self" when sourceCard != null => [sourceCard],
                "EventSource" when triggeredBy?.SourceCard is { } eventCard => [eventCard],
                "Random" => owner.GetField(),
                _ when ReferenceEquals(sourceCard?.Owner, owner) &&
                    CombatBackpack.ReadSlideDirection(selection) is CombatCardSlideType.Up or CombatCardSlideType.Down
                        or CombatCardSlideType.Left or CombatCardSlideType.Right =>
                    APIDomainFunc.GetDirectionalCards(sourceCard, selection, "Any"),
                _ => []
            };

            var recallable = candidates.Where(owner.CanRecall)
                .Where(card => keyword == "Any" || card.GetKeywords().Contains(keyword))
                .DistinctBy(card => card.Id)
                .OrderBy(card => card.Id)
                .ToArray();
            if (recallable.Length == 0) return ctx;

            var chosen = recallable[recallable.Length == 1 ? 0 : owner.Scene.RandomIndex(recallable.Length)];
            ctx.Set("Recalled", owner.TryRecall(chosen));
            return ctx;
        }
    }
}
