using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    // 先检查存档本身，再把整批位面交给领域管理器。地形和通行取存档值，不再问生成器。
    internal static SaveModel.PlaneRecord[] ReadPlanes()
    {
        var planes = Read<SaveModel.PlaneRecord[]>(nameof(PlaneMgr), "Planes");
        var ids = new HashSet<PlaneId>();
        var catalog = GameDataMgr.Instance.MapCatalog;
        foreach (var row in planes)
        {
            if (row == null) throw new InvalidDataException("PlaneMgr.Planes 存在空位面记录。");
            int id = row.Id.Value;
            if (!ids.Add(row.Id) || id < 0 || id > PlaneIdGenerator.LastIssued ||
                !Enum.IsDefined(row.Kind) || (id == 0) != (row.Kind == PlaneTypes.PlaneKind.MainPlane))
                throw new InvalidDataException($"PlaneMgr 位面 {id} 身份重复或与发号记录不符。");
            if (row.State is not (PlaneTypes.PlaneState.Active or PlaneTypes.PlaneState.Sealed) ||
                row.NextBirthOrder < 0 || row.AuraBonus == null || row.Tiles == null ||
                row.Width < 0 || row.Height < 0 || (row.Width == 0) != (row.Height == 0) ||
                (id == 0 && (row.Width != 200 || row.Height != 200)))
                throw new InvalidDataException($"PlaneMgr 位面 {id} 的状态、入场序号或地图尺寸无效。");
            var coordinates = new HashSet<TileId>();
            foreach (var tile in row.Tiles)
            {
                if (tile == null) throw new InvalidDataException($"PlaneMgr 位面 {id} 存在空地块。");
                var (col, line) = Plane.AxialToOffset(tile.Id);
                if (!coordinates.Add(tile.Id) || row.Width > 0 &&
                    (col < 0 || col >= row.Width || line < 0 || line >= row.Height))
                    throw new InvalidDataException($"PlaneMgr 位面 {id} 地块 {tile.Id} 重复或越界。");
                if (string.IsNullOrWhiteSpace(tile.TypeId) || !catalog.Tiles.ContainsKey(tile.TypeId) ||
                    tile.Environment == null || !Enum.IsDefined(tile.Source))
                    throw new InvalidDataException($"PlaneMgr 位面 {id} 地块 {tile.Id} 的地形「{tile.TypeId}」或环境无效。");
                if (tile.CurrentAura == null || tile.Modifiers == null || tile.Modifiers.Any(modifier =>
                    modifier == null || modifier.AuraData == null || string.IsNullOrWhiteSpace(modifier.Id) ||
                    modifier.SourceId == null || modifier.Duration < -1f))
                    throw new InvalidDataException($"PlaneMgr 位面 {id} 地块 {tile.Id} 缺少当前元气或有效的地块修正。");
            }
        }
        if (!ids.Contains(new PlaneId(0))) throw new InvalidDataException("PlaneMgr 缺少主位面 0。");
        return planes;
    }

    internal static void ValidateOrigins(Dictionary<PlaneId, Dictionary<TileId, TileAura>> origins)
    {
        var planes = PlaneMgr.Instance;
        foreach (var plane in planes.GetAll())
        {
            if (!origins.TryGetValue(plane.Id, out var values) || values == null)
                throw new InvalidDataException($"AuraDaoMgr 缺少位面 {plane.Id} 的原初快照。");
            foreach (var id in plane.Tiles.Keys)
                if (!values.TryGetValue(id, out var value) || value == null)
                    throw new InvalidDataException($"AuraDaoMgr 位面 {plane.Id} 地块 {id} 缺少原初元气。");
            if (values.Count != plane.TileCount)
                throw new InvalidDataException($"AuraDaoMgr 位面 {plane.Id} 原初快照中有未登记的地块。");
        }
        if (origins.Count != planes.Count)
            throw new InvalidDataException("AuraDaoMgr 原初快照中有未登记的位面。");
    }

    internal static void ValidateRegions(SaveModel.RegionRecord[] regions, int lastId)
    {
        if (lastId is < 0 or int.MaxValue) throw new InvalidDataException($"RegionMgr 地区计数 {lastId} 无效。");
        var ids = new HashSet<int>();
        var occupied = new HashSet<(int, TileId)>();
        foreach (var region in regions)
        {
            if (region == null) throw new InvalidDataException("RegionMgr 存在空地区记录。");
            var plane = PlaneMgr.Instance.GetPlaneById(region.PlaneId);
            if (region.Id <= 0 || region.Id > lastId || !ids.Add(region.Id) || plane == null ||
                region.OwnedTiles == null || string.IsNullOrWhiteSpace(region.DefineId) ||
                !GameDataMgr.Instance.MapCatalog.Regions.ContainsKey(region.DefineId))
                throw new InvalidDataException($"RegionMgr 地区 {region.Id}「{region.DefineId}」或位面 {region.PlaneId} 无效。");
            foreach (var cell in region.OwnedTiles)
                if (!occupied.Add((region.PlaneId, cell)) || !plane.HasTile(cell))
                    throw new InvalidDataException($"RegionMgr 地区 {region.Id} 占地 {cell} 缺失或重复。");
        }
        foreach (var plane in PlaneMgr.Instance.GetAll())
            foreach (var tile in plane.Tiles.Values)
                if (tile.Source == TileGenerationSource.Region && !occupied.Contains((plane.Id.Value, tile.Id)))
                    throw new InvalidDataException($"RegionMgr 位面 {plane.Id} 地块 {tile.Id} 缺少地区归属。");
    }

    internal static Dictionary<int, (int Plane, Tile Tile)> LandMarkPositions(SaveModel.LandMarkRecord[] records)
    {
        var positions = new Dictionary<int, (int, Tile)>();
        foreach (var plane in PlaneMgr.Instance.GetAll())
            foreach (var tile in plane.Tiles.Values)
                foreach (int id in tile.LandMarkIds)
                    if (!positions.TryAdd(id, (plane.Id.Value, tile)))
                        throw new InvalidDataException($"LandMarkMgr 地标 {id} 重复出现在位面 {plane.Id} 地块 {tile.Id}。");

        var remaining = positions.Keys.ToHashSet();
        var issued = current!.World.IssuedIds.ToHashSet();
        var singletons = new HashSet<string>();
        foreach (var row in records)
        {
            if (row == null) throw new InvalidDataException("LandMarkMgr 存在空地标记录。");
            if (!remaining.Remove(row.Id) || !issued.Contains(row.Id))
                throw new InvalidDataException($"LandMarkMgr 地标 {row.Id} 重复或缺少落点、发号记录。");
            if (string.IsNullOrWhiteSpace(row.DefineId) ||
                !GameDataMgr.Instance.MapCatalog.LandMarks.TryGetValue(row.DefineId, out var define) ||
                define.IsSingleton && row.IsActive && !singletons.Add(row.DefineId))
                throw new InvalidDataException($"LandMarkMgr 地标 {row.Id} 定义「{row.DefineId}」缺失或重复占用单例。");
        }
        if (remaining.Count > 0) throw new InvalidDataException($"LandMarkMgr 缺少地标 {remaining.First()} 的记录。");
        return positions;
    }
}
