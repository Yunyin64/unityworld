using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;
using Xianxia.Client.Exploration;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI.SectWorld;

/// <summary>天下图右侧的地块、人物与势力详情。链接只传出目标，由地图统一处理定位和切换。</summary>
public partial class SectInspector : PanelContainer
{
    internal event Action<int>? PersonRequested;
    internal event Action<int>? SectRequested;
    internal event Action<int>? TrainingRequested;
    internal event Action<TileId>? TileRequested;
    internal event Action? CloseRequested;

    private static readonly PackedScene Heading = GD.Load<PackedScene>("res://scenes/sect/sect_inspector_heading.tscn");
    private static readonly PackedScene Link = GD.Load<PackedScene>("res://scenes/sect/sect_inspector_link.tscn");
    private static readonly PackedScene Landmark = GD.Load<PackedScene>("res://scenes/sect/sect_inspector_landmark.tscn");
    private static readonly PackedScene Elements = GD.Load<PackedScene>("res://scenes/sect/sect_inspector_elements.tscn");
    private SectAtlasData data = null!;
    private ExplorationArt art = null!;
    private TemplateSpinePreview actor = null!;
    private VBoxContainer rows = null!;
    private Button train = null!;
    private int trainingNpcId;

    /// <summary>关闭、培养始终在滚动区之外，人物切换时只换绑定目标。</summary>
    public override void _Ready()
    {
        art = new ExplorationArt();
        rows = GetNode<VBoxContainer>("%Rows");
        actor = GetNode<TemplateSpinePreview>("%Actor");
        train = GetNode<Button>("%Train");
        train.Pressed += () => TrainingRequested?.Invoke(trainingNpcId);
        GetNode<Button>("%Close").Pressed += () => CloseRequested?.Invoke();
        actor.VisibilityChanged += () => actor.SetProcess(actor.IsVisibleInTree());
    }

    internal void Bind(SectAtlasData value) => data = value;

    internal void ShowTile(TileId tile)
    {
        var place = data.Describe(tile);
        var catalog = GameDataMgr.Instance.MapCatalog;
        string? description = place.Tile.RegionId is int id
            ? catalog.Regions[RegionMgr.Instance.GetById(id).DefineId].Description : null;
        Begin("地块", place.Name, $"{Region(place)}  ·  {Coordinates(tile)}",
            place.CanWalk ? "可步行" : "不可步行", description, place);

        // 观察副本已经剔除隐藏地标，同一格的其他地标也保留各自的图片和介绍。
        var marks = place.Tile.LandMarkIds.Select(LandMarkMgr.Instance.GetById).Where(m => m.IsActive).ToArray();
        if (marks.Length > 0)
        {
            AddHeading("地标", $"{marks.Length} 处");
            foreach (var mark in marks) AddLandmark(catalog.LandMarks[mark.DefineId]);
        }

        var people = data.People.GetValueOrDefault(tile) ?? [];
        AddHeading("在场人物", people.Count == 0 ? "此地无人" : $"{people.Count} 人");
        var groups = new Dictionary<Sect, int>();
        foreach (var npc in people)
        {
            var memberships = SectMgr.Instance.GetByMember(npc.Id);
            foreach (var sect in memberships) groups[sect] = groups.GetValueOrDefault(sect) + 1;
            string affiliation = memberships.Length == 0 ? "散修" : string.Join("、", memberships.Select(s => s.Name));
            AddPerson(npc, affiliation);
        }
        if (groups.Count > 0)
        {
            AddHeading("在场势力", $"{groups.Count} 方");
            foreach (var (sect, count) in groups)
                AddSect(sect, $"在场 {count} 人  ·  共 {sect.MemberCount} 人");
        }
        var aura = data.Plane.GetEffectiveAura(tile);
        AddElements("五行元气", aura.Jin, aura.Mu, aura.Shui, aura.Huo, aura.Tu);
    }

    internal void ShowPerson(int npcId)
    {
        var npc = NpcMgr.Instance.GetById(npcId);
        var bio = NpcMgr.Instance.BioSystem.GetData(npcId);
        var location = data.Locations.TryGetValue(npcId, out var tile) ? data.Describe(tile) : null;
        string race = bio.NpcType switch
        {
            NpcTypes.NpcType.Monster => "妖族", NpcTypes.NpcType.Animal => "兽类", _ => "人族"
        };
        string sex = bio.Gender switch
        {
            NpcTypes.Gender.Male => "男  ·  ", NpcTypes.Gender.Female => "女  ·  ", _ => ""
        };
        string title = string.IsNullOrWhiteSpace(bio.NameData.DaoTitle) ? "" : $"道号 {bio.NameData.DaoTitle}\n";
        var traits = TraitMgr.Instance!.GetDefinitions(nameof(Npc), npcId);
        Begin("人物", npc.GetName(), $"{data.Realm(npc)}  ·  {data.Activity(npc)}",
            $"{title}{race}  ·  {sex}{npc.AgeWeeks / WorldDate.WeeksPerYear} 岁",
            string.Join("、", traits.Select(trait => trait.DisplayName)), location, npc);

        AddHeading("所在地点", location == null ? "不在此方天地" : "");
        if (location != null) AddLocation(location);
        var memberships = SectMgr.Instance.GetByMember(npcId);
        AddHeading("所属势力", memberships.Length == 0 ? "散修" : "");
        foreach (var sect in memberships) AddSect(sect, $"名册 {sect.MemberCount} 人");

        var affinity = npc.GetAffinity();
        AddElements("五行亲和", affinity.Jin, affinity.Mu, affinity.Shui, affinity.Huo, affinity.Tu);
        if (!data.CanTrain(npc)) return;
        trainingNpcId = npcId;
        train.Text = TrainMgr.Instance.GetByNpcId(npcId) == null ? "进入培养" : "继续培养";
        train.Show();
    }

