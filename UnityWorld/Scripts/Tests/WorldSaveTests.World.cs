using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static void RestoreCalendar()
    {
        WorldTime.Initialize(97);
        var previous = WorldTime.Calendar;
        int weeks = 0, terms = 0;
        previous.WeekAdvanced += _ => weeks++;
        previous.SolarTermChanged += _ => terms++;
        var undo = WorldTime.Restore(new SaveModel.WorldRecord
        {
            RandomSeed = 73, ElapsedWeeks = 49, CurrentTick = 12, DeltaTime = .25f, TotalTime = 3,
            IssuedIds = [], LastPlaneId = 1,
            PlayerSectId = 7, ActiveNpcId = 11, TrainId = 22
        });
        Check(WorldTime.CurrentDate is { Year: 4000, WeekOfYear: 50, PeriodKind: WorldPeriodKind.NewYearsEve } &&
            WorldTime.RandomSeed == 73 && WorldTime.CurrentTick == 12 && WorldTime.DeltaTime == .25f &&
            WorldTime.TotalTime == 3 && weeks == 0 && terms == 0, "恢复除夕及物理时钟，不补发周历通知");
        WorldTime.Calendar.WeekAdvanced += _ => weeks++;
        WorldTime.Calendar.SolarTermChanged += _ => terms++;
        WorldTime.AdvanceWeek();
        Check(WorldTime.CurrentDate is { Year: 4001, WeekOfYear: 1 } && weeks == 1 && terms == 0 &&
            WorldTime.CurrentTick == 12, "下一周正常跨年，新年和除夕都没有节气");
        undo();
        Check(WorldTime.Calendar == previous && WorldTime.RandomSeed == 97, "中断恢复可交还原时钟");
    }

    private static void RestoreLuck()
    {
        var file = NewFile();
        var saved = new SoulData(123) { Guid = 71, NI = 94, BirthTime = new DateTime(2025, 4, 5) };
        var reward = new GongFaRewardData();
        reward.Candidates.Add(1, ["乙", "甲"]);
        SaveMgr.WithRecords(file, true, () =>
        {
            SaveMgr.Write("Npc", "Soul", saved);
            SaveMgr.Write("Reward", "Drawn", reward);
        });

        (int birth, int explore, int roll) Resume(int seed)
        {
            var undo = WorldTime.Restore(file.World, new Rng(seed));
            SoulData soul = default;
            SaveMgr.WithRecords(file, false, () =>
            {
                soul = SaveMgr.Read<SoulData>("Npc", "Soul");
                Check(soul.Guid == 71 && soul.NI == 94 && soul.ME == saved.ME && soul.BirthTime == saved.BirthTime,
                    "实例编号与灵魂种子不同，不能靠编号重抽人物");
                Check(SaveMgr.Read<GongFaRewardData>("Reward", "Drawn").GetCandidates(1).SequenceEqual(["乙", "甲"]),
                    "已抽定候选不随未来随机源改变");
            });
            int birth = PlaneSystemNpc.CreateRandom(0, 3, 0, 1).Range(0, int.MaxValue);
            int explore = PlaneSystemNpc.CreateRandom(0, 3, 4, 4).Range(0, int.MaxValue);
            int roll = soul.Random(0, int.MaxValue);
            undo();
            return (birth, explore, roll);
        }
        var first = Resume(1);
        var second = Resume(2);
        Check(first == Resume(1) && first.birth == second.birth && first.explore != second.explore &&
            first.roll != second.roll, "指定不同后续随机输入时仅未决结果变化，出生取数仍固定");
    }

    private static void RestoreIssuance()
    {
        // 相同种子从头取数可以确定性地撞上两枚历史编号。
        var original = new Rng(71);
        int departed = original.NewId(), lostReward = original.NewId();
        int[] issued = Rng.IssuedIds();
        int next = original.NewId();
        for (int load = 0; load < 2; load++)
        {
            Rng.ResetIds(issued);
            int resumed = new Rng(71).NewId();
            Check(resumed == next && resumed != departed && resumed != lostReward,
                "重复恢复避开已离开角色和已失去奖励卡，读档后的额外发号不会串局");
        }
        WorldMgr.End();
        Check(new Rng(71).NewId() == departed && PlaneIdGenerator.LastIssued == 1, "新局不受旧编号影响");
    }

    private static void WorldRoundTrip(string directory)
    {
        RestoreCalendar();
        RestoreIssuance();
        RestoreLuck();
        // 文件头有效，进入管理器读取时才发现缺表，验证已安装的时钟和编号能一并清理。
        var broken = NewFile();
        SaveMgr.WriteFile(directory, "缺表", broken);
        Reject<InvalidDataException>(() => WorldMgr.Load(directory, "缺表"));
        Check(WorldTime.RandomSeed == 97 && !WorldMgr.IsSavingOrLoading &&
            WorldMgr._domains.Count == 0 && WorldMgr._gameplays.Count == 0 &&
            NpcMgr.Instance == null && SectMgr.Instance == null && PlaneMgr.Instance == null &&
            RegionMgr.Instance == null && LandMarkMgr.Instance == null &&
            AuraDaoMgr.Instance == null, "读档装配失败释放两组管理器和地图查询");

        var dataRoot = StoryOptionTests.WriteFixture(directory);
        PrepareEraFixture(dataRoot);
        WorldMgr.Initialize(12345, directory);
        WorldMgr.Start();
        HealthGameplayTests.CheckManager();
        Check(PlaneMgr.Instance.Count == 1 && PlaneMgr.Instance.MainPlane.Id.Value == 0,
            "失败后可以开新局，且只创建一个主大陆");
        Reject<InvalidOperationException>(() => WorldMgr.Load(directory, "缺表"));
        Check(PlaneMgr.Instance.Count == 1, "已有世界时拒绝用另一个档覆盖现场");

        var planes = PlaneMgr.Instance;
        var main = planes.MainPlane;
        var spot = main.Tiles.Values.First(tile => tile.RegionId.HasValue && !tile.LandMarkId.HasValue);
        var region = RegionMgr.Instance.GetAt(0, spot.Id);
        var landmarks = LandMarkMgr.Instance;
        var definition = GameDataMgr.Instance.MapCatalog.LandMarks.Values.First(mark => !mark.IsSingleton);
        var first = landmarks.Prepare(main, spot, definition.ID, fromLandMarkGroup: true);
        var second = landmarks.Prepare(main, spot, definition.ID, fromLandMarkGroup: true);
        landmarks.Publish(first, spot);
        landmarks.Publish(second, spot);
        second.IsActive = false;
        spot.OrderLandMarks([second.Id, first.Id]);
        int[] regionMarks = region.LandMarkIds.ToArray();
        string[] sources = spot.Modifiers.Select(modifier => modifier.SourceId).ToArray();
        float mainOrigin = WorldMgr.AuraDaoMgr.GetOrigin(0, TileId.Zero).Huo;
        spot.BlockAllMovement = true;
        spot.AllowedMovement = [];
        var sub = planes.CreatePlane(new PlaneConfig
        {
            Name = "副位面", Width = 2, Height = 2, TimeFlowRate = 3, AuraBonus = new TileAura { Huo = 4 },
            InitialTiles = [new Tile(TileId.Zero, new TileAura { Huo = 10 })]
        });
        var water = sub.GetTile(TileId.Zero);
        water.Water = new MapWater { Kind = "river", BodyId = "试验河", Width = 2, IncomingMask = 4, OutDirection = 3 };
        water.Environment = new MapEnvironment { Temperature = .375, Elevation = .5, Moisture = .75 };
        water.AllowedMovement = ["boat"];
        water.CurrentAura.Huo = 7;
        water.AddModifier(new TileModifier("余火", "火源17",
            new TileAura { Jin = 0, Mu = 0, Shui = 0, Huo = 2, Tu = 0 }, 5) { RemainingTime = 2 });
        for (int id = 11; id <= 13; id++)
        {
            planes.NpcSystem.PlaceMember(sub.Id, id, true);
            planes.NpcSystem.RemoveMemberFromAll(id);
        }
        sub.Seal();
        var removed = planes.CreateSubPlane("已销毁").Id;
        Check(planes.Destroy(removed), "准备已经销毁的副位面");
        var sect = SectMgr.Instance.Create("opening");
        WorldTime.Advance(.25f);
        WorldTime.AdvanceWeek();
        int departedNpc = NpcMgr.Instance.Soul.NewId();
        int spentRewardCard = CardMgr.Instance.Soul.NewId();
        var actors = PrepareActors();
        var verifyPools = PrepareStoryPools();
        var verifyQueue = PrepareStoryQueue();
        var talents = PrepareTalentRoster();
        // 让当前修士排在后面，防止读档从名册首位或仙苗来源推算当前培养对象。
        var recruit = TalentMgr.Instance.Recruits.Single();
        var actor = NpcMgr.Instance.GetById(actors.NpcId);
        Check(sect.TryAddMember(recruit) && sect.TryAddMember(actor), "已招仙苗与当前修士依次入册");
        var train = TrainMgr.Instance.Create(actor, new WorldDate(49));
        train.AdvanceTo(new WorldDate(53), practiceSettled: true);
        int itemCount = ItemMgr.Instance.Count;
        int[] history = Rng.IssuedIds();
        WorldMgr.Save(directory, "地图", sect.Id, actor.Id, train.Id);
        WorldMgr.End();
        Check(HealthMgr.Instance == null && SectMgr.Instance == null, "结束时清空健康玩法与组织");
        var header = WorldMgr.Load(directory, "地图", directory);
        HealthGameplayTests.CheckManager();
        var restoredSect = SectMgr.Instance.GetById(header.PlayerSectId);
        Check(header.PlayerSectId == sect.Id && header.ActiveNpcId == actor.Id && header.TrainId == train.Id &&
            restoredSect != sect && restoredSect.GetMemberIds().SequenceEqual([recruit.Id, actor.Id]) &&
            TalentMgr.Instance.Recruits.Single().Id == recruit.Id, "组织和名册保持原编号，仍在培养后加入的成员");
        var resumed = TrainMgr.Instance.GetById(header.TrainId.Value);
        Check(resumed != train && resumed.Id == train.Id && resumed.DefineId == train.DefineId &&
            resumed == TrainMgr.Instance.GetByNpcId(header.ActiveNpcId.Value) &&
            resumed.Actor == NpcMgr.Instance.GetById(header.ActiveNpcId.Value) &&
            resumed.StartDate.ElapsedWeeks == 49 && resumed.CurrentDate.ElapsedWeeks == 53 && resumed.ElapsedWeeks == 4 &&
            WorldTime.CurrentDate.ElapsedWeeks == 1, "培养与修士索引指向本局同一轮，个人过年不推进世界周历");
        actors.Verify();
        talents.Verify();
        Check(ItemMgr.Instance.Count == itemCount, "全世界的物品实例没有重复生成");
        Check(Rng.IssuedIds().SequenceEqual(history) && history.Contains(departedNpc) &&
            history.Contains(spentRewardCard), "未在场的角色和奖励卡编号仍然保留");
        var loaded = PlaneMgr.Instance;
        Check(loaded.Count == 2 && loaded.MainPlane.TileCount == 40_000 &&
            loaded.MainPlane.GenerationResult == null && loaded.GetPlaneById(removed) == null,
            "读档不重跑大陆生成，不恢复已销毁位面");
        Check(WorldTime.CurrentDate.ElapsedWeeks == 1 && WorldTime.CurrentTick == 1 &&
            WorldTime.TotalTime == .25f && WorldTime.RandomSeed == 12345, "装配完成后仍然是保存时的两种时钟");
        var restored = loaded.GetPlaneById(sub.Id);
        Check(restored.State == PlaneTypes.PlaneState.Sealed && restored.TimeFlowRate == 3 &&
            restored.PlaneAuraBonus.Huo == 4 && restored.NpcCount == 0 && restored.NpcData.NextBirthOrder == 3,
            "封印、时间流速、元气加成及离场后的入位面序号");
        var river = restored.GetTile(TileId.Zero);
        Check(river.Water is { BodyId: "试验河", Width: 2, IncomingMask: 4, OutDirection: 3 } &&
            river.Environment.Temperature == .375 && river.AllowedMovement.SequenceEqual(["boat"]) &&
            restored.GetTile(new TileId(1, 0)).AllowedMovement == null, "跨位面保留水文、环境、显式通行与继承状态");
        var cell = TileMgr.Instance.GetTile(0, spot.Id);
        var area = RegionMgr.Instance.GetById(region.Id);
        Check(cell == loaded.MainPlane.GetTile(spot.Id) && cell.TypeId == spot.TypeId &&
            cell.BlockAllMovement && cell.AllowedMovement.Count == 0 && !loaded.MainPlane.CanWalk(spot.Id) &&
            cell.RegionId == area.Id && RegionMgr.Instance.GetAt(0, spot.Id) == area &&
            area.OwnedTiles.SetEquals(region.OwnedTiles), "地块和地区反查指向本局原编号对象，显式禁止不能退回默认通行");
        Check(cell.LandMarkIds.SequenceEqual([second.Id, first.Id]) && area.LandMarkIds.SequenceEqual(regionMarks) &&
            LandMarkMgr.Instance.GetById(second.Id) is { IsActive: false } mark && mark.Position == spot.Id,
            "格内主次顺序与地区登记顺序各自还原，停用地标不重新启用");
        var dao = WorldMgr.AuraDaoMgr;
        Check(cell.Modifiers.Select(modifier => modifier.SourceId).SequenceEqual(sources) &&
            dao.GetOrigin(0, TileId.Zero).Huo == mainOrigin && dao.GetOrigin(restored.Id, TileId.Zero).Huo == 10 &&
            river.CurrentAura.Huo == 7 && dao.CalculateBalance()[BaseElementType.Huo] == -3 &&
            dao.GetImbalanceWeight(BaseElementType.Huo) == 3, "多地标不重复加修正，同坐标保留各自原初值和火元气偏差");
        Check(river.Modifiers.Single() is { Id: "余火", SourceId: "火源17", Duration: 5, RemainingTime: 2 },
            "修正来源与剩余时间没有重开");
        // 用刚恢复的对象再保存一轮，检查由特质和功法提供的贡献不会越存越多。
        WorldMgr.Save(directory, "地图", restoredSect.Id, actors.NpcId, resumed.Id);
        restored.Unseal();
        WorldMgr.TileSystemAura.Tick(restored, .5f);
        dao.OnTick(.5f);
        Check(river.CurrentAura.Huo == 8 && river.Modifiers.Single().RemainingTime == 1.5f &&
            dao.GetImbalanceWeight(BaseElementType.Huo) == 2, "半秒只结算一次，原初值仍为 10");
        Check(loaded.CreateSubPlane("后续").Id.Value == removed.Value + 1, "后续位面编号跨过已销毁的位面");
        _ = NpcMgr.Instance.Soul.NewId();
        WorldMgr.End();
        WorldMgr.Load(directory, "地图", directory);
        HealthGameplayTests.CheckManager();
        actors.Verify();
        talents.Verify();
        Check(Rng.IssuedIds().SequenceEqual(history) && PlaneIdGenerator.LastIssued == removed.Value &&
            PlaneMgr.Instance.GetPlaneById(sub.Id).GetTile(TileId.Zero).CurrentAura.Huo == 7,
            "再次读同一档时舍弃上次读档后的发号和元气变化");
        actors.Continue(sub.Id);
        verifyQueue();
        verifyPools();
        talents.AdvanceEra();
        WorldMgr.End();
        SectRoundTrip(directory);
        HealthGameplayTests.RoundTrip(directory);
    }
}
