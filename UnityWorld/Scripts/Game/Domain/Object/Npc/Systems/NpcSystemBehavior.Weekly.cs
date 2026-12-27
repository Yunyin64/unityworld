// 重要 TODO：未来建立独立的 NPC 周行动系统时，将周决策和结算流程迁入该系统。主次行为槽继续由 NpcSystemBehavior 管理。
#nullable enable annotations

using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

public partial class NpcSystemBehavior
{
    // 每种行动只有一个名额。可走邻格的数量只影响第二次抽选。
    /// <summary>有可达邻格时的行动选项</summary>
    private static readonly IReadOnlyList<string> AllActions =
        Array.AsReadOnly(new[] { BehaviorMgr.MoveId, BehaviorMgr.ExploreId, BehaviorMgr.WorkId });
    /// <summary>原地可做的行动选项</summary>
    private static readonly IReadOnlyList<string> LocalActions =
        Array.AsReadOnly(new[] { BehaviorMgr.ExploreId, BehaviorMgr.WorkId });

    /// <summary>行程处理完毕，通知角色、目标、清理前的累计路程和本周速度。零速时路程不变。</summary>
    public event Action<int, TileId, double, float>? MoveProcessed;
    /// <summary>本格探索完成，通知角色、实际命中的遭遇和授予的卡。未命中或未授卡时对应编号为空。</summary>
    public event Action<int, string?, string?>? Explored;
    /// <summary>本格工作完成，通知角色编号。</summary>
    public event Action<int>? Worked;
    /// <summary>周行动受阻，通知角色、行为标识和原因。</summary>
    public event Action<int, string?, string>? ActionBlocked;

    // 显式指令和 NPC 自主决策共用启动规则。这里只占用主行为槽，进度由 AdvanceAction 结算。
    /// <summary>尝试占用主行为槽并发起到目标格的周制移动</summary>
    public bool TryStartMove(int id, TileId target) => TryStartWeeklyAction(id, BehaviorMgr.MoveId, target) != null;
    /// <summary>尝试启动周制原地探索</summary>
    public bool TryStartExplore(int id) => TryStartWeeklyAction(id, BehaviorMgr.ExploreId, null) != null;
    /// <summary>尝试启动周制原地工作</summary>
    public bool TryStartWork(int id) => TryStartWeeklyAction(id, BehaviorMgr.WorkId, null) != null;

    /// <summary>确认角色已登记、仍存活且属于当前位面</summary>
    private static bool IsLiveMember(Npc? npc, NpcPositionData? position, Plane? plane)
        => npc != null && position != null && plane != null && position.PlaneId == plane.Id.Value
            && plane.ContainsNpc(npc.Id) && NpcMgr.Instance.HealthSystem.Contains(npc.Id)
            && npc.IsAlive;

    /// <summary>校验角色和目标格，为空闲角色建立周制行动</summary>
    private BehaviorData? TryStartWeeklyAction(int id, string action, TileId? target)
    {
        if (WorldMgr.IsSavingOrLoading) return null;
        var mgr = NpcMgr.Instance;
        if (mgr == null || !IsIdle(id)) return null;
        var npc = mgr.GetById(id);
        var position = mgr.PositionSystem.GetPosition(id);
        var plane = position == null ? null : PlaneMgr.Instance?.GetPlaneById(position.PlaneId);
        if (!IsLiveMember(npc, position, plane) || plane.State != PlaneTypes.PlaneState.Active
            || !plane.CanWalk(position.TileId)) return null;

        if (action == BehaviorMgr.MoveId)
        {
            if (target == null || !mgr.PositionSystem.TryStartMove(id, target.Value)) return null;
        }
        else if (action is not (BehaviorMgr.ExploreId or BehaviorMgr.WorkId)) return null;

        var next = new BehaviorData
        {
            BehaviorId = action, IsWeeklyManaged = true,
            PlaneId = position.PlaneId, FromTile = position.TileId
        };
        StartPrimary(id, next);
        return next;
    }

    /// <summary>卸载角色、离开位面或结束培养时只解除行程，不执行完成奖励。</summary>
    internal void StopWeeklyAction(int id)
    {
        if (GetPrimary(id) is not { IsWeeklyManaged: true } weekly) return;
        if (weekly.BehaviorId == BehaviorMgr.MoveId) NpcMgr.Instance.PositionSystem.StopMove(id);
        GetData(id).PrimaryBehavior = null;
    }

    /// <summary>预留按角色和地图提供行动意向地点的入口</summary>
    private static void GetPreferredDestinations(Npc npc, Plane plane, long week,
        List<(int PlaneId, TileId Tile)> destinations)
    {
        // TODO: 空闲决策时根据角色和地图提供零到多个意向点，可跨多步。当前留空供后两步读取。
    }

    /// <summary>预留按角色意向选择本周行动的入口</summary>
    private static void SelectWeeklyBehavior(Npc npc, IReadOnlyList<(int PlaneId, TileId Tile)> destinations,
        IReadOnlyList<string> availableActions, ref string? selected)
    {
        // TODO: 按角色意向从本周可用选项中选一个主行为。当前不填写，由调用方执行默认抽选。
    }

    /// <summary>预留按角色意向选择可达邻格的入口</summary>
    private static void SelectMoveTargetByStrategy(Npc npc, IReadOnlyList<(int PlaneId, TileId Tile)> destinations,
        IReadOnlyList<TileId> neighbors, ref TileId? target)
    {
        // TODO: 仅在新选 Move 时结合角色意向挑一个可走邻格。当前不填写，由外层抽选和校验。
    }

