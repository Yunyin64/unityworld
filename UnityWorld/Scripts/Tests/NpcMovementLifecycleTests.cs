using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class NpcMovementTests
{
    private static void StationaryLifecycle(Plane plane, TileId center)
    {
        var mgr = NpcMgr.Instance;
        var actions = mgr.BehaviorSystem;
        var cards = BehaviorMgr.Instance;
        var npc = mgr.Birth(new BirthContext());
        var initial = cards.GetCards(npc.Id).ToArray();
        TileValue(plane.GetTile(center), nameof(Tile.TypeId), "plain");
        Check(!actions.TryStartExplore(npc.Id) && !actions.TryStartWork(npc.Id), "未落地不能显式开始原地行动");
        Check(mgr.PositionSystem.TryPlace(npc.Id, plane.Id.Value, center), "实际落在有奖励事件的本格");
        Speed(npc, 0);
        Check(actions.TryStartExplore(npc.Id), "零移速仍可开始探索");
        mgr.HealthSystem.GetData(npc.Id).IsAlive = false;
        Check(Week().Count == 0 && actions.IsIdle(npc.Id)
            && !actions.TryStartWork(npc.Id) && !actions.TryStartExplore(npc.Id) && cards.GetCards(npc.Id).SequenceEqual(initial),
            "死亡后释放绑定，不能发卡或接受新行动");
        mgr.HealthSystem.GetData(npc.Id).IsAlive = true;

        Check(actions.TryStartExplore(npc.Id), "准备在过周前移除来源格");
        var source = plane.GetTile(center);
        plane.RemoveTile(center);
        var blocked = Week().Single();
        Check(blocked.Id == npc.Id && blocked.Action == "blocked:Explore" && actions.IsIdle(npc.Id)
            && mgr.PositionSystem.GetData(npc.Id).TileId == center && cards.GetCards(npc.Id).SequenceEqual(initial),
            "锁定本格消失，探索受阻后当周不再决定或发卡");
        Check(!actions.TryStartWork(npc.Id) && !actions.TryStartExplore(npc.Id), "本格无效时拒绝原地命令");
        plane.SetTile(source);

        Check(actions.TryStartWork(npc.Id), "零移速仍可工作");
        var pending = npc.GetPrimaryBehavior();
        var position = mgr.PositionSystem.GetPosition(npc.Id);
        plane.Seal();
        Check(Week().Count == 0 && npc.GetPrimaryBehavior() == pending && pending.ElapsedTime == 0 &&
            SamePosition(npc, position) && cards.GetCards(npc.Id).SequenceEqual(initial),
            "暂停保留待结算工作和所在格");
        plane.Unseal();
        Check(Week().Single().Action == "work" && actions.IsIdle(npc.Id) && cards.GetCards(npc.Id).SequenceEqual(initial),
            "位面恢复后才完成一次工作");
        plane.Seal();
        Check(!actions.TryStartWork(npc.Id) && !actions.TryStartExplore(npc.Id), "暂停时空闲角色也不能接单");
        plane.Unseal();

        Check(actions.TryStartExplore(npc.Id) && plane.RemoveNpc(npc.Id), "已开始探索的角色离开位面");
        Check(!mgr.PositionSystem.GetData(npc.Id).IsPlaced && actions.IsIdle(npc.Id) && Week().Count == 0
            && cards.GetCards(npc.Id).SequenceEqual(initial), "离位解除原地绑定，原地点的奖励不再发放");
        Check(mgr.PositionSystem.TryPlace(npc.Id, plane.Id.Value, center.Neighbor(0))
            && actions.TryStartWork(npc.Id), "重新落地可以开始新工作");
        mgr.Remove(npc.Id);
        Check(cards.GetCards(npc.Id).Count == 0 && initial.All(card => BehaviorCardMgr.Instance.GetById(card.Id) == null),
            "角色注销后释放随身行为卡及其绑定");
        Check(!actions.TryStartExplore(npc.Id) && !actions.TryStartWork(npc.Id) && Week().Count == 0,
            "注销释放待执行主槽，之后不能以旧 ID 启动");
    }

    private static void FailureBoundaries()
    {
        var mgr=NpcMgr.Instance; var calendar=WorldTime.Calendar;
        var property=typeof(WorldTime).GetProperty(nameof(WorldTime.Calendar));
        try
        {
            property.SetValue(null,new WorldCalendar(long.MaxValue));
            Reject<OverflowException>(()=>WorldMgr.AdvanceWeek(),"最大周数预检");
            Check(WorldTime.CurrentDate.ElapsedWeeks==long.MaxValue && PlaneMgr.Instance.GetAll().Sum(p=>p.NpcCount)==0,"溢出不提交");
        }
        finally { property.SetValue(null,calendar); }

        // 过周开始时确定参与名单。周内正常出生、落地和接取行动，下一周才结算。
        var plane = Fixture();
        var origin = Plane.OffsetToAxial(10, 10);
        var npc = Placed(plane, origin);
        Check(mgr.BehaviorSystem.TryStartWork(npc.Id), "原成员已接取工作");
        var leaving = Placed(plane, origin);
        long leavingAge = leaving.AgeWeeks;
        var injury = npc.GainCard("card_wound_stab");
        mgr.BackpackSystem.GetData(npc.Id).PendingWounds.Add(injury.Id, null);
        long health = npc.GetHealth();
        var observed = new List<long>();
        void ReadHealth(WorldWeekResult _) => observed.Add(npc.GetHealth());
        Npc newcomer = null;
        long initialAge = 0;
        bool workPending = false;
        bool placed = false;
        void OnDateChanged(WorldCalendarTransition _)
        {
            workPending = npc.GetPrimaryBehavior() is { BehaviorId: BehaviorMgr.WorkId, IsWeeklyManaged: true };
            plane.RemoveNpc(leaving.Id);
            newcomer = plane.Spawn(new BirthContext());
            initialAge = newcomer.AgeWeeks;
            placed = mgr.PositionSystem.TryPlace(newcomer.Id, plane.Id.Value, origin)
                && mgr.BehaviorSystem.TryStartWork(newcomer.Id);
        }
        calendar.WeekAdvanced += OnDateChanged;
        WorldMgr.WeekCompleted += ReadHealth;
        WorldMgr.WeekCompleted += ReadHealth;
        bool onlyOriginalWorked;
        try { onlyOriginalWorked = Week().Single() is { Id: var id, Action: "work" } && id == npc.Id; }
        finally
        {
            calendar.WeekAdvanced -= OnDateChanged;
            WorldMgr.WeekCompleted -= ReadHealth;
            WorldMgr.WeekCompleted -= ReadHealth;
        }
        Check(workPending && onlyOriginalWorked && mgr.BehaviorSystem.IsIdle(npc.Id),
            "周历通知先于行动结算，本周只处理原成员");
        Check(placed && newcomer.GetPrimaryBehavior() is { BehaviorId: BehaviorMgr.WorkId, IsWeeklyManaged: true, ElapsedTime: 0 },
            "新成员工作未被提前结算");
        WorldTime.AdvanceWeek();
        WorldMgr.Tick(1f / 60f);
        Check(observed.SequenceEqual([health - 2, health - 2]) && npc.GetHealth() == health - 2 &&
            leaving.AgeWeeks == leavingAge && newcomer.AgeWeeks == initialAge,
            "两次周完成读取、纯日期和帧更新都不补扣，周中新入和离开的角色不计本周");
        mgr.Remove(leaving.Id);
        mgr.Remove(npc.Id);
        var next = Week().Single();
        Check(next.Id == newcomer.Id && next.Action == "work" && mgr.BehaviorSystem.IsIdle(newcomer.Id), "下一周只处理仍在位面的新成员");
        var train = TrainMgr.Instance.Create(newcomer, new WorldDate(48))!;
        var wound = newcomer.GainCard("card_wound_stab");
        mgr.BackpackSystem.GetData(newcomer.Id).PendingWounds.Add(wound.Id, null);
        long beforeTraining = newcomer.AgeWeeks;
        train.AdvanceTo(new WorldDate(50));
        TrainMgr.Instance.Finish(train.Id);
        Check(mgr.BehaviorSystem.TryStartWork(newcomer.Id), "结束培养后回到世界工作");
        Week();
        Check(newcomer.AgeWeeks == beforeTraining + 3 && newcomer.HealthData.WoundLossWeeks == 3,
            "带伤跨年两周，切回世界一周，个人与世界日期差不计入年龄和伤损");
        mgr.Remove(newcomer.Id);
    }
    private static void ReplayAndLifecycle()
    {
        List<string> Run(bool perturb,out int firstId)
        {
            NpcMgr oldMgr=null; Plane oldPlane=null; var transcript=new List<string>(); firstId=0;
            try
            {
                WorldMgr.Initialize(12345); oldMgr=NpcMgr.Instance; oldPlane=PlaneMgr.Instance.MainPlane;
                Check(oldPlane.NpcCount==0 && oldMgr.PositionSystem.RegisteredCount==0 && oldMgr.BehaviorSystem.RegisteredCount==0,"重建没有旧成员位置行为");
                if(perturb)
                {
                    var temp=oldMgr.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
                    Check(oldPlane.NpcCount==0 && oldMgr.PositionSystem.GetPosition(temp.Id)==null,"临时模板不属于位面");
                    for(int i=0;i<3;i++) oldMgr.Birth(new BirthContext());
                    var tiles=oldPlane.Tiles.Values.Reverse().ToArray();
                    foreach(var tile in tiles) oldPlane.RemoveTile(tile.Id);
                    foreach(var tile in tiles) oldPlane.SetTile(tile);
                }
                var people=Enumerable.Range(0,8).Select(_=>oldPlane.Spawn(new BirthContext())).ToArray();
                firstId=people[0].Id;
                foreach(var npc in people) transcript.Add("born:"+oldMgr.PositionSystem.GetPosition(npc.Id).TileId);
                if(perturb) oldMgr._allEntities=oldMgr._allEntities.Reverse().ToDictionary(x=>x.Key,x=>x.Value);
                for(int i=0;i<8;i++)
                    foreach (var action in Week())
                    {
                        var location = oldMgr.PositionSystem.GetPosition(action.Id);
                        transcript.Add($"{location.BirthOrder}:{action.Action}:{location.TileId}:{action.Target}:{action.Progress}:{location.Progress}:{action.EventId}:{action.GrantedCardId}");
                    }
                Check(oldPlane.NpcCount==8,"未落地对象不计入位面人口");
                foreach (var person in people) oldMgr.Remove(person.Id);
                CheckDefaultActionDraws(transcript);
            }
            finally { WorldMgr.End(); }
            Check(oldPlane.NpcCount==0 && oldMgr.PositionSystem.RegisteredCount==0 && oldMgr.BehaviorSystem.RegisteredCount==0,"世界结束释放位面成员和位置行为");
            Reject<InvalidOperationException>(()=>oldPlane.Spawn(new BirthContext()),"不能在已销毁位面出生");
            return transcript;
        }
        var baseline=Run(false,out int oldId); var changed=Run(true,out int newId);
        Check(oldId != newId, "重放实际使用了不同历史实体 ID");
        Check(baseline.Count == changed.Count, "重放记录的条数一致");
        for (int i = 0; i < baseline.Count; i++)
            Check(baseline[i] == changed[i], $"重放第 {i} 条记录不同：{baseline[i]} / {changed[i]}");
        Reject<InvalidOperationException>(()=>WorldMgr.AdvanceWeek(),"未初始化不许过周");
    }
}
