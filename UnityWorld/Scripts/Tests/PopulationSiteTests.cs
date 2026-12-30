using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

internal static class PopulationSiteTests
{
    internal static void Run(Plane plane)
    {
        CheckDefinitions();
        IReadOnlyList<TileId> Plan(InitialPlacement rule, params TileId[] fixedSites) =>
            WorldMapGenerator.PopulationSites(plane, "sect/check", rule, fixedSites, new Rng(101));

        var marks = LandMarkMgr.Instance.GetByPlane(plane.Id.Value).Where(mark => plane.CanWalk(mark.Position)).ToArray();
        var landmark = marks.First(mark => GameDataMgr.Instance.MapCatalog.Tiles[plane.GetTile(mark.Position).TypeId].Tags.Count > 0);
        var terrain = plane.GetTile(landmark.Position).TypeId;
        var tag = GameDataMgr.Instance.MapCatalog.Tiles[terrain].Tags.First();
        var rule = new InitialPlacement { TerrainConditions = [terrain], TagConditions = [tag],
            LandMarkConditions = [landmark.DefineId], PerTileChance = 0 };
        var expected = marks.Where(mark => mark.DefineId == landmark.DefineId && plane.GetTile(mark.Position).TypeId == terrain)
            .Select(mark => mark.Position).ToHashSet();
        if (!expected.SetEquals(Plan(rule)) || !plane.GetTile(landmark.Position).LandMarkIds.Contains(landmark.Id))
            throw new InvalidOperationException("未在匹配地标的可走格落位，或选址改写了原地标。");
        rule.TagConditions = ["No:" + tag];
        if (Plan(rule).Count != 0) throw new InvalidOperationException("排除地形标签未生效。");

        var first = landmark.Position;
        var second = plane.Tiles.Keys.First(id => first.DistanceTo(id) > 5 && plane.CanWalk(id));
        var (col, row) = Plane.AxialToOffset(second);
        rule.ForcedPositions = [new() { Col = col, Row = row }];
        rule.NeedCount = 3;
        rule.MinSpacing = 5;
        var filled = Plan(rule, first);
        if (filled.Count != 3 || !filled.Contains(first) || !filled.Contains(second) || filled.Any(id => !plane.CanWalk(id)))
            throw new InvalidOperationException("地区预摆和指定坐标各一处，放宽普通选址条件后只应补足一处。");

        rule.TerrainConditions.Clear();
        rule.TagConditions.Clear();
        rule.LandMarkConditions.Clear();
        rule.PerTileChance = 0.5;
        rule.MinCount = rule.MaxCount = 5;
        var sites = Plan(rule, first);
        if (sites.Count != 5 || !sites.SequenceEqual(Plan(rule, first)) ||
            sites.Where((id, i) => sites.Take(i).Any(previous => id.DistanceTo(previous) < 5)).Any())
            throw new InvalidOperationException("同种子抽选、总数上限或六边形间距不符。");

        try { Plan(new InitialPlacement { NeedCount = 2, MinSpacing = 1000 }, first); }
        catch (InvalidDataException ex) when (ex.Message.Contains("sect/check") && ex.Message.Contains("缺少 1")) { return; }
        throw new InvalidOperationException("保底无法满足时应指出模板和缺口。");
    }

    private static void CheckDefinitions()
    {
        var definitions = SectDefineMgr.Instance;
        var school = definitions.Require("taihang_sword");
        if (definitions.Require("opening").InitialPlacement != null ||
            school.FixedMembers.Single() is not { Count: 1, Radius: 0, NpcDefineId: "taihang_elder" } ||
            school.RandomMembers.Single() is not { NpcType: NpcTypes.NpcType.Human, MinCount: 2, MaxCount: 4,
                RealmId: "ling_foundation", Radius: 2, Tags: ["火"] })
            throw new InvalidOperationException("组织开局定义或两类成员默认值不符。");

        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "GlobalSetting.json")));
        void Reject(string field)
        {
            try { definitions.LoadPopulation(GameDataMgr.Instance.MapCatalog, data.RootElement); }
            catch (InvalidDataException ex) when (ex.Message.Contains(school.ID) && ex.Message.Contains(field)) { return; }
            throw new InvalidOperationException($"未定位组织定义 {school.ID} 的 {field} 错误。");
        }
        school.FixedMembers.Add(new() { NpcDefineId = "missing_npc" });
        Reject("FixedMembers");
        school.FixedMembers.RemoveAt(1);
        school.RandomMembers.Add(new() { RealmId = "missing_realm" });
        Reject("RandomMembers");
        school.RandomMembers[1] = new() { RealmId = "ling_foundation", MinCount = 3, MaxCount = 2 };
        Reject("RandomMembers");
        school.RandomMembers.RemoveAt(1);
    }
}
