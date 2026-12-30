using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.SectWorld;

/// <summary>天下图左册。重名的组织和地点以实际方位、距离与位置区分，点击只查看。</summary>
public partial class SectIndex : PanelContainer
{
    private enum Kind { Members, Groups, People, Places }
    private sealed record Entry(string Title, string Note, string Mark, string Keywords, TileId? Place,
        int? Person = null, int? Group = null, bool Region = false);

    internal event Action<int>? PersonRequested;
    internal event Action<int>? SectRequested;
    internal event Action<TileId, bool>? PlaceRequested;

    private const int PageSize = 12;
    private readonly List<Entry> members = [], groups = [], people = [], places = [];
    private readonly List<Button> rows = [];
    private SectAtlasData data = null!;
    private Button[] tabs = [];
    private LineEdit search = null!;
    private ScrollContainer scroll = null!;
    private Button previous = null!, next = null!;
    private Entry[] shown = [];
    private Kind kind;
    private int page;
    private int? selectedPerson, selectedGroup;
    private TileId? selectedPlace;

    /// <summary>翻页只复用一页名录按钮。</summary>
    public override void _Ready()
    {
        tabs = [GetNode<Button>("%Members"), GetNode<Button>("%Groups"), GetNode<Button>("%People"), GetNode<Button>("%Places")];
        for (int i = 0; i < tabs.Length; i++)
        {
            var tab = (Kind)i;
            tabs[i].Pressed += () => Switch(tab);
        }
        search = GetNode<LineEdit>("%Search");
        search.TextChanged += _ => Filter();
        search.TextSubmitted += _ =>
        {
            if (shown.Length > 0) OpenEntry(page * PageSize);
        };
        scroll = GetNode<ScrollContainer>("%ListScroll");
        previous = GetNode<Button>("%Previous");
        next = GetNode<Button>("%Next");
        previous.Pressed += () => { page--; Present(); };
        next.Pressed += () => { page++; Present(); };
        GetNode<Button>("%House").Pressed += () => SectRequested?.Invoke(data.Player.Id);
        var container = GetNode<VBoxContainer>("%Entries");
        var template = GD.Load<PackedScene>("res://scenes/sect/sect_index_row.tscn");
        for (int i = 0; i < PageSize; i++)
        {
            var row = template.Instantiate<Button>();
            int index = i;
            row.Pressed += () => OpenEntry(page * PageSize + index);
            container.AddChild(row);
            rows.Add(row);
        }
    }

    internal void Bind(SectAtlasData value)
    {
        data = value;
        members.Clear();
        groups.Clear();
        people.Clear();
        places.Clear();
        var catalog = GameDataMgr.Instance.MapCatalog;
        var belonging = new Dictionary<int, List<string>>();
        foreach (var sect in data.Sects)
        {
            foreach (int id in sect.GetMemberIds())
            {
                if (!belonging.TryGetValue(id, out var names)) belonging.Add(id, names = []);
                names.Add(sect.Name);
            }
            TileId? flag = data.Banners.TryGetValue(sect.Id, out var banner) ? banner : null;
            string part = sect.Id == data.Player.Id ? "本门" : "势力";
            groups.Add(new(sect.Name, $"{sect.MemberCount} 人　{Locality(flag)}", part,
                sect.Description, flag, Group: sect.Id));
        }
        foreach (int id in data.Player.GetMemberIds())
        {
            var npc = NpcMgr.Instance.GetById(id);
            TileId? point = data.Locations.TryGetValue(id, out var pos) ? pos : null;
            members.Add(new(npc.GetName(), $"{data.Realm(npc)} · {data.Activity(npc)}", "门人",
                Locality(point), point, Person: id));
        }
        foreach (var (id, point) in data.Locations)
        {
            var npc = NpcMgr.Instance.GetById(id);
            string owner = belonging.TryGetValue(id, out var names) ? string.Join("、", names) : "散修";
            people.Add(new(npc.GetName(), $"{data.Realm(npc)} · {owner}",
                data.Player.HasMember(id) ? "门人" : "人物", Locality(point), point, Person: id));
        }
        foreach (var site in LandMarkMgr.Instance.GetByPlane(data.Plane.Id.Value))
        {
            if (!site.IsActive || !catalog.LandMarks.TryGetValue(site.DefineId, out var def) || def.IsHide) continue;
            places.Add(new(def.DisplayName, Locality(site.Position), "地标",
                string.Join(" ", def.Tags), site.Position));
        }
        foreach (var region in RegionMgr.Instance.GetByPlane(data.Plane.Id.Value))
        {
            if (region.OwnedTiles.Count == 0) continue;
            var center = region.OwnedTiles.MinBy(tile => tile.DistanceTo(region.Anchor));
            places.Add(new(catalog.Regions[region.DefineId].DisplayName, $"范围 {region.OwnedTiles.Count} 格",
                "地区", "", center, Region: true));
        }
        var house = GetNode<Button>("%House");
        house.Text = house.TooltipText = data.Player.Name;
        GetNode<Label>("%Reference").Text = $"距 ({data.Origin.Q}, {data.Origin.R}) 的直线格数";
        var status = data.Player.FoundedWeek is long week ? $"立宗已 {UnityWorld.Game.World.WorldTime.CurrentDate.ElapsedWeeks - week} 周" : "尚未建宗";
        GetNode<Label>("%HouseNote").Text = $"{status}　·　门下 {members.Count} 人";
        Filter();
    }

