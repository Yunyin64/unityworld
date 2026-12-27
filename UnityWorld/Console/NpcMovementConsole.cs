using System.Globalization;
using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.ConsoleHost;

/// <summary>每周展示 NPC 选择的主行为、实际落脚格和本地探索结果。</summary>
public static class NpcMovementConsole
{
    public static int Run(string[] args)
    {
        bool ownsWorld = false;
        try
        {
            int seed=12345, count=20, weeks=8;
            var seen = new HashSet<string>();
            for (int i=0;i<args.Length;i++)
            {
                string key = args[i];
                if (!seen.Add(key)) throw new ArgumentException($"重复参数：{key}");
                if (key == "--npc-movement-demo") continue;
                if (key is not ("--seed" or "--npc-count" or "--weeks") || ++i >= args.Length ||
                    !int.TryParse(args[i],NumberStyles.Integer,CultureInfo.InvariantCulture,out int value))
                    throw new ArgumentException($"非法演示参数：{key}");
                switch(key)
                {
                    case "--seed": seed=value; break;
                    case "--npc-count": count=value; break;
                    case "--weeks": weeks=value; break;
                }
            }
            if (count < 0 || weeks < 0) throw new ArgumentOutOfRangeException("人数与周数必须非负。");
            LogMgr.MinLevel = LogLevel.Warn;
            WorldMgr.Initialize(seed); ownsWorld = true;
            var mgr=NpcMgr.Instance; var plane=PlaneMgr.Instance.MainPlane;
            Console.WriteLine($"NPC_MOVEMENT_DEMO seed={seed} count={count} weeks={weeks} date={WorldTime.CurrentDate}");
            for (int i=0;i<count;i++)
            {
                var npc=plane.Spawn(new BirthContext());
                var position=mgr.PositionSystem.GetPosition(npc.Id);
                Console.WriteLine($"BORN order={position.BirthOrder} id={npc.Id} plane={position.PlaneId} tile={position.TileId}");
            }
            // 诊断只在演示期间订阅，逐条输出，世界无需保留所有人的行动。
            void Report(int id, string action, string kind, string details = "", string reason = "")
            {
                var position = mgr.PositionSystem.GetData(id);
                var primary = mgr.BehaviorSystem.GetPrimary(id);
                string state = primary == null ? "idle" : primary is { IsWeeklyManaged: true, Duration: null }
                    ? primary.BehaviorId.ToLowerInvariant() : "busy";
                Console.WriteLine($"NPC order={position.BirthOrder} id={id} action={action} result={kind} tile={position.TileId} state={state}{details} reason={reason}");
            }
            var actions = mgr.BehaviorSystem;
            actions.MoveProcessed += (id, target, progress, speed) =>
                Report(id, "move", progress >= NpcSystemPosition.AdjacentDistance ? "arrived" : "moving",
                    FormattableString.Invariant($" target={target} progress={progress}/{NpcSystemPosition.AdjacentDistance} speed={speed}"));
            actions.Explored += (id, encounter, card) =>
                Report(id, "explore", "explored", $" event={encounter ?? "none"} card={card ?? "none"}");
            actions.Worked += id => Report(id, "work", "worked");
            actions.ActionBlocked += (id, action, reason) => Report(id, action?.ToLowerInvariant(), "blocked", reason: reason);
            for (int i=0;i<weeks;i++)
            {
                var date = WorldTime.CurrentDate.AfterWeeks(1);
                Console.WriteLine($"WEEK elapsed={date.ElapsedWeeks} date={date} moon={date.MoonPhase?.ToString() ?? "none"}");
                WorldMgr.AdvanceWeek();
            }
            Console.WriteLine($"NPC_MOVEMENT_DEMO_OK population={plane.NpcCount} elapsed={WorldTime.CurrentDate.ElapsedWeeks}");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine("NPC_MOVEMENT_DEMO_FAILED "+ex); return 1; }
        finally { if (ownsWorld) WorldMgr.End(); }
    }
}
