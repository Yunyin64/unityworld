using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static string PopulationSnapshot()
    {
        var npcs = NpcMgr.Instance;
        return JsonSerializer.Serialize(new
        {
            Sects = SectMgr.Instance.GetAll().OrderBy(s => s.Id).Select(s =>
                new { s.Id, s.DefineId, s.Name, s.CreatedWeek, s.FoundedWeek, Members = s.GetMemberIds() }),
            Npcs = npcs.GetAll().OrderBy(n => n.Id).Select(n =>
            {
                var p = npcs.PositionSystem.GetPosition(n.Id);
                var a = n.GetAffinity();
                return new
                {
                    n.Id, Bio = npcs.BioSystem.GetData(n.Id), Appearance = npcs.AppearanceSystem.GetData(n.Id),
                    n.AgeWeeks, n.PracticeData.CurrentRealmId, n.PracticeData.RealmProgress, npcs.CultivationSystem.GetData(n.Id).TrainingTags,
                    a.Jin, a.Mu, a.Shui, a.Huo, a.Tu, p.PlaneId, p.TileId.Q, p.TileId.R, p.BirthOrder,
                    Traits = npcs.TraitSystem.GetTraits(n.Id).Select(t => t.Id.ToString()).Order(),
                    Field = n.GetFieldIds(), Reserve = n.GetReserveIds(),
                    Cards = n.GetAllCards().Select(c => new { c.Id, c.DefineId })
                };
            }),
            Stock = TalentMgr.Instance.Stock.Select(t => new { t.Trait.ID, t.Available, t.Pending, t.Recruited }),
            Roster = TalentMgr.Instance.Candidates.Select(c => c.Capture())
        });
    }

    private static void PopulationRoundTrip(string directory)
    {
        WorldMgr.Initialize(12345);
        WorldMgr.Start();
        Check(PlaneMgr.Instance.MainPlane.NpcCount == 0 && !SectMgr.Instance.GetAll().Any(), "纯地图不生人");
        PopulationSiteTests.Run(PlaneMgr.Instance.MainPlane);
        var candidates = TalentMgr.Instance.Candidates.ToArray();
        WorldPopulation.CreateOpening();
        Check(candidates.SequenceEqual(TalentMgr.Instance.Candidates) && TalentMgr.Instance.Recruits.Count == 0 &&
            !TrainMgr.Instance.GetAll().Any() && WorldTime.CurrentDate.ElapsedWeeks == 0, "创世不动仙苗、不耗周、不开培养");
        var first = PopulationSnapshot();
        WorldMgr.End();

        WorldMgr.Initialize(12345);
        WorldMgr.Start();
        var (player, actor) = WorldPopulation.CreateOpening();
        Check(first == PopulationSnapshot(), "同种子重开应复现人物、位置和名册");
        var plane = PlaneMgr.Instance.MainPlane;
        var npcs = NpcMgr.Instance;
        var sects = SectMgr.Instance;
        var initial = GlobalSettingMgr.Instance.GetList("InitialCardIds").EnumerateArray().Select(x => x.GetString()).ToArray();
        Check(player.GetMemberIds().SequenceEqual([actor.Id]) && actor.GetAllSlots().Any() &&
            plane.NpcCount == npcs.Count && sects.GetAll().All(s => s.FoundedWeek == null), "首位修士保留功法，创世无人自动建宗");
        foreach (var npc in npcs.GetAll().Where(n => n != actor))
        {
            Check(npc.GetAllCards().Select(c => c.DefineId).SequenceEqual(initial) && npc.GetMainGongFa() == null &&
                npc.GetFieldIds().Count == 0 && npc.GetReserveIds().Count == 0 &&
                npc.GetAllSlots().Count == 0 && !npc.ValidateBackpackLayout().Success && npc.PracticeData.RealmProgress == 0 &&
                npc.AgeWeeks > 0 && npcs.TraitSystem.GetTraits(npc.Id, "personality").Count == 1, $"人物 {npc.Id} 空构筑与先天资料");
            Check(plane.GetNpcIdsAt(npcs.PositionSystem.GetPosition(npc.Id).TileId).Contains(npc.Id), "同格查询返回本人");
        }
        var regions = RegionMgr.Instance.GetByDefine(plane.Id.Value, "region_taihang").ToArray();
        var groups = new HashSet<int>();
        foreach (var region in regions)
        {
            var center = region.Anchor + new TileId(1, 0);
            var group = sects.GetAll().Single(s => s.DefineId == "mountain_fellows" && s.GetMemberIds().All(id =>
                npcs.PositionSystem.GetPosition(id).TileId.DistanceTo(center) <= 1));
            Check(groups.Add(group.Id) && group.MemberCount is >= 2 and <= 4 &&
                plane.GetTile(center).LandMarkIds.Count > 0, "同一地区模板分别生成同修并保留古观星台");
        }
        var school = sects.GetAll().Single(s => s.DefineId == "taihang_sword");
        var members = school.GetMemberIds();
        var elder = npcs.GetById(members[0]);
        var sword = npcs.PositionSystem.GetPosition(elder.Id).TileId;
        Check(regions.Length > 0 && regions.Any(r => r.Anchor + new TileId(1, 1) == sword) &&
            elder.GetName() == "陆明川" && elder.PracticeData.CurrentRealmId == "ling_golden_core" &&
            members.Count is >= 3 and <= 5 && members.Skip(1).All(id =>
                npcs.GetById(id).PracticeData.CurrentRealmId == "ling_foundation" &&
                npcs.CultivationSystem.GetData(id).TrainingTags.SequenceEqual(["火"]) &&
                npcs.PositionSystem.GetPosition(id).TileId.DistanceTo(sword) <= 2), "固定金丹与随机同门落在试剑台附近");
        var cave = RegionMgr.Instance.GetByDefine(plane.Id.Value, "lake_mountain").Single().Anchor + new TileId(4, 1);
        var hermit = plane.GetNpcIdsAt(cave).Single(id => npcs.GetById(id).GetName() == "许微");
        Check(sects.GetByMember(hermit).Length == 0, "地区预摆人物独立入世");
        var free = npcs.GetAll().Where(n => sects.GetByMember(n.Id).Length == 0 && n.Id != hermit).ToArray();
        Check(free.Count(n => n.PracticeData.CurrentRealmId == "ling_qi_refining") is >= 36 and <= 48 &&
            free.Count(n => n.PracticeData.CurrentRealmId == "ling_foundation") is >= 8 and <= 12, "散修独立计数");
        int moved = members[1], left = members[2];
        var from = npcs.PositionSystem.GetPosition(moved).TileId;
        var to = npcs.PositionSystem.GetPosition(free[0].Id).TileId;
        Check(npcs.PositionSystem.TryPlace(moved, plane.Id.Value, to) && !plane.GetNpcIdsAt(from).Contains(moved) &&
            plane.GetNpcIdsAt(to).Contains(moved) && school.RemoveMember(left), "存档前改派并从名册移出另一人");
        var traveler = free.First(n => npcs.PositionSystem.GetMoveCandidates(n.Id).Count > 1);
        var practice = BehaviorMgr.Instance.GetCards(traveler.Id).Single(c => c.DefineId == "Behavior_practice");
        Check(CultivationMgr.Instance.PreparePractice(traveler, practice.Id).Stage == null, "空构筑持有修炼卡仍不能闭关");
        var destination = npcs.PositionSystem.GetMoveCandidates(traveler.Id)[1];
        Check(npcs.BehaviorSystem.TryStartMove(traveler.Id, destination), "独立散修开始移动");
        var train = player.StartTraining(actor.Id, "opening");
        var expected = PopulationSnapshot();
        var history = Rng.IssuedIds();
        for (int round = 1; round <= 2; round++)
        {
            WorldMgr.Save(directory, "创世", player.Id, actor.Id, train.Id);
            WorldMgr.End();
            var header = WorldMgr.Load(directory, "创世");
            Check(header.PlayerSectId == player.Id && header.ActiveNpcId == actor.Id && header.TrainId == train.Id &&
                TrainMgr.Instance.GetAll().Single().NpcId == actor.Id && WorldTime.CurrentDate.ElapsedWeeks == 0 &&
                history.SequenceEqual(Rng.IssuedIds()) && PopulationSnapshot() == expected, $"创世存读第 {round} 次人物、位置、卡牌、组织与天道库存");
            Check(NpcMgr.Instance.PositionSystem.GetPosition(traveler.Id).TargetTile == destination &&
                PlaneMgr.Instance.MainPlane.GetNpcIdsAt(to).Contains(moved) &&
                SectMgr.Instance.GetByMember(moved).Single().Id == school.Id &&
                SectMgr.Instance.GetByMember(left).Length == 0, "读档恢复位置和现存归属");
        }
        Console.WriteLine($"POPULATION_SAVE_OK sects={SectMgr.Instance.GetAll().Count()} npcs={NpcMgr.Instance.Count} independent={free.Length} groups={groups.Count} swordMembers={members.Count} rounds=2");
        WorldMgr.End();

        WorldMgr.Initialize(12345);
        WorldMgr.Start();
        var (playerId, guardId) = SectTests.CreateMixedPopulation();
        expected = PopulationSnapshot();
        WorldMgr.Save(directory, "混合配装", playerId);
        WorldMgr.End();
        WorldMgr.Load(directory, "混合配装");
        var guard = NpcMgr.Instance.GetById(guardId);
        Check(PopulationSnapshot() == expected && guard.ValidateBackpackLayout().Success &&
            guard.GetMainGongFa()?.DefineId == NpcDefineMgr.Instance.Get("test_npc_a").MainGongFaId,
            "载入正式定义后保留指定成员的配装、随机人数和注销状态");
        Console.WriteLine("MIXED_POPULATION_SAVE_OK");
        WorldMgr.End();
    }

    private static void SectRoundTrip(string directory)
    {
        WorldMgr.Initialize(12345, directory);
        WorldMgr.Start();
        var sect = SectMgr.Instance.Create("opening");
        var other = SectMgr.Instance.Create("opening");
        var first = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        var second = PlaneMgr.Instance.MainPlane.Spawn(new BirthContext());
        Check(sect.TryAddMember(first) && sect.TryAddMember(second), "准备两名尚未开始培养的成员");
        int sectId = sect.Id;
        // 资料使用与定义不同的值，按模板重新创建组织不能通过断言。
        var data = SectMgr.Instance.DataSystem.GetData(sectId);
        data.Name = "松溪";
        data.Description = "同修二人";
        SectMgr.Instance.DataSystem.GetData(other.Id).FoundedWeek = 0;
        WorldMgr.Save(directory, "无人培养", sectId);
        WorldMgr.End();

        var header = WorldMgr.Load(directory, "无人培养", directory);
        sect = SectMgr.Instance.GetById(header.PlayerSectId);
        Check(header.PlayerSectId == sectId && header.ActiveNpcId == null && header.TrainId == null &&
            sect.DefineId == "opening" && sect.Name == "松溪" && sect.Description == "同修二人" &&
            sect.CreatedWeek == 0 && sect.FoundedWeek == null && sect.GetMemberIds().SequenceEqual([first.Id, second.Id]) &&
            SectMgr.Instance.GetById(other.Id) is { MemberCount: 0, FoundedWeek: 0 } && !TrainMgr.Instance.GetAll().Any(),
            "只恢复资料和名册，未建宗和第零周建宗有别，不选首人或创建培养");

        // 只给独立夹具写入建宗事实，世界日期与两轮培养日期各不相同。
        WorldTime.AdvanceWeek();
        SectMgr.Instance.DataSystem.GetData(sectId).FoundedWeek = WorldTime.CurrentDate.ElapsedWeeks;
        var a = sect.StartTraining(first.Id, "opening");
        var b = sect.StartTraining(second.Id);
        a.AdvanceTo(new WorldDate(4), practiceSettled: true);
        b.AdvanceTo(new WorldDate(9), practiceSettled: true);
        StoryMgr.Instance.AddToKarmaPool(second.Id, "shared", 3);
        WorldMgr.Save(directory, "未查看培养", sectId);
        WorldMgr.End();

        // 只修改有效档的绑定，保留完整的组织、修士及培养表。
        var saved = SaveMgr.ReadFile(directory, "未查看培养");
        void RejectBinding(string slot, int playerSectId, int trainId, int problemId)
        {
            var world = JsonSerializer.SerializeToNode(saved.World);
            world[nameof(header.PlayerSectId)] = playerSectId;
            world[nameof(header.ActiveNpcId)] = second.Id;
            world[nameof(header.TrainId)] = trainId;
            SaveMgr.WriteFile(directory, slot, new SaveModel
            {
                World = world.Deserialize<SaveModel.WorldRecord>(), Managers = saved.Managers
            });
            var error = Reject<InvalidDataException>(() => WorldMgr.Load(directory, slot, directory));
            Check(error.Message.Contains(problemId.ToString()) && SectMgr.Instance == null &&
                NpcMgr.Instance == null && TrainMgr.Instance == null && !WorldMgr.IsSavingOrLoading,
                $"{slot} 应指出编号 {problemId} 并清理世界，实际为 {error.Message}");
        }
        RejectBinding("玩家组织不存在", first.Id, b.Id, first.Id);
        RejectBinding("当前修士不在组织中", other.Id, b.Id, second.Id);
        RejectBinding("当前培养与修士不符", sectId, a.Id, a.Id);

        header = WorldMgr.Load(directory, "未查看培养", directory);
        sect = SectMgr.Instance.GetById(header.PlayerSectId);
        var loadedA = TrainMgr.Instance.GetByNpcId(first.Id);
        var loadedB = TrainMgr.Instance.GetByNpcId(second.Id);
        Check(header.PlayerSectId == sectId && header.ActiveNpcId == null && header.TrainId == null &&
            sect.CreatedWeek == 0 && sect.FoundedWeek == 1 && WorldTime.CurrentDate.ElapsedWeeks == 1 &&
            sect.GetMemberIds().SequenceEqual([first.Id, second.Id]) && TrainMgr.Instance.GetAll().Count() == 2,
            "不自动选中任何培养，保留原建宗周、名册和全部培养");
        Check(loadedA.Id == a.Id && loadedA.StartDate == a.StartDate && loadedA.CurrentDate == a.CurrentDate &&
            loadedB.Id == b.Id && loadedB.StartDate == b.StartDate && loadedB.CurrentDate == b.CurrentDate &&
            loadedA.Actor.StoryData.KarmaPool.Contains("tutorial_wolf") &&
            loadedB.Actor.StoryData.KarmaPool.Contains("shared") && sect.StartTraining(second.Id) == loadedB &&
            loadedA.ElapsedWeeks == 4 && loadedB.ElapsedWeeks == 8,
            "未查看的两轮培养各自保留日期与个人故事，再进入乙仍是原轮次");
        Check(StoryMgr.Instance.TriggerStory("trial_visit", loadedB.Actor) && loadedB.Actor.CurrentStory != null,
            "成员乙遇到了需要答复的故事");
        var pending = Reject<InvalidDataException>(() => WorldMgr.Save(directory, "待答未查看", sectId));
        Check(pending.Message.Contains(second.Id.ToString()), "解除绑定不能绕过成员乙的待答故事");
        WorldMgr.End();
    }
}
