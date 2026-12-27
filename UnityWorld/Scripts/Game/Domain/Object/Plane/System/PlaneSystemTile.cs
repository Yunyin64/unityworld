using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain;

/// <summary>按位面编号管理地块，并提供通行与空间查询。</summary>
public sealed class PlaneSystemTile
{
    private readonly Dictionary<PlaneId, PlaneTileData> _dataTable = new();

    internal PlaneSystemTile() { }

    /// <summary>读取指定位面的地块表，未登记时返回 null。</summary>
    public PlaneTileData? GetData(PlaneId planeId) => _dataTable.GetValueOrDefault(planeId);

    /// <summary>登记位面管理器已建齐的地块表。</summary>
    internal void Register(PlaneId planeId, PlaneTileData data) => _dataTable.Add(planeId, data);

    // 保留地块的实际顺序，恢复不走矩形填充，也不从生成预设重新推算通行和水文。
    internal Tile[] Export(PlaneId planeId) => _dataTable[planeId].Entries.Values.ToArray();

    internal void Restore(PlaneId planeId, Tile[] tiles)
    {
        var data = new PlaneTileData();
        foreach (var tile in tiles) data.Entries.Add(tile.Id, tile);
        Register(planeId, data);
    }

    /// <summary>注销指定位面的地块表。</summary>
    internal void Unregister(PlaneId planeId) => _dataTable.Remove(planeId);

    /// <summary>结束世界时清空全部地块表。</summary>
    internal void Clear() => _dataTable.Clear();

    /// <summary>写入或覆盖指定位面的地块。</summary>
    internal void SetTile(PlaneId planeId, Tile tile)
        => _dataTable[planeId].Entries[tile.Id] = tile;

    /// <summary>移除指定位面的地块。</summary>
    internal bool RemoveTile(PlaneId planeId, TileId id)
        => _dataTable[planeId].Entries.Remove(id);

    /// <summary>读取地块覆盖或定义中的允许移动方式</summary>
    public IReadOnlyList<string> GetMovementModes(Tile tile)
    {
        var define = tile == null ? null : GameDataMgr.Instance?.MapCatalog?.Tiles.GetValueOrDefault(tile.TypeId);
        var modes = tile?.AllowedMovement ?? (IReadOnlyList<string>)define?.MovementModes ?? Array.Empty<string>();
        return Array.AsReadOnly(modes.ToArray());
    }

    /// <summary>检查地块在活跃位面内且允许步行</summary>
    internal bool CanWalk(Plane plane, TileId id)
    {
        if (plane.State != PlaneTypes.PlaneState.Active || !plane.IsInBounds(id)) return false;
        var tile = plane.GetTile(id);
        var define = tile == null ? null : GameDataMgr.Instance?.MapCatalog?.Tiles.GetValueOrDefault(tile.TypeId);
        if (define == null || tile.BlockAllMovement || define.BlocksAllMovement || !GetMovementModes(tile).Contains("walk")) return false;
        var water = tile.Water;
        return define.WaterKind == "none" && water.Kind == "none" && !water.Active;
    }

    /// <summary>只筛选实际地块；大半径不创建坐标网格，返回独立Tile副本。</summary>
    internal IReadOnlyList<Tile> GetTilesInRange(Plane plane, TileId center, double radius)
    {
        if (!double.IsFinite(radius) || radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        radius = Math.Floor(radius);
        return Array.AsReadOnly(plane.Tiles.Values.Where(tile => plane.IsInBounds(tile.Id) && Distance(center, tile.Id) <= radius)
            .OrderBy(tile => Plane.AxialToOffset(tile.Id).row).ThenBy(tile => Plane.AxialToOffset(tile.Id).col)
            .Select(tile => tile.CopyForObservation()).ToArray());
    }

    /// <summary>用长整数计算两个六边形格之间的距离</summary>
    private static long Distance(TileId a, TileId b)
    {
        long q = (long)a.Q - b.Q, r = (long)a.R - b.R;
        return (Math.Abs(q) + Math.Abs(r) + Math.Abs(q + r)) / 2;
    }
}
