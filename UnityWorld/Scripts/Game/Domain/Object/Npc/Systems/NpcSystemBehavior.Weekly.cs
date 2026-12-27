// 重要 TODO：未来建立独立的 NPC 周行动系统时，将周决策和结算流程迁入该系统。主次行为槽继续由 NpcSystemBehavior 管理。
#nullable enable annotations

using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

public partial class NpcSystemBehavior
{
    /// <summary>移动行动标识</summary>
    private const string Move = MoveBehavior.BehaviorIdConstant;
    /// <summary>探索行动标识</summary>
    private const string Explore = ExploreBehavior.BehaviorIdConstant;
    /// <summary>工作行动标识</summary>
    private const string Work = WorkBehavior.BehaviorIdConstant;

    // 每种行动只有一个名额。可走邻格的数量只影响第二次抽选。
    /// <summary>有可达邻格时的行动选项</summary>
    private static readonly IReadOnlyList<string> AllActions = Array.AsReadOnly(new[] { Move, Explore, Work });
    /// <summary>原地可做的行动选项</summary>
    private static readonly IReadOnlyList<string> LocalActions = Array.AsReadOnly(new[] { Explore, Work });

    /// <summary>读取角色的当前地块和主行动状态快照</summary>
    public NpcActionSnapshot GetAction(int id)
    {
        var position = NpcMgr.Instance.PositionSystem.GetPosition(id);
        var primary = GetPrimary(id);
        var weekly = primary?.IsWeeklyManaged == true ? primary : null;
        var move = weekly as MoveBehavior;
        string state = primary == null ? "idle" : weekly?.BehaviorId.ToLowerInvariant() ?? "busy";
        return new(id, position != null, position?.PlaneId, position?.TileId, state,
            weekly?.FromTile, move?.TargetTile ?? weekly?.FromTile,
            move?.Progress ?? 0, move != null ? MoveBehavior.AdjacentDistance : 0);
    }

    // 显式指令和 NPC 自主决策共用启动规则。这里只占用主行为槽，进度由 OnWeek 结算。
    /// <summary>尝试占用主行为槽并发起到目标格的周制移动</summary>
    public bool TryStartMove(int id, TileId target) => TryStartWeeklyAction(id, Move, target) != null;
    /// <summary>尝试启动周制原地探索</summary>
    public bool TryStartExplore(int id) => TryStartWeeklyAction(id, Explore, null) != null;
    /// <summary>尝试启动周制原地工作</summary>
    public bool TryStartWork(int id) => TryStartWeeklyAction(id, Work, null) != null;

    /// <summary>确认角色已登记、仍存活且属于当前位面</summary>
    private static bool IsLiveMember(Npc? npc, NpcPositionData? position, Plane? plane)
        => npc != null && position != null && plane != null && position.PlaneId == plane.Id.Value
            && plane.ContainsNpc(npc.Id) && NpcMgr.Instance.BioSystem.Contains(npc.Id)
            && NpcMgr.Instance.BioSystem.GetData(npc.Id).IsAlive;

    /// <summary>校验角色和目标格，为空闲角色建立周制行动</summary>
    private BehaviorBase? TryStartWeeklyAction(int id, string action, TileId? target)
    {
        if (WorldMgr.IsSavingOrLoading) return null;
        var mgr = NpcMgr.Instance;
        if (mgr == null || !IsIdle(id)) return null;
        var npc = mgr.GetById(id);
        var position = mgr.PositionSystem.GetPosition(id);
        var plane = position == null ? null : PlaneMgr.Instance?.GetPlaneById(position.PlaneId);
        if (!IsLiveMember(npc, position, plane) || plane.State != PlaneTypes.PlaneState.Active
            || !plane.CanWalk(position.TileId)) return null;

        BehaviorBase next;
        switch (action)
        {
            case Move:
                // 对外的位置查询含本格；真正启动一步移动只接受有正速度的合法邻格。
                if (!target.HasValue || target.Value == position.TileId
                    || !NpcMgr.Instance.PositionSystem.GetMoveCandidates(npc.Id).Contains(target.Value)) return null;
                next = new MoveBehavior(position.PlaneId, position.TileId, target.Value);
                NpcMgr.Instance.PositionSystem.SetMoving(npc.Id, true);
                break;
            case Explore:
                next = new ExploreBehavior(position.PlaneId, position.TileId);
                break;
            case Work:
                next = new WorkBehavior(position.PlaneId, position.TileId);
                break;
            default:
                return null;
        }
        // 周主行为的开始和结束都不调用旧秒制行为的故事回调。
        next.Ownerint = npc.Id;
        _dataTable[npc.Id].PrimaryBehavior = next;
        return next;
    }

