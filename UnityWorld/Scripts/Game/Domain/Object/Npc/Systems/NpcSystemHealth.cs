using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>按修士编号登记和修改健康记录。</summary>
    public sealed class NpcSystemHealth : NpcSystemBase<NpcHealthData>
    {
        /// <summary>角色健康记录。</summary>
        protected override Dictionary<int, NpcHealthData> _dataTable { get; set; } = new();

        /// <summary>在初始境界确定后，按本人模板中的初始年龄赋龄一次。</summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            Register(npc, new NpcHealthData
            {
                BirthTick = WorldTime.CurrentTick,
                AgeWeeks = checked((long)Math.Round(context.GetValue<float>("InitAge") * (double)WorldDate.WeeksPerYear)),
                BaseLifespanWeeks = HealthMgr.Instance.GetBaseLifespanWeeks(npc.PracticeData.CurrentRealmId)
            });
        }

        /// <summary>健康不按秒推进。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }

        internal void AdvanceWeek(int npcId, int woundLoss)
        {
            var data = GetData(npcId);
            data.AgeWeeks++;
            data.WoundLossWeeks += woundLoss;
        }

        internal void ExtendLife(int npcId, int weeks) => GetData(npcId).ExtensionWeeks += weeks;

        internal void Clear() => _dataTable.Clear();
    }
}
