using UnityWorld.Core;

namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatStage
    {
        /// <summary>在认领双方之前广播候选，等待所有监听者处理。</summary>
        internal bool TryContestPair(ContestData first, ContestData second)
        {
            if (IsFinished || !first.OwnerNpc.IsActive || !second.OwnerNpc.IsActive)
                return false;

            var allowed = true;
            using var activation = EnterDeferredActivation(first.Context.Activation);
            var ctx = new APIContext { Caster = first.OwnerNpc, SourceCard = first.SourceCard,
                CancelPairing = () => allowed = false };
            ctx.Set("ContestA", first.OwnerNpc);
            ctx.Set("ContestB", second.OwnerNpc);
            ctx.Set("ContestCardA", first.SourceCard);
            ctx.Set("ContestCardB", second.SourceCard);
            ctx.Set("ContestTypeA", first.ContestType.ToString());
            ctx.Set("ContestTypeB", second.ContestType.ToString());
            ctx.Set("ContestAIsDefense", first.IsDefenseType);
            ctx.Set("ContestBIsDefense", second.IsDefenseType);
            TriggerContestEvent("OnPreContest", ctx);
            return allowed && !IsFinished && first.OwnerNpc.IsActive && second.OwnerNpc.IsActive;
        }
    }
}
