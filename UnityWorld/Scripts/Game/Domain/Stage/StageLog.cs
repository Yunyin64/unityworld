using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public abstract partial class Stage
    {
        // 多场可以交错推进。追踪只读取本场数据，静态日志不保留任何场景引用。
        private readonly List<string> trace = new();

        /// <summary>按执行顺序记录各角色的 Tick、轮次、扫描批次和动作。</summary>
        public IReadOnlyList<string> TraceLog => trace.AsReadOnly();

        /// <summary>记录本场 NPC 的动作并写入调试日志。</summary>
        public void Trace(StageNpc npc, string message)
        {
            // 客户端按 Row 字段读取射击点数。此处保留一基批号，扫描记录另列实际行、列或圈。
            var line = $"Tick={CurrentTick} Npc={npc.Id} Round={npc.Backpack.Round} Row={npc.Backpack.BatchIndex + 1} {message}";
            trace.Add(line);
            LogMgr.Instance?.Dbg(line);
        }

        /// <summary>记录没有所属角色的局内日志。</summary>
        public static void Log(string message) => LogMgr.Instance?.Dbg($"[Stage]{message}");

        /// <summary>输出场景标识与参加本场的角色。</summary>
        public override void LogAllInfo()
        {
            Log(ToString());
            foreach (var npc in OrderedParticipants) npc.LogAllInfo();
        }

        /// <summary>标识玩法、时步、阶段与参与人数。</summary>
        public override string ToString() =>
            $"{GetType().Name} [{phase}] Tick={CurrentTick}/{MaxTicks} 参与者={OrderedParticipants.Count}";
    }
}
