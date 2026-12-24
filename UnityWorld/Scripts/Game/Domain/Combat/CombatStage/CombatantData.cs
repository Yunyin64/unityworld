namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>以局内角色 Id 索引的战斗状态。只在本场战斗内创建，不复制角色或卡牌。</summary>
    internal sealed class CombatantData
    {
        internal CombatTeam Team { get; set; }
        internal CombatantStatus Status { get; set; } = CombatantStatus.Active;
        internal StageNpc Target { get; set; }
        internal ContestData PendingSlot { get; set; }
        internal (ContestData Contest, ContestData Previous, StageNpc Target) RowContest { get; set; }
        internal Queue<DamageInfo> DamageQueue { get; } = new();
    }
}
