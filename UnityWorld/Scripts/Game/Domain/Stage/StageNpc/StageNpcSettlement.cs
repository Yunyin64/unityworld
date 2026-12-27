using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>本场闭关所有卡牌通过「获得修为」动作累计的点数，尚未应用每周倍率。</summary>
        public long DirectPracticePoints { get; private set; }

        /// <summary>只改闭关副本。战斗中同一张卡仍照常发动、支付灵元。</summary>
        internal void GainCultivation(int amount, StageCard? sourceCard = null)
        {
            if (Scene is not PracticeStage || !IsActive || amount <= 0) return;
            DirectPracticePoints = checked(DirectPracticePoints + amount);
            var card = Scene.MarkPresentationEffect() ?? sourceCard;
            if (card != null)
                Scene.RecordPresentation(StagePresentationKind.CultivationGained, card.Owner, card, cultivationGain: amount);
        }

        // 收尾后只采集一次。消耗卡可能已离场，监听者仍按来源卡实例确定是否应从世界移除。
        internal StageSettlement CollectSettlement() => new(Id, Backpack.MainCardId, Flags.GetLong(GeneratedManaCountFlag),
            GetConsumptionResults(), GetGainedWounds()) { DirectPracticePoints = this.DirectPracticePoints };

        private IReadOnlyList<StageWoundResult> GetGainedWounds()
        {
            var origin = BackpackData.MainOrigin;
            var wounds = new List<StageWoundResult>();
            foreach (var card in CardData.AllCards.OfType<StageCard>())
            {
                if (initialCardIds.Contains(card.Id) || card.MarkedForDestruction || !card.IsWound || card.IsTemp)
                    continue;

                BackpackCell? anchor = null;
                if (Backpack.GetCardPosition(card.Id) is { } position)
                {
                    var cell = BackpackCoordinates.ToCell(position);
                    anchor = new BackpackCell(cell.X - origin.X, cell.Y - origin.Y);
                }
                wounds.Add(new StageWoundResult(card.Id, card.DefineId, anchor));
            }
            return wounds.AsReadOnly();
        }

        /// <summary>汇总本场各消耗卡的初始及剩余次数</summary>
        private IReadOnlyList<StageConsumptionResult> GetConsumptionResults()
        {
            return Array.AsReadOnly(CardData.AllCards.OfType<StageCard>().Where(card => initialCardIds.Contains(card.Id) && card.InitialConsumeStack >= 0)
                .OrderBy(card => card.Id)
                .Select(card =>
                {
                    var ctx = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
                    card.RunKeywordHooks("OnCollectSettlement", ctx);
                    int remaining = card.GetStack();
                    return new StageConsumptionResult(card.Id, card.InitialConsumeStack, remaining, remaining)
                    {
                        RemoveFromInventory = ctx.GetValue("RemoveFromInventory", false)
                    };
                }).ToArray());
        }
    }
}
