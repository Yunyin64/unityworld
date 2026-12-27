using UnityWorld.Core;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名修士的一轮培养。只接受本轮指令，耗时与世界周历相互独立。</summary>
    public sealed partial class Train : GameEntityBase
    {
        /// <summary>本轮的实例编号。同一修士再次开始培养时会取得新编号。</summary>
        public int Id { get; }

        /// <summary>创建本轮所用的培养定义。</summary>
        public string DefineId => Data.DefineId;

        /// <summary>本轮绑定的修士编号。</summary>
        public int NpcId => Data.NpcId;

        /// <summary>培养起始日。</summary>
        public WorldDate StartDate => new(Data.StartWeek);

        /// <summary>最近一次成功提交行动后的培养日期。</summary>
        public WorldDate CurrentDate => new(Data.CurrentWeek);

        /// <summary>累计耗周。结束后仍可从本轮结果读取。</summary>
        public long ElapsedWeeks => Data.CurrentWeek - Data.StartWeek;

        internal TrainData Data { get; }
        internal Npc Actor { get; }
        internal bool IsActive => ReferenceEquals(TrainMgr.Instance?.GetById(Id), this);

        internal Train(int id, TrainData data, Npc npc)
        {
            Id = id;
            Data = data;
            Actor = npc;
        }

        // 只有修炼舞台已结算基础进度。行走、探索和闭关疗伤按实际耗周结算日常练功。
        internal void AdvanceTo(WorldDate after, bool practiceSettled = false, BehaviorData? action = null)
        {
            // 培养可以一次提交多周。每周只推进本人，让定时故事看到实际到达的日期。
            while (Data.CurrentWeek < after.ElapsedWeeks)
            {
                if (!practiceSettled) CultivationMgr.Instance.SettleWeek(Actor);
                Data.CurrentWeek++;
                HealthMgr.Instance.SettleWeek(Actor);
                if (action != null) NpcSystemBehavior.Advance(NpcId, action, 1);
            }
        }

        /// <summary>返回本轮培养和修士的编号。</summary>
        public override string ToString() => $"Train#{Id}({DefineId}, npc={NpcId})";

        /// <summary>记录本轮培养起止日期及耗时。</summary>
        public override void LogAllInfo() =>
            LogMgr.Instance.Dbg("{0} {1} → {2}，累计 {3} 周", this, StartDate, CurrentDate, ElapsedWeeks);
    }
}