    /// <summary>终止周制主行为，移动时一并清除步行标记</summary>
    internal void StopWeeklyAction(int id)
    {
        // 离位、注销或源格失效时释放同一个绑定。只有走路才持有位置系统的 Walking 标记。
        if (GetPrimary(id) is not { IsWeeklyManaged: true } weekly) return;
        _dataTable[id].PrimaryBehavior = null;
        if (weekly is MoveBehavior) NpcMgr.Instance.PositionSystem.SetMoving(id, false);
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
        if (action == Move && neighbors.Count > 0)
        {
            SelectMoveTargetByStrategy(npc, destinations, neighbors, ref target);
            target ??= neighbors[PlaneSystemNpc.CreateRandom(plane.Id, position.BirthOrder, week, 2).Range(0, neighbors.Count)];
        }
        // 非法的非空答案原样交给启动校验，以便产生 decision_error，不能回退重抽。
        return (action, target);
    }

    /// <summary>结算本角色的世界周，空闲时可以选择新行动。</summary>
    internal NpcWeekResult OnWeek(Plane plane, int id, long week) =>
        AdvanceAction(plane, id, week, confirmedMoveOnly: false);

    // 只走已确认的行程，既不调度其他角色，也不会在到达后替玩家选择下一件事。
    internal NpcWeekResult AdvanceConfirmedMove(Plane plane, int id) =>
        AdvanceAction(plane, id, 0, confirmedMoveOnly: true);

    private NpcWeekResult AdvanceAction(Plane plane, int id, long week, bool confirmedMoveOnly)
    {
        var mgr = NpcMgr.Instance;
        var before = GetAction(id);
        var npc = mgr.GetById(id);
        var position = mgr.PositionSystem.GetPosition(id);
        var primary = GetPrimary(id);
        var weekly = primary?.IsWeeklyManaged == true ? primary : null;
        float speed = 0;

        // 汇总本周结算类型、前后快照和遭遇
        NpcWeekResult Result(string kind, string reason = "", TileId? rejectedTarget = null,
            string? eventId = null, string? cardId = null)
        {
            var move = weekly as MoveBehavior;
            return new(id, position?.BirthOrder ?? -1, kind, rejectedTarget ?? move?.TargetTile ?? weekly?.FromTile,
                move != null ? speed : 0, before, GetAction(id), move?.Progress ?? 0, reason)
            {
                Action = weekly?.BehaviorId.ToLowerInvariant(),
                EventId = eventId,
                GrantedCardId = cardId
            };
        }

        if (!IsLiveMember(npc, position, plane))
        {
            StopWeeklyAction(id);
            return Result("skipped", "NPC不存在、死亡或不属于此位面。");
        }
        if (plane.State != PlaneTypes.PlaneState.Active) return Result("skipped", "位面未激活。");
        bool canWalk = plane.CanWalk(position.TileId);
        // 世界周只记日常基础。秒制行为不提供闭关收益，运转点仅来自单人舞台。
        if (confirmedMoveOnly && weekly is not MoveBehavior)
            return Result("skipped", "当前没有已确认的行程。");
        if (!confirmedMoveOnly && canWalk) CultivationMgr.Instance.SettleWeek(npc);
        if (primary != null && weekly == null) return Result("busy", "已有秒制主行为。");
        if (!canWalk
            || weekly != null && (weekly.PlaneId != position.PlaneId || weekly.FromTile != position.TileId)
            || weekly is MoveBehavior route && !plane.CanWalk(route.TargetTile))
        {
            StopWeeklyAction(id);
            return Result("blocked", "周行动的来源或目标已失效。");
        }

        if (weekly == null || weekly is MoveBehavior)
        {
            // 空闲者用速度确定可选种类，途中 Move 每周重新读速度。原地行动与速度无关。
            speed = mgr.PositionSystem.GetActionSpeed(npc);
        }
        if (weekly == null)
        {
            var neighbors = mgr.PositionSystem.GetMoveCandidates(id).Where(tile => tile != position.TileId).ToArray();
            var choice = ChooseWeeklyAction(npc, plane, position, week, neighbors);
            weekly = TryStartWeeklyAction(id, choice.Action, choice.Target);
            if (weekly == null)
                return Result("decision_error", $"不合法的周行动或目标：{choice.Action} / {choice.Target}。", choice.Target);
        }

        // 每一条分支只办一次当前行动。即使到达或本格行动结束，也到下周才会重新选择。
        switch (weekly)
        {
            case MoveBehavior move:
                string outcome = move.AdvanceWeek(npc, speed);
                if (outcome != "moving") StopWeeklyAction(id);
                return Result(outcome, outcome == "blocked" ? "目标无法到达。" : "");
            case ExploreBehavior explore:
                var random = PlaneSystemNpc.CreateRandom(plane.Id, position.BirthOrder, week, 4);
                var encounter = explore.AdvanceWeek(plane, random);
                StopWeeklyAction(id);
                return Result("explored", eventId: encounter.EventId, cardId: encounter.GrantedCardId);
            case WorkBehavior:
                StopWeeklyAction(id);
                return Result("worked");
            default:
                return Result("invalid_state", $"未识别的周行为：{weekly.BehaviorId}。");
        }
    }
}
