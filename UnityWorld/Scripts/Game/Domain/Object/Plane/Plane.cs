using System.Collections.Generic;

namespace UnityWorld.Game.Domain
{
    public enum PlaneGenerationMode
    {
        /// <summary>按默认地块填补矩形位面</summary>
        BasicFill,
        /// <summary>按大陆生成规则建图</summary>
        Continent
    }

    /// <summary>
    /// 创建位面时的配置参数，传给 PlaneMgr.CreatePlane 使用
    /// </summary>
    public class PlaneConfig
    {
        /// <summary>位面名称（必填）</summary>
        public string Name { get; set; } = "未命名位面";

        /// <summary>位面类型，默认小世界</summary>
        public PlaneTypes.PlaneKind Kind { get; set; } = PlaneTypes.PlaneKind.SubPlane;

        /// <summary>
        /// 地图宽度（列数）。由 PlaneDefine 填入，0 表示未指定（空位面）。
        /// </summary>
        public int Width { get; set; } = 0;

        /// <summary>
        /// 地图高度（行数）。由 PlaneDefine 填入，0 表示未指定（空位面）。
        /// </summary>
        public int Height { get; set; } = 0;

        /// <summary>时间流速倍率，默认 1.0（与主世界同步）</summary>
        public float TimeFlowRate { get; set; } = 1f;

        /// <summary>位面级五行元气加成，默认全 0</summary>
        public TileAura? AuraBonus { get; set; } = null;

        /// <summary>
        /// 预填地块列表（可选）。
        /// 传入后会在位面创建时一次性写入，适合从模板/存档加载。
        /// </summary>
        public IEnumerable<Tile>? InitialTiles { get; set; } = null;

        /// <summary>位面采用的地图生成模式</summary>
        public PlaneGenerationMode GenerationMode { get; set; } = PlaneGenerationMode.BasicFill;
        /// <summary>地图生成预设编号</summary>
        public string GenerationProfileId { get; set; } = "china-inspired-v1";
        /// <summary>地图生成随机种子</summary>
        public int GenerationSeed { get; set; } = 12345;
        /// <summary>可选的普通生成参数；为空时使用代码默认预设，没有额外的 Define JSON。</summary>
        public UnityWorld.Game.Data.WorldGenerationOptions GenerationOptions { get; set; }

        // ── 快捷工厂方法 ────────────────────────────────────

        /// <summary>创建主世界配置</summary>
        public static PlaneConfig ForMainPlane(string name = "主世界", string profileId = "china-inspired-v1", int seed = 12345) => new()
        {
            Name = name,
            Width = 200,   // 主大陆固定 200×200，其他位面显式选择 BasicFill。
            Height = 200,
            Kind = PlaneTypes.PlaneKind.MainPlane,
            TimeFlowRate = 1f,
            GenerationMode = PlaneGenerationMode.Continent,
            GenerationProfileId = profileId,
            GenerationSeed = seed,
        };

        /// <summary>创建小世界配置</summary>
        public static PlaneConfig ForSubPlane(string name, float timeFlowRate = 1f, TileAura? auraBonus = null) => new()
        {
            Name         = name,
            Kind         = PlaneTypes.PlaneKind.SubPlane,
            TimeFlowRate = timeFlowRate,
            AuraBonus    = auraBonus,
        };
    }

    /// <summary>
    /// 位面核心实体：代表世界中一张独立的空间地图。
    /// 提供本位面的六边形地块与NPC成员访问入口，坐标空间独立。
    /// </summary>
    public class Plane
    {
        // ── 基本信息 ──────────────────────────────────────

        /// <summary>唯一ID</summary>
        public PlaneId Id { get; }

        /// <summary>位面名称（如"剑冢秘境"、"东荒大陆"）</summary>
        public string Name { get; set; }

        /// <summary>位面种类</summary>
        public PlaneTypes.PlaneKind Kind { get; }

        /// <summary>位面当前状态</summary>
        public PlaneTypes.PlaneState State { get; private set; } = PlaneTypes.PlaneState.Active;

        // ── 地图尺寸 ──────────────────────────────────────

        /// <summary>
        /// 地图宽度（列数，即 Offset 坐标的 col 范围 [0, Width-1]）。
        /// 0 表示未定义（空位面，不限制坐标范围）。
        /// </summary>
        public int Width { get; }

        /// <summary>
        /// 地图高度（行数，即 Offset 坐标的 row 范围 [0, Height-1]）。
        /// 0 表示未定义（空位面，不限制坐标范围）。
        /// </summary>
        public int Height { get; }

        /// <summary>地块总格数（Width × Height，未定义时为 0）</summary>
        public int Capacity => Width * Height;

        // ── 时间 ──────────────────────────────────────────

