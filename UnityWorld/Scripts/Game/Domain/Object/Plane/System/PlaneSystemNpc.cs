using UnityWorld.Core;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

/// <summary>按位面编号管理NPC成员、入位面序号、出生落点和周遍历。</summary>
public sealed class PlaneSystemNpc
{
    private readonly Dictionary<PlaneId, PlaneNpcData> _dataTable = new();

    internal PlaneSystemNpc() { }

    /// <summary>从共享系统读取指定位面的成员数据。位面未登记时返回 null。</summary>
    public PlaneNpcData? GetData(PlaneId planeId) => _dataTable.GetValueOrDefault(planeId);

    /// <summary>随位面发布登记空成员表。</summary>
    internal void Register(PlaneId planeId, long nextBirthOrder = 0)
        => _dataTable.Add(planeId, new PlaneNpcData { NextBirthOrder = nextBirthOrder });

    /// <summary>校验角色已在本位面的可走格后补登记成员</summary>
    internal bool AddNpc(Plane plane, int id)
    {
        var position = NpcMgr.Instance?.PositionSystem.GetPosition(id);
        if (position == null || position.PlaneId != plane.Id.Value || !plane.CanWalk(position.TileId)) return false;
        return _dataTable[plane.Id].Members.Add(id);
    }

    /// <summary>移除成员并解除该角色在此位面的位置</summary>
    internal bool RemoveNpc(PlaneId planeId, int id)
    {
        if (!_dataTable[planeId].Members.Remove(id)) return false;
        NpcMgr.Instance?.PositionSystem.LeavePlane(id, planeId.Value);
        return true;
    }

    /// <summary>更新成员归属，并只在首次进入或跨位面时分配入位面序号。</summary>
    internal long? PlaceMember(PlaneId planeId, int id, bool entering)
    {
        var data = _dataTable[planeId];
        long order = data.NextBirthOrder;
        // 先检查序号溢出，失败时角色仍留在原成员表。
        long next = entering ? checked(order + 1) : order;
        foreach (var entry in _dataTable)
            if (entry.Key != planeId) entry.Value.Members.Remove(id);
        data.Members.Add(id);
        data.NextBirthOrder = next;
        return entering ? order : null;
    }

    /// <summary>角色注销时移除其成员登记。</summary>
    internal void RemoveMemberFromAll(int id)
    {
        foreach (var data in _dataTable.Values) data.Members.Remove(id);
    }

    /// <summary>解除成员落地并注销位面的成员表。</summary>
    internal void Unregister(PlaneId planeId)
    {
        var data = _dataTable[planeId];
        foreach (int id in data.NpcIds) NpcMgr.Instance?.PositionSystem.LeavePlane(id, planeId.Value);
        data.Members.Clear();
        _dataTable.Remove(planeId);
    }

    /// <summary>在随机可走地块出生并放置一个生成角色</summary>
    internal Npc Spawn(Plane plane, BirthContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.AssemblySource != NpcAssemblySource.Generated || context.MainNpc != null)
            throw new ArgumentException("随机出生需要新的Generated创建上下文。");
        return BirthAndPlace(plane, context);
    }

    /// <summary>玩家的出生来源由开局模板入口确定，普通出生仍只接受 Generated。</summary>
    internal Npc SpawnPlayer(Plane plane)
        => BirthAndPlace(plane, NpcMgr.Instance.CreatePlayerBirthContext());

    // 两种来源共用同一套落点、出生序号和失败清理。
    private Npc BirthAndPlace(Plane plane, BirthContext context)
    {
        var candidates = plane.Tiles.Values.Where(tile => plane.CanWalk(tile.Id))
            .OrderBy(tile => Plane.AxialToOffset(tile.Id).row).ThenBy(tile => Plane.AxialToOffset(tile.Id).col).ToArray();
        if (candidates.Length == 0) throw new InvalidOperationException("此位面没有合法的可步行陆地出生格。");
        // 先找落点再造NPC；失败不留下空壳，也不消耗成功出生序号。
        var target = candidates[CreateRandom(plane.Id, _dataTable[plane.Id].NextBirthOrder, 0, 1).Range(0, candidates.Length)].Id;
        var mgr = NpcMgr.Instance;
        try
        {
            var npc = mgr.Birth(context);
            if (!mgr.PositionSystem.TryPlace(npc.Id, plane.Id.Value, target))
                throw new InvalidOperationException($"角色 {npc.Id} 在位面 {plane.Id.Value} 的出生格 {target} 落地失败。");
            return npc;
        }
        catch
        {
            if (context.MainNpc != null) mgr.CleanupFailedWorldBirth(context.MainNpc);
            throw;
        }
    }

    /// <summary>按出生顺序及编号取得一周的成员快照</summary>
    internal int[] GetWeeklyNpcIds(PlaneId planeId)
        => _dataTable[planeId].NpcIds.OrderBy(id => NpcMgr.Instance.PositionSystem.GetPosition(id)?.BirthOrder ?? long.MaxValue)
            .ThenBy(id => id).ToArray();

    /// <summary>按给定顺序结算成员本周行动并追加结果</summary>
    internal void AdvanceWeek(Plane plane, long week, IEnumerable<int> ids, List<NpcWeekResult> results)
    {
        foreach (int id in ids)
            results.Add(NpcMgr.Instance.BehaviorSystem.OnWeek(plane, id, week));
    }

    /// <summary>随机数只是位面系统的局部辅助；不用实体ID或墙钟决定移动。</summary>
    internal static Rng CreateRandom(PlaneId planeId, long birthOrder, long week, uint purpose)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (uint word in new[] { (uint)WorldTime.RandomSeed, (uint)planeId.Value, (uint)birthOrder,
                (uint)(birthOrder >> 32), (uint)week, (uint)(week >> 32), purpose }) h = (h ^ word) * 16777619;
            // 种类与落脚格都取各自随机流的第一个数。打散新增用途的种子，
            // 避免一旦抽中 Move 就总往少数方向走；用途 1、2 沿用原有出生和选格序列。
            if (purpose >= 3)
            {
                h ^= h >> 16;
                h *= 0x85ebca6bu;
                h ^= h >> 13;
                h *= 0xc2b2ae35u;
                h ^= h >> 16;
            }
            // 用途 4 是尚未揭晓的探索遭遇，出生和移动仍沿用世界种子。
            return new Rng(purpose == 4 ? WorldTime.FutureSeed((int)h) : (int)h);
        }
    }
}
