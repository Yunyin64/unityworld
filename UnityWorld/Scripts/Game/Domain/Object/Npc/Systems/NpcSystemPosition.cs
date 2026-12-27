using System.Collections.Generic;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC位置系统：管理 NPC 在哪个位面、哪个地块上
    /// </summary>
    public class NpcSystemPosition : NpcSystemBase<NpcPositionData>
    {
        /// <summary>走完一段相邻地块所需进度。</summary>
        public const double AdjacentDistance = 100;

        /// <summary>按角色编号保存的位置数据</summary>
        protected override Dictionary<int, NpcPositionData> _dataTable { get ; set  ; } = new();

        /// <summary>
        /// NPC 诞生时：创建位置数据（默认值）并注册
        /// </summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            Register(npc, new NpcPositionData());
        }

        /// <summary>保留角色位置的时步入口</summary>
        public override void OnTick(Npc npc, float deltaTime)
        {
            
        }

        /// <summary>读取已放置角色的位置快照</summary>
        public NpcPositionData GetPosition(int id)
            => _dataTable.TryGetValue(id, out var data) && data.IsPlaced ? data.Clone() : null;

        // 原入场序号和位面下一个序号都来自档案。读档只恢复成员关系，不能再次按新入场发号。
        internal void Restore(Npc npc, NpcPositionData position)
        {
            Register(npc, position);
            if (position.IsPlaced)
                PlaneMgr.Instance.NpcSystem.PlaceMember(position.PlaneId, npc.Id, entering: false);
        }

        /// <summary>位置和位面成员只在全部检查通过后一起写入。</summary>
        public bool TryPlace(int id, int planeId, TileId tile)
        {
            // 周行动锁定启动时的格子，普通放置不能在执行前把探索或工作搬到别处。
            if (NpcMgr.Instance.BehaviorSystem.GetPrimary(id)?.IsWeeklyManaged == true) return false;
            return PlaceCore(id, planeId, tile);
        }

        /// <summary>校验落点并更新位置、位面成员和出生顺序</summary>
        private bool PlaceCore(int id, int planeId, TileId tile)
        {
            var planeMgr = PlaneMgr.Instance;
            var plane = planeMgr?.GetPlaneById(planeId);
            if (NpcMgr.Instance.GetById(id) == null || !_dataTable.TryGetValue(id, out var data) ||
                plane == null || !plane.CanWalk(tile)) return false;
            bool entering = !data.IsPlaced || data.PlaneId != planeId;
            data.BirthOrder = planeMgr.NpcSystem.PlaceMember(plane.Id, id, entering) ?? data.BirthOrder;
            data.PlaneId = planeId; data.TileId = tile; data.IsPlaced = true;
            return true;
        }

        /// <summary>启动前核对可达邻格，空闲时没有上一次行程的残留进度。</summary>
        internal bool TryStartMove(int id, TileId target)
        {
            var data = GetData(id);
            if (target == data.TileId || !GetMoveCandidates(id).Contains(target)) return false;
            data.TargetTile = target;
            return true;
        }

        /// <summary>每周按当前速度推进，抵达时才更新正式所在格。</summary>
        internal string AdvanceMove(int id, float speed)
        {
            var data = GetData(id);
            var target = data.TargetTile!.Value;
            double next = data.Progress + Math.Min((double)speed, AdjacentDistance - data.Progress);
            if (next >= AdjacentDistance &&
                (data.TileId.DistanceTo(target) != 1 || !PlaceCore(id, data.PlaneId, target)))
                return "blocked";
            data.Progress = next;
            data.ProcessedWeeks = checked(data.ProcessedWeeks + 1);
            return next >= AdjacentDistance ? "arrived" : "moving";
        }

        // 由行为槽在抵达、受阻或离开位面时统一清理。
        internal void StopMove(int id)
        {
            var data = GetData(id);
            data.TargetTile = null;
            data.Progress = 0;
            data.ProcessedWeeks = 0;
        }

        /// <summary>位面销毁只解除落地，不销毁NPC实体；以后仍可通过本系统重新放置。</summary>
        internal void LeavePlane(int id, int planeId)
        {
            if (_dataTable.TryGetValue(id, out var data) && data.IsPlaced && data.PlaneId == planeId)
            {
                NpcMgr.Instance.BehaviorSystem.StopWeeklyAction(id);
                data.IsPlaced = false; data.BirthOrder = -1;
            }
        }

        /// <summary>列出已放置且空闲的活跃角色可走的邻格</summary>
        public IReadOnlyList<TileId> GetMoveCandidates(int id)
        {
            var mgr = NpcMgr.Instance;
            var npc = mgr.GetById(id);
            var data = GetPosition(id) ?? throw new InvalidOperationException("NPC尚未落地。");
            if (!npc.IsAlive || mgr.BehaviorSystem.GetPrimary(id) != null)
                return Array.Empty<TileId>();
            var plane = PlaneMgr.Instance?.GetPlaneById(data.PlaneId);
            if (plane == null || !plane.CanWalk(data.TileId)) return Array.Empty<TileId>();
            var result = new List<TileId> { data.TileId };
            if (GetActionSpeed(npc) > 0)
                for (int direction = 0; direction < 6; direction++)
                {
                    var target = data.TileId.Neighbor(direction);
                    if (plane.CanWalk(target)) result.Add(target);
                }
            return result.AsReadOnly();
        }

        /// <summary>位置提供中心和半径，实际空间查询交给本位面的地块系统。</summary>
        public IReadOnlyList<Tile> GetVisibleTiles(int id)
        {
            var npc = NpcMgr.Instance.GetById(id);
            var data = GetPosition(id) ?? throw new InvalidOperationException("NPC尚未落地。");
            var plane = PlaneMgr.Instance.GetPlaneById(data.PlaneId);
            return plane.GetTilesInRange(data.TileId, GetDisplayRadius(npc));
        }

        /// <summary>读取角色当前探索行动速度</summary>
        public float GetActionSpeed(Npc npc) => ReadExplorationValue(npc, "ExploreActionSpeed");
        /// <summary>向下取整得到角色的探索展示半径</summary>
        public double GetDisplayRadius(Npc npc) => Math.Floor((double)ReadExplorationValue(npc, "ExploreDisplayRadius"));

        /// <summary>校验探索行动速度和展示半径的属性定义</summary>
        internal static void ValidateExplorationDefinitions()
        {
            ValidateDefinition(StatDefineMgr.Instance?.Get("ExploreActionSpeed"), "ExploreActionSpeed");
            ValidateDefinition(StatDefineMgr.Instance?.Get("ExploreDisplayRadius"), "ExploreDisplayRadius");
        }

        /// <summary>验证探索属性的归属、类型、上下限及默认值</summary>
        private static void ValidateDefinition(StatDefine define, string id)
        {
            if (define == null || define.ID != id || define.Type != "Npc" || define.BaseType != StatBaseType.Derived ||
                !float.IsFinite(define.DefaultValue) || define.DefaultValue < 0 || define.MinValue != 0 ||
                define.MaxValue is float max && (!float.IsFinite(max) || max < 0))
                throw new InvalidOperationException($"探索属性{id}缺失或定义非法。");
        }

        /// <summary>校验探索属性定义并读取非负有限的最终值</summary>
        private static float ReadExplorationValue(Npc npc, string id)
        {
            ValidateDefinition(npc.Stats?.FindDefinition(id), id);
            // 直接复用现有属性计算；不新建属性包装类，也不以默认0掩盖缺定义。
            float value = npc.Stats.GetReadOnly(id);
            if (!float.IsFinite(value) || value < 0) throw new InvalidOperationException($"探索属性{id}的最终值非法。");
            return value;
        }

        /// <summary>终止周行动，解除位面成员身份并注销位置</summary>
        public override void Unregister(int id)
        {
            NpcMgr.Instance?.BehaviorSystem.StopWeeklyAction(id);
            PlaneMgr.Instance?.NpcSystem.RemoveMemberFromAll(id);
            base.Unregister(id);
        }

        /// <summary>逐个注销角色位置及各自关联状态</summary>
        public void Clear()
        {
            foreach (int id in _dataTable.Keys.ToArray()) Unregister(id);
        }
    }
}