        /// <summary>
        /// 本位面时间流速倍率（相对于世界主时间）。
        /// 默认 1.0；小世界可设为 10.0 表示内部时间快10倍。
        /// </summary>
        public float TimeFlowRate { get; set; } = 1f;

        // ── 位面级元气加成 ─────────────────────────────────

        /// <summary>
        /// 位面对所有地块的五行元气加成（计算有效元气时叠加到地块 CurrentAura 上）。
        /// 默认全为 0。
        /// </summary>
        public TileAura PlaneAuraBonus { get; } = new()
        {
            Jin = 0f, Mu = 0f, Shui = 0f, Huo = 0f, Tu = 0f,
        };

        // ── 地块 ──────────────────────────────────────────

        private static readonly PlaneTileData EmptyTileData = new();

        /// <summary>按本位面编号读取共享系统中的地块表。已销毁的位面返回空表。</summary>
        public PlaneTileData TileData => State == PlaneTypes.PlaneState.Destroyed
            ? EmptyTileData
            : PlaneMgr.Instance?.TileSystem.GetData(Id) ?? EmptyTileData;

        /// <summary>本位面所有地块（只读视图）</summary>
        public IReadOnlyDictionary<TileId, Tile> Tiles => TileData.Tiles;

        /// <summary>当前地块数量</summary>
        public int TileCount => TileData.Entries.Count;

        /// <summary>发布的结构计划用于预览与运行时入口一致性核验，不参与 Tick。</summary>
        public GeneratedWorld GenerationResult { get; internal set; }

        // ── NPC列表 ───────────────────────────────────────

        private static readonly PlaneNpcData EmptyNpcData = new();

        /// <summary>按本位面编号读取成员表。已销毁的位面始终为空。</summary>
        public PlaneNpcData NpcData => State == PlaneTypes.PlaneState.Destroyed
            ? EmptyNpcData
            : PlaneMgr.Instance?.NpcSystem.GetData(Id) ?? EmptyNpcData;

        /// <summary>本位面所有NPC的ID（只读快照）</summary>
        public IReadOnlyCollection<int> NpcIds => NpcData.NpcIds;

        /// <summary>本位面当前NPC数量</summary>
        public int NpcCount => NpcData.Members.Count;

        // ── 构造 ──────────────────────────────────────────

        /// <summary>通过 PlaneConfig 构造（推荐通过 PlaneMgr.CreatePlane 创建）</summary>
        internal Plane(PlaneId id, PlaneConfig config)
        {
            Id           = id;
            Name         = config.Name;
            Kind         = config.Kind;
            Width        = config.Width;
            Height       = config.Height;
            TimeFlowRate = config.TimeFlowRate;

            if (config.AuraBonus != null)
            {
                PlaneAuraBonus.Jin = config.AuraBonus.Jin;
                PlaneAuraBonus.Mu   = config.AuraBonus.Mu;
                PlaneAuraBonus.Shui = config.AuraBonus.Shui;
                PlaneAuraBonus.Huo  = config.AuraBonus.Huo;
                PlaneAuraBonus.Tu   = config.AuraBonus.Tu;
            }
        }

        // ── 坐标工具 ──────────────────────────────────────

        /// <summary>
        /// 将 Offset 行列坐标（视觉长方形，奇偶行交错）转换为 Axial(q, r) 坐标。
        /// 采用「奇数行右移」（odd-r）布局：偶数行对齐左侧，奇数行向右偏移半格。
        /// </summary>
        /// <param name="col">列下标 [0, Width-1]</param>
        /// <param name="row">行下标 [0, Height-1]</param>
        public static TileId OffsetToAxial(int col, int row)
        {
            int q = col - (row - (row & 1)) / 2;
            int r = row;
            return new TileId(q, r);
        }

        /// <summary>
        /// 将 Axial(q, r) 坐标反转换为 Offset 行列坐标。
        /// </summary>
        public static (int col, int row) AxialToOffset(TileId id)
        {
            int row = id.R;
            int col = id.Q + (id.R - (id.R & 1)) / 2;
            return (col, row);
        }

        /// <summary>
        /// 判断 Axial 坐标是否在本位面的 Offset 长方形范围内。
        /// 若 Width/Height 为 0（未定义），始终返回 true。
        /// </summary>
        public bool IsInBounds(TileId id)
        {
            if (Width == 0 || Height == 0) return true;
            var (col, row) = AxialToOffset(id);
            return col >= 0 && col < Width && row >= 0 && row < Height;
        }

        // ── 地块管理 ──────────────────────────────────────

        /// <summary>添加或覆盖一个地块</summary>
        public void SetTile(Tile tile)
        {
            if (State == PlaneTypes.PlaneState.Destroyed)
                throw new InvalidOperationException("位面已销毁，不能添加地块。");
            PlaneMgr.Instance.TileSystem.SetTile(Id, tile);
        }

