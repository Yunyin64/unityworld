using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.SectWorld;

/// <summary>同一局世界的组织视角。人员、地格与势力互相索引，只有明确进入培养才重新绑定成员。</summary>
public partial class SectWorldView : Control
{
    internal event Action<int, TileId?>? TrainingRequested;
    internal event Action? SaveRequested;
    internal event Action? HomeRequested;

    private readonly record struct Selection(TileId Tile, int? Person = null, int? Group = null);
    private readonly Stack<Selection> history = new();
    private SectAtlasData data = null!;
    private SectAtlas atlas = null!;
    private SectIndex index = null!;
    private SectInspector inspector = null!;
    private OptionButton aura = null!;
    private Button[] layers = [];
    private Button back = null!;
    private Control legend = null!;
    private Selection selection;
    private int? previous;
    private bool indexOpen = true;
    private bool Narrow => Size.X < 1330;

    /// <summary>面板、列表和地图共用同一条查看历史。</summary>
    public override void _Ready()
    {
        atlas = GetNode<SectAtlas>("%Atlas");
        index = GetNode<SectIndex>("%Index");
        inspector = GetNode<SectInspector>("%Inspector");
        legend = GetNode<Control>("%Legend");
        back = GetNode<Button>("%Back");
        var key = GetNode<Button>("%Key");
        var close = legend.GetNode<Button>("Center/Paper/Content/Close");
        GetNode<TextureRect>("%Seal").Texture = GameBootstrap.Assets.UiImage("recruitment.target");
        legend.VisibilityChanged += () => GetNode<Control>("Margin").FocusBehaviorRecursive =
            legend.Visible ? FocusBehaviorRecursiveEnum.Disabled : FocusBehaviorRecursiveEnum.Inherited;
        key.Pressed += () => { legend.Show(); close.GrabFocus(); };
        close.Pressed += () => { legend.Hide(); key.GrabFocus(); };
        back.Pressed += GoBack;
        GetNode<Button>("%ToggleIndex").Pressed += () => SetIndex(!index.Visible);
        GetNode<Button>("%SaveWorld").Pressed += () => SaveRequested?.Invoke();
        GetNode<Button>("%GoHome").Pressed += () => HomeRequested?.Invoke();
        GetNode<Button>("%Return").Pressed += Resume;
        GetNode<Timer>("%Dismiss").Timeout += () => GetNode<Control>("%Toast").Hide();

        atlas.TilePressed += tile => Inspect(new(tile), focus: false);
        atlas.SectPressed += ShowGroup;
        atlas.ScaleChanged += scale => GetNode<Label>("%Scale").Text = scale;
        atlas.HoverChanged += ShowPlace;
        index.PersonRequested += ShowPerson;
        index.SectRequested += ShowGroup;
        index.PlaceRequested += (tile, closeUp) => Inspect(new(tile), closeUp: closeUp);
        inspector.PersonRequested += ShowPerson;
        inspector.SectRequested += ShowGroup;
        inspector.TileRequested += tile => Inspect(new(tile), closeUp: true);
        inspector.TrainingRequested += id => TrainingRequested?.Invoke(id, null);
        inspector.CloseRequested += CloseInspector;
        GetNode<Button>("%Plus").Pressed += () => atlas.ZoomStep(1);
        GetNode<Button>("%Minus").Pressed += () => atlas.ZoomStep(-1);
        GetNode<Button>("%Fit").Pressed += atlas.FitWorld;
        GetNode<Button>("%Focus").Pressed += () => atlas.FocusTile(selection.Tile, true);
        layers = [GetNode<Button>("%Regions"), GetNode<Button>("%Groups"), GetNode<Button>("%Sites"), GetNode<Button>("%People")];
        foreach (var layer in layers)
        {
            layer.Toggled += on =>
            {
                layer.ThemeTypeVariation = on ? "SelectedButton" : "";
                atlas.SetLayers(layers[0].ButtonPressed, layers[1].ButtonPressed,
                    layers[2].ButtonPressed, layers[3].ButtonPressed);
            };
        }
        aura = GetNode<OptionButton>("%Aura");
        foreach (string label in new[] { "地貌", "金元气", "木元气", "水元气", "火元气", "土元气" }) aura.AddItem(label);
        aura.Select(0);
        aura.ItemSelected += value =>
        {
            atlas.SetAura((int)value);
            ShowPlace(null);
            if (value > 0) Notify("同色越亮，所选元气在本界越浓。指向地格可看数值。");
        };
        ConnectTravel();
        Resized += Arrange;
        atlas.Resized += ArrangeHints;
    }

    internal void Open(ExplorationSession session, int? previousNpcId)
    {
        previous = previousNpcId;
        data = new SectAtlasData(session.PlayerSect!, previousNpcId);
        selection = new(data.Origin);
        history.Clear();
        inspector.Hide();
        legend.Hide();
        back.Hide();
        GetNode<Control>("%Toast").Hide();
        GetNode<Button>("%Return").Visible = previous.HasValue;
        var census = GetNode<Label>("%Census");
        census.Text = $"{data.Player.Name}　·　门下 {data.Player.MemberCount} 人　　{data.Plane.Name}　{data.Sects.Count} 方势力　{data.Locations.Count} 人";
        census.TooltipText = census.Text;
        var date = WorldTime.CurrentDate;
        GetNode<Label>("%Today").Text = date.ToString();
        var moon = GetNode<TextureRect>("%Moon");
        moon.Texture = date.MoonPhase is { } phase ? GameBootstrap.Assets.UiImage($"calendar.{phase}") : null;
        index.Bind(data);
        index.Highlight(null, null, null);
        inspector.Bind(data);
        atlas.Bind(data);
        atlas.SelectTile(selection.Tile);
        PrepareTravelers();
        ShowPlace(null);
        Arrange();
    }