    /// <summary>结合策略和独立随机流决定新周行动及其目标</summary>
    private static (string Action, TileId? Target) ChooseWeeklyAction(Npc npc, Plane plane,
        NpcPositionData position, long week, IReadOnlyList<TileId> neighbors)
    {
        var destinations = new List<(int PlaneId, TileId Tile)>();
        GetPreferredDestinations(npc, plane, week, destinations);

        var available = neighbors.Count > 0 ? AllActions : LocalActions;
        string? action = null;
        SelectWeeklyBehavior(npc, destinations, available, ref action);
        // 选种类、选邻格和探索遇事分别使用独立随机流，后续某一步的抽数不会改变其余结果。
        action ??= available[PlaneSystemNpc.CreateRandom(plane.Id, position.BirthOrder, week, 3).Range(0, available.Count)];
        TileId? target = null;
        if (action == BehaviorMgr.MoveId && neighbors.Count > 0)
        {
            SelectMoveTargetByStrategy(npc, destinations, neighbors, ref target);
            target ??= neighbors[PlaneSystemNpc.CreateRandom(plane.Id, position.BirthOrder, week, 2).Range(0, neighbors.Count)];
        }
        // 非法的非空答案原样交给启动校验，不能回退重抽。
        return (action, target);
    }

    // 世界周可以自主决策。培养不传世界周数，只推进已确认的行程，返回是否实际走出了距离。
    internal bool AdvanceAction(Plane plane, int id, long? worldWeek)
    {
        var mgr = NpcMgr.Instance;
        var npc = mgr.GetById(id);
        // GetPosition 返回推进前的位置副本，抵达后真实行程会清零。
        var position = mgr.PositionSystem.GetPosition(id);
        if (!IsLiveMember(npc, position, plane))
        {
            StopWeeklyAction(id);
            return false;
        }
        if (plane.State != PlaneTypes.PlaneState.Active) return false;

        var primary = GetPrimary(id);
        var weekly = primary is { IsWeeklyManaged: true, Duration: null } ? primary : null;
        if (worldWeek == null && weekly?.BehaviorId != BehaviorMgr.MoveId) return false;
        bool canWalk = plane.CanWalk(position.TileId);
        // 培养移动由 Train 在实际耗周后结算。参加世界周的修士忙碌或受阻也经过了一周。
        if (worldWeek != null)
        {
            HealthMgr.Instance.SettleWeek(npc);
            if (canWalk) CultivationMgr.Instance.SettleWeek(npc);
        }
        if (primary != null && weekly == null) return false;

        bool Blocked(string reason)
        {
            StopWeeklyAction(id);
            if (weekly != null) Trigger(id, weekly, BehaviorStoryTrigger.OnInterrupt);
            ActionBlocked?.Invoke(id, weekly?.BehaviorId, reason);
            return false;
        }

        if (!canWalk || weekly != null && (weekly.PlaneId != position.PlaneId || weekly.FromTile != position.TileId)
            || weekly?.BehaviorId == BehaviorMgr.MoveId && !plane.CanWalk(position.TargetTile!.Value))
            return Blocked("周行动的来源或目标已失效。");

        if (weekly == null)
        {
            var neighbors = mgr.PositionSystem.GetMoveCandidates(id).Where(tile => tile != position.TileId).ToArray();
            var choice = ChooseWeeklyAction(npc, plane, position, worldWeek.Value, neighbors);
            weekly = TryStartWeeklyAction(id, choice.Action, choice.Target);
            if (weekly == null)
            {
                ActionBlocked?.Invoke(id, choice.Action, $"不合法的周行动或目标：{choice.Action} / {choice.Target}。");
                return false;
            }
        }

        // 一周只办一次当前行动。抵达后先释放行程，再触发完成故事。
        switch (weekly.BehaviorId)
        {
            case BehaviorMgr.MoveId:
                var route = mgr.PositionSystem.GetData(id);
                var target = route.TargetTile!.Value;
                float speed = mgr.PositionSystem.GetActionSpeed(npc);
                string outcome = mgr.PositionSystem.AdvanceMove(id, speed);
                if (outcome == "blocked") return Blocked("目标无法到达。");
                double progress = route.Progress;
                Advance(id, weekly, 1);
                if (outcome == "arrived")
                {
                    mgr.PositionSystem.StopMove(id);
                    CompletePrimary(id, weekly);
                }
                MoveProcessed?.Invoke(id, target, progress, speed);
                return progress > position.Progress;
            case BehaviorMgr.ExploreId:
                Advance(id, weekly, 1);
                var random = PlaneSystemNpc.CreateRandom(plane.Id, position.BirthOrder, worldWeek.Value, 4);
                var encounter = ExploreEncounterData.Resolve(plane, weekly.FromTile, id, random);
                CompletePrimary(id, weekly);
                Explored?.Invoke(id, encounter.EventId, encounter.GrantedCardId);
                return true;
            case BehaviorMgr.WorkId:
                Advance(id, weekly, 1);
                CompletePrimary(id, weekly);
                Worked?.Invoke(id);
                return true;
            default:
                ActionBlocked?.Invoke(id, weekly.BehaviorId, $"未识别的周行为：{weekly.BehaviorId}。");
                return false;
        }
    }
}
