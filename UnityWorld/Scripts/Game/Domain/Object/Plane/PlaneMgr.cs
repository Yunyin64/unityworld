
using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 位面管理器：负责位面的创建、销毁、查询，以及驱动各位面Tick
    /// </summary>
    public class PlaneMgr:IDomainMgrBase
    {
        // ── 数据 ─────────────────────────────────────────

        /// <summary>按位面编号索引的实例</summary>
        private readonly Dictionary<PlaneId, Plane> _planes = new();

        /// <summary>当前位面管理器</summary>
        public static PlaneMgr Instance { get; private set; } 

        /// <summary>主世界（唯一，游戏初始化时创建）</summary>
        public Plane MainPlane { get; private set; }

        /// <summary>由位面管理器统一持有的NPC成员系统。</summary>
        public PlaneSystemNpc NpcSystem { get; } = new();
        /// <summary>由位面管理器统一持有的地块系统。</summary>
        public PlaneSystemTile TileSystem { get; } = new();

        // ── 初始化 ────────────────────────────────────────

        /// <summary>
        /// 初始化查询入口；所有地图依赖就绪后再调用 CreateMainPlane。
        /// </summary>
        public void Init()
        {
            Instance  = this;
        }

        /// <summary>仅在地图依赖全部 Init 后显式创建，避免依赖注册列表的偶然顺序。</summary>
        public Plane CreateMainPlane(int seed = 12345, string profileId = "china-inspired-v1")
            => CreatePlane(PlaneConfig.ForMainPlane("主世界", profileId, seed));

        /// <summary>诊断测试注入发布阶段失败，生产保持 null。</summary>
        public string PublicationFailureStageForTesting { get; set; }

        // ── 创建 ─────────────────────────────────────────

        /// <summary>
        /// 通用位面创建入口：接受完整的 <see cref="PlaneConfig"/> 参数，
        /// 生成唯一ID后构造并注册位面。
        /// </summary>
        /// <param name="config">位面配置，含名称、类型、时间流速、元气加成、初始地块等</param>
        /// <returns>新建的位面实例</returns>
        public Plane CreatePlane(PlaneConfig config)
        {
            ArgumentNullException.ThrowIfNull(config);
            if (!Enum.IsDefined(config.GenerationMode)) throw new ArgumentException("未知位面生成模式。");
            if (config.Kind == PlaneTypes.PlaneKind.MainPlane && config.GenerationMode != PlaneGenerationMode.Continent)
                throw new ArgumentException("主位面必须使用完整大陆生成模式，不允许基础填充降级。");
            if (config.Width < 0 || config.Height < 0 || (config.Width == 0) != (config.Height == 0))
                throw new ArgumentException("位面尺寸须同为零或同为正数。");
            if (config.GenerationMode == PlaneGenerationMode.Continent &&
                (config.Width != 200 || config.Height != 200 || config.InitialTiles != null))
                throw new ArgumentException("大陆生成固定 200×200，不能混用 InitialTiles 恢复。");
            var id = config.Kind == PlaneTypes.PlaneKind.MainPlane ? new PlaneId(0) : PlaneIdGenerator.Generate();
            if (_planes.ContainsKey(id)) throw new InvalidOperationException($"位面 {id} 已存在。");
            var aura = AuraDaoMgr.Instance;
            if (aura.HasSnapshot(id)) throw new InvalidOperationException($"位面 {id} 已登记快照。");
            var plane = CreatePlaneWithTiles(id, config);

            // 填图和落地标使用已建齐的地块表，位面实例在地图准备完成后才加入查询入口。
            bool snapshotRegistered = false;
            bool npcDataRegistered = false;
            try
            {
                var prepared = PrepareMap(plane, config);
                FailIfRequested("prepared");
                foreach (var region in prepared.Regions) RegionMgr.Instance.Publish(region);
                FailIfRequested("regions");
                foreach (var landmark in prepared.LandMarks)
                    LandMarkMgr.Instance.Publish(landmark, plane.GetTile(landmark.Position));
                FailIfRequested("landmarks");
                snapshotRegistered = aura.RegisterSnapshot(plane, prepared.NaturalSnapshot);
                if (!snapshotRegistered) throw new InvalidOperationException($"位面 {id} 的原初快照未能登记。");
                FailIfRequested("snapshot");
                NpcSystem.Register(id);
                npcDataRegistered = true;
                _planes.Add(id, plane);
                if (config.Kind == PlaneTypes.PlaneKind.MainPlane) MainPlane = plane;
            }
            catch
            {
                if (npcDataRegistered) NpcSystem.Unregister(id);
                if (snapshotRegistered) aura.UnregisterPlane(id);
                LandMarkMgr.Instance?.RemovePlane(id);
                RegionMgr.Instance?.RemovePlane(id);
                TileSystem.Unregister(id);
                _planes.Remove(id);
                throw;
            }
            return plane;
        }

        /// <summary>建立位面和地块表，已有的初始格保留原实例，空位补默认格。</summary>
        private Plane CreatePlaneWithTiles(PlaneId id, PlaneConfig config)
        {
            var plane = new Plane(id, config);
            var tileData = new PlaneTileData();
            if (config.InitialTiles != null)
            {
                foreach (var tile in config.InitialTiles)
                {
                    if (!plane.IsInBounds(tile.Id) || !tileData.Entries.TryAdd(tile.Id, tile))
                        throw new ArgumentException($"初始地块坐标重复或越界：{tile.Id}");
                }
            }

            for (int row = 0; row < plane.Height; row++)
            {
                for (int col = 0; col < plane.Width; col++)
                {
                    var tileId = Plane.OffsetToAxial(col, row);
                    if (!tileData.Entries.ContainsKey(tileId)) tileData.Entries.Add(tileId, new Tile(tileId));
                }
            }

            TileSystem.Register(id, tileData);
            return plane;
        }

        /// <summary>在已有地块上应用地图方案，并准备地区、地标和原初元气。</summary>
        private static PlaneGenerator.PreparedContent PrepareMap(Plane plane, PlaneConfig config)
        {
            if (config.GenerationMode == PlaneGenerationMode.BasicFill)
                return new PlaneGenerator.PreparedContent { NaturalSnapshot = AuraDaoMgr.PrepareSnapshot(plane) };

            var catalog = GameDataMgr.Instance.MapCatalog;
            var regions = RegionMgr.Instance;
            var landmarks = LandMarkMgr.Instance;
            var profile = config.GenerationOptions ?? catalog.Profiles[config.GenerationProfileId];
            catalog.Validate();
            landmarks.SetCatalog(catalog);
            var generated = WorldMapGenerator.Generate(catalog, profile, config.GenerationSeed, landmarks.ReservedSingletons);
            return PlaneGenerator.BuildContinent(plane, catalog, generated, regions, landmarks);
        }

        /// <summary>到达测试指定的发布阶段时抛出异常</summary>
        private void FailIfRequested(string stage)
        {
            if (PublicationFailureStageForTesting == stage)
                throw new InvalidOperationException($"地图发布故障注入：{stage}");
        }

        /// <summary>
        /// 快捷方式：以最简参数创建一个小世界。
        /// </summary>
        /// <param name="name">小世界名称</param>
        /// <param name="timeFlowRate">时间流速倍率（默认 1.0）</param>
        /// <param name="auraBonus">位面元气加成（可选）</param>
        public Plane CreateSubPlane(string name, float timeFlowRate = 1f, TileAura? auraBonus = null)
            => CreatePlane(PlaneConfig.ForSubPlane(name, timeFlowRate, auraBonus));

        // ── 销毁 ─────────────────────────────────────────

        /// <summary>
        /// 销毁指定位面（主世界不可销毁）。
        /// 位面内NPC实体保留；解除其落地与未完成移动，之后可重新放置。
        /// </summary>
        public bool Destroy(PlaneId id)
        {
            if (!_planes.TryGetValue(id, out var plane)) return false;
            if (plane.Kind == PlaneTypes.PlaneKind.MainPlane) return false; // 主世界不可销毁

            NpcSystem.Unregister(id);
            plane.MarkDestroyed();
            LandMarkMgr.Instance?.RemovePlane(id);
            RegionMgr.Instance?.RemovePlane(id);
            AuraDaoMgr.Instance?.UnregisterPlane(id);
            TileSystem.Unregister(id);
            _planes.Remove(id);
            return true;
        }

        // ── 查询 ─────────────────────────────────────────

        /// <summary>根据ID获取位面</summary>
        public Plane? GetPlaneById(PlaneId id)
            => _planes.TryGetValue(id, out var p) ? p : null;

        /// <summary>获取所有活跃位面</summary>
        public IEnumerable<Plane> GetAllActive()
            => _planes.Values.Where(p => p.State == PlaneTypes.PlaneState.Active);

        /// <summary>获取所有位面（含封印）</summary>
        public IEnumerable<Plane> GetAll() => _planes.Values;

        /// <summary>当前位面总数（含封印）</summary>
        public int Count => _planes.Count;

        /// <summary>管理器名称</summary>
        public string Name => "PlaneMgr";

        /// <summary>管理器说明，当前为空</summary>
        public string Desc => "";

        // ── NPC归属 ───────────────────────────────────────

        /// <summary>
        /// 查找某NPC当前所在的位面（线性查找，仅适合低频调用）
        /// </summary>
        public Plane? FindPlaneOfNpc(int npcId)
        {
            foreach (var plane in _planes.Values)
                if (plane.ContainsNpc(npcId)) return plane;
            return null;
        }

        /// <summary>
        /// 将 NPC 放置到目标位面的指定地块。
        /// 通过现有 NpcSystemPosition 更新位置，可传入该实例。
        /// </summary>
        public bool MoveNpc(int npcId, PlaneId targetPlaneId,
                            TileId targetTileId = default,
                            NpcSystemPosition? posSystem = null)
        {
            // 兼容入口也必须写回真实坐标，不能只移动成员列表。
            var owner = NpcMgr.Instance?.PositionSystem;
            if (owner == null || posSystem != null && !ReferenceEquals(owner, posSystem)) return false;
            return owner.TryPlace(npcId, targetPlaneId.Value, targetTileId);
        }

        // ── Tick ─────────────────────────────────────────

        /// <summary>
        /// 驱动所有活跃位面Tick（预留扩展点，当前位面无独立逻辑）
        /// </summary>
        public void Tick(float deltaTime)
        {
            // 后续位面可有自己的时间流速、天气、事件等系统
            foreach (var plane in GetAllActive())
            {
                // plane.Tick(deltaTime * plane.TimeFlowRate); // 预留：独立时间流速
            }
        }

        /// <summary>保留世界启动回调</summary>
        public void Begin()
        {
             
        }

        /// <summary>保留帧更新回调</summary>
        public void Update()
        {
             
        }

        /// <summary>保留渲染回调</summary>
        public void Render(float dt)
        {
             
        }

        /// <summary>销毁位面并清除地块、NPC成员、地标、地区和原初元气登记。</summary>
        public void End()
        {
            foreach (var plane in _planes.Values.ToArray())
            {
                NpcSystem.Unregister(plane.Id);
                LandMarkMgr.Instance?.RemovePlane(plane.Id);
                RegionMgr.Instance?.RemovePlane(plane.Id);
                AuraDaoMgr.Instance?.UnregisterPlane(plane.Id);
                plane.MarkDestroyed();
            }
            TileSystem.Clear();
            _planes.Clear();
            MainPlane = null;
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        /// <summary>保存所有位面的实际地图和下一个入位面序号。成员由角色位置接回。</summary>
        public IEnumerator Save()
        {
            var planes = _planes.Values.Select(plane => new SaveModel.PlaneRecord(plane.Id, plane.Name,
                plane.Kind, plane.State, plane.Width, plane.Height, plane.TimeFlowRate, plane.PlaneAuraBonus,
                plane.NpcData.NextBirthOrder, TileSystem.Export(plane.Id))).ToArray();
            SaveMgr.Write(Name, "Planes", planes);
            yield break;
        }

        /// <summary>按原编号装配位面和完整地块表，不走创世、地标投放或自然快照采集。</summary>
        public IEnumerator Load()
        {
            foreach (var record in SaveMgr.ReadPlanes())
            {
                var plane = new Plane(record.Id, new PlaneConfig
                {
                    Name = record.Name, Kind = record.Kind, Width = record.Width, Height = record.Height,
                    TimeFlowRate = record.TimeFlowRate, AuraBonus = record.AuraBonus
                });
                if (record.State == PlaneTypes.PlaneState.Sealed) plane.Seal();
                TileSystem.Restore(plane.Id, record.Tiles);
                NpcSystem.Register(plane.Id, record.NextBirthOrder);
                _planes.Add(plane.Id, plane);
                if (plane.Kind == PlaneTypes.PlaneKind.MainPlane) MainPlane = plane;
            }
            yield break;
        }
    }
}
