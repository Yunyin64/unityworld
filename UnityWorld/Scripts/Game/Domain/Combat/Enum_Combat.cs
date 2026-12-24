namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>
    /// 战斗参与者当前状态
    /// </summary>
    public enum CombatantStatus
    {
        /// <summary>正常行动中</summary>
        Active,

        /// <summary>已被击败</summary>
        Defeated,

        /// <summary>已逃离战场</summary>
        Escaped,

        /// <summary>跳过本回合（眩晕/冻结等）</summary>
        Skipped,
        /// <summary>角色已死亡</summary>
        Death
    }
}
