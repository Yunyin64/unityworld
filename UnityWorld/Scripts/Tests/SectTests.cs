using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

/// <summary>用开局修士、试战模板和实际招募的仙苗验证组织与名册。</summary>
internal static class SectTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("组织成员：" + message);
    }

    // 仅在独立存档夹具中指定人数。读档时恢复正式定义，人数和名册仍应取自档案。
    internal static (int PlayerId, int GuardId) CreateMixedPopulation()
    {
        var definitions = SectDefineMgr.Instance;
        var group = definitions.Require("taihang_sword").RandomMembers.Single();
        group.MinCount = 3;
        group.MaxCount = 3;
        group.Radius = 0;
        var placement = definitions.IndependentNpcs.Single(row => row.RealmId == "ling_foundation").InitialPlacement;
        placement.MinCount = placement.MaxCount = 2;
        var (player, _) = WorldPopulation.CreateOpening();
        var npcs = NpcMgr.Instance;
        var sects = SectMgr.Instance;
        var school = sects.GetAll().Single(s => s.DefineId == "taihang_sword");
        var ids = school.GetMemberIds();
        var center = npcs.PositionSystem.GetPosition(ids[0]).TileId;
        Check(ids.Distinct().Count() == 4 && npcs.GetById(ids[0]).PracticeData.CurrentRealmId == "ling_golden_core" &&
            ids.Skip(1).All(id => npcs.GetById(id).PracticeData.CurrentRealmId == "ling_foundation" &&
                npcs.PositionSystem.GetPosition(id).TileId == center), "零半径的一名固定金丹和三名随机筑基同格");
        var free = npcs.GetAll().Where(n => n.PracticeData.CurrentRealmId == "ling_foundation" &&
            sects.GetByMember(n.Id).Length == 0 && n.GetName() != "许微").ToArray();
        Check(free.Length == 2 && npcs.PositionSystem.GetPosition(free[0].Id).TileId !=
            npcs.PositionSystem.GetPosition(free[1].Id).TileId, "独立两处各一人，不占三名同门的配额");
        var guard = npcs.BirthFixed(NpcDefineMgr.Instance.Get("test_npc_a"));
        var plane = PlaneMgr.Instance.MainPlane;
        Check(npcs.PositionSystem.TryPlace(guard.Id, plane.Id.Value, center) && school.TryAddMember(guard) &&
            guard.ValidateBackpackLayout().Success, "另行接收保留完整构筑的指定成员");
        npcs.Remove(ids[1]);
        Check(!plane.GetNpcIdsAt(center).Contains(ids[1]) && !school.HasMember(ids[1]), "注销后离开地格和名册");
        return (player.Id, guard.Id);
    }

    internal static void Run()
    {
        var sects = SectMgr.Instance;
        var npcs = NpcMgr.Instance;
        var trains = TrainMgr.Instance;
        var pool = TalentMgr.Instance;
        var date = WorldTime.CurrentDate;
        int npcCount = npcs.Count, trainCount = trains.GetAll().Count();
        var definition = SectDefineMgr.Instance.Require(GlobalSettingMgr.Instance.GetString("OpeningSectId"));
        var sect = sects.Create(definition.ID);
        var other = sects.Create(definition.ID);
        Check(sect.Id != other.Id && sects.GetById(sect.Id) == sect && sects.GetById(other.Id) == other &&
            sect.DefineId == definition.ID && sect.Name == definition.DisplayName && sect.Description == definition.Description,
            "同一定义产生独立组织，基础资料来自定义");
        Check(sect.CreatedWeek == date.ElapsedWeeks && sect.FoundedWeek == null && sect.MemberCount == 0 &&
            other.MemberCount == 0 && npcs.Count == npcCount && trains.GetAll().Count() == trainCount &&
            WorldTime.CurrentDate == date, "创建空组织不生人、不开培养、不耗周");

        var first = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        var template = NpcDefineMgr.Instance.Get("test_npc_a");
        var trial = npcs.Assemble(template)
            ?? throw new InvalidOperationException("组织夹具未能装配试战角色");
        var guard = npcs.BirthFixed(template);
        var elder = npcs.BirthFixed(new NpcDefine
        {
            ID = "sect_elder", Surname = "白", GivenName = "霜", Gender = NpcTypes.Gender.Female,
            InitAge = 37, InitRealmId = "ling_foundation", InitialTraits = ["diligent"]
        });
        var candidate = pool.Candidates.First();
        var recruit = pool.Recruit(candidate) ?? throw new InvalidOperationException("组织夹具未能招募仙苗");
        try
        {
            Check(!other.TryAddMember(trial) && other.MemberCount == 0, "临时装配的角色不能入册");
            Check(npcs.Add(trial.Id, trial) && npcs.PositionSystem.GetPosition(trial.Id) == null &&
                other.TryAddMember(trial) && sect.MemberCount == 0, "正式登记后无需地图落点即可加入指定组织");
            Check(other.TryAddMember(guard) && guard.GetName() == template.Surname + template.GivenName &&
                guard.PracticeData.CurrentRealmId == template.InitRealmId && guard.GetMainGongFa()?.DefineId == template.MainGongFaId &&
                guard.ValidateBackpackLayout().Success && guard.GetStageCardSnapshot().AllCards.Select(card => card.DefineId)
                    .SequenceEqual(template.InitCardPlacements.Select(entry => entry.Key)), "指定人物正式入世并保留模板构筑");
            Check(other.TryAddMember(elder) && elder.GetName() == "白霜" && elder.GetGender() == NpcTypes.Gender.Female &&
                elder.AgeWeeks == 37 * WorldDate.WeeksPerYear && elder.PracticeData.CurrentRealmId == "ling_foundation" &&
                elder.HasTrait("diligent") && elder.GetMainGongFa() == null && !elder.ValidateBackpackLayout().Success &&
                elder.GetAllCards().Select(card => card.DefineId).SequenceEqual(GlobalSettingMgr.Instance.GetList("InitialCardIds")
                    .EnumerateArray().Select(item => item.GetString())), "空构筑保留身份、性格与基础行为卡，不能直接进战");
            sects.Remove(other.Id);
            Check(sects.GetById(other.Id) == null && !sects.DataSystem.Contains(other.Id) &&
                !sects.MemberSystem.Contains(other.Id) && StatMgr.Instance.GetBlock(other, other.Id) == null &&
                npcs.GetById(trial.Id) == trial && sects.GetById(sect.Id) == sect, "注销组织只释放本组织的状态");

            Check(sect.TryAddMember(first) && !sect.TryAddMember(first) && !pool.Recruits.Contains(first) &&
                !sect.HasMember(recruit.Id) && sect.MemberCount == 1, "开局成员不重复，招募来源与组织归属独立");
            Check(sect.StartTraining(recruit.Id) == null && trains.GetByNpcId(recruit.Id) == null,
                "组织不能直接培养名册外的仙苗");

            var before = sect.GetMemberIds();
            var copy = sects.MemberSystem.GetData(sect.Id).Clone();
            var data = sects.DataSystem.GetData(sect.Id).Clone();
            Check(data.CreatedWeek == sect.CreatedWeek && data.FoundedWeek == null, "基础资料副本保留创建周与未建宗状态");
            data.FoundedWeek = date.ElapsedWeeks;
            Check(data.Clone().FoundedWeek == date.ElapsedWeeks && sect.FoundedWeek == null, "改变副本的建宗周不影响原组织");
            var stock = pool.Stock;
            var bonus = pool.BonusStock;
            int candidates = pool.Candidates.Count, registered = npcs.Count;
            var tile = npcs.PositionSystem.GetPosition(recruit.Id).TileId;
            var cards = recruit.GetAllCardIds().ToArray();
            Check(sect.TryAddMember(recruit) && sect.MemberCount == 2 && sect.HasMember(recruit.Id) &&
                trains.GetByNpcId(recruit.Id) == null, "入册沿用招募所得修士，不自动开启培养");
            Check(before.SequenceEqual([first.Id]) && copy.NpcIds.SequenceEqual([first.Id]),
                "名册快照和副本都保留加入前的独立内容");
            copy.NpcIds = [];
            Check(sect.MemberCount == 2 && sect.HasMember(first.Id), "清空名册副本不影响实际成员");
            Check(npcs.Count == registered && pool.OriginOf(recruit) == candidate && pool.Candidates.Count == candidates &&
                pool.Stock.SequenceEqual(stock) && pool.BonusStock.SequenceEqual(bonus), "入册不重新招募或扣减两种库存");

            var opening = sect.StartTraining(first.Id, "opening");
            var second = sect.StartTraining(recruit.Id);
            Check(opening?.Actor == first && second?.Actor == recruit, "成员各自绑定原有修士");
            var secondDate = second.CurrentDate;
            opening.AdvanceTo(opening.CurrentDate.AfterWeeks(1));
            Check(sect.StartTraining(first.Id) == opening && opening.ElapsedWeeks == 1 &&
                second.CurrentDate == secondDate && WorldTime.CurrentDate == date && sect.FoundedWeek == null,
                "重复请求沿用原轮次，个人培养不推进其他成员和世界，不自动建宗");

            npcs.Remove(first.Id);
            Check(!sect.HasMember(first.Id) && sect.GetMemberIds().SequenceEqual([recruit.Id]) &&
                trains.GetByNpcId(first.Id) == null, "注销修士时清理其名册引用和培养");
            Check(sect.RemoveMember(recruit.Id) && !sect.RemoveMember(recruit.Id) && sect.MemberCount == 0 &&
                sects.GetById(sect.Id) == sect && npcs.GetById(recruit.Id) == recruit &&
                npcs.PositionSystem.GetPosition(recruit.Id).TileId == tile && recruit.GetAllCardIds().SequenceEqual(cards) &&
                pool.OriginOf(recruit) == candidate, "移出最后一人不注销组织，不改变修士的位置、持卡和招募来源");
        }
        finally
        {
            if (sects.GetById(other.Id) != null) sects.Remove(other.Id);
            sects.Remove(sect.Id);
            if (npcs.GetById(first.Id) != null) npcs.Remove(first.Id);
            npcs.Remove(recruit.Id);
            npcs.Remove(trial.Id);
            npcs.Remove(guard.Id);
            npcs.Remove(elder.Id);
        }
    }
}