    private void ShowPerson(int npcId)
    {
        bool located = data.Locations.TryGetValue(npcId, out var place);
        Inspect(new(located ? place : selection.Tile, Person: npcId), located, closeUp: true);
    }

    private void ShowGroup(int sectId)
    {
        bool located = data.Banners.TryGetValue(sectId, out var place);
        Inspect(new(located ? place : selection.Tile, Group: sectId), located);
    }

    private void Inspect(Selection next, bool focus = true, bool closeUp = false, bool remember = true)
    {
        bool wasOpen = inspector.Visible;
        if (remember && wasOpen && next != selection) history.Push(selection);
        back.Visible = history.Count > 0;
        selection = next;
        inspector.Show();
        Arrange();
        if (next.Person is int id)
        {
            inspector.ShowPerson(id);
            int slot = travelers.IndexOf(id);
            if (slot >= 0) traveler.Select(slot);
        }
        else if (next.Group is int group) inspector.ShowSect(group);
        else inspector.ShowTile(next.Tile);
        index.Highlight(next.Person, next.Group, next.Tile);
        // 展开右栏会改变画布宽度。首次点格时让所选格保持可见。
        if (focus || !wasOpen) atlas.FocusTile(next.Tile, closeUp);
        else atlas.SelectTile(next.Tile);
        atlas.ShowMembers(next.Group);
        ClearRoute();
        ShowPlace(null);
    }

    private void GoBack()
    {
        if (history.TryPop(out var target)) Inspect(target, remember: false);
        else CloseInspector();
    }

    private void CloseInspector()
    {
        history.Clear();
        back.Hide();
        inspector.Hide();
        atlas.ShowMembers(null);
        index.Highlight(null, null, selection.Tile);
        Arrange();
    }

    private void ShowPlace(TileId? hover)
    {
        if (!IsVisibleInTree()) return;
        var tile = hover ?? selection.Tile;
        var place = data.Describe(tile);
        var label = GetNode<Label>("%Place");
        string region = string.IsNullOrWhiteSpace(place.RegionName) ? "" : $"{place.RegionName} · ";
        string mark = string.IsNullOrWhiteSpace(place.LandmarkName) ? "" : $" · {place.LandmarkName}";
        string at = data.People.TryGetValue(tile, out var list) ? $"　{list.Count} 人" : "";
        string text = $"({tile.Q}, {tile.R})　{region}{place.Name}{mark}{at}";
        if (aura.Selected > 0) text = $"{aura.GetItemText(aura.Selected)} {atlas.AuraAt(tile):0.##}　{text}";
        label.Text = label.TooltipText = text;
    }

    private void SetIndex(bool open)
    {
        indexOpen = open;
        if (open && Narrow) CloseInspector();
        Arrange();
    }

    private void Arrange()
    {
        if (data == null) return;
        index.Visible = indexOpen && (!Narrow || !inspector.Visible);
        GetNode<Button>("%ToggleIndex").ThemeTypeVariation = index.Visible ? "SelectedButton" : "";
        GetNode<Control>("%Seal").Visible = Size.X > 1024;
        GetNode<Control>("%Today").Visible = Size.X > 945;
        var moon = GetNode<TextureRect>("%Moon");
        moon.Visible = Size.X > 1100 && moon.Texture != null;
        GetNode<Control>("%DispatchTitle").Visible = Size.X > 1000;
        ArrangeHints();
    }

    private void ArrangeHints() => GetNode<Control>("%Hint").Visible = atlas.Size.X > 910;

    private void Resume()
    {
        if (previous is int id) TrainingRequested?.Invoke(id, null);
    }

    internal void Notify(string message)
    {
        GetNode<Label>("%Message").Text = message;
        GetNode<Control>("%Toast").Show();
        GetNode<Timer>("%Dismiss").Start();
    }

    /// <summary>查找优先于地图热键，返回依次退出图例、搜索、详情与天下。</summary>
    public override void _ShortcutInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (legend.Visible)
        {
            if (key.Keycode == Key.Escape) legend.Hide();
            else return;
        }
        else if (key.Keycode == Key.Escape)
        {
            if (!index.Visible || !index.ClearSearch())
            {
                if (inspector.Visible) GoBack();
                else if (route.Count > 0) ClearRoute();
                else Resume();
            }
        }
        else if (key.Keycode == Key.F && key.CtrlPressed)
        {
            SetIndex(true);
            index.FocusSearch();
        }
        else if (key.Keycode == Key.F && GetViewport().GuiGetFocusOwner() is not LineEdit) atlas.FitWorld();
        else return;
        GetViewport().SetInputAsHandled();
    }
}
