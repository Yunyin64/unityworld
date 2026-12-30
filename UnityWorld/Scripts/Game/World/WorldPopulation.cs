using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.World;

/// <summary>正式新局的人物和组织安置。读档只恢复各自的实例表与名册。</summary>
public static class WorldPopulation
{
    internal static void FailPlacement(string key, string reason) =>
        throw new InvalidDataException($"创世安置失败 {key}：{reason}");

    /// <summary>先沿用原开局落点接收首位成员，再安置世界人口。调用方随后开启首位成员的培养。</summary>
    public static (Sect PlayerSect, Npc Actor) CreateOpening()
    {
        var plane = PlaneMgr.Instance.MainPlane;
        var player = SectMgr.Instance.Create(GlobalSettingMgr.Instance!.GetString("OpeningSectId"));
        var actor = plane.SpawnPlayer();
        if (!player.TryAddMember(actor)) FailPlacement(player.DefineId, $"首位修士 {actor.Id} 无法入册。");

        var catalog = GameDataMgr.Instance.MapCatalog;
        var regions = RegionMgr.Instance.GetByPlane(plane.Id.Value).OrderBy(r => r.GenerationIndex)
            .Select(r => (r.Anchor, Template: catalog.Regions[r.DefineId])).ToArray();
        var plans = new List<(RandomNpcEntry Entry, TileId Tile, Sect? Owner)>();
        var npcs = NpcMgr.Instance;
        var definitions = SectDefineMgr.Instance;
        Rng Stream(string key) => new MapRandom(WorldTime.RandomSeed, "population", key, 0).Stream;

        // 地区内是相对轴坐标。相同模板的多个地区各自贡献一组真实落点。
        var sectSites = regions.SelectMany(r => (r.Template.SectLayout ?? []).Select(p =>
            (p.Value, Tile: r.Anchor + new TileId(p.Key.dq, p.Key.dr)))).ToLookup(p => p.Value, p => p.Tile);
        var npcSites = regions.SelectMany(r => (r.Template.NpcLayout ?? []).Select(p =>
            (p.Value, Tile: r.Anchor + new TileId(p.Key.dq, p.Key.dr)))).ToLookup(p => p.Value, p => p.Tile);

        void Place(Npc npc, TileId tile, Sect? owner)
        {
            if (npc == null || !npcs.PositionSystem.TryPlace(npc.Id, plane.Id.Value, tile))
                FailPlacement(owner?.DefineId ?? "独立人物", $"人物无法落在 {tile}。");
            if (owner != null && !owner.TryAddMember(npc))
                FailPlacement(owner.DefineId, $"人物 {npc.Id} 无法入册。");
        }

        foreach (var npc in NpcDefineMgr.Instance.GetAll().OrderBy(n => n.ID, StringComparer.Ordinal))
        {
            string key = "npc/" + npc.ID;
            foreach (var tile in WorldMapGenerator.PopulationSites(plane, key, npc.InitialPlacement,
                         npcSites[npc.ID].ToArray(), Stream(key)))
                Place(npcs.BirthFixed(npc), tile, null);
        }
        foreach (var define in definitions.GetAll().OrderBy(s => s.ID, StringComparer.Ordinal))
        {
            string key = "sect/" + define.ID;
            var random = Stream(key);
            foreach (var center in WorldMapGenerator.PopulationSites(plane, key, define.InitialPlacement,
                         sectSites[define.ID].ToArray(), random))
            {
                var sect = SectMgr.Instance.Create(define.ID);
                foreach (var group in define.FixedMembers)
                {
                    var sites = Reachable(plane, center, group.Radius);
                    var template = NpcDefineMgr.Instance.Get(group.NpcDefineId);
                    for (int i = 0; i < group.Count; i++)
                        Place(npcs.BirthFixed(template), sites[random.Range(0, sites.Count)], sect);
                }
                foreach (var group in define.RandomMembers)
                {
                    int count = random.Range(group.MinCount, (group.MaxCount ?? group.MinCount) + 1);
                    var sites = Reachable(plane, center, group.Radius);
                    for (int i = 0; i < count; i++)
                        plans.Add((group, sites[random.Range(0, sites.Count)], sect));
                }
            }
        }
        for (int i = 0; i < definitions.IndependentNpcs.Length; i++)
        {
            var group = definitions.IndependentNpcs[i];
            string key = $"IndependentNpcs[{i}]";
            foreach (var tile in WorldMapGenerator.PopulationSites(plane, key, group.InitialPlacement, [], Stream(key)))
                plans.Add((group, tile, null));
        }

        // 先让指定人物持有自己的特质，再统一分配剩余份额。随机人物不占用仙苗榜位。
        var traits = TalentMgr.Instance.DrawWorldTraits(plans.Count, Stream("traits"));
        for (int i = 0; i < plans.Count; i++)
        {
            var (entry, tile, owner) = plans[i];
            var context = new BirthContext();
            context.Set("NpcType", entry.NpcType);
            context.Set("InitAge", entry.InitAge);
            context.Set("InitRealmId", entry.RealmId);
            context.Set("TrainingTags", entry.Tags.ToArray());
            context.Set("InitTraits", traits[i]);
            Place(npcs.Birth(context), tile, owner);
        }
        return (player, actor);
    }

    // 按步行距离向外扩展，不能隔着河或山壁落在另一侧。每次选格后保留原候选，允许同格。
    private static List<TileId> Reachable(Plane plane, TileId center, int radius)
    {
        var tiles = new List<TileId> { center };
        if (radius == 0) return tiles;
        var seen = new HashSet<TileId> { center };
        int first = 0;
        for (int step = 0; step < radius && first < tiles.Count; step++)
        {
            int end = tiles.Count;
            for (; first < end; first++)
                foreach (var neighbor in tiles[first].Neighbors())
                    if (seen.Add(neighbor) && plane.CanWalk(neighbor)) tiles.Add(neighbor);
        }
        return tiles;
    }
}
