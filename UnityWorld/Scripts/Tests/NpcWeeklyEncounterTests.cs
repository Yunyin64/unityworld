using System.Text.Json;
using System.Text.Json.Nodes;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class NpcMovementTests
{
    private const string RewardCard = "ac_explore_surroundings";

    private static void ConfiguredExploration()
    {
        // 修改临时副本，让启动校验、地形引用、授卡和以后用卡都经过游戏实际使用的入口。
        var fixture = Directory.CreateTempSubdirectory("unityworld-weekly-actions-");
        try
        {
            var source = Path.Combine(AppContext.BaseDirectory, "Data");
            var dataDir = Path.Combine(fixture.FullName, "Data");
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(dataDir, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            void SetRefs(string terrain, params string[] encounters)
            {
                var path = Path.Combine(dataDir, "TileDefines", terrain + ".json");
                var definitions = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
                var tile = definitions.Single(node => (string)node["ID"] == terrain)!;
                tile["EncounterRefs"] = JsonSerializer.SerializeToNode(encounters);
                File.WriteAllText(path, definitions.ToJsonString());
            }
            var table = Path.Combine(dataDir, "ExploreEncounters.json");
            void CheckBadConfig(string json, string field, string id)
            {
                File.WriteAllText(table, json);
                var date = WorldTime.CurrentDate;
                try { WorldMgr.Initialize(12345, fixture.FullName); }
                catch (InvalidDataException ex)
                {
                    Check(ex.Message.Contains(id, StringComparison.Ordinal) && ex.Message.Contains(field, StringComparison.OrdinalIgnoreCase),
                        $"错误标明 {field} 和来源 ID {id}，实际为 {ex.Message}");
                    Check(WorldTime.CurrentDate == date, "无效遭遇配置不提交世界日期");
                    return;
                }
                throw new InvalidOperationException("未拒绝无效配置 " + id);
            }
            SetRefs("plain", "test_reward");
            CheckBadConfig("[]", "EncounterRefs", "test_reward");
            CheckBadConfig("""[{"ID":"test_reward","Chance":1.1}]""", "Chance", "test_reward");
            CheckBadConfig("""[{"ID":"test_reward","Chance":1,"BehaviorCardId":"missing_card"}]""", "BehaviorCardId", "missing_card");
            File.WriteAllText(table, """
                [
                  {"ID":"test_reward","Chance":1,"BehaviorCardId":"ac_explore_surroundings"},
                  {"ID":"test_no_card","Chance":1},
                  {"ID":"test_miss","Chance":0,"BehaviorCardId":"ac_explore_surroundings"}
                ]
                """);
            SetRefs("grassland");
            SetRefs("forest", "test_no_card");
            SetRefs("hill", "test_miss");
            SetRefs("basin", "test_miss", "test_reward");

            CultivationRewardTests.WriteWeekFixture(dataDir);
            WorldMgr.Initialize(12345, fixture.FullName);
            var plane = Fixture(7, 7);
            var center = Plane.OffsetToAxial(3, 3);
            RewardTravelAndWork(plane, center);
            LocalFindings(plane, center);
            SameWeekActions(plane, center);
            WeeklyCultivation(plane, center);
            TutorialTimeline(plane, center);
            TutorialExploration(plane, center);
            TrainIsolation(plane, center);
            CultivationRewardTests.Week(plane, center);
            StationaryLifecycle(plane, center);
        }
        finally
        {
            WorldMgr.End();
            if (fixture.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath())
                || !fixture.Name.StartsWith("unityworld-weekly-actions-", StringComparison.Ordinal))
                throw new InvalidOperationException("临时测试目录路径异常：" + fixture.FullName);
            fixture.Delete(recursive: true);
        }
    }

    private static void RewardTravelAndWork(Plane plane, TileId center)
    {
        var mgr = NpcMgr.Instance;
        var actions = mgr.BehaviorSystem;
        var cards = BehaviorMgr.Instance;
        var npc = Placed(plane, center);
        // 出生已持有基础行为卡，区分本次探索新增的实例，保留旧卡的身份和使用记录。
        var initial = cards.GetCards(npc.Id).ToArray();
        var destination = center.Neighbor(0);
        TileValue(plane.GetTile(center), nameof(Tile.TypeId), "plain");
        TileValue(plane.GetTile(destination), nameof(Tile.TypeId), "plain");
        var startDate = WorldTime.CurrentDate;
        var secondary = new BehaviorData { BehaviorId = BehaviorMgr.SocialId, Duration = 3 };
        actions.AddSecondary(npc.Id, secondary);
        Check(actions.TryStartExplore(npc.Id), "只有次要行为也能主动开始探索");
        var pending = npc.GetPrimaryBehavior();
        var position = mgr.PositionSystem.GetPosition(npc.Id);
        Check(pending is { BehaviorId: BehaviorMgr.ExploreId, IsWeeklyManaged: true } && pending.FromTile == center &&
            position.TileId == center && position.TargetTile == null && position.Progress == 0,
            "查询到待结算的原地探索，没有移动距离和进度");
        Check(!actions.TryStartWork(npc.Id) && !actions.TryStartMove(npc.Id, destination) && !actions.TryStartExplore(npc.Id)
            && npc.GetPrimaryBehavior() == pending && SamePosition(npc, position) && WorldTime.CurrentDate == startDate && cards.GetCards(npc.Id).SequenceEqual(initial),
            "占主槽后重复或竞争指令被拒绝，日期、位置和持卡都未变");
        Check(!mgr.PositionSystem.TryPlace(npc.Id, plane.Id.Value, destination), "不能把待结算的探索换到邻格");
        WorldMgr.Tick(1);
        WorldTime.AdvanceWeek();
        Check(secondary.ElapsedTime == 1 && npc.GetPrimaryBehavior() == pending && pending.ElapsedTime == 0 &&
            SamePosition(npc, position) && cards.GetCards(npc.Id).SequenceEqual(initial),
            "经过秒 Tick 与纯历法后，只推进了次要行为的秒数");

        // 周完成通知内的异常会被生产代码隔离，先记录看到的值，回调退出后再做断言。
        var observations = new List<(WorldWeekResult Week, bool Idle, TileId Tile, int Cards)>();
        void Observe(WorldWeekResult week) => observations.Add((week, actions.IsIdle(npc.Id),
            mgr.PositionSystem.GetData(npc.Id).TileId, cards.GetCards(npc.Id).Count));
        var ticks = WorldTime.CurrentTick;
        var seconds = WorldTime.TotalTime;
        WorldMgr.WeekCompleted += Observe;
        WorldMgr.WeekCompleted += Observe;
        try
        {
            var action = Week().Single();
            Check(action.Id == npc.Id && action.Action == "explore" && action.EventId == "test_reward" &&
                action.GrantedCardId == RewardCard && actions.IsIdle(npc.Id) && mgr.PositionSystem.GetData(npc.Id).TileId == center,
                "周探索命中本格的确定事件，原地结束并通知实际所得卡");
        }
        finally { WorldMgr.WeekCompleted -= Observe; WorldMgr.WeekCompleted -= Observe; }
        var granted = cards.GetCards(npc.Id).Single(card => !initial.Contains(card));
        var expected = initial.Append(granted).ToArray();
        Check(granted.OwnerId == npc.Id && granted.DefineId == RewardCard && granted.UsageCount == 0,
            "卡已进入本 NPC 实际持卡列表且尚未使用");
        Check(observations.Count == 2 && observations.All(read => ReferenceEquals(read.Week, WorldMgr.LastWeekResult)
                && read.Idle && read.Tile == center && read.Cards == expected.Length)
            && cards.GetCards(npc.Id).SequenceEqual(expected) && WorldTime.CurrentDate == WorldMgr.LastWeekResult.After,
            "两个完成通知及后续查询都不重复结算");
        Check(WorldTime.CurrentTick == ticks && WorldTime.TotalTime == seconds && secondary.ElapsedTime == 1,
            "过周不推进秒时钟或次要行为");

        Start(npc, destination);
        var first = Week().Single();
        Check(first.Action == "move" && first.Progress == 50 && mgr.PositionSystem.GetData(npc.Id).Progress == 50,
            "第一周走出半程");
        var arrival = Week().Single();
        Check(arrival.Action == "move" && arrival.Progress == 100 && mgr.PositionSystem.GetData(npc.Id).TileId == destination
            && actions.IsIdle(npc.Id) && cards.GetCards(npc.Id).SequenceEqual(expected), "拿卡以后明确走两周，途经必中奖地形也不触发探索");
        CultivationMgr.Instance.AddCultivation(npc, "Ling_XuanRui", 95);
        npc.PracticeData.CurrentRealmId = "ling_qi_refining";
        npc.Stats.SetBase("WuXing", 10);
        var gongFa = npc.GetAllSlots().Single();
        Check(npc.SelectMainGongFa(gongFa.Id).Success, "为工作验收装上未修满的主功法");
        var oldPoints = gongFa.CurrentPoint;
        var realmProgress = npc.PracticeData.RealmProgress;
        const int weeklyPoints = 5;
        int spells = npc.GetAllCards().Count(card => card.DefineId == "card_basic_buff_jin");
        var workDate = WorldTime.CurrentDate;
        Check(actions.TryStartWork(npc.Id) && npc.GetPrimaryBehavior() is { BehaviorId: BehaviorMgr.WorkId, IsWeeklyManaged: true }
            && WorldTime.CurrentDate == workDate,
            "显式工作只登记待执行状态");
        var cultivationReads = new List<(int Points, int Realm, int Cards)>();
        void ReadCultivation(WorldWeekResult _) => cultivationReads.Add((gongFa.CurrentPoint, npc.PracticeData.RealmProgress,
            npc.GetAllCards().Count(card => card.DefineId == "card_basic_buff_jin")));
        WorldMgr.WeekCompleted += ReadCultivation;
        WorldMgr.WeekCompleted += ReadCultivation;
        try { Check(Week().Single().Action == "work", "本周只发出一次工作完成通知"); }
        finally { WorldMgr.WeekCompleted -= ReadCultivation; WorldMgr.WeekCompleted -= ReadCultivation; }
        Check(mgr.PositionSystem.GetData(npc.Id).TileId == destination && actions.IsIdle(npc.Id)
            && cards.GetCards(npc.Id).SequenceEqual(expected) && granted.UsageCount == 0,
            "工作行动不触发探索或授予行为卡");
        ReadCultivation(WorldMgr.LastWeekResult);
        Check(cultivationReads.Count == 3 &&
            cultivationReads.All(read => read == (oldPoints + weeklyPoints, realmProgress + weeklyPoints, spells + 1)),
            "工作同周练功，功法奖励与修为在通知前入账且只发一次");
        npc.RemoveCard(npc.GetAllCards().Single(card => card.Id == gongFa.Id));
        Check(npc.GetMainGongFa() == null && actions.TryStartWork(npc.Id), "空丹田可照常工作");
        Check(Week().Single().Action == "work" && gongFa.CurrentPoint == oldPoints + weeklyPoints &&
            npc.PracticeData.RealmProgress == realmProgress + weeklyPoints, "空丹田工作不增加两类进度");

        // 用刚才真正获得的卡来核实同名 Explore 的两种时钟，而非手动 new 旧行为代替用卡。
        Check(cards.UseCard(npc.Id, granted.Id), "按实际获得的行为卡实例启动秒制探索");
        var oldExplore = actions.GetPrimary(npc.Id);
        Check(oldExplore is { BehaviorId: BehaviorMgr.ExploreId, IsWeeklyManaged: false } && granted.UsageCount == 1 && !actions.IsIdle(npc.Id),
            "主动用探索四方卡进入原秒制探索");
        Check(Week().Count == 0 && actions.GetPrimary(npc.Id) == oldExplore && oldExplore.ElapsedTime == 0
            && cards.GetCards(npc.Id).SequenceEqual(expected) && secondary.ElapsedTime == 1, "世界周跳过旧探索卡和次要行为");
        WorldMgr.Tick(2);
        Check(oldExplore.ElapsedTime == 2 && actions.GetSecondaries(npc.Id).Count == 0 && secondary.IsFinished, "只有秒 Tick 令次要行为结束");
        WorldMgr.Tick(oldExplore.Duration.Value - oldExplore.ElapsedTime);
        Check(oldExplore.IsFinished && actions.IsIdle(npc.Id) && cards.GetCards(npc.Id).SequenceEqual(expected), "探索四方卡依配置秒数自然结束");
        mgr.Remove(npc.Id);
    }

    private static void LocalFindings(Plane plane, TileId center)
    {
        var npc = Placed(plane, center);
        var actions = NpcMgr.Instance.BehaviorSystem;
        var cards = BehaviorMgr.Instance;
        var initial = cards.GetCards(npc.Id).ToArray();
        TileValue(plane.GetTile(center.Neighbor(0)), nameof(Tile.TypeId), "plain");
        foreach (var (terrain, eventId) in new (string, string)[] { ("grassland", null), ("forest", "test_no_card"), ("hill", null) })
        {
            TileValue(plane.GetTile(center), nameof(Tile.TypeId), terrain);
            Check(actions.TryStartExplore(npc.Id), "下周可重新探索 " + terrain);
            var result = Week().Single();
            Check(result.Action == "explore" && result.EventId == eventId && result.GrantedCardId == null
                && NpcMgr.Instance.PositionSystem.GetData(npc.Id).TileId == center && actions.IsIdle(npc.Id)
                && cards.GetCards(npc.Id).SequenceEqual(initial), $"{terrain} 只按本格空引用、无卡事件或零命中率结算");
        }

        // basin 同时有未命中和必中奖两条，选到前者也必须当周收手。
        TileValue(plane.GetTile(center), nameof(Tile.TypeId), "basin");
        var random = GetWeeklyRandom(plane);
        var birthOrder = NpcMgr.Instance.PositionSystem.GetPosition(npc.Id).BirthOrder;
        for (int slot = 0; slot < 2; slot++)
        {
            SelectTestWeek(w => random(birthOrder, w, 4).Range(0, 2) == slot);
            Check(actions.TryStartExplore(npc.Id), "显式探索多个候选事件的同一格");
            int before = cards.GetCards(npc.Id).Count;
            var result = Week().Single();
            bool rewarded = slot == 1;
            Check(result.Action == "explore" && result.EventId == (rewarded ? "test_reward" : null)
                && result.GrantedCardId == (rewarded ? RewardCard : null) && cards.GetCards(npc.Id).Count == before + (rewarded ? 1 : 0),
                "单周选一个本地事件，未命中就不重抽，所得卡与实际增量相同");
        }
        NpcMgr.Instance.Remove(npc.Id);
    }

    private static void SameWeekActions(Plane plane, TileId center)
    {
        TileValue(plane.GetTile(center), nameof(Tile.TypeId), "plain");
        var mgr = NpcMgr.Instance;
        var cards = BehaviorMgr.Instance;
        var explorer = Placed(plane, center);
        var worker = Placed(plane, center);
        var traveler = Placed(plane, center);
        var explorerCards = cards.GetCards(explorer.Id).ToArray();
        var workerCards = cards.GetCards(worker.Id).ToArray();
        var travelerCards = cards.GetCards(traveler.Id).ToArray();
        foreach (var npc in new[] { explorer, worker, traveler })
        {
            CultivationMgr.Instance.AddCultivation(npc, "Ling_XuanRui", 0);
            npc.PracticeData.CurrentRealmId = "ling_qi_refining";
            npc.Stats.SetBase("WuXing", 11);
            Check(npc.SelectMainGongFa(npc.GetAllSlots().Single().Id).Success, "为三种周行动装上正式主功法");
        }
        var destination = center.Neighbor(0);
        Check(mgr.BehaviorSystem.TryStartExplore(explorer.Id) && mgr.BehaviorSystem.TryStartWork(worker.Id),
            "不同 NPC 同时登记原地探索与工作");
        Speed(traveler, 150);
        Start(traveler, destination);
        var week = Week();
        Check(week.Select(r => (r.Id, r.Action)).SequenceEqual(new[] { (explorer.Id, "explore"), (worker.Id, "work"), (traveler.Id, "move") })
            && week[2].Progress == 100 && week.All(r => mgr.BehaviorSystem.IsIdle(r.Id)),
            "同周按出生顺序结算三个人，周末空闲也能区分各自行动");
        Check(cards.GetCards(explorer.Id).Select(card => card.DefineId).SequenceEqual(
                explorerCards.Select(card => card.DefineId).Append(RewardCard))
            && cards.GetCards(worker.Id).SequenceEqual(workerCards) && cards.GetCards(traveler.Id).SequenceEqual(travelerCards)
            && mgr.PositionSystem.GetPosition(explorer.Id).TileId == center && mgr.PositionSystem.GetPosition(worker.Id).TileId == center
            && mgr.PositionSystem.GetPosition(traveler.Id).TileId == destination, "同格只给探索者发卡，移动者独自换格");
        Check(new[] { explorer, worker, traveler }.All(npc =>
            npc.GetMainGongFa()?.CurrentPoint == 6 && npc.PracticeData.RealmProgress == 6),
            "移动、探索和工作都照常结算修炼");
        mgr.Remove(explorer.Id);
        mgr.Remove(worker.Id);
        mgr.Remove(traveler.Id);
    }

    private static void TutorialTimeline(Plane plane, TileId center)
    {
        var manager = NpcMgr.Instance;
        var cultivation = CultivationMgr.Instance;
        var player = manager.Birth(manager.CreatePlayerBirthContext());
        var other = Placed(plane, center);
        int events = 0;
        void OnWeek(WorldWeekResult result) => events++;
        var world = WorldTime.CurrentDate;
        var lastWeek = WorldMgr.LastWeekResult;
        WorldMgr.WeekCompleted += OnWeek;
        try
        {
            Check(manager.PositionSystem.TryPlace(player.Id, plane.Id.Value, center) &&
                manager.BehaviorSystem.TryStartWork(other.Id), "另一个角色有待结算的工作");
            var otherBefore = manager.PositionSystem.GetPosition(other.Id);
            var work = other.GetPrimaryBehavior();
            var start = new WorldDate(49);
            long startingAge = player.AgeWeeks;
            var train = TrainMgr.Instance.Create(player, start, "opening");
            var practice = BehaviorMgr.Instance.GetCards(player.Id).Single(card => card.DefineId == "Behavior_practice");
            int frames = 0;
            var empty = BehaviorMgr.Instance.RunPractice(player, practice.Id, _ => frames++);
            Check(empty.Result == null && !string.IsNullOrWhiteSpace(empty.Issue) && frames == 0 &&
                practice.UsageCount == 0 && train.ElapsedWeeks == 0, "空丹田不录制、不耗时、不消耗行为");
            var book = player.GetAllSlots().Single();
            Check(player.SelectMainGongFa(book.Id).Success, "保存开局主功法");
            // 这里验证跨年完整时序。给闭关中新增的伤势留出空间，避免提前收功。
            player.Stats.AddModifier("SpMax", StatModifier.Override(19, "完整闭关验收"));
            PracticeStage recorded = null;
            long sequence = 0;
            var run = BehaviorMgr.Instance.RunPractice(player, practice.Id, frame =>
            {
                recorded ??= frame;
                Check(ReferenceEquals(recorded, frame) && frame.CurrentTick == frames &&
                    frame.IsFinished == (frames == frame.MaxTicks), "开场、每个完整 Tick 和末帧来自同一场闭关");
                foreach (var e in frame.DrainPresentationEvents())
                    Check(e.Tick == frames && e.Sequence == ++sequence, "回放事件按原始 Tick 和顺序完整取出");
                Check(train.CurrentDate == start && practice.UsageCount == 0 && book.CurrentPoint == 0,
                    "取完末帧之前不提交耗周、次数或进度");
                frames++;
            });
            var result = run.Result ?? throw new InvalidOperationException(run.Issue);
            var stage = recorded ?? throw new InvalidOperationException("未记录闭关开场");
            Check(StoryMgr.Instance.KarmaCount(player.Id) == 1 && StoryMgr.Instance.GetPending(player) == null,
                "闭关不抽取或补发新手事件");
            Check(frames == stage.MaxTicks + 1 && sequence > 0 && stage.CompletedWeeks == result.DurationWeeks &&
                stage.BasePoints == result.BasePoints && stage.OperationPoints == result.OperationPoints &&
                train.ElapsedWeeks == result.DurationWeeks && practice.UsageCount == 1,
                "开始操作返回前已经录完并提交，播放无需再推进时间或发放收益");
            int gained = book.CurrentPoint;
            var after = start.AfterWeeks(result.DurationWeeks);
            Check(ReferenceEquals(cultivation.SettlePractice(stage).Result, result) && practice.UsageCount == 1 &&
                train.ElapsedWeeks == result.DurationWeeks && train.CurrentDate == after &&
                gained == result.MethodGain && player.PracticeData.RealmProgress == result.RealmGain,
                "重复收功只提交一次，教程独立跨年");
            Check(player.AgeWeeks == startingAge + result.DurationWeeks, "培养闭关跨年只按实际耗周计龄");

            // 改装一本新书，将移动收益与刚才的运转分开核对。
            var stale = cultivation.PreparePractice(player, practice.Id).Stage!;
            stale.Run();
            cultivation.AddCultivation(player, "Ling_XuanRui", 0);
            var next = player.GetAllSlots().Last();
            Check(player.SelectMainGongFa(next.Id).Success, "移动前换主功法");
            var rejected = cultivation.SettlePractice(stale);
            Check(rejected.Result == null && rejected.Issue.Contains("主功法已变化") && stale.Settlement == null,
                "换书后不能提交旧功法的闭关");
            Check(train.CurrentDate == after && practice.UsageCount == 1 && next.CurrentPoint == 0 &&
                book.CurrentPoint == gained && player.PracticeData.RealmProgress == result.RealmGain,
                "无效收功不记耗周、使用次数、功法点或境界修为");
            player.Stats.SetBase("WuXing", 10);
            Speed(player, 50);
            var destination = center.Neighbor(0);
            Check(!train.Move(start, destination) && manager.BehaviorSystem.IsIdle(player.Id),
                "过期日期不能占用移动行为槽");
            Check(TrainMgr.Instance.GetByNpcId(other.Id) == null &&
                train.Move(after, destination) && manager.BehaviorSystem.IsMoving(player.Id) &&
                manager.PositionSystem.GetData(player.Id) is { MoveState: NpcTypes.MoveState.Walking, Progress: 50 } &&
                !train.Move(after) && next.CurrentPoint == 5 &&
                train.CurrentDate == after.AfterWeeks(1), "只接受本人本周的行程，不重复结算旧指令");
            Speed(player, 0);
            Check(!train.Move(after.AfterWeeks(1)) && train.CurrentDate == after.AfterWeeks(1) && next.CurrentPoint == 5 &&
                manager.BehaviorSystem.IsMoving(player.Id) && manager.PositionSystem.GetData(player.Id) is { MoveState: NpcTypes.MoveState.Walking, Progress: 50 },
                "零速保留行程，不消耗培养周或练功");
            Check(player.AgeWeeks == startingAge + result.DurationWeeks + 1,
                "过期收功、重复行程和零速受阻不耗周，真实半程只加一周");
            Speed(player, 50);
            Check(train.Move(after.AfterWeeks(1)) && manager.BehaviorSystem.IsIdle(player.Id) &&
                manager.PositionSystem.GetPosition(player.Id).TileId == destination && next.CurrentPoint == 10 &&
                book.CurrentPoint == gained && player.PracticeData.RealmProgress == result.RealmGain + 10,
                "第二周真实到达，移动共两周基础练功，旧功法不再增长");
            var done = after.AfterWeeks(2);
            Check(!train.Move(done) && train.CurrentDate == done && manager.BehaviorSystem.IsIdle(player.Id) &&
                next.CurrentPoint == 10 && events == 0 && WorldTime.CurrentDate == world &&
                ReferenceEquals(lastWeek, WorldMgr.LastWeekResult) && SamePosition(other, otherBefore) &&
                other.GetPrimaryBehavior() == work && work.ElapsedTime == 0,
                "到达后不自动决策，无额外练功、不驱动其他人物及世界周事件");
            var finished = TrainMgr.Instance.Finish(train.Id);
            Check(ReferenceEquals(finished, train) && finished.ElapsedWeeks == result.DurationWeeks + 2 &&
                TrainMgr.Instance.GetByNpcId(player.Id) == null && TrainMgr.Instance.GetById(train.Id) == null &&
                manager.BehaviorSystem.TryStartWork(player.Id) && next.CurrentPoint == 10 && WorldTime.CurrentDate == world,
                "结束教程后本人立即可用，不补跑培养耗周");
        }
        finally
        {
            WorldMgr.WeekCompleted -= OnWeek;
            manager.Remove(player.Id);
            manager.Remove(other.Id);
        }
    }

    private static void TutorialExploration(Plane plane, TileId center)
    {
        var npcs = NpcMgr.Instance;
        var actions = BehaviorMgr.Instance;
        var cultivation = CultivationMgr.Instance;
        var stories = StoryMgr.Instance;
        var world = WorldTime.CurrentDate;
        var previous = WorldMgr.LastWeekResult;
        var duration = BehaviorCardDataMgr.Instance.Get("Behavior_explore");
        Check(duration.DurationWeeks == 4, "正式基础探索耗时四周");
        foreach (string mode in new[] { "empty", "normal", "cap" })
        {
            var player = npcs.Birth(npcs.CreatePlayerBirthContext());
            var other = npcs.Birth(new BirthContext());
            int original = duration.DurationWeeks;
            try
            {
                Check(npcs.PositionSystem.TryPlace(player.Id, plane.Id.Value, center), "探索者已落地");
                var start = new WorldDate(1);
                var train = TrainMgr.Instance.Create(player, start, "opening");
                var held = actions.GetCards(player.Id).Single(card => card.DefineId == "Behavior_explore");
                var selected = actions.GiveCard(player.Id, held.DefineId);
                var foreign = actions.GiveCard(other.Id, held.DefineId);
                var practice = actions.GetCards(player.Id).Single(card => card.DefineId == "Behavior_practice");
                Check(TrainMgr.Instance.GetByNpcId(other.Id) == null &&
                    train.Explore(foreign.Id, start).StoryId == null &&
                    train.Explore(practice.Id, start).StoryId == null &&
                    train.Explore(held.Id, new WorldDate(0)).StoryId == null &&
                    !actions.UseCard(player.Id, held.Id), "非本人、未持有、错卡、过期快照和秒制入口均不能探索");
                Check(npcs.BehaviorSystem.AddPrimary(player.Id, new BehaviorData { BehaviorId = BehaviorMgr.PracticeId, Duration = 1 }) &&
                    train.Explore(held.Id, start).StoryId == null, "主行为忙碌时不能探索");
                npcs.BehaviorSystem.InterruptPrimary(player.Id);
                Check(train.CurrentDate == start && stories.KarmaCount(player.Id) == 1 && held.UsageCount == 0 &&
                    selected.UsageCount == 0 && foreign.UsageCount == 0, "失败保留时间、池和所有卡次数");

                var book = player.GetAllSlots().Single();
                if (mode != "empty") Check(player.SelectMainGongFa(book.Id).Success, "装备真实主功法");
                if (mode == "cap")
                {
                    // 此世界只读临时目录中的定义，结束后还原该夹具供其他用例使用。
                    duration.DurationWeeks = 2;
                    book.CurrentPoint = CultivationDefineMgr.Instance.Get(book.DefineId).MaxPoint - 7;
                    player.PracticeData.RealmProgress = player.PracticeData.CurrentRealm!.ProgressRequired - 3;
                }
                int points = book.CurrentPoint, realm = player.PracticeData.RealmProgress;
                int weeks = mode == "cap" ? 2 : 4;
                int gain = mode == "cap" ? 7 : mode == "normal" ? 20 : 0;
                int realmGain = mode == "cap" ? 3 : gain;
                var outcome = train.Explore(selected.Id, start);
                var prompt = stories.GetPending(player);
                Check(outcome.StoryId == "tutorial_wolf" && prompt.CardId == selected.Id && prompt.Options.Single().Text == "迎战" &&
                    stories.KarmaCount(player.Id) == 0 && selected.UsageCount == 1 && held.UsageCount == 0 &&
                    train.CurrentDate == start.AfterWeeks(weeks) && train.ElapsedWeeks == weeks &&
                    book.CurrentPoint == points + gain && player.PracticeData.RealmProgress == realm + realmGain,
                    $"探索 {mode} 仅推进本人日期，四周基础收益或两周分别封顶");
                Check(train.Explore(selected.Id, start).StoryId == null &&
                    train.Explore(held.Id, train.CurrentDate).StoryId == null &&
                    cultivation.PreparePractice(player, practice.Id).Stage == null &&
                    !train.Move(train.CurrentDate) &&
                    ReferenceEquals(prompt, stories.GetPending(player)) && selected.UsageCount == 1 && held.UsageCount == 0 &&
                    npcs.PositionSystem.GetPosition(player.Id).TileId == center && WorldTime.CurrentDate == world &&
                    ReferenceEquals(WorldMgr.LastWeekResult, previous), "待答时不能连点、闭关或移动，不触发世界周");
                TrainMgr.Instance.Finish(train.Id);
                Check(stories.GetPending(player) == null && prompt.Scripts.Count == 0 &&
                    !stories.TryChooseOption(player, prompt, "tutorial_wolf_fight").Accepted,
                    "结束培养释放待答，旧按钮不能再触发战斗");
            }
            finally
            {
                duration.DurationWeeks = original;
                npcs.Remove(player.Id);
                npcs.Remove(other.Id);
            }
        }
    }

    private static void TrainIsolation(Plane plane, TileId center)
    {
        var npcs = NpcMgr.Instance;
        var trains = TrainMgr.Instance;
        var stories = StoryMgr.Instance;
        var actor = npcs.Birth(npcs.CreatePlayerBirthContext());
        var other = Placed(plane, center);
        var worker = Placed(plane, center);
        try
        {
            Check(npcs.PositionSystem.TryPlace(actor.Id, plane.Id.Value, center), "培养对象已落地");
            var book = actor.GetAllSlots().Single();
            Check(actor.SelectMainGongFa(book.Id).Success, "培养对象拥有可练习的主功法");
            var cards = BehaviorMgr.Instance.GetCards(actor.Id);
            var explore = cards.Single(card => card.DefineId == "Behavior_explore");
            var practice = cards.Single(card => card.DefineId == "Behavior_practice");
            var start = WorldTime.CurrentDate;
            var first = trains.Create(actor);
            var second = trains.Create(other, new WorldDate(7), "opening");
            Check(first.Id != second.Id && first.NpcId == actor.Id && second.NpcId == other.Id &&
                ReferenceEquals(trains.GetById(first.Id), first) && ReferenceEquals(trains.GetByNpcId(other.Id), second) &&
                ReferenceEquals(trains.Create(actor, new WorldDate(99)), first) && first.StartDate == start &&
                first.Explore(explore.Id, start).StoryId == null && first.ElapsedWeeks == 0 && explore.UsageCount == 0 &&
                stories.KarmaCount(actor.Id) == 0 && stories.KarmaCount(other.Id) == 1,
                "同一修士重取原培养，两人按各自定义开局，普通培养不会自动遇狼");

            Speed(other, 50);
            Start(other, center.Neighbor(0));
            var beforeMove = npcs.PositionSystem.GetPosition(other.Id);
            var movement = other.GetPrimaryBehavior();
            long actorAge = actor.AgeWeeks, otherAge = other.AgeWeeks, workerAge = worker.AgeWeeks;
            var wound = worker.GainCard("card_wound_severe");
            npcs.BackpackSystem.GetData(worker.Id).PendingWounds.Add(wound.Id, null);
            Check(npcs.BehaviorSystem.TryStartWork(worker.Id), "世界修士准备工作");
            var worked = Week().Single();
            Check(actor.AgeWeeks == actorAge && other.AgeWeeks == otherAge &&
                worker.AgeWeeks == workerAge + 1 && worker.HealthData.WoundLossWeeks == 2,
                "世界周只结算世界修士的年龄和伤损");
            var worldDate = WorldTime.CurrentDate;
            Check(worked.Action == "work" && worked.Id == worker.Id &&
                first.CurrentDate == start && second.ElapsedWeeks == 0 && book.CurrentPoint == 0 &&
                other.GetPrimaryBehavior() == movement && SamePosition(other, beforeMove), "世界周只结算世界修士，不替培养对象练功或移动");
            Check(second.Move(second.CurrentDate) && npcs.BehaviorSystem.IsMoving(other.Id) &&
                npcs.PositionSystem.GetData(other.Id) is { MoveState: NpcTypes.MoveState.Walking, Progress: 50 } &&
                second.CurrentDate == new WorldDate(8) && first.CurrentDate == start && WorldTime.CurrentDate == worldDate,
                "推进一名修士的培养不改变另一轮培养或世界日期");

            // 使用同一个人物、同一张卡和相同日期，只替换培养轮次。
            var stage = CultivationMgr.Instance.PreparePractice(actor, practice.Id).Stage!;
            stage.Run();
            Check(ReferenceEquals(trains.Finish(first.Id), first) && trains.Finish(first.Id) == null,
                "一轮培养只结束一次");
            var renewed = trains.Create(actor, start, "opening");
            var stale = CultivationMgr.Instance.SettlePractice(stage);
            Check(renewed.Id != first.Id && stale.Result == null && stale.Issue.Length > 0 && stage.Settlement == null &&
                first.Explore(explore.Id, start).StoryId == null && !first.Move(start) &&
                book.CurrentPoint == 0 && practice.UsageCount == 0 && explore.UsageCount == 0 &&
                renewed.ElapsedWeeks == 0 && stories.KarmaCount(actor.Id) == 1, "旧闭关和旧指令都不能提交到新一轮");
            var trainingWound = actor.GainCard("card_wound_severe");
            npcs.BackpackSystem.GetData(actor.Id).PendingWounds.Add(trainingWound.Id, null);
            Check(renewed.Explore(explore.Id, start).StoryId == "tutorial_wolf" && renewed.ElapsedWeeks == 4 &&
                second.ElapsedWeeks == 1 && stories.KarmaCount(other.Id) == 1 && WorldTime.CurrentDate == worldDate,
                "新一轮可以正常探索，耗时和抽取记录互不影响");
            Check(actor.AgeWeeks == actorAge + 4 && actor.HealthData.WoundLossWeeks == 8 && other.AgeWeeks == otherAge + 1 &&
                worker.AgeWeeks == workerAge + 1 && worker.HealthData.WoundLossWeeks == 2,
                "换轮不重设年龄，移动和探索分别计入本人，世界角色不随培养结算");
            var prompt = stories.GetPending(actor);
            npcs.Remove(actor.Id);
            Check(trains.GetById(renewed.Id) == null && trains.GetByNpcId(actor.Id) == null &&
                trains.Create(actor) == null && stories.GetPending(actor) == null && prompt.Scripts.Count == 0 &&
                ReferenceEquals(trains.GetById(second.Id), second), "注销修士只释放本人培养和待答，旧对象不可再次培养");
            Check(trains.Finish(second.Id) == second && npcs.BehaviorSystem.IsIdle(other.Id) &&
                !second.Move(second.CurrentDate, center.Neighbor(0)), "培养结束时解除未完成行程，旧指令不能重新占槽");
        }
        finally
        {
            if (npcs.GetById(actor.Id) != null) npcs.Remove(actor.Id);
            npcs.Remove(other.Id);
            npcs.Remove(worker.Id);
        }
    }

    private static void WeeklyCultivation(Plane plane, TileId center)
    {
        var manager = NpcMgr.Instance;
        var actions = manager.BehaviorSystem;
        var npc = Placed(plane, center);
        var other = manager.Birth(new BirthContext());
        var cultivation = CultivationMgr.Instance;
        cultivation.AddCultivation(npc, "Ling_XuanRui", 0);
        int maxPoint = CultivationDefineMgr.Instance.Get("Ling_XuanRui").MaxPoint;
        cultivation.AddCultivation(npc, "Ling_XuanRui", maxPoint - 2);
        var methods = npc.GetAllSlots();
        npc.PracticeData.CurrentRealmId = "ling_qi_refining";
        Check(npc.GetMainGongFa() == null && !other.TrySetPracticeGongFa(methods[0].Id),
            "获得功法不会自动装书，其他角色无法选中");
        Check(npc.TrySetPracticeGongFa(methods[0].Id), "按卡实例选择第一本同名功法");
        var copy = npc.PracticeData.Clone();
        copy.NowGongFaCardIds.Clear();
        Check(npc.GetNowGongFaData() == methods[0] && copy.CurrentRealmId == "ling_qi_refining" &&
            npc.GetMainGongFa() == null && cultivation.AddProgress(npc, 5) == 0,
            "保留独立选择记录和境界，空丹田不按记录练功");
        Check(npc.SelectMainGongFa(methods[0].Id).Success, "正式装备第一册");

        npc.Stats.SetBase("WuXing", 10);
        npc.Stats.SetBase("QiGan", 19);
        manager.CultivationSystem.GetData(npc.Id).Affinity = new ElementalAffinity
            { Jin = 100, Mu = 100, Shui = 100, Huo = 100, Tu = 100 };
        Check(plane.GetEffectiveAura(center).Total == 5, "闭关测试格五行有效灵气总浓度为 5");

        long age = npc.AgeWeeks;
        WorldMgr.Tick(1);
        WorldTime.AdvanceWeek();
        Check(npc.AgeWeeks == age && methods[0].CurrentPoint == 0 && npc.PracticeData.RealmProgress == 0,
            "秒更新和纯周历都不结算修炼");
        const string meditation = "ac_practice_meditate";
        var meditationCard = BehaviorMgr.Instance.GiveCard(npc.Id, meditation);
        Check(meditationCard != null && BehaviorMgr.Instance.UseCard(npc.Id, meditationCard.Id), "按持有实例启动秒制闭关卡");
        var practice = actions.GetPrimary(npc.Id);
        Check(practice.BehaviorId == BehaviorMgr.PracticeId, "秒制行为保留修炼标识");
        Check(Week().Count == 0 && actions.GetPrimary(npc.Id) == practice && practice.ElapsedTime == 0 &&
            methods[0].CurrentPoint == 5 && npc.PracticeData.RealmProgress == 5, "旧秒制行为只产生正常周收益");
        Week();
        Check(methods[0].CurrentPoint == 10 && npc.PracticeData.RealmProgress == 10, "没有真实运转不产生额外修为");
        plane.PlaneAuraBonus.Jin = 10;
        Week();
        plane.PlaneAuraBonus.Jin = 0;
        Check(methods[0].CurrentPoint == 15 && npc.PracticeData.RealmProgress == 15, "改变地块灵气不再额外放大周收益");
        actions.InterruptPrimary(npc.Id);
        Check(actions.TryStartWork(npc.Id) && Week().Single().Action == "work" &&
            npc.PracticeData.RealmProgress == 20, "中断秒制行为后工作周仍然练功");
        Check(actions.AddPrimary(npc.Id, new BehaviorData { BehaviorId = BehaviorMgr.PracticeId, Duration = 1 }), "开始可自然结束的闭关");
        WorldMgr.Tick(1);
        Check(npc.SelectMainGongFa(methods[1].Id).Success && npc.GetNowGongFaData() == methods[0],
            "换装同名第二册后，旧选择仍保留但不接收进度");
        Week();
        Check(methods[0].CurrentPoint == 20 && methods[1].CurrentPoint == maxPoint &&
            npc.PracticeData.RealmProgress == 22, "功法只剩两点，日常修为只加实际增长的两点");
        Week();
        Check(npc.PracticeData.RealmProgress == 22, "满功法零收益");
        Check(npc.SelectMainGongFa(methods[0].Id).Success, "切回第一册");
        Check(cultivation.AddProgress(npc, 75) == 75, "第一册补至入门前五点");
        int limit = npc.PracticeData.CurrentRealm!.ProgressRequired;
        npc.PracticeData.RealmProgress = limit - 2;
        cultivation.SettleWeek(npc);
        Check(methods[0].CurrentPoint == 100 && npc.PracticeData.RealmProgress == limit,
            "境界只剩两点时功法正常加五点并跨过节点");
        cultivation.SettleWeek(npc);
        Check(methods[0].CurrentPoint == 105 && npc.PracticeData.RealmProgress == limit, "境界满后只练功法");
        cultivation.AddProgress(npc, maxPoint - methods[0].CurrentPoint - 70);
        npc.PracticeData.RealmProgress = limit - 70;
        Check(cultivation.AddProgress(npc, 90) == 70 && methods[0].CurrentPoint == maxPoint &&
            npc.PracticeData.RealmProgress == limit, "同时封顶，溢出不再增加修为");
        cultivation.AddCultivation(npc, "Ling_XuanRui", 0);
        var fresh = npc.GetAllSlots().Last();
        Check(npc.SelectMainGongFa(fresh.Id).Success, "使用未练满的主功法检查死亡跳过");
        manager.HealthSystem.GetData(npc.Id).IsAlive = false;
        Check(npc.TrySetPracticeGongFa(methods[0].Id) && Week().Count == 0 &&
            fresh.CurrentPoint == 0, "已死亡角色跳过修炼");
        GongFaMgr.Instance.Remove(methods[0].Id);
        npc.RemoveCard(npc.GetAllCards().Single(card => card.Id == methods[0].Id));
        Check(!npc.GongFaData.AllSlotCardIds.Contains(methods[0].Id) &&
            !npc.GongFaData.ActiveSlotCardIds.Contains(methods[0].Id) &&
            npc.PracticeData.NowGongFaCardIds.Count == 0, "功法对象已经移除时，删卡仍清理全部功法索引");
        manager.Remove(npc.Id);
        manager.Remove(other.Id);
    }
}
