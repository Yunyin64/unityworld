using System.Collections.Generic;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 地块实体：六边形网格中的最小空间单元
    /// 持有实时五行元气（CurrentAura）和作用于本地块的修正源列表（Modifiers）
    /// </summary>
    public class Tile
    {
        // ── 基本信息 ──────────────────────────────────────

        /// <summary>地块唯一坐标ID（Axial 坐标）</summary>
        public TileId Id { get; private init; }

        /// <summary>独立地域类型 ID，与共同筛选标签分别表达。</summary>
        public string TypeId { get; internal set; } = "plain";
        /// <summary>唯一生成来源，固定边界不归入无地区的基础填充。</summary>
        public TileGenerationSource Source { get; internal set; } = TileGenerationSource.Fill;
        /// <summary>该地块所属的地区编号</summary>
        public int? RegionId { get; internal set; }
        private List<int>? landMarkIds;
        private IReadOnlyList<int>? landMarkView;
        /// <summary>主地标实例编号。旧调用可继续使用。</summary>
        public int? LandMarkId => landMarkIds is { Count: > 0 } ? landMarkIds[0] : null;
        /// <summary>该地块的地标实例编号，主地标在前。</summary>
        public IReadOnlyList<int> LandMarkIds => landMarkView ?? Array.Empty<int>();
        /// <summary>地块是否被强制地区锁定</summary>
        public bool IsFixed { get; internal set; }
        /// <summary>本格是否预留绝对位置地标</summary>
        public bool HasForcedLandmark { get; internal set; }
        /// <summary>地块的海拔、温度和湿度</summary>
        public MapEnvironment Environment { get; internal set; } = new();
        /// <summary>内部持有的水文数据</summary>
        private MapWater _water = new();
        /// <summary>Detached read-only projection: callers may inspect/copy it without mutating the world.</summary>
        public MapWater Water { get => _water.Copy(); internal set => _water = value.Copy(); }
        /// <summary>是否禁用全部移动方式</summary>
        public bool BlockAllMovement { get; internal set; }
        // null 表示继承类型定义；显式空集合表示禁止，不能按“没有权限”回退放行。
        /// <summary>地块覆盖的允许移动方式</summary>
        public IReadOnlyList<string> AllowedMovement { get; internal set; }

        // ── 五行元气 ──────────────────────────────────────

        /// <summary>地块当前五行元气浓度（实时值，由 TileSystemAura 每 Tick 根据修正源累积更新）</summary>
        public TileAura CurrentAura { get; private init; } = new();

        // ── 修正源 ────────────────────────────────────────

        /// <summary>作用于本地块的修正源列表（地标、NPC 影响、事件等）</summary>
        public List<TileModifier> Modifiers { get; private init; } = new();


        // ── 构造 ──────────────────────────────────────────

        /// <summary>用指定坐标创建默认地块</summary>
        public Tile(TileId id)
        {
            Id = id;
        }

        /// <summary>用指定坐标和五行元气值创建地块</summary>
        public Tile(TileId id, TileAura currentAura) : this(id)
        {
            SetInitialAura(currentAura);
        }

        /// <summary>把地形定义的基础元气写入已有地块。</summary>
        internal void SetInitialAura(TileAura currentAura)
        {
            CurrentAura.Jin  = currentAura.Jin;
            CurrentAura.Mu    = currentAura.Mu;
            CurrentAura.Shui  = currentAura.Shui;
            CurrentAura.Huo   = currentAura.Huo;
            CurrentAura.Tu    = currentAura.Tu;
        }

        // ── 修正源管理 ────────────────────────────────────

        /// <summary>地理与元气观察副本，不携带活动Modifier引用，也不另造地图摘要类型。</summary>
        public Tile CopyForObservation()
        {
            var copy = new Tile(Id, CurrentAura)
            {
                TypeId = TypeId, Source = Source, RegionId = RegionId,
                IsFixed = IsFixed,
                Environment = Environment.Copy(), Water = Water, BlockAllMovement = BlockAllMovement,
                AllowedMovement = AllowedMovement == null ? null : Array.AsReadOnly(AllowedMovement.ToArray())
            };
            if (landMarkIds != null)
                foreach (int id in landMarkIds)
                {
                    if (LandMarkMgr.Instance?.IsHidden(id) == true) continue;
                    copy.AddLandMark(id);
                    if (HasForcedLandmark && id == LandMarkId) copy.HasForcedLandmark = true;
                }
            return copy;
        }

        internal void AddLandMark(int id)
        {
            if (landMarkIds == null)
            {
                landMarkIds = new();
                landMarkView = landMarkIds.AsReadOnly();
            }
            landMarkIds.Add(id);
        }

        internal void RemoveLandMark(int id) => landMarkIds?.Remove(id);

        // 实例按元气阶段创建，展示顺序按区域作者配置恢复。
        internal void OrderLandMarks(int[] ids)
        {
            landMarkIds!.Clear();
            landMarkIds.AddRange(ids);
        }

        /// <summary>向本地块添加一个修正源</summary>
        public void AddModifier(TileModifier modifier)
        {
            Modifiers.Add(modifier);
        }

        /// <summary>从本地块移除一个修正源</summary>
        public void RemoveModifier(TileModifier modifier)
        {
            Modifiers.Remove(modifier);
        }

        /// <summary>移除指定来源的全部未来速率，不撤销已经累积的元气。</summary>
        public int RemoveModifiersFromSource(string sourceId)
            => Modifiers.RemoveAll(modifier => modifier.SourceId == sourceId);

        // ── 工具 ──────────────────────────────────────────

        /// <summary>格式化地块坐标和当前元气</summary>
        public override string ToString() => $"Tile({Id}, {CurrentAura})";
    }
}
