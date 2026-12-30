using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.SectWorld;

public partial class SectWorldView
{
    private readonly List<int> travelers = [];
    private OptionButton traveler = null!;
    private IReadOnlyList<TileId> route = [];
    private (int Member, TileId Goal)? plannedTrip;

    private void ConnectTravel()
    {
        traveler = GetNode<OptionButton>("%Traveler");
        traveler.ItemSelected += _ => ClearRoute();
        GetNode<Button>("%Locate").Pressed += () =>
        {
            if (traveler.Selected >= 0) ShowPerson(travelers[traveler.Selected]);
        };
        GetNode<Button>("%Plan").Pressed += Plan;
        GetNode<Button>("%CancelPlan").Pressed += ClearRoute;
        GetNode<Button>("%First").Pressed += () =>
        {
            if (traveler.Selected < 0 || route.Count < 2) return;
            int id = travelers[traveler.Selected];
            plannedTrip = (id, selection.Tile);
            TrainingRequested?.Invoke(id, route[1]);
        };
    }

    private void PrepareTravelers()
    {
        traveler.Clear();
        travelers.Clear();
        foreach (int id in data.Player.GetMemberIds())
        {
            var npc = NpcMgr.Instance.GetById(id);
            if (!data.CanTrain(npc)) continue;
            travelers.Add(id);
            traveler.AddItem(npc.GetName());
        }
        // 组织档不推选新的当前成员。下拉框只选规划对象，不开始任何培养。
        int slot = previous is int idBefore ? travelers.IndexOf(idBefore) : -1;
        traveler.Select(slot);
        if (slot < 0) traveler.Text = travelers.Count == 0 ? "暂无门人" : "选择门人";
        traveler.Disabled = travelers.Count == 0;
        if (plannedTrip is not { } saved || slot < 0 || saved.Member != previous || data.Origin == saved.Goal)
        {
            ClearRoute();
            return;
        }
        selection = new(saved.Goal);
        atlas.SelectTile(selection.Tile);
        ClearRoute();
        var actor = NpcMgr.Instance.GetById(saved.Member);
        var action = actor.GetPrimaryBehavior();
        if (action == null) Plan();
        else if (action.BehaviorId == BehaviorMgr.MoveId)
        {
            // 一格可能需要数周。查图期间仍留着终点，抵达当前邻格后才重新查下一步。
            plannedTrip = saved;
            GetNode<Control>("%CancelPlan").Show();
            GetNode<Control>("%Plan").Hide();
            WriteJourney($"{actor.GetName()} · 赶路中　目标 ({saved.Goal.Q}, {saved.Goal.R})",
                "回到培养继续当前行程。抵达下一格后，天下图会重新规划余程。");
        }
    }

    private void ClearRoute()
    {
        plannedTrip = null;
        route = [];
        atlas.SetRoute(route);
        GetNode<Control>("%First").Hide();
        GetNode<Control>("%CancelPlan").Hide();
        var plan = GetNode<Button>("%Plan");
        plan.Show();
        plan.Disabled = true;
        bool assigned = traveler.Selected >= 0;
        GetNode<Button>("%Locate").Disabled = !assigned;
        if (!assigned)
        {
            WriteJourney("选择门下修士", "点选名录中的门人或从下拉列表选人，再指定目的地。");
            return;
        }
        int member = travelers[traveler.Selected];
        var npc = NpcMgr.Instance.GetById(member);
        var start = data.Locations[member];
        var target = selection.Tile;
        var place = data.Describe(target);
        string goal = string.IsNullOrWhiteSpace(place.LandmarkName) ? place.Name : place.LandmarkName;
        string title = $"{npc.GetName()}　→　{goal} ({target.Q}, {target.R})";
        if (npc.GetPrimaryBehavior() != null)
        {
            WriteJourney($"{npc.GetName()} · {data.Activity(npc)}", "回到个人培养处理当前行动后，再安排新行程。");
        }
        else if (start == target)
        {
            WriteJourney($"{npc.GetName()}　驻足于{goal} ({target.Q}, {target.R})", "在地图或名录选一处目的地，查看步行路线。");
        }
        else if (!place.CanWalk) WriteJourney(title, "此地不可步行，请选附近可通行的地格。");
        else
        {
            plan.Disabled = false;
            WriteJourney(title, $"直线相距 {start.DistanceTo(target)} 格　·　规划不消耗时间");
        }
    }

    private void Plan()
    {
        if (traveler.Selected < 0) return;
        int id = travelers[traveler.Selected];
        var goal = selection.Tile;
        route = data.PlanWalk(id, goal);
        atlas.SetRoute(route);
        if (route.Count < 2)
        {
            Notify("没有找到从当前所在格出发的步行路线。");
            return;
        }
        var destination = data.Describe(goal);
        string name = string.IsNullOrWhiteSpace(destination.LandmarkName) ? destination.Name : destination.LandmarkName;
        var first = route[1];
        WriteJourney($"{NpcMgr.Instance.GetById(id).GetName()}　→　{name} ({goal.Q}, {goal.R})　·　步行 {route.Count - 1} 格",
            $"首步去 {data.Describe(first).Name} ({first.Q}, {first.R})，回到个人地图再点该格启程。");
        GetNode<Control>("%Plan").Hide();
        GetNode<Control>("%CancelPlan").Show();
        GetNode<Control>("%First").Show();
    }

    private void WriteJourney(string title, string guidance)
    {
        var top = GetNode<Label>("%Itinerary");
        var bottom = GetNode<Label>("%Guidance");
        top.Text = top.TooltipText = title;
        bottom.Text = bottom.TooltipText = guidance;
    }
}
