using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.SectWorld;

/// <summary>打开天下时取一次当前位面的名册和位置。查阅期间不推进世界或个人周历。</summary>
internal sealed class SectAtlasData
{
    internal Plane Plane { get; }
    internal Sect Player { get; }
    internal TileId Origin { get; }
    internal IReadOnlyList<Sect> Sects { get; }
    internal IReadOnlyDictionary<TileId, List<Npc>> People { get; }
    internal IReadOnlyDictionary<int, TileId> Locations { get; }
    internal IReadOnlyDictionary<int, TileId> Banners { get; }

    internal SectAtlasData(Sect player, int? previousNpcId)
    {
        Player = player;
        Plane = PlaneMgr.Instance.MainPlane;
        Sects = SectMgr.Instance.GetAll().OrderBy(s => s.Id).ToArray();
        var people = new Dictionary<TileId, List<Npc>>();
        var locations = new Dictionary<int, TileId>();
        foreach (int id in Plane.NpcIds.Order())
        {
            var position = NpcMgr.Instance.PositionSystem.GetPosition(id);
            if (position == null || position.PlaneId != Plane.Id.Value) continue;
            locations.Add(id, position.TileId);
            if (!people.TryGetValue(position.TileId, out var group)) people.Add(position.TileId, group = []);
            group.Add(NpcMgr.Instance.GetById(id));
        }
        Locations = locations;
        People = people;

        // 创世落点不会随档案保留。旗记跟随名册中第一位在场者，不代表山门或土地归属。
        var banners = new Dictionary<int, TileId>();
        foreach (var sect in Sects)
        {
            foreach (int id in sect.GetMemberIds())
            {
                if (!locations.TryGetValue(id, out var point)) continue;
                banners.Add(sect.Id, point);
                break;
            }
        }
        Banners = banners;
        Origin = previousNpcId is int member && locations.TryGetValue(member, out var origin)
            ? origin : banners.TryGetValue(player.Id, out var home) ? home : Plane.Tiles.Keys.First();
    }

    internal ExplorationTile Describe(TileId tile) =>
        ExplorationSession.DescribeTile(Plane, GameDataMgr.Instance.MapCatalog, Plane.Tiles[tile].CopyForObservation());

    internal string Realm(Npc npc) => PlayerLoadoutAttributes.RealmName(npc);

    internal bool CanTrain(Npc npc) => Player.HasMember(npc.Id) && Locations.ContainsKey(npc.Id) && npc.IsAlive;

    internal string Activity(Npc npc)
    {
        if (!npc.IsAlive) return "已故";
        return npc.GetPrimaryBehavior()?.BehaviorId switch
        {
            BehaviorMgr.MoveId => "赶路中",
            BehaviorMgr.ExploreId => "探索中",
            BehaviorMgr.WorkId => "劳作中",
            BehaviorMgr.PracticeId => "修炼中",
            BehaviorMgr.SocialId => "交游中",
            BehaviorMgr.HealId => "疗伤中",
            null when TrainMgr.Instance.GetByNpcId(npc.Id) is { } train => $"培养 {train.ElapsedWeeks} 周",
            null => "空闲",
            _ => "行动中"
        };
    }

    // 地图只标出步行路径。出发仍由培养页对第一格重新检查和确认。
    internal IReadOnlyList<TileId> PlanWalk(int npcId, TileId goal)
    {
        var start = Locations[npcId];
        if (start == goal || !Plane.CanWalk(goal)) return [];
        var positions = NpcMgr.Instance.PositionSystem;
        var firstSteps = positions.GetMoveCandidates(npcId).Where(tile => tile != start).ToHashSet();
        // 候选均为邻格，直接读与个人地图相同的观察半径，避免为一次预览扫描整个位面。
        if (firstSteps.Count == 0 || positions.GetDisplayRadius(NpcMgr.Instance.GetById(npcId)) < 1) return [];
        var queue = new PriorityQueue<TileId, (int Total, int Remaining)>();
        var previous = new Dictionary<TileId, TileId>();
        var distance = new Dictionary<TileId, int> { [start] = 0 };
        var settled = new HashSet<TileId>();
        queue.Enqueue(start, (0, 0));
        while (queue.TryDequeue(out var tile, out _))
        {
            if (!settled.Add(tile)) continue;
            if (tile == goal)
            {
                var route = new List<TileId> { goal };
                while (tile != start) route.Add(tile = previous[tile]);
                route.Reverse();
                return route;
            }
            int steps = distance[tile] + 1;
            for (int i = 0; i < 6; i++)
            {
                var next = tile.Neighbor(i);
                if (settled.Contains(next) || distance.GetValueOrDefault(next, int.MaxValue) <= steps) continue;
                if (tile == start && !firstSteps.Contains(next)) continue;
                if (!Plane.CanWalk(next))
                {
                    settled.Add(next);
                    continue;
                }
                previous[next] = tile;
                distance[next] = steps;
                int remaining = next.DistanceTo(goal);
                queue.Enqueue(next, (steps + remaining, remaining));
            }
        }
        return [];
    }
}
