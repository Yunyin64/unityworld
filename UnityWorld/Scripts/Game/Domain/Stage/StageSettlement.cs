using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名参与者在本场留下的事实。只保留值，不持有角色、卡牌或场景引用。</summary>
    public sealed record StageSettlement(int NpcId, int MainGongFaCardId, long GeneratedManaCount,
        IReadOnlyList<StageConsumptionResult> Consumption, IReadOnlyList<StageWoundResult> GainedWounds);

    /// <summary>新增的非临时伤口。锚点相对主包原点记录，世界侧可按自己的布局重新投影。</summary>
    public sealed record StageWoundResult(int CardId, string DefineId, BackpackCell? RelativeAnchor);

    /// <summary>记录原卡本次入场、耗用后和正式结算后的次数。</summary>
    /// <param name="CardId">所属世界卡实例 ID。</param>
    /// <param name="InitialCount">入场时的次数。</param>
    /// <param name="RemainingCount">本场实际耗用后剩余的次数。</param>
    /// <param name="FinalCount">计入准备后的世界回写次数。</param>
    public sealed record StageConsumptionResult(int CardId, int InitialCount, int RemainingCount, int FinalCount)
    {
        /// <summary>卡牌规则是否请求正式结算时移除原卡。</summary>
        internal bool RemoveFromInventory { get; init; }
    }
}
