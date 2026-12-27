using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>修士的寿数按周记录。疗伤移除卡牌，已经折损的寿数留在本人身上。</summary>
    public sealed class NpcHealthData : IDomainDataBase
    {
        /// <summary>包含初始年龄的实际年龄周数。</summary>
        public long AgeWeeks { get; set; }

        /// <summary>境界提供的基础寿数。</summary>
        public long BaseLifespanWeeks { get; set; }

        /// <summary>用药等途径累计增加的寿数。</summary>
        public long ExtensionWeeks { get; set; }

        /// <summary>历周因伤势累计折损的寿数。</summary>
        public long WoundLossWeeks { get; set; }

        /// <summary>角色出生时的世界 Tick，不用于计算培养年龄。</summary>
        public int BirthTick { get; set; }

        /// <summary>是否存活。</summary>
        public bool IsAlive { get; set; } = true;

        /// <summary>死亡时的世界 Tick。</summary>
        public int DeathTick { get; set; }

        /// <summary>剩余健康，1 点对应 1 周余寿。</summary>
        public long GetHealth() => Math.Max(0L, BaseLifespanWeeks + ExtensionWeeks - AgeWeeks - WoundLossWeeks);

        /// <summary>复制本人的健康记录。</summary>
        public NpcHealthData Clone() => (NpcHealthData)MemberwiseClone();
        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>记录年龄、寿数构成与存活状态。</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("│  年龄 {0} 周，健康 {1}，基础 {2}，延寿 {3}，伤损 {4}",
                AgeWeeks, GetHealth(), BaseLifespanWeeks, ExtensionWeeks, WoundLossWeeks);
            LogMgr.Instance.Dbg("│  出生 Tick {0}，存活 {1}，死亡 Tick {2}", BirthTick, IsAlive, DeathTick);
        }
    }

    public partial class Npc
    {
        internal NpcHealthData HealthData => NpcMgr.Instance.HealthSystem.GetData(Id);

        /// <summary>实际年龄，单位为周。</summary>
        public long AgeWeeks => HealthData.AgeWeeks;

        /// <summary>角色是否存活。</summary>
        public bool IsAlive => HealthData.IsAlive;

        /// <summary>当前余寿，单位为周。</summary>
        public long GetHealth() => HealthData.GetHealth();

        /// <summary>本周所有常驻伤势带来的额外折寿。</summary>
        public int GetWeeklyWoundLoss() => HealthMgr.Instance.GetWeeklyWoundLoss(this);
    }
}
