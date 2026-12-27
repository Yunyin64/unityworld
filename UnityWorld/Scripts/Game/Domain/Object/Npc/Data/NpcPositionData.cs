using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC位置数据：基于位面 + 六边形地块坐标
    /// </summary>
    public class NpcPositionData : IDomainDataBase
    {
        /// <summary>默认零坐标不是出生；只有受校验的放置成功后才为 true。</summary>
        public bool IsPlaced { get; internal set; }
        /// <summary>成功进入本位面时的稳定序号；只是位置数据，不是额外的成员登记。</summary>
        public long BirthOrder { get; internal set; } = -1;
        /// <summary>所在位面ID</summary>
        public int PlaneId { get; set; }

        /// <summary>所在地块坐标（Axial 六边形）</summary>
        public TileId TileId { get; set; }

        /// <summary>周行程的目标邻格。没有行程时为空，抵达前 TileId 仍在出发格。</summary>
        public TileId? TargetTile { get; internal set; }

        /// <summary>从出发格到目标格已经走过的路程。</summary>
        public double Progress { get; internal set; }

        /// <summary>当前行程已经处理的周数。</summary>
        public long ProcessedWeeks { get; internal set; }

        /// <summary>移动标记从行程派生，避免停止或读档时与目标不一致。</summary>
        public NpcTypes.MoveState MoveState => TargetTile.HasValue ? NpcTypes.MoveState.Walking : NpcTypes.MoveState.Idle;

        /// <summary>浅复制角色当前位面和地块位置数据</summary>
        public NpcPositionData Clone()
        {
            var copy = (NpcPositionData)MemberwiseClone();
            return copy;
        }
        /// <summary>通过领域数据接口复制位置数据</summary>
        IDomainDataBase IDomainDataBase.Clone() => Clone();


        // ── 日志 ────────────────────────────────────

        /// <summary>输出所在格和当前行程。</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("位面 {0}，所在格 {1}，目标 {2}，进度 {3}，经过 {4} 周",
                PlaneId, TileId, TargetTile, Progress, ProcessedWeeks);
        }
    }
}
