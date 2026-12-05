using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 将大陆生成结果写入位面已创建的地块，并准备地区、地标和自然元气快照。
    /// </summary>
    public static class PlaneGenerator
    {
        internal sealed class PreparedContent
        {
            /// <summary>准备发布的地区实例</summary>
            public List<Region> Regions { get; } = new();
            /// <summary>准备发布的地标实例</summary>
            public List<LandMark> LandMarks { get; } = new();
            /// <summary>添加人工地标前的元气快照</summary>
            public Dictionary<TileId, TileAura> NaturalSnapshot { get; set; }
        }

        /// <summary>地块类型与基础元气 → 自然地标 → 原初快照 → 人工地标；绝不推进 Tick。</summary>
        internal static PreparedContent BuildContinent(Plane plane, MapCatalog catalog, GeneratedWorld world,
            RegionMgr regions, LandMarkMgr landMarks)
        {
            if (world.Width != plane.Width || world.Height != plane.Height || world.Cells.Length != plane.Capacity)
                throw new InvalidDataException("候选地图尺寸不完整。");
            var prepared = new PreparedContent();
            var regionByIndex = new Dictionary<int, Region>();
            foreach (var plan in world.Regions.OrderBy(r => r.Index))
            {
                var region = regions.Prepare(plane.Id, plan, world);
                if (!regionByIndex.TryAdd(plan.Index, region)) throw new InvalidDataException("重复地区生成序号。");
                prepared.Regions.Add(region);
            }
            var filled = new HashSet<TileId>();
            foreach (var cell in world.Cells)
            {
                var tile = plane.GetTile(cell.Id);
                if (tile == null || !plane.IsInBounds(cell.Id) || !filled.Add(cell.Id))
                    throw new InvalidDataException("候选地块缺失、重复或越界。");
                var definition = catalog.Tiles[cell.TileDefineId];
                // 保留默认格的实例身份，后续地标和快照都读写这一格。
                tile.TypeId = cell.TileDefineId;
                tile.Source = cell.Source;
                tile.IsFixed = cell.IsFixed;
                tile.HasForcedLandmark = cell.HasForcedLandmark;
                tile.Environment = cell.Environment.Copy();
                tile.Water = cell.Water;
                tile.BlockAllMovement = cell.BlockAllMovement || definition.BlocksAllMovement;
                tile.AllowedMovement = (cell.AllowedMovement ?? definition.MovementModes).ToArray();
                tile.SetInitialAura(definition.InitialAura);
                if (cell.RegionIndex.HasValue)
                {
                    var region = regionByIndex[cell.RegionIndex.Value];
                    if (!region.OwnedTiles.Contains(cell.Id)) throw new InvalidDataException("地区格子归属不一致。");
                    tile.RegionId = region.Id;
                    tile.CurrentAura.AddFrom(catalog.Regions[region.DefineId].AuraProfile);
                }
            }

            var singletons = new HashSet<string>(landMarks.ReservedSingletons, StringComparer.Ordinal);
            var authoredOrder = new Dictionary<TileId, int[]>();
            // 按天然或人工阶段准备地标并检查单例冲突
            void PrepareLandmarks(bool isNatural)
            {
                // 地区附带和独立散布都只提供位置计划，按同一个 IsNatural 阶段创建实际实体。
                foreach (var cell in world.Cells.Where(c => c.LandMarkDefineId != null))
                {
                    bool hasGroup = cell.AdditionalLandMarkDefineIds.Count > 0;
                    if (hasGroup && (!cell.RegionIndex.HasValue || cell.HasForcedLandmark))
                        throw new InvalidDataException($"地块 {cell.Id} 的多地标必须来自地区模板。");
                    var tile = plane.GetTile(cell.Id);
                    int index = 0;
                    foreach (string id in cell.PlannedLandMarks())
                    {
                        int slot = index++;
                        var define = catalog.LandMarks[id];
                        if (define.IsNatural != isNatural) continue;
                        if (define.IsSingleton && !singletons.Add(define.ID)) throw new InvalidDataException($"重复单例地标 {define.ID}");
                        var phase = isNatural ? LandMarkPlacementPhase.CreationNatural : LandMarkPlacementPhase.Dynamic;
                        var landmark = landMarks.Prepare(plane, tile, define.ID, phase, fromLandMarkGroup: hasGroup);
                        prepared.LandMarks.Add(landmark);
                        if (cell.RegionIndex.HasValue) regionByIndex[cell.RegionIndex.Value].AddLandMark(landmark.Id);
                        if (!hasGroup) continue;
                        if (!authoredOrder.TryGetValue(cell.Id, out var ids))
                            authoredOrder.Add(cell.Id, ids = new int[1 + cell.AdditionalLandMarkDefineIds.Count]);
                        ids[slot] = landmark.Id;
                    }
                }
            }
            PrepareLandmarks(isNatural: true);
            prepared.NaturalSnapshot = AuraDaoMgr.PrepareSnapshot(plane);
            PrepareLandmarks(isNatural: false);
            foreach (var (cell, order) in authoredOrder) plane.GetTile(cell).OrderLandMarks(order);
            plane.GenerationResult = world;
            return prepared;
        }
    }
}