        /// <summary>获取指定坐标的地块，不存在则返回 null</summary>
        public Tile? GetTile(TileId id) => TileData.Entries.GetValueOrDefault(id);

        /// <summary>移除指定坐标的地块</summary>
        public bool RemoveTile(TileId id)
            => State != PlaneTypes.PlaneState.Destroyed && PlaneMgr.Instance.TileSystem.RemoveTile(Id, id);

        /// <summary>判断指定坐标是否有地块</summary>
        public bool HasTile(TileId id) => TileData.Entries.ContainsKey(id);

        /// <summary>检查本位面指定地块是否可步行。</summary>
        public bool CanWalk(TileId id) => PlaneMgr.Instance?.TileSystem.CanWalk(this, id) == true;

        /// <summary>读取本位面指定六边形范围内的地块观察副本。</summary>
        public IReadOnlyList<Tile> GetTilesInRange(TileId center, double radius)
            => PlaneMgr.Instance?.TileSystem.GetTilesInRange(this, center, radius) ?? Array.Empty<Tile>();

        /// <summary>
        /// 计算某地块的有效元气（地块当前值 + 位面加成）
        /// </summary>
        public TileAura GetEffectiveAura(TileId id)
        {
            var effective = new TileAura();
            if (TileData.Entries.TryGetValue(id, out var tile))
            {
                effective.Jin = tile.CurrentAura.Jin + PlaneAuraBonus.Jin;
                effective.Mu   = tile.CurrentAura.Mu   + PlaneAuraBonus.Mu;
                effective.Shui = tile.CurrentAura.Shui + PlaneAuraBonus.Shui;
                effective.Huo  = tile.CurrentAura.Huo  + PlaneAuraBonus.Huo;
                effective.Tu   = tile.CurrentAura.Tu   + PlaneAuraBonus.Tu;
            }
            return effective;
        }

        // ── NPC管理 ───────────────────────────────────────

        /// <summary>将NPC加入本位面</summary>
        public bool AddNpc(int npcId)
        {
            return State != PlaneTypes.PlaneState.Destroyed && PlaneMgr.Instance.NpcSystem.AddNpc(this, npcId);
        }

        /// <summary>将NPC从本位面移除</summary>
        public bool RemoveNpc(int npcId)
        {
            return State != PlaneTypes.PlaneState.Destroyed && PlaneMgr.Instance.NpcSystem.RemoveNpc(Id, npcId);
        }

        /// <summary>在本位面为新生成的NPC选择可走落点并完成出生。</summary>
        public Npc Spawn(BirthContext context)
        {
            if (State == PlaneTypes.PlaneState.Destroyed)
                throw new InvalidOperationException("已销毁的位面不能生成NPC。");
            return PlaneMgr.Instance.NpcSystem.Spawn(this, context);
        }

        /// <summary>从开局模板创建玩家，成功登记到主位面的可步行格后返回该角色。</summary>
        public Npc SpawnPlayer()
        {
            if (State == PlaneTypes.PlaneState.Destroyed || !ReferenceEquals(this, PlaneMgr.Instance.MainPlane))
                throw new InvalidOperationException("开局玩家只能在当前主位面出生。");
            return PlaneMgr.Instance.NpcSystem.SpawnPlayer(this);
        }

        /// <summary>判断NPC是否在本位面</summary>
        public bool ContainsNpc(int npcId) => NpcData.Members.Contains(npcId);

        /// <summary>按人物当前所在格查询，行程完成前仍属于出发格。</summary>
        public int[] GetNpcIdsAt(TileId tile) => NpcData.Members
            .Where(id => NpcMgr.Instance.PositionSystem.GetData(id).TileId == tile).Order().ToArray();

        // ── 状态控制 ──────────────────────────────────────

        /// <summary>封印位面（暂停，保留数据）</summary>
        public void Seal()
        {
            if (State == PlaneTypes.PlaneState.Active)
                State = PlaneTypes.PlaneState.Sealed;
        }

        /// <summary>解封位面</summary>
        public void Unseal()
        {
            if (State == PlaneTypes.PlaneState.Sealed)
                State = PlaneTypes.PlaneState.Active;
        }

        /// <summary>标记为已销毁</summary>
        internal void MarkDestroyed() => State = PlaneTypes.PlaneState.Destroyed;

        // ── 工具 ──────────────────────────────────────────

        /// <summary>格式化位面编号、类型、流速和成员数量</summary>
        public override string ToString()
            => $"Plane({Id.Value}, \"{Name}\", {Kind}, x{TimeFlowRate}, tiles={TileCount}, npcs={NpcCount})";
    }
}
