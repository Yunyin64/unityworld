namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 一次闭关的连续背包运转。默认没有对手，时长由发起方提供，跨周不重建副本。
    /// 这里提供运转事实，功法进度和境界修为仍由 CultivationMgr 管理。
    /// </summary>
    public sealed class PracticeStage : Stage
    {
        /// <summary>准备一次单人闭关，创建独立的属性、配装与卡牌副本。</summary>
        public (bool Success, List<string> Issues) Init(int guid, Npc npc, int maxTicks) =>
            Init(guid, new[] { npc }, maxTicks);

        /// <summary>多名修士共享自然 Tick，各自按主功法扫描和补灵。</summary>
        public (bool Success, List<string> Issues) Init(int guid, IEnumerable<Npc> participants, int maxTicks) =>
            InitializeStage(guid, participants.ToArray(), maxTicks, "准备闭关");

        /// <summary>连续运行到收功，返回各角色的主功法、实际生成量、消耗与伤口，不直接修改世界。</summary>
        public IReadOnlyList<StageSettlement> Run()
        {
            RunToEnd();
            return GetSettlements();
        }
    }
}
