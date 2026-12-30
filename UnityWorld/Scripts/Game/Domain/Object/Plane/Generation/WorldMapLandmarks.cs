using System.Globalization;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

public static partial class WorldMapGenerator
{
    // 选址语法只在地图生成中解释，配置对象可以供其他内容类型复用。
    internal static (string Id, bool Exclude, int Radius, bool OrderOnly) ParseLandmarkCondition(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("LandMarkConditions contains an empty condition.");
        bool exclude = text.StartsWith("No:", StringComparison.Ordinal);
        string id = exclude ? text[3..] : text;
        bool orderOnly = id.StartsWith("After:", StringComparison.Ordinal);
        int radius = 0;
        if (orderOnly && !exclude) id = id[6..];
        else if (id.StartsWith("Near(", StringComparison.Ordinal))
        {
            int end = id.IndexOf("):", StringComparison.Ordinal);
            if (end < 0 || !int.TryParse(id.AsSpan(5, end - 5), NumberStyles.None, CultureInfo.InvariantCulture, out radius) || radius < 1)
                throw new InvalidDataException($"Invalid landmark condition '{text}'.");
            id = id[(end + 2)..];
        }
        if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny([':', '(', ')']) >= 0 || (orderOnly && exclude))
            throw new InvalidDataException($"Invalid landmark condition '{text}'.");
        return (id, exclude, radius, orderOnly);
    }

    // 注入固定的遍历顺序供校验使用，生成时则使用种子打乱的遍历顺序解决无依赖竞争。
    internal static IReadOnlyList<LandMarkDefine> OrderInitialLandmarks(IEnumerable<LandMarkDefine> definitions)
    {
        var active = definitions.Where(define => define.InitialPlacement?.IsEnabled == true)
            .ToDictionary(define => define.ID, StringComparer.Ordinal);
        var ordered = new List<LandMarkDefine>();
        var visiting = new List<string>();
        var pending = active.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var id in active.Keys) Visit(id);
        return ordered;

        void Visit(string id)
        {
            if (visiting.Contains(id))
                throw new InvalidDataException($"Landmark placement dependency cycle: {string.Join(" -> ", visiting.SkipWhile(value => value != id).Append(id))}.");
            if (!pending.Remove(id)) return;
            visiting.Add(id);
            foreach (var condition in active[id].InitialPlacement!.LandMarkConditions)
                Visit(ParseLandmarkCondition(condition).Id);
            visiting.RemoveAt(visiting.Count - 1);
            ordered.Add(active[id]);
        }
    }

    /// <summary>基于锁定后的地图和已有作者地标，规划独立地标。</summary>
    private static void ScatterLandmarks(Context c)
    {
        var positions = c.Catalog.LandMarks.Keys.ToDictionary(id => id, _ => new HashSet<TileId>(), StringComparer.Ordinal);
        foreach (var cell in c.World.Cells)
        foreach (var id in cell.PlannedLandMarks())
            positions[id].Add(cell.Id);

        var definitions = c.Catalog.LandMarks.Values.Where(define => define.InitialPlacement?.IsEnabled == true)
            .OrderBy(define => define.ID, StringComparer.Ordinal).ToArray();
        Shuffle(definitions, c.LandmarkRandom.Stream);
        // 先给仍有保底缺口的定义安排空间。明确声明的地标依赖仍需先完成规划。
        var prioritized = definitions.OrderByDescending(define =>
            (define.InitialPlacement!.NeedCount ?? 0) > positions[define.ID].Count);
        foreach (var define in OrderInitialLandmarks(prioritized))
        {
            var placement = define.InitialPlacement!;
            var existing = positions[define.ID];
            int authored = existing.Count;
            int cap = placement.MaxCount ?? int.MaxValue;
            if (authored > cap) c.Fail("landmarks", $"{define.ID}: {authored} author placements exceed MaxCount {cap}.");
            var random = c.Random("landmarks/" + define.ID).Stream;
            var siteConditions = placement.LandMarkConditions.Select(ParseLandmarkCondition).Where(rule => !rule.OrderOnly).ToArray();
            var acceptedTypes = c.Catalog.Tiles.Values.Where(tile => MatchesTerrainAndTags(placement, tile))
                .Select(tile => tile.ID).ToHashSet(StringComparer.Ordinal);
            var candidates = c.World.Cells.Where(cell => cell.LandMarkDefineId == null && !cell.HasForcedLandmark &&
                AllowsInitialLandmarks(c, cell)).ToArray();
            Shuffle(candidates, random);
            var eligible = candidates.Where(cell => acceptedTypes.Contains(cell.TileDefineId) &&
                siteConditions.All(rule => Within(cell.Id, positions[rule.Id], rule.Radius) != rule.Exclude))
                .Select(cell => cell.Id).ToArray();

            int available = define.IsSingleton ? (c.Singletons.Contains(define.ID) ? 0 : 1) : candidates.Length;
            var sites = ScatterSites(placement, candidates.Select(cell => cell.Id), eligible,
                existing, available, random, define.ID, c.World.Diagnostics);
            foreach (var id in sites)
            {
                var cell = c.World.Cells[c.Index(id)];
                cell.AddPlannedLandMark(define.ID);
                cell.HasGeneratedLandMark = true;
                if (define.IsSingleton) c.Singletons.Add(define.ID);
            }
            int need = placement.NeedCount ?? 0;
            if (existing.Count < need)
            {
                int free = candidates.Count(cell => cell.LandMarkDefineId == null);
                string limit = define.IsSingleton && c.Singletons.Contains(define.ID)
                    ? "IsSingleton already reserved"
                    : free == 0 ? "no writable sites remain under occupancy and region settings"
                    : $"{free} writable sites remain, all blocked by MinSpacing {placement.MinSpacing}";
                c.Fail("landmarks", $"{define.ID}: NeedCount {need}, placed {existing.Count}, missing {need - existing.Count}; {limit} in this attempt.");
            }
        }
    }

    /// <summary>创世人物使用已发布地图的可步行地格，地标只影响选址，不占用人物名额。</summary>
    internal static IReadOnlyList<TileId> PopulationSites(Plane plane, string key, InitialPlacement? placement,
        IReadOnlyList<TileId> authored, Rng random)
    {
        var sites = authored.ToList();
        if (placement != null)
            foreach (var point in placement.ForcedPositions)
                sites.Add(Plane.OffsetToAxial(point.Col, point.Row));
        foreach (var id in sites)
            if (!plane.CanWalk(id)) WorldPopulation.FailPlacement(key, $"预设位置 {id} 不可步行。");
        if (placement?.IsEnabled != true) return sites;
        if (sites.Count > placement.MaxCount)
            WorldPopulation.FailPlacement(key, $"预设数量 {sites.Count} 超过 MaxCount {placement.MaxCount}。");
        if (sites.Count == placement.MaxCount || (!placement.EnablesOrdinaryPlacement && sites.Count >= placement.NeedCount))
            return sites;

        var existing = sites.ToHashSet();
        var candidates = plane.Tiles.Keys.Where(id => !existing.Contains(id) && plane.CanWalk(id))
            .OrderBy(id => id.R).ThenBy(id => id.Q).ToArray();
        Shuffle(candidates, random);
        var types = GameDataMgr.Instance.MapCatalog.Tiles.Values.Where(tile => MatchesTerrainAndTags(placement, tile))
            .Select(tile => tile.ID).ToHashSet(StringComparer.Ordinal);
        var rules = placement.LandMarkConditions.Select(ParseLandmarkCondition).Where(rule => !rule.OrderOnly)
            .Select(rule => (rule.Radius, rule.Exclude, Positions: LandMarkMgr.Instance.GetByPlane(plane.Id.Value)
                .Where(mark => mark.IsActive && mark.DefineId == rule.Id).Select(mark => mark.Position).ToHashSet())).ToArray();
        var eligible = candidates.Where(id => types.Contains(plane.GetTile(id).TypeId) &&
            rules.All(rule => Within(id, rule.Positions, rule.Radius) != rule.Exclude)).ToArray();
        sites.AddRange(ScatterSites(placement, candidates, eligible, existing, candidates.Length, random, key));
        if (sites.Count < placement.NeedCount)
            WorldPopulation.FailPlacement(key, $"NeedCount {placement.NeedCount}，已放置 {sites.Count}，缺少 {placement.NeedCount - sites.Count}。");
        return sites;
    }

    // 地标和人物共用同一套逐格抽取、间距、数量截取与保底规则。仅返回本次新增落点。
    private static List<TileId> ScatterSites(InitialPlacement placement, IEnumerable<TileId> candidates, TileId[] eligible,
        HashSet<TileId> existing, int available, Rng random, string key, MapGenerationDiagnostics? diagnostics = null)
    {
        int authored = existing.Count;
        int cap = placement.MaxCount ?? int.MaxValue;
        var rolled = Array.Empty<TileId>();
        if (placement.EnablesOrdinaryPlacement)
            rolled = placement.PerTileChance is > 0 and < 1
                ? eligible.Where(id => random.Range(0f, 1f) < placement.PerTileChance.Value).ToArray()
                : eligible;
        var selected = SelectSites(rolled, existing, placement.MinSpacing, available);
        int possible = authored + selected.Count;
        int normal = possible;
        if (possible > cap)
        {
            int lower = Math.Max(authored, placement.MinCount ?? 0);
            normal = lower + random.Range(0, cap - lower + 1);
            selected.RemoveRange(normal - authored, possible - normal);
        }
        existing.UnionWith(selected);
        int conditionFill = FillNeed(eligible);
        int fallback = FillNeed(candidates);
        if (diagnostics != null)
        {
            if (placement.MinCount is int preferred && normal < preferred)
                diagnostics.Warnings.Add($"{key}: normal placements {normal} below MinCount {preferred}.");
            var metrics = diagnostics.Metrics;
            key = "landmarks." + key;
            metrics[key + ".authored"] = authored;
            metrics[key + ".eligible"] = eligible.Length;
            metrics[key + ".rolled"] = rolled.Length;
            metrics[key + ".possible"] = possible;
            metrics[key + ".normal"] = normal;
            metrics[key + ".conditionFill"] = conditionFill;
            metrics[key + ".fallback"] = fallback;
            metrics[key + ".total"] = existing.Count;
        }
        return selected;

        int FillNeed(IEnumerable<TileId> pool)
        {
            int missing = Math.Min(available - selected.Count, (placement.NeedCount ?? 0) - existing.Count);
            var extra = SelectSites(pool.Where(id => !existing.Contains(id)), existing, placement.MinSpacing, missing);
            existing.UnionWith(extra);
            selected.AddRange(extra);
            return extra.Count;
        }
    }

    private static bool AllowsInitialLandmarks(Context c, GeneratedCell cell) =>
        cell.RegionIndex is int region ? c.Catalog.Regions[c.World.Regions[region].DefineId].AllowInitialLandMarks
            : cell.Source == TileGenerationSource.Fill && !cell.IsFixed;

    private static bool MatchesTerrainAndTags(InitialPlacement placement, TileDefine tile)
    {
        var allowed = placement.TerrainConditions.Where(value => !value.StartsWith("No:", StringComparison.Ordinal));
        return (!allowed.Any() || allowed.Contains(tile.ID)) && !placement.TerrainConditions.Contains("No:" + tile.ID) &&
            placement.TagConditions.All(value => value.StartsWith("No:", StringComparison.Ordinal)
                ? !tile.Tags.Contains(value[3..]) : tile.Tags.Contains(value));
    }

    private static List<TileId> SelectSites(IEnumerable<TileId> pool, HashSet<TileId> existing, int spacing, int limit)
    {
        var selected = new List<TileId>();
        if (limit <= 0) return selected;
        var occupied = spacing > 1 ? new HashSet<TileId>(existing) : null;
        foreach (var cell in pool)
        {
            if (occupied != null && Within(cell, occupied, spacing - 1)) continue;
            selected.Add(cell);
            occupied?.Add(cell);
            if (selected.Count == limit) break;
        }
        return selected;
    }

    private static bool Within(TileId origin, HashSet<TileId> positions, int radius)
    {
        if (radius == 0) return positions.Contains(origin);
        // 稀疏地标直接查已有位置，密集时只扫六边形范围。
        if (radius > 200 || 1 + 3 * radius * (radius + 1) >= positions.Count)
            return positions.Any(position => origin.DistanceTo(position) <= radius);
        for (int q = -radius; q <= radius; q++)
        for (int r = Math.Max(-radius, -q - radius); r <= Math.Min(radius, -q + radius); r++)
            if (positions.Contains(origin + new TileId(q, r))) return true;
        return false;
    }

    private static void Shuffle<T>(T[] items, Rng random)
    {
        for (int last = items.Length - 1; last > 0; last--)
        {
            int pick = random.Range(0, last + 1);
            (items[last], items[pick]) = (items[pick], items[last]);
        }
    }
}
