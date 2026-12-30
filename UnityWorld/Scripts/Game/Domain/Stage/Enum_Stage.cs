namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 局内运转阶段。
    /// </summary>
    public enum StagePhase
    {
        /// <summary>空闲，未初始化</summary>
        Idle,
        /// <summary>已初始化（参与者已登记）</summary>
        Initialized,
        /// <summary>预备完成（卡组初始化、目标分配）</summary>
        PreStarted,
        /// <summary>运转中</summary>
        Running,
        /// <summary>本场结束</summary>
        Finished,
    }

    /// <summary>场上卡牌的延迟变更。</summary>
    public enum StageFieldChangeType
    {
        /// <summary>移除卡牌。</summary>
        Remove = 1,
        /// <summary>加入卡牌。</summary>
        Add = 2,
    }

    /// <summary>局内背包中的滑移方向。整张牌沿该方向移动到阻碍前。</summary>
    public enum StageCardSlideType
    {
        /// <summary>未指定方向，卡牌保持原位。</summary>
        None,
        /// <summary>沿出发中线向上滑移，仅供显式滑移。</summary>
        Up,
        /// <summary>沿出发中线向下滑移，仅供显式滑移。</summary>
        Down,
        /// <summary>向左滑移。</summary>
        Left,
        /// <summary>向右滑移。</summary>
        Right,
        /// <summary>从能走第一步的固定六向中等概率选一个。</summary>
        Random,
        /// <summary>左上共边。</summary>
        UpLeft,
        /// <summary>右上共边。</summary>
        UpRight,
        /// <summary>左下共边。</summary>
        DownLeft,
        /// <summary>右下共边。</summary>
        DownRight,
        /// <summary>沿来源卡指向目标卡的可走共边方向向外滑移。</summary>
        Outward
    }

    /// <summary>局内卡牌的蓄灵、发动、延迟结算和完成阶段。</summary>
    public enum StageCardPhase
    {
        /// <summary>
        /// 正在等待充灵元
        /// </summary>
        Waiting,
        /// <summary>
        /// 充能完毕，等待扫描
        /// </summary>
        Fulling,
        /// <summary>
        /// 扫描完毕，正在等待生效或者变为拼点
        /// </summary>
        Active,
        /// <summary>
        /// 在待发槽等待拼点
        /// </summary>
        InPending,
        /// <summary>
        /// 正在结算apply中
        /// </summary>
        Applying,
        /// <summary>
        /// 标志使用完成一次，记录使用次数
        /// </summary>
        Finished,
    }
}
