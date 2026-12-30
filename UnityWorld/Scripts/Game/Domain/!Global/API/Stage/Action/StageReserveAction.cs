using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public static partial class StageBaseFunc
    {
        /// <summary>从己方候补挑选可部署的卡，并按指定方式落位。</summary>
        [APIFunc("Deploy", APIType.Action, "从可部署的己方候补中选一张，随机落位或沿来源卡固定六向找最近整牌落点", Scope.StageCard,
            "Selection:String", "Keyword:String", "Landing:String", "?CardDefineId:String", "?ReserveCard:StageCard")]
        public static APIContext Deploy(APIContext ctx)
        {
            ctx.Set("Deployed", false);
            if (ctx.Caster is not { } owner) return ctx;

            var direction = StageBackpack.ReadSlideDirection(ctx.GetObject("Landing") ?? StageCardSlideType.Random);

            var specified = ctx.GetObject("ReserveCard");
            var defineId = ctx.GetStringValue("CardDefineId");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            IEnumerable<StageCard> candidates = ctx.GetStringValue("Selection") switch
            {
                "Random" => owner.GetReserve(),
                "Specified" when specified is StageCard card => [card],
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
            int index = direction == StageCardSlideType.Random && chosen.Anchors.Count > 1
                ? owner.Scene.RandomIndex(chosen.Anchors.Count) : 0;
            ctx.Set("Deployed", owner.TryDeploy(chosen.Card, chosen.Anchors[index]));
            return ctx;
        }

        /// <summary>从己方场上选择一张符合条件的牌并召回候补。</summary>
        [APIFunc("Recall", APIType.Action, "按本卡、事件来源、六向共边、选区或随机召回一张符合条件的己方场上牌", Scope.StageCard,
            "Selection:CardDomain", "Keyword:String", "?RecallSourceCard:StageCard")]
        public static APIContext Recall(APIContext ctx)
        {
            ctx.Set("Recalled", false);
            var sourceCard = ctx.Get<StageCard>("RecallSourceCard");
            // 原始事件的 Caster 和 SourceCard 属于触发者，监听牌需显式传入自己。
            if (sourceCard == null && ctx.EventId != 0) return ctx;
            var owner = sourceCard != null ? sourceCard.Owner : ctx.Caster;
            if (owner == null || (ctx.Scene != null && !ReferenceEquals(ctx.Scene, owner.Scene))) return ctx;

            sourceCard ??= ctx.SourceCard;
            var selection = ctx.GetStringValue("Selection");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            IEnumerable<StageCard> candidates = selection switch
            {
                "Self" when sourceCard != null => [sourceCard],
                "EventSource" when ctx.EventSourceCard is { } eventCard => [eventCard],
                "Selected" => APIMgr.Instance.GetTargetCard("Selected", ctx),
                "Random" => owner.GetField(),
                _ when ReferenceEquals(sourceCard?.Owner, owner) &&
                    StageBackpack.FixedDirections.Contains(StageBackpack.ReadSlideDirection(selection)) =>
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