    private string Locality(TileId? position)
    {
        if (position is not TileId tile) return "未在本界";
        var value = data.Plane.Tiles[tile];
        var catalog = GameDataMgr.Instance.MapCatalog;
        return value.RegionId is int region && RegionMgr.Instance.GetById(region) is { } area
            ? catalog.Regions[area.DefineId].DisplayName : catalog.Tiles[value.TypeId].DisplayName;
    }

    internal void FocusSearch() { search.GrabFocus(); search.SelectAll(); }

    internal bool ClearSearch()
    {
        if (search.Text.Length == 0) return false;
        search.Text = "";
        Filter();
        return true;
    }

    private void Switch(Kind tab)
    {
        kind = tab;
        search.Text = "";
        Filter();
    }

    private void Filter()
    {
        if (data == null) return;
        for (int i = 0; i < tabs.Length; i++)
            tabs[i].ThemeTypeVariation = (int)kind == i ? "SelectedButton" : "";
        var (items, hint) = kind switch
        {
            Kind.Members => (members, "找门人、境界或行程"),
            Kind.Groups => (groups, "找势力或所在地"),
            Kind.People => (people, "找姓名、境界或所属势力"),
            _ => (places, "找地区、地标或标签")
        };
        search.PlaceholderText = hint;
        string term = search.Text.Trim();
        bool Matches(Entry item) => term.Length == 0 ||
            $"{item.Title} {item.Note} {item.Mark} {item.Keywords}".Contains(term, StringComparison.OrdinalIgnoreCase);
        IEnumerable<Entry> filtered = items.Where(Matches);
        if (kind != Kind.Members) filtered = filtered.OrderBy(Distance);
        shown = filtered.ToArray();
        int count = shown.Length;
        string title = $"{tabs[(int)kind].Text}  {count}";
        // 人手少时让玩家也能从门下直接找到附近的去处，不混进名册人数。
        if (kind == Kind.Members && term.Length == 0 && count is > 0 and < 5)
        {
            var nearby = places.Where(entry => !entry.Region).OrderBy(Distance)
                .DistinctBy(entry => entry.Place).Take(5).ToArray();
            if (nearby.Length > 0)
            {
                shown = [.. shown, .. nearby];
                title += "　·　附近地标";
            }
        }
        GetNode<Label>("%Results").Text = title;
        page = 0;
        Present();
    }

    private int Distance(Entry item) => item.Place?.DistanceTo(data.Origin) ?? int.MaxValue;

    private void Present()
    {
        int pages = Math.Max(1, (shown.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        previous.Disabled = page == 0;
        next.Disabled = page == pages - 1;
        GetNode<Control>("%Pages").Visible = pages > 1;
        GetNode<Label>("%Page").Text = $"{page + 1} / {pages}";
        var empty = GetNode<Label>("%Empty");
        empty.Visible = shown.Length == 0;
        empty.Text = search.Text.Trim().Length > 0 ? "没有相符的记录" : "此册暂无记录";
        scroll.ScrollVertical = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            int index = page * PageSize + i;
            var row = rows[i];
            row.Visible = index < shown.Length;
            if (!row.Visible) continue;
            var item = shown[index];
            row.GetNode<Label>("Title").Text = item.Title;
            row.GetNode<Label>("Note").Text = item.Note;
            row.GetNode<Label>("Kind").Text = item.Mark;
            row.GetNode<Label>("Range").Text = item.Place == null ? "" : Distance(item) == 0 ? "同格" : $"{Distance(item)} 格";
            row.TooltipText = item.Title + "　" + item.Note +
                (item.Place is TileId t ? $"\n({t.Q}, {t.R})　距参照格 {Distance(item)} 格（直线）" : "");
        }
        Highlight(selectedPerson, selectedGroup, selectedPlace);
    }

    internal void Highlight(int? person, int? group, TileId? place)
    {
        (selectedPerson, selectedGroup, selectedPlace) = (person, group, place);
        for (int i = 0; i < rows.Count && page * PageSize + i < shown.Length; i++)
        {
            var item = shown[page * PageSize + i];
            bool active = person != null ? item.Person == person : group != null ? item.Group == group :
                place != null && item.Person == null && item.Group == null && item.Place == place;
            rows[i].ThemeTypeVariation = active ? "SelectedButton" : "";
        }
    }

    private void OpenEntry(int index)
    {
        if (index >= shown.Length) return;
        var item = shown[index];
        if (item.Person is int npcId) PersonRequested?.Invoke(npcId);
        else if (item.Group is int sectId) SectRequested?.Invoke(sectId);
        else if (item.Place is TileId tile) PlaceRequested?.Invoke(tile, !item.Region);
    }
}
