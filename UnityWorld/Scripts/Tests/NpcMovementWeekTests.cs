using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class NpcMovementTests
{
    // 测试只在本次过周期间记录实际发出的通知。角色位置和行为槽直接从对应系统核对。
    private static List<(int Id, string Action, TileId? Target, double Progress, string EventId, string GrantedCardId)> Week()
    {
        var actions = NpcMgr.Instance.BehaviorSystem;
        var events = new List<(int, string, TileId?, double, string, string)>();
        void Move(int id, TileId target, double progress, float speed) => events.Add((id, "move", target, progress, null, null));
        void Explore(int id, string encounter, string card) => events.Add((id, "explore", null, 0, encounter, card));
        void Work(int id) => events.Add((id, "work", null, 0, null, null));
        void Blocked(int id, string action, string reason) => events.Add((id, $"blocked:{action}", null, 0, null, null));

        actions.MoveProcessed += Move;
        actions.Explored += Explore;
        actions.Worked += Work;
        actions.ActionBlocked += Blocked;
        try
        {
            var result = WorldMgr.AdvanceWeek();
            Check(result.After.ElapsedWeeks == result.Before.ElapsedWeeks + 1 && result.After == WorldTime.CurrentDate,
                "一次调用只推进一周，返回日期与世界日期一致");
            return events;
        }
        finally
        {
            actions.MoveProcessed -= Move;
            actions.Explored -= Explore;
            actions.Worked -= Work;
            actions.ActionBlocked -= Blocked;
        }
    }
    private static bool SamePosition(Npc npc, NpcPositionData before)
    {
        var now = NpcMgr.Instance.PositionSystem.GetData(npc.Id);
        return now.IsPlaced == before.IsPlaced && now.PlaneId == before.PlaneId && now.TileId == before.TileId &&
            now.TargetTile == before.TargetTile && now.Progress == before.Progress && now.ProcessedWeeks == before.ProcessedWeeks;
    }
    private static void Speed(Npc npc,float value)
    {
        npc.Stats.RemoveModifiersBySource("movement-speed-test");
        npc.Stats.AddModifier("ExploreActionSpeed",StatModifier.Override(value,"movement-speed-test"));
    }
    private static void Start(Npc npc,TileId target)
        => Check(NpcMgr.Instance.BehaviorSystem.TryStartMove(npc.Id,target),"经既有行为系统启动移动");
    private static void MovementAndWeeks()
    {
        var mgr=NpcMgr.Instance; var position=mgr.PositionSystem; var behavior=mgr.BehaviorSystem;
        var plane=Fixture(); var origin=Plane.OffsetToAxial(10,10); var target=origin.Neighbor(0);
        Check(WorldTime.CurrentDate.ElapsedWeeks==0 && WorldTime.CurrentDate.MoonPhase==null,"开局新年空月相");
        Check(Week().Count==0 && WorldTime.CurrentDate.MoonPhase==MoonPhase.NewMoon,"空世界一周新月");
        var npc=Placed(plane,origin);
        Check(position.GetMoveCandidates(npc.Id).Count==7,"自己和六邻格");
        TileValue(plane.GetTile(origin.Neighbor(1)),nameof(Tile.BlockAllMovement),true);
        TileValue(plane.GetTile(origin.Neighbor(2)),nameof(Tile.BlockAllMovement),true);
        Check(position.GetMoveCandidates(npc.Id).Count==5,"过滤阻挡剩五格");
        TileValue(plane.GetTile(origin.Neighbor(1)),nameof(Tile.BlockAllMovement),false);
        TileValue(plane.GetTile(origin.Neighbor(2)),nameof(Tile.BlockAllMovement),false);
        Check(!behavior.TryStartMove(npc.Id,origin) && !behavior.TryStartMove(npc.Id,target.Neighbor(0)),"本格和远格启动拒绝");
        Start(npc,target);
        int ticks=WorldTime.CurrentTick; float seconds=WorldTime.TotalTime;
        var step = Week().Single();
        var first = position.GetPosition(npc.Id);
        var move = npc.GetPrimaryBehavior();
        Check(step.Action == "move" && step.Progress == 50 && first.Progress == 50 && first.TileId == origin &&
            move is { BehaviorId: BehaviorMgr.MoveId, IsWeeklyManaged: true } && move.FromTile == origin,
            "第一周50/100不换格");
        Check(position.GetMoveCandidates(npc.Id).Count==0 && first.TargetTile==target && step.Target==target,"途中锁定");
        Check(!behavior.TryStartMove(npc.Id,origin.Neighbor(1)) && !behavior.TryStartExplore(npc.Id)
            && !behavior.TryStartWork(npc.Id),"途中不能改目标或另起主行为");
        Check(!behavior.InterruptPrimary(npc.Id) && npc.GetPrimaryBehavior() == move && SamePosition(npc, first),
            "普通打断被拒绝，移动进度保持不变");
        Check(!position.TryPlace(npc.Id,plane.Id.Value,target),"途中不能改位置");
        Check(WorldTime.CurrentTick==ticks && WorldTime.TotalTime==seconds,"周结算不改秒时钟");
        WorldMgr.Tick(.01f); WorldTime.AdvanceWeek();
        Check(npc.GetPrimaryBehavior() == move && SamePosition(npc, first), "秒Tick与纯周历不推进移动");
        var second = Week().Single();
        var arrived = position.GetData(npc.Id);
        Check(second.Action == "move" && second.Progress == 100 && arrived.TileId == target &&
            behavior.IsIdle(npc.Id) && arrived.TargetTile == null && arrived.Progress == 0, "第二个移动周到达且不连走");
        Start(npc,target.Neighbor(0));
        Week(); Speed(npc,25); Check(Week().Single().Progress==75 && position.GetData(npc.Id).Progress==75,"速度改25累到75");
        Speed(npc,0); Check(Week().Single().Progress==75 && position.GetData(npc.Id).Progress==75,"零速保留进度");
        Speed(npc,25); Check(Week().Single().Progress==100 && position.GetPosition(npc.Id).TileId==target.Neighbor(0),"恢复25后到达");
        foreach(float speed in new[]{100f,150f})
        {
            Speed(npc,speed); var from=position.GetPosition(npc.Id).TileId;
            Start(npc,from.Neighbor(0)); var result=Week().Single();
            Check(result.Action=="move" && result.Progress==100 && result.Target==from.Neighbor(0)
                && position.GetPosition(npc.Id).TileId==from.Neighbor(0) && behavior.IsIdle(npc.Id),"高速只走一格，多余速度不转入下一步");
        }
        Speed(npc,0);
        var stoppedAt=position.GetPosition(npc.Id).TileId;
        Check(position.GetMoveCandidates(npc.Id).Count==1 && !behavior.TryStartMove(npc.Id,stoppedAt.Neighbor(0)),"零速保留本格查询且不能启动移动");
        var stationary = Week().Single();
        Check(stationary.Action is "explore" or "work" && position.GetPosition(npc.Id).TileId==stoppedAt,"零速自动在本格探索或工作");
        Speed(npc,50);
        var current=position.GetPosition(npc.Id).TileId; Start(npc,current.Neighbor(0)); Week();
        var missing=plane.GetTile(current.Neighbor(0)); plane.RemoveTile(missing.Id);
        long beforeBlock = npc.AgeWeeks;
        var blocked = Week().Single();
        Check(npc.AgeWeeks == beforeBlock + 1, "世界周受阻仍实际过一周");
        Check(blocked.Action == "blocked:Move" && position.GetPosition(npc.Id).TileId == current && behavior.IsIdle(npc.Id)
            && position.GetPosition(npc.Id).TargetTile == null, "目标失效留原格");
        plane.SetTile(missing);
        Check(behavior.AddPrimary(npc.Id,new BehaviorData { BehaviorId = BehaviorMgr.PracticeId, Duration = 100 }),"可加入原秒行为");
        var busy = behavior.GetPrimary(npc.Id);
        Check(Week().Count == 0 && behavior.GetPrimary(npc.Id) == busy, "不抢占已有主行为");
        Check(npc.AgeWeeks == beforeBlock + 2, "主槽忙碌仍计世界周");
        behavior.InterruptPrimary(npc.Id);
        mgr.HealthSystem.GetData(npc.Id).IsAlive=false;
        Check(Week().Count == 0 && behavior.IsIdle(npc.Id), "死亡跳过");
        mgr.HealthSystem.GetData(npc.Id).IsAlive=true;
        Speed(npc, float.NaN);
        Reject<InvalidOperationException>(() => Week(), "非法速度由原属性读取点报错");
        Speed(npc,50);
        Check(behavior.TryStartWork(npc.Id), "周完成通知应当看到工作已结束");
        // 在回调外断言，避免观察者的异常隔离吞掉断言失败。
        int notifications = 0;
        bool recursionRejected = false;
        bool sawFinalAction = false;
        Npc newcomer = null;
        void Broken(WorldWeekResult _) => throw new Exception("observer-test");
        void Observe(WorldWeekResult result)
        {
            if (++notifications > 1) return;
            sawFinalAction = behavior.IsIdle(npc.Id) && result.After == WorldTime.CurrentDate;
            try { WorldMgr.AdvanceWeek(); }
            catch (InvalidOperationException) { recursionRejected = true; }
            newcomer = plane.Spawn(new BirthContext());
        }
        WorldMgr.WeekCompleted += Broken;
        WorldMgr.WeekCompleted += Observe;
        int worker;
        try { worker = Week().Single().Id; }
        finally { WorldMgr.WeekCompleted -= Broken; WorldMgr.WeekCompleted -= Observe; }
        Check(notifications == 1 && sawFinalAction && recursionRejected, "观察者异常隔离，递归过周不多走一周");
        Check(newcomer != null && plane.ContainsNpc(newcomer.Id) && worker == npc.Id && behavior.IsIdle(newcomer.Id),
            "完成通知中出生的角色立即入世，不参与已经结束的行动结算");
        mgr.Remove(newcomer.Id);
        var definition=StatDefineMgr.Instance.Get("ExploreActionSpeed"); string type=definition.Type; definition.Type="Card";
        var unchanged = position.GetPosition(npc.Id);
        var primary = npc.GetPrimaryBehavior();
        long oldWeek = WorldTime.CurrentDate.ElapsedWeeks;
        try { Reject<InvalidOperationException>(()=>WorldMgr.AdvanceWeek(),"非法配置提前失败"); }
        finally { definition.Type=type; }
        Check(oldWeek == WorldTime.CurrentDate.ElapsedWeeks && SamePosition(npc, unchanged) && npc.GetPrimaryBehavior() == primary,
            "预检失败日期位置不变");
        mgr.Remove(npc.Id); Check(Week().Count==0 && !plane.ContainsNpc(npc.Id),"途中注销不复活");
        var stay=Fixture(1,1); var waiter=Placed(stay,TileId.Zero);
        var isolated=Week().Single();
        Check(isolated.Action is "explore" or "work" && position.GetPosition(waiter.Id).TileId==TileId.Zero,"有速度但孤立的地块只能探索或工作");
        mgr.Remove(waiter.Id);
        var people=Enumerable.Range(0,20).Select(i=>Placed(i<12?plane:stay,i<12?origin:TileId.Zero)).ToArray();
        Speed(people[0],float.NaN);
        Reject<InvalidOperationException>(() => Week(), "单人属性错误不能伪装成成功结算的一周");
        Speed(people[0], 50);
        var many = Week();
        Check(many.Count == 20 && many.All(x => x.Action is "move" or "explore" or "work"), "修复速度后两位面20人正常结算");
        Check(many.Select(x => x.Id).ToHashSet().SetEquals(people.Select(person => person.Id)), "每个NPC只处理一次");
        foreach(var person in people) mgr.Remove(person.Id);
        var timedActor = Placed(plane, origin);
        var timedMove = new BehaviorData { BehaviorId = BehaviorMgr.MoveId, Duration = 2 };
        Check(behavior.AddPrimary(timedActor.Id, timedMove), "秒制移动可以进入主行为槽");
        behavior.OnTick(timedActor, 1);
        Check(!timedMove.IsFinished && position.GetPosition(timedActor.Id).TargetTile == null, "限时移动还剩一秒且没有启动周行程");
        behavior.OnTick(timedActor, 1);
        Check(timedMove.IsFinished && behavior.IsIdle(timedActor.Id), "限时移动按秒自然结束");
        mgr.Remove(timedActor.Id);
    }
}
