using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名修士的一轮培养。只接受本轮指令，耗时与世界周历相互独立。</summary>
    public sealed partial class Train : GameEntityBase
    {
        /// <summary>本轮的实例编号。同一修士再次开始培养时会取得新编号。</summary>
        public int Id { get; }

        /// <summary>创建本轮所用的培养定义。</summary>
        public string DefineId { get; }

        /// <summary>本轮绑定的修士编号。</summary>
        public int NpcId => Actor.Id;

        /// <summary>培养起始日。</summary>
        public WorldDate StartDate { get; }

        /// <summary>最近一次成功提交行动后的培养日期。</summary>
        public WorldDate CurrentDate { get; private set; }

        /// <summary>累计耗周。结束后仍可从本轮结果读取。</summary>
        public long ElapsedWeeks => CurrentDate.ElapsedWeeks - StartDate.ElapsedWeeks;

        internal Npc Actor { get; }
        internal bool IsActive => ReferenceEquals(TrainMgr.Instance?.GetById(Id), this);

        internal Train(int id, TrainDefine define, Npc npc, WorldDate start)
        {
            Id = id;
            DefineId = define.ID;
            Actor = npc;
            StartDate = CurrentDate = start;
        }

        // 行动提交前先算出结束日期。闭关已经结算基础进度，行走、探索才逐周补日常练功。
        internal void AdvanceTo(WorldDate after, bool practiceSettled = false)
        {
            if (!practiceSettled)
            {
                for (long week = CurrentDate.ElapsedWeeks; week < after.ElapsedWeeks; week++)
                    CultivationMgr.Instance.SettleWeek(Actor);
            }
            CurrentDate = after;
        }

        /// <summary>返回本轮培养和修士的编号。</summary>
        public override string ToString() => $"Train#{Id}({DefineId}, npc={NpcId})";

        /// <summary>记录本轮培养起止日期及耗时。</summary>
        public override void LogAllInfo() =>
            LogMgr.Instance.Dbg("{0} {1} → {2}，累计 {3} 周", this, StartDate, CurrentDate, ElapsedWeeks);
    }
}