    internal void ShowSect(int sectId)
    {
        var sect = SectMgr.Instance.GetById(sectId);
        var members = sect.GetMemberIds();
        int places = members.Where(data.Locations.ContainsKey).Select(id => data.Locations[id]).Distinct().Count();
        var banner = data.Banners.TryGetValue(sectId, out var tile) ? data.Describe(tile) : null;
        Begin(sect == data.Player ? "本门" : "势力", sect.Name,
            $"成员 {members.Count} 人  ·  分布于 {places} 处",
            sect.FoundedWeek is long week ? $"建宗于 {new WorldDate(week)}" : "", sect.Description, banner);

        // 旗记只跟随名册中的在场成员，既不推断驻地，也不将旗记格当成领土。
        if (banner != null)
        {
            AddHeading("旗记所在", "随成员位置");
            AddLocation(banner);
        }
        AddHeading("成员名册", members.Count == 0 ? "暂无成员" : $"{members.Count} 人");
        foreach (int id in members)
        {
            var npc = NpcMgr.Instance.GetById(id);
            string where = data.Locations.TryGetValue(id, out var at) ? Coordinates(at) : "不在此方天地";
            AddPerson(npc, where);
        }
    }

    private void Begin(string kind, string title, string summary, string details, string? description,
        ExplorationTile? place, Npc? npc = null)
    {
        GetNode<ScrollContainer>("%Scroll").ScrollVertical = 0;
        foreach (var child in rows.GetChildren())
        {
            rows.RemoveChild(child);
            child.QueueFree();
        }
        train.Hide();
        GetNode<Label>("%Kind").Text = kind;
        GetNode<Label>("%Title").Text = title;
        GetNode<Label>("%Summary").Text = summary;
        SetText(GetNode<Label>("%Details"), details);
        SetText(GetNode<Label>("%Description"), description);
        var landscape = GetNode<TextureRect>("%Landscape");
        landscape.Texture = place == null ? null : art.CellBackground(place, WorldTime.RandomSeed, data.Plane.Id.Value);
        actor.SetLook(npc == null ? null : BattleActorLook.FromData(npc.AppearanceData));
        GetNode<Control>("%Vista").Visible = landscape.Texture != null || actor.Visible;
    }

    private static void SetText(Label label, string? text)
    {
        label.Visible = !string.IsNullOrWhiteSpace(text);
        label.Text = text ?? "";
    }

    private static string Coordinates(TileId tile) => $"({tile.Q}, {tile.R})";
    private static string Region(ExplorationTile place) =>
        string.IsNullOrWhiteSpace(place.RegionName) ? "野外" : place.RegionName;

    private void AddHeading(string caption, string count = "")
    {
        var line = Heading.Instantiate<HBoxContainer>();
        line.GetNode<Label>("Caption").Text = caption;
        SetText(line.GetNode<Label>("Count"), count);
        rows.AddChild(line);
    }

    private void AddLocation(ExplorationTile place) =>
        AddLink($"{Region(place)}  ·  {place.Name}", $"{Coordinates(place.Tile.Id)}  {place.LandmarkName}",
            () => TileRequested?.Invoke(place.Tile.Id));

    private void AddPerson(Npc npc, string detail) =>
        AddLink($"{npc.GetName()}  ·  {data.Realm(npc)}", $"{detail}  ·  {data.Activity(npc)}",
            () => PersonRequested?.Invoke(npc.Id));

    private void AddSect(Sect sect, string detail) =>
        AddLink(sect == data.Player ? $"本门  ·  {sect.Name}" : sect.Name, detail,
            () => SectRequested?.Invoke(sect.Id));

    private void AddLink(string title, string detail, Action open)
    {
        var link = Link.Instantiate<Button>();
        link.GetNode<Label>("Line/Words/Title").Text = title;
        link.GetNode<Label>("Line/Words/Detail").Text = detail;
        link.TooltipText = $"{title}\n{detail}";
        link.Pressed += open;
        rows.AddChild(link);
    }

    private void AddLandmark(LandMarkDefine mark)
    {
        var view = Landmark.Instantiate<VBoxContainer>();
        view.GetNode<Label>("Header/Words/Name").Text = mark.DisplayName;
        view.GetNode<Label>("Header/Words/Kind").Text = mark.IsNatural ? "自然地标" : "人文地标";
        SetText(view.GetNode<Label>("Description"), mark.Explain);
        var image = string.IsNullOrWhiteSpace(mark.ImagePath) ? null : GameBootstrap.Assets.Texture(mark.ImagePath);
        if (image == null && !string.IsNullOrWhiteSpace(mark.ImagePath))
            GD.PushWarning($"[天下图] 无法加载地标 {mark.ID} 图片 {mark.ImagePath}");
        view.GetNode<TextureRect>("Header/Frame/Image").Texture = image ?? GameBootstrap.Assets.UiImage("map.landmark");
        rows.AddChild(view);
    }

    private void AddElements(string caption, float jin, float mu, float shui, float huo, float tu)
    {
        AddHeading(caption);
        var line = Elements.Instantiate<HBoxContainer>();
        line.GetNode<Label>("Jin").Text = $"金\n{jin:0.##}";
        line.GetNode<Label>("Mu").Text = $"木\n{mu:0.##}";
        line.GetNode<Label>("Shui").Text = $"水\n{shui:0.##}";
        line.GetNode<Label>("Huo").Text = $"火\n{huo:0.##}";
        line.GetNode<Label>("Tu").Text = $"土\n{tu:0.##}";
        rows.AddChild(line);
    }
}
